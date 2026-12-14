using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.Alerts;
using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Core.Search;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.AniList;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Aris.Moe.Anime.Grid.DataAccess.Sqlite;
using Aris.Moe.Anime.Grid.Metrics;
using Aris.Moe.Anime.Grid.Discord;
using Aris.Moe.Anime.Grid.RateLimiting;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Enums as names and numbers as plain numbers. The OpenAPI document reads the minimal-API options, so both are set.
builder.Services.AddControllers().AddJsonOptions(o => ConfigureJson(o.JsonSerializerOptions));
builder.Services.ConfigureHttpJsonOptions(o => ConfigureJson(o.SerializerOptions));
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();

var inMemoryDatabase = builder.Configuration.GetValue("Database:UseSqliteInMemory", builder.Environment.IsDevelopment());

// Production uses one SQLite file (backed up by Litestream, see docs/deploy.md); development and tests use SQLite in
// memory, which starts empty on every run.
var databaseFile = inMemoryDatabase ? null : new SqliteConnectionStringBuilder(
    builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=data/anime-grid.db").DataSource;

// Keys for the player cookie, stored in the database (see CookieKeys).
builder.Services.AddCookieKeys(inDatabase: !inMemoryDatabase);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<NewPlayerRefusedHandler>();

// Discord webhook alerts (Alerts:DiscordWebhookUrl or ALERT_DISCORD_WEBHOOK_URL); without a URL nothing is sent.
builder.Services.AddGridAlerts(builder.Configuration);

// Hard caps: new players per IP per day, guesses per grid, and the database size.
builder.Services.AddOptions<LimitsOptions>().BindConfiguration(LimitsOptions.SectionName)
    .PostConfigure(o => o.DatabaseFile ??= databaseFile is null ? null : Path.GetFullPath(databaseFile));
builder.Services.AddSingleton<DatabaseSize>();
builder.Services.AddSingleton<NewPlayerGuard>();
builder.Services.AddHostedService<DatabaseSizeMonitor>();

// Players are anonymous and identified by a long-lived cookie that holds their player ID.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = PlayerIdentity.CookieName;
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromDays(400);
        o.SlidingExpiration = true;
        // This is an API: answer with status codes instead of redirecting to a login page.
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
        // Promoting or demoting an admin reaches their cookie within a minute.
        o.Events.OnValidatePrincipal = AdminRoles.Validate;
    })
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, AdminKeyAuthenticationHandler>(
        AdminKeyAuthenticationHandler.SchemeName, null);

builder.Services.AddExternalLogins(builder.Configuration);

// Admins are signed-in players with IsAdmin set, or requests with the admin key.
builder.Services.AddAuthorization(o => o.AddPolicy(AdminKey.Policy, p => p
    .AddAuthenticationSchemes(AdminKeyAuthenticationHandler.SchemeName, CookieAuthenticationDefaults.AuthenticationScheme)
    .RequireRole(AdminKey.Role)));

