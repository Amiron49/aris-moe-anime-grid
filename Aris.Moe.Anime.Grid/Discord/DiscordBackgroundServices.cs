using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Aris.Moe.Anime.Grid.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Discord;

/// <summary>
/// Sends queued posts. Waits out Discord's rate limits, retries failures with backoff up to
/// <see cref="DiscordOptions.MaxAttempts"/> times, and stops posting to a server whose channel is gone or forbidden.
/// </summary>
public class DiscordOutboxSender(
    IServiceScopeFactory scopeFactory,
    DiscordOutboxSignal signal,
    IOptionsMonitor<DiscordOptions> options,
    TimeProvider timeProvider,
    ILogger<DiscordOutboxSender> logger) : BackgroundService
{
    public static readonly TimeSpan KeepSentFor = TimeSpan.FromDays(7);
    private DateTimeOffset _lastCleanup = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CurrentValue.BackgroundSending)
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (options.CurrentValue.Enabled)
                    await SendDue(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Sending Discord posts failed.");
            }

            try
            {
                await signal.Wait(options.CurrentValue.SendInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Sends every post that is due. Returns how many were sent.
    /// </summary>
    public async Task<int> SendDue(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
        var client = scope.ServiceProvider.GetRequiredService<IDiscordRestClient>();
        var posts = scope.ServiceProvider.GetRequiredService<DiscordPosts>();
        var now = timeProvider.GetUtcNow();

        // SQLite can't compare DateTimeOffset in SQL; the pending list is small, so the due check runs here.
        var pending = await db.DiscordOutbox.Where(o => o.SentAt == null && o.Error == null).ToListAsync(ct);
        var sent = 0;
        foreach (var row in pending.Where(o => o.NextAttemptAt <= now).OrderBy(o => o.CreatedAt))
        {
            DiscordMessage? message;
            try
            {
                message = await posts.Build(row, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Building Discord post {Id} failed.", row.Id);
                Fail(row, now, "Could not build the post.");
                continue;
            }

            if (message == null)
            {
                row.Error = "Nothing to post any more.";
                continue;
            }

            var result = await client.CreateMessage(row.ChannelId, message, ct);
            if (result.Success)
            {
                row.SentAt = now;
                sent++;
            }
            else if (result.RetryAfter is { } wait)
            {
                row.NextAttemptAt = now + wait;
                await db.SaveChangesAsync(ct);
                break; // rate limited: the rest waits too
            }
            else if (result.ChannelUnreachable)
            {
                row.Error = $"Channel not reachable ({(int)result.Status}).";
                await DisableChannel(db, row.GuildId, row.ChannelId, ct);
                logger.LogWarning("Discord channel {Channel} in server {Guild} is not reachable; posting there is off.",
                    row.ChannelId, row.GuildId);
            }
            else
            {
                Fail(row, now, $"{(int)result.Status}: {result.Error}");
            }

            await db.SaveChangesAsync(ct);
        }

        await db.SaveChangesAsync(ct);

        if (now - _lastCleanup > TimeSpan.FromHours(1))
        {
            _lastCleanup = now;
            var old = (await db.DiscordOutbox.Where(o => o.SentAt != null || o.Error != null).ToListAsync(ct))
                .Where(o => o.CreatedAt < now - KeepSentFor).ToList();
            db.DiscordOutbox.RemoveRange(old);
            await db.SaveChangesAsync(ct);
        }

        return sent;
    }

    private void Fail(DbDiscordOutbox row, DateTimeOffset now, string error)
    {
        row.Attempts++;
        if (row.Attempts >= options.CurrentValue.MaxAttempts)
        {
            row.Error = error.Length > 256 ? error[..256] : error;
            logger.LogWarning("Gave up on Discord post {Id}: {Error}", row.Id, error);
            return;
        }

        row.NextAttemptAt = now + TimeSpan.FromMinutes(Math.Pow(2, row.Attempts - 1));
    }

    private static async Task DisableChannel(GridDbContext db, ulong guildId, ulong channelId, CancellationToken ct)
    {
        var guild = await db.DiscordGuilds.FirstOrDefaultAsync(g => g.GuildId == guildId, ct);
        if (guild?.ChannelId == channelId)
            guild.ChannelId = null;

        // Other posts to the same channel would fail the same way.
        foreach (var other in db.DiscordOutbox.Local.Where(o => o.ChannelId == channelId && o.SentAt == null && o.Error == null))
            other.Error = "Channel not reachable.";
    }
}

/// <summary>
/// Queues the daily announcement at every rollover (and right after startup, if the rollover was recent).
/// </summary>
public class DiscordAnnouncer(
    IServiceScopeFactory scopeFactory,
    IPuzzleClock clock,
    IOptionsMonitor<DiscordOptions> options,
    TimeProvider timeProvider,
    ILogger<DiscordAnnouncer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var sinceRollover = timeProvider.GetUtcNow() - (clock.NextRollover - TimeSpan.FromDays(1));
        if (sinceRollover <= options.CurrentValue.AnnouncementCatchUp)
            await Announce(clock.Today, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var wait = clock.NextRollover - timeProvider.GetUtcNow() + TimeSpan.FromSeconds(5);
            try
            {
                await Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.FromSeconds(5), timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await Announce(clock.Today, stoppingToken);
        }
    }

    public async Task Announce(DateOnly date, CancellationToken ct)
    {
        if (!options.CurrentValue.Enabled)
            return;

        try
        {
            using var scope = scopeFactory.CreateScope();
            var queued = await scope.ServiceProvider.GetRequiredService<DiscordOutboxQueue>().QueueAnnouncements(date, ct);
            if (queued > 0)
                logger.LogInformation("Queued {Count} Discord announcements for {Date}.", queued, date);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Queueing Discord announcements failed.");
        }
    }
}

/// <summary>
/// Registers the slash command with Discord on startup.
/// </summary>
public class DiscordCommandRegistrar(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<DiscordOptions> options,
    ILogger<DiscordCommandRegistrar> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.CurrentValue;
        if (!o.Enabled || !o.RegisterCommands || string.IsNullOrEmpty(o.ApplicationId) || string.IsNullOrEmpty(o.BotToken))
            return;

        using var scope = scopeFactory.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDiscordRestClient>()
            .OverwriteCommands(DiscordInteractions.Commands(), stoppingToken);
        if (result.Success)
            logger.LogInformation("Registered the /{Command} and /{Autopost} Discord commands.", DiscordInteractions.CommandName,
                DiscordInteractions.AutopostCommandName);
        else
            logger.LogWarning("Registering Discord commands failed: {Status} {Error}", result.Status, result.Error);
    }
}

public static class DiscordServiceCollectionExtensions
{
    public static IServiceCollection AddDiscordBot(this IServiceCollection services)
    {
        services.AddOptions<DiscordOptions>().BindConfiguration(DiscordOptions.SectionName);
        services.AddGridImageRenderer();
        services.AddHttpClient<IDiscordRestClient, DiscordRestClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<DiscordOutboxSignal>();
        services.AddSingleton<DiscordLinkTokens>();
        services.AddSingleton<GridFinishedNotifier>();
        services.AddScoped<DiscordOutboxQueue>();
        services.AddScoped<DiscordPosts>();
        services.AddScoped<DiscordInteractions>();
        services.AddScoped<AdminDiscordService>();
        services.AddHostedService<DiscordCommandRegistrar>();
        services.AddSingleton<DiscordAnnouncer>();
        services.AddHostedService(sp => sp.GetRequiredService<DiscordAnnouncer>());
        services.AddSingleton<DiscordOutboxSender>();
        services.AddHostedService(sp => sp.GetRequiredService<DiscordOutboxSender>());
        return services;
    }
}
