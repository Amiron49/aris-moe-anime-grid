# Data and ops

## Goal

Make the anime data and the app reliable enough to run in production: stable IDs, correct scores, schema migrations, a deployable container, and no template leftovers.

## Depends on

Nothing. This is the first thing to build; most other plans assume stable anime IDs and working migrations.

## Current state

- `OfflineAnimeRepository` loads the anime-offline-database JSONL into memory and caches it forever. `OfflineAnimeOptions.FilePath` defaults to `example-anime-offline-database.jsonl`.
- `OfflineAnimeDatabaseUpdateService` calls `OfflineAnimeDatabaseUpdater.Update` on startup and every 24 hours. The updater:
  - writes straight over the live file (`FileMode.Create`), so a read during a download sees a half-written file,
  - keeps the last release tag only in memory, so every restart downloads again,
  - never tells the repository to reload, so the new data is only used after a restart.
- IDs come from the MyAnimeList URL, then AniList. The final fallback is `sources[0].GetHashCode()`, which is **randomized per process in .NET**, so those IDs change on every restart and saved grid entries break.
- `OfflineScore` reads `WeightedMean`, which the current schema doesn't have (it has `arithmeticGeometricMean`, `arithmeticMean`, `median`). The score always falls back to `arithmeticMean`.
- `Top` is computed from score rank at load time. Anime without a score get ranked last but still get a `Top` value.
- All relations are mapped as `RelationType.Other`.
- EF Core: dev uses SQLite in memory with `EnsureCreated()`. Prod calls `Migrate()`, but there are no migrations. `PostgresGridDbContextFactory` exists for design-time tooling.
- `DbGridDefinition.CreatedAt` is never set.
- `WeatherForecast` controller and model are still present.
- The Dockerfile restores only the web csproj before copying the rest, so restore can't see the referenced projects. compose has no Postgres service. Nothing in the image builds the frontend.
- Tests: `Aris.Moe.Anime.Grid.Core.Tests` (TUnit + NSubstitute) covers Core and OfflineAnimeDb. There are no tests for DataAccess or the web project.

## Decisions

- **Hosting:** probably DigitalOcean. Everything ships as Docker, so the provider shouldn't matter much.
- **Database (changed 2026-12-08):** one SQLite file on the data volume instead of Postgres, backed up continuously by Litestream to S3-compatible storage. One small VPS runs one container; a nightly `pg_dump` would have been needed anyway, and Litestream gives a backup seconds behind with no database server. See `docs/deploy.md`.
- **Anime without a MAL or AniList ID:** dropped from the pool.
- **Anime that disappears after a DB update:** the grid shows a placeholder (`AnimeInfo.UnresolveAbleAnime` on the backend, a placeholder tile in the frontend).
- **`Top` rank:** not frozen. Always use whatever the current database says.
- **Popularity:** from the AniList API. Top 500 by popularity, refreshed weekly, plus single lookups for picked anime. Short-lived caching only, no mirroring or long-term storage.

## Design

### Anime ID

- Prefer the MAL ID. If there's none, use the AniList ID **offset into a separate range** (for example `1_000_000_000 + aniListId`) so a MAL ID and an AniList ID can never collide.
- If neither exists, skip the entry and log a count at load time.

### Reloading the anime data

- `IAnimeRepository` gets a `Reload()` (or the repository subscribes to an `IAnimeDataChanged` signal).
- The updater downloads to `<FilePath>.tmp`, validates it (first line is metadata, at least N entries parse), then `File.Move(tmp, FilePath, overwrite: true)` and triggers the reload.
- The repository builds the new array completely, then swaps the cached reference in one step. Readers never see a half-built cache.
- The release tag is written next to the file (`<FilePath>.tag`) so restarts don't re-download.

### Configuration (appsettings)

```json
"OfflineAnime": {
  "FilePath": "data/anime-offline-database.jsonl",
  "Repository": "cedya77/anime-offline-database", // manami-project's original was archived 2026-07-04
  "StaleAfter": "21.00:00:00",                    // alert when the latest release is older than this
  "UpdateInterval": "1.00:00:00"
},
"ConnectionStrings": { "DefaultConnection": "..." }
```

### AniList popularity client

`IAnimePopularity` (Core), implemented by `AniListPopularityStore` in the `Aris.Moe.Anime.Grid.DataAccess.AniList` project.

```csharp
public record PopularityEntry(int Rank, int Popularity);

public interface IAnimePopularity
{
    bool IsLoaded { get; }
    DateTimeOffset? FetchedAt { get; }
    int Count { get; }
    PopularityEntry? Get(AnimeInfo anime);   // matched by AnimeInfo.MalId, then AnimeInfo.AniListId
    int? Rank(AnimeInfo anime);
}
```

Single lookups (not built yet) will add `Task<int?> LookupPopularity(AnimeInfo anime, CancellationToken ct)`.

