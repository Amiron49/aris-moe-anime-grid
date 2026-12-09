using System.Collections.Concurrent;
using Aris.Moe.Anime.Grid.Core.Alerts;
using Aris.Moe.Anime.Grid.RateLimiting;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Hard caps against abuse, on top of the rate limits: they bound how big the database (and its backup) can get.
/// </summary>
public class LimitsOptions
{
    public const string SectionName = "Limits";

    /// <summary>
    /// New players (guest cookies) one IP address (an IPv6 /64) may create per UTC day. 0 turns the cap off. Generous,
    /// because many people can share one address (mobile networks, campuses).
    /// </summary>
    public int NewPlayersPerIpPerDay { get; set; } = 50;

    /// <summary>
    /// Guesses one grid takes, right or wrong. 0 turns the cap off.
    /// </summary>
    public int MaxGuessesPerGrid { get; set; } = 2000;

    /// <summary>
    /// An alert goes out once the database file (with its WAL) is this big. 0 turns it off.
    /// </summary>
    public long DatabaseAlertSizeMb { get; set; } = 500;

    /// <summary>
    /// From this size on no new players are created; existing ones keep playing. 0 turns it off.
    /// </summary>
    public long DatabaseMaxSizeMb { get; set; } = 1024;

    public TimeSpan DatabaseSizeCheckInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The SQLite file. Set by Program.cs; null with the in-memory database, which has no size to watch.
    /// </summary>
    public string? DatabaseFile { get; set; }
}

/// <summary>
/// A new player was turned away (see <see cref="NewPlayerGuard"/>). Answered as a problem response, not logged as an
/// error.
/// </summary>
public class NewPlayerRefusedException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// The size of the database file, checked every minute by <see cref="DatabaseSizeMonitor"/>.
/// </summary>
public class DatabaseSize(IOptionsMonitor<LimitsOptions> options, IAlerts alerts)
{
    private const long Mb = 1024 * 1024;

    public long? Bytes { get; private set; }

    public bool IsFull => Bytes is { } bytes && options.CurrentValue.DatabaseMaxSizeMb > 0 &&
                          bytes >= options.CurrentValue.DatabaseMaxSizeMb * Mb;

    /// <summary>
    /// Records a new size and raises an alert above either limit (the alert cooldown keeps that to one an hour).
    /// </summary>
    public void Update(long? bytes)
    {
        Bytes = bytes;
        if (bytes is not { } size)
            return;

        var o = options.CurrentValue;
        var sizeMb = size / Mb;
        if (IsFull)
            alerts.Raise(AlertKind.DatabaseFull,
                $"The database is {sizeMb} MB, over the {o.DatabaseMaxSizeMb} MB limit: no new players are created " +
                "until it shrinks or the limit (Limits__DatabaseMaxSizeMb) goes up. Existing players still play.");
        else if (o.DatabaseAlertSizeMb > 0 && size >= o.DatabaseAlertSizeMb * Mb)
            alerts.Raise(AlertKind.DatabaseSizeWarning,
                $"The database is {sizeMb} MB (alert at {o.DatabaseAlertSizeMb} MB). New players stop at " +
                $"{o.DatabaseMaxSizeMb} MB.");
    }

    /// <summary>
    /// The database file plus its WAL, or null when there is no file.
    /// </summary>
    public static long? Measure(string? databaseFile)
    {
        if (string.IsNullOrEmpty(databaseFile) || !File.Exists(databaseFile))
            return null;
        var wal = databaseFile + "-wal";
        return new FileInfo(databaseFile).Length + (File.Exists(wal) ? new FileInfo(wal).Length : 0);
    }
}

public class DatabaseSizeMonitor(
    DatabaseSize size,
    IOptionsMonitor<LimitsOptions> options,
    TimeProvider timeProvider,
    ILogger<DatabaseSizeMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrEmpty(options.CurrentValue.DatabaseFile))
            return;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    size.Update(DatabaseSize.Measure(options.CurrentValue.DatabaseFile));
                }
                catch (IOException ex)
                {
                    logger.LogWarning("Could not measure the database file: {Error}", ex.Message);
                }

                var interval = options.CurrentValue.DatabaseSizeCheckInterval;
                await Task.Delay(interval > TimeSpan.Zero ? interval : TimeSpan.FromMinutes(1), timeProvider, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}

/// <summary>
/// Decides whether a request may create a new player: not when the database is over its size limit, and not past the
/// per-IP daily cap. Counts are kept in memory, so a restart resets them.
/// </summary>
public class NewPlayerGuard(IOptionsMonitor<LimitsOptions> options, DatabaseSize databaseSize, TimeProvider timeProvider)
{
    // Enough for any real day; a flood of distinct addresses past this just starts the counts over.
    private const int MaxTrackedAddresses = 200_000;

    private readonly Lock _lock = new();
    private readonly ConcurrentDictionary<string, int> _counts = new();
    private DateOnly _day;

    /// <summary>
    /// Counts a new player for the request's address, or throws <see cref="NewPlayerRefusedException"/>.
    /// </summary>
    public void Admit(HttpContext context)
    {
        if (databaseSize.IsFull)
            throw new NewPlayerRefusedException(StatusCodes.Status503ServiceUnavailable,
                "The game isn't taking new players right now. Please try again later.");

        var limit = options.CurrentValue.NewPlayersPerIpPerDay;
        if (limit <= 0)
            return;

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        lock (_lock)
        {
            if (today != _day || _counts.Count > MaxTrackedAddresses)
            {
                _counts.Clear();
                _day = today;
            }
        }

        var address = RateLimits.ClientAddress(context.Connection.RemoteIpAddress);
        var count = _counts.AddOrUpdate(address, 1, (_, c) => c + 1);
        if (count > limit)
            throw new NewPlayerRefusedException(StatusCodes.Status429TooManyRequests,
                "Too many new players from your network today. Please keep using the browser you already play in, " +
                "or try again tomorrow.");
    }
}

/// <summary>
/// Answers <see cref="NewPlayerRefusedException"/> with its status code and a problem response.
/// </summary>
public class NewPlayerRefusedHandler(IProblemDetailsService problemDetails, TimeProvider timeProvider) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        if (exception is not NewPlayerRefusedException refused)
            return false;

        httpContext.Response.StatusCode = refused.StatusCode;
        if (refused.StatusCode == StatusCodes.Status429TooManyRequests)
        {
            var now = timeProvider.GetUtcNow();
            var midnight = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
            httpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling((midnight - now).TotalSeconds)).ToString();
        }

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = refused.StatusCode,
                Title = refused.StatusCode == StatusCodes.Status503ServiceUnavailable
                    ? "No new players right now."
                    : "Too many new players.",
                Detail = refused.Message
            }
        });
    }
}