// Accounts: ASP.NET Identity with passkeys only (no passwords), on the same IDs as players.
builder.Services.AddIdentityCore<DbAccount>(o =>
    {
        o.Stores.SchemaVersion = IdentitySchema.Version;
        o.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<GridDbContext>();
builder.Services.AddOptions<IdentityPasskeyOptions>().BindConfiguration("Accounts:Passkeys");
builder.Services.TryAddScoped<IPasskeyHandler<DbAccount>, PasskeyHandler<DbAccount>>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AccountDtoFactory>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddSingleton<AdminRoles>();
builder.Services.AddDiscordBot();
builder.Services.AddGridRateLimiting(builder.Configuration);

builder.Services.AddOptions<AdminOptions>().BindConfiguration(AdminOptions.SectionName);
builder.Services.AddOptions<DailyPuzzleOptions>().BindConfiguration(DailyPuzzleOptions.SectionName)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<RestrictionOptions>().BindConfiguration(RestrictionOptions.SectionName);
builder.Services.AddOptions<ScoringOptions>().BindConfiguration(ScoringOptions.SectionName);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddGridDataAccess();
builder.Services.AddOfflineAnimeRepository();
builder.Services.AddAniListPopularity();
builder.Services.AddAnimeRestrictionSerializers();

builder.Services.AddSingleton<IPuzzleClock, PuzzleClock>();
builder.Services.AddSingleton<IAnimeSearch, InMemoryAnimeSearch>();
builder.Services.AddSingleton<ObscurityProxyProvider>();
builder.Services.AddSingleton<IAnimeRarity, AnimeRarity>();
builder.Services.AddSingleton<AdminAnimeService>();
builder.Services.AddSingleton<ScoreRecalculationService>();
builder.Services.AddScoped<IDailyPuzzleService, DailyPuzzleService>();
builder.Services.AddScoped<PlayerIdentity>();
builder.Services.AddScoped<PlayerGridService>();
builder.Services.AddScoped<GridDrafts>();
builder.Services.AddScoped<NerfVoteService>();
builder.Services.AddHostedService<NerfVoteCloser>();
builder.Services.AddOptions<TemporaryGridOptions>().BindConfiguration(TemporaryGridOptions.SectionName);
builder.Services.AddHostedService<TemporaryGridCleanupService>();
builder.Services.AddMemoryCache(o => o.SizeLimit = 100_000);
builder.Services.AddOptions<PlayerOptions>().BindConfiguration(PlayerOptions.SectionName);
builder.Services.AddHostedService<PlayerCleanupService>();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<GridDbContext>("database")
    .AddCheck<AnimeDataHealthCheck>("anime-data")
    .AddCheck<PopularityHealthCheck>("anilist-popularity");
builder.Services.AddHostedService<DailyGridScheduler>();

// The live server dashboard in the admin area.
builder.Services.AddOptions<ServerMetricsOptions>().BindConfiguration(ServerMetricsOptions.SectionName)
    .PostConfigure(o =>
    {
        o.DatabaseFile ??= databaseFile is null ? null : Path.GetFullPath(databaseFile);
        o.DataDirectory ??= builder.Environment.ContentRootPath;
    });
builder.Services.AddSingleton<ServerMetrics>();
if (builder.Configuration.GetValue($"{ServerMetricsOptions.SectionName}:Enabled", true))
    builder.Services.AddHostedService<ServerMetricsSampler>();

if (inMemoryDatabase)
{
    // A named in-memory database that lives as long as this connection stays open. Every DbContext opens its own
    // connection to it: one connection shared between requests and background services fails when they overlap.
    var inMemoryConnectionString = new SqliteConnectionStringBuilder
    {
        DataSource = $"anime-grid-{Guid.NewGuid():N}",
        Mode = SqliteOpenMode.Memory,
        Cache = SqliteCacheMode.Shared
    }.ToString();
    var connection = new SqliteConnection(inMemoryConnectionString);
    connection.Open();
    builder.Services.AddSingleton(connection);
    builder.Services.AddDbContext<GridDbContext, SqliteGridDbContext>(options => options.UseSqlite(inMemoryConnectionString));
}
else
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databaseFile!))!);
    var connectionString = SqliteFile.ConnectionString(databaseFile!);
    builder.Services.AddDbContext<GridDbContext, SqliteGridDbContext>(options => options.UseSqliteFile(connectionString));
}

// The build-time OpenAPI generator runs this file too; it must not start background work or touch a database.
var isGeneratingOpenApi = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
if (isGeneratingOpenApi)
    builder.Services.RemoveAll<IHostedService>();

var app = builder.Build();

// Tag clue explanations come from an embedded JSON file; load it now so a broken file stops startup.
app.Logger.LogInformation("Loaded {Count} tag explanations.", TagHelp.EnsureLoaded());

if (!isGeneratingOpenApi)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
    if (inMemoryDatabase)
    {
        db.Database.EnsureCreated();
    }
    else
    {
        db.UseWal();
        db.Database.Migrate();
    }
}

// First, so everything after sees the client's address and scheme instead of the reverse proxy's.
app.UseGridForwardedHeaders();
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHttpsRedirection();
}

// index.html must be revalidated so a deploy is picked up at once: a cached copy points at hashed chunks the new
// image no longer has. The hashed bundles themselves never change under their name, so they can be cached for good.
// Angular's output-hashed bundles, e.g. chunk-B0sBfLHe.js, main-IX4J5FU6.js, styles-5INURTSO.css.
var hashedBundle = new System.Text.RegularExpressions.Regex(@"^(chunk|main|polyfills|styles)-[A-Za-z0-9_-]{8}\.(js|css)$");
var staticFileOptions = new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var name = ctx.File.Name;
        if (name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            ctx.Context.Response.Headers.CacheControl = "no-cache";
        else if (hashedBundle.IsMatch(name))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    }
};

app.UseDefaultFiles();
app.UseStaticFiles(staticFileOptions);

app.UseAuthentication();
// After authentication, so requests count against their player; before anything that touches the database.
app.UseRateLimiter();
app.UseAuthorization();

// Creates the player's row on their first visit and keeps LastSeenAt current (at most daily).
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
        await context.RequestServices.GetRequiredService<PlayerIdentity>().Touch();
    await next();
});

app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = HealthResponse.Write
});

app.MapControllers();

// The Angular app handles every other route.
app.MapFallbackToFile("index.html", staticFileOptions);

app.Run();

static void ConfigureJson(System.Text.Json.JsonSerializerOptions options)
{
    options.Converters.Add(new JsonStringEnumConverter());
    options.NumberHandling = JsonNumberHandling.Strict;
}

public partial class Program;