- **Top 500:** `AniListPopularityRefreshService : BackgroundService`. On startup and then weekly, fetch 10 pages of `Page(page: n, perPage: 50) { media(type: ANIME, sort: POPULARITY_DESC) { id idMal popularity } }`, 3 seconds apart. Keep only `id`, `idMal`, popularity count and rank. Match to offline DB anime by MAL ID first, else AniList ID. Swap the in-memory list in one step.
- **Restart cache:** write the list to `data/anilist-top500.json` with a fetch timestamp. On startup, use it only if it's less than 7 days old, otherwise refetch. Overwritten every week, never accumulated. This is the "short-lived local cache" AniList allows.
- **Single lookups:** `Media(idMal: X, type: ANIME) { id popularity rankings { rank type allTime } }`. In-memory cache with a 7-day expiry, max 5,000 entries. Never written to disk or the database.
- **Rate limits:** AniList allows [90 requests per minute, currently degraded to 30](https://docs.anilist.co/guide/rate-limiting). Requests are spaced 3 seconds apart (20 per minute). On HTTP 429, respect `Retry-After` and let callers fall back to the proxy.
- **Failure:** if the weekly fetch fails, keep the old list until it's 7 days past expiry, retry every hour, and log a warning.
- **Naming:** AniList's terms say an app with "AniList" in its name must be marked unofficial. "Anime Grid" doesn't use the name, so nothing to do. Add a "Popularity data from AniList" credit in the footer as a courtesy.

Config:

```json
"AniList": {
  "Endpoint": "https://graphql.anilist.co",
  "TopCount": 500,
  "RefreshInterval": "7.00:00:00",
  "DelayBetweenRequests": "00:00:03",
  "CacheFilePath": "data/anilist-top500.json",
  "CacheMaxAge": "7.00:00:00"
}
```

### Migrations

- Migrations live in `Aris.Moe.Anime.Grid.DataAccess.Sqlite` (Postgres until 2026-12-08) and are created with `dotnet ef migrations add <Name> --project Aris.Moe.Anime.Grid.DataAccess.Sqlite --startup-project Aris.Moe.Anime.Grid --context SqliteGridDbContext`.
- Dev keeps SQLite in memory with `EnsureCreated()`.
- Every plan that changes the schema adds its own migration.

### Container

- One image: the .NET build stage, a Node stage that builds the Angular app with pnpm, and the runtime stage with the Angular output in `wwwroot`.
- A volume for `data/` so the anime JSONL survives restarts.
- ~~`compose.yaml` adds `postgres:17`~~ Replaced 2026-12-08: no database container. The SQLite file is on the `data/` volume and Litestream runs inside the app container (`docker-entrypoint.sh`).

## Tasks

1. **Stable IDs.** Change `OfflineAnimeRepository.ExtractId`: MAL, then offset AniList, else skip. Remove the `GetHashCode` fallback. Tests: the same file loaded twice gives the same IDs, entries without either ID are skipped, MAL and AniList IDs can't collide.
2. **Score mapping.** Update `OfflineScore` to `ArithmeticGeometricMean`, `ArithmeticMean`, `Median`. Use `ArithmeticGeometricMean ?? ArithmeticMean ?? Median`. Test against the example JSONL.
3. **Top rank.** Only rank anime that have a score. Unscored anime get `Top = null`.
4. **Safe updates.** Download to a temp file, validate, atomic move, persist the tag, trigger the repository reload. Tests: a failed download leaves the old file in place, a successful one causes a reload.
5. **Atomic cache swap** in `OfflineAnimeRepository` (build, then swap the reference).
6. **Initial migration.** Add the `InitialCreate` migration for Postgres. Add a short `docs/migrations.md` with the commands.
7. **Set `CreatedAt`** on `DbGridDefinition` when saving.
8. **Cleanup.** Delete `WeatherForecast.cs` and `WeatherForecastController.cs`. Remove the `.http` sample entries for them.
9. **Dockerfile.** Copy all csproj files (or the whole solution) before `dotnet restore`. Add the Node/pnpm stage once the frontend exists (see the frontend plan). Mount `data/`.
10. **compose.** Add Postgres with a volume and healthcheck. Pass the connection string through an environment variable.
11. **Health check.** `app.MapHealthChecks("/health")` with a DbContext check and an "anime data loaded" check.
12. **DataAccess tests.** New `Aris.Moe.Anime.Grid.DataAccess.Tests` project (TUnit) running repositories against SQLite in memory. Start with `GridRepository` and `AnimeGridRepository` round trips.
13. **AniList client.** *Top 500 part implemented 2026-12-08 (`Aris.Moe.Anime.Grid.DataAccess.AniList`, `IAnimePopularity` in Core, `AnimeInfo.MalId`/`AniListId`). Single `Media` lookups still to do.* New project with `AniListPopularityClient`, the weekly refresh service, the restart cache, the lookup cache and the rate limiter. Tests with a fake HTTP handler: paging, ID mapping (MAL and AniList-only), 429 handling, expired restart cache is ignored.
14. **Health check for popularity.** Report degraded (not unhealthy) when the top 500 list isn't loaded.
15. **Later: deploy.** A small VPS running compose, HTTPS for `anime-grid.aris.moe` through a reverse proxy, structured logging. Database backups are Litestream (done 2026-12-08, `docs/deploy.md`).

## Done when

- Restarting the app never changes an anime's ID, and saved grids still resolve.
- A new offline DB release is picked up without a restart, and a broken download doesn't take the app down.
- `docker compose up` starts the app from scratch, restores the database from the Litestream backup if the file is missing, and applies migrations.
- `/health` reports healthy.
- No WeatherForecast code remains.
- The top 500 popularity list loads within a minute of start, refreshes weekly, and the app keeps working when AniList is down.
