# Daily puzzle

## Goal

Every day there is exactly one grid for everyone, generated automatically ahead of time, varied from day to day, and fair in difficulty.

## Depends on

- Data and ops: stable IDs (grids reference restriction values, and player grids reference anime IDs), migrations.

## Current state

- `GridDefinition.Generate(anime, size)` produces a viable square grid using backtracking over candidate restrictions. Bounds are hardcoded (`MinimumViableAnimeBetweenTwoRestrictions = 50`, `Maximum... = 1000`, `maxAttempts = 250`).
- `GridDefinitionController.Generate` (role `create`) generates and saves a grid, but does **not** assign it to a date.
- `DbDailyChallenge` (`Date` key, `GridDefinitionId`) and `IGridRepository.GetByDate` exist, so the date link is modeled but nothing creates it.
- "Today" is computed inline with `DateTime.UtcNow` in each controller.
- Nothing stops two dates from using the same grid, or a grid from being replaced after people played it.

## Decisions

- **Day boundary:** UTC midnight by default, configurable in appsettings.
- **Grid size:** configurable in appsettings, default 3x3.
- **Difficulty band:** the 50 to 1000 matches per cell rule is a placeholder heuristic. Make it configurable and tune later.
- **Replacing grids:** a grid that has already been played can't be replaced.
- **Curation:** fully automatic. Admin endpoints to generate, preview and replace. No admin UI.

## Design

### Configuration

```json
"DailyPuzzle": {
  "TimeZone": "UTC",
  "GridSize": 3,
  "ScheduleDaysAhead": 7,
  "MinMatchesPerCell": 50,
  "MaxMatchesPerCell": 1000,
  "MaxGenerationAttempts": 250,
  "RestrictionCooldownDays": 7,
  "MaxTagsPerGrid": 3
}
```

`TimeZone` is an IANA ID. "Today" is the calendar date in that zone.

### Clock

```csharp
public interface IPuzzleClock
{
    DateOnly Today { get; }
    DateTimeOffset NextRollover { get; }   // used by the frontend countdown
}
```

Built on `TimeProvider` so tests can control time. Every place that needs "today" uses it (controllers, scheduler, streaks).

### Generation inputs

`Generate` takes a `GridGenerationOptions` instead of constants:

- min and max matches per cell, max attempts, grid size,
- `RecentlyUsed`: restrictions used in the last `RestrictionCooldownDays` days (compared by type and value), which are excluded,
- `MaxTagsPerGrid`,
- type weights from the restrictions plan.

### Scheduler

`DailyGridScheduler : BackgroundService`

- On startup and then hourly: for each date from today to today + `ScheduleDaysAhead`, if there's no `DailyChallenge`, generate a grid and assign it.
- Never touches an existing date.
- Runs in one instance only. With one container that's automatic; there can't be more, since the SQLite file belongs to one container.
- If generation fails, log an error and retry next run. Today must always have a grid; if it's missing at request time, generate on demand as a fallback.

### Repository changes

```csharp
Task AssignToDate(Guid gridId, DateOnly date);          // fails if the date already has a grid
Task<bool> HasBeenPlayed(Guid gridDefinitionId);         // any AnimeGrid exists
Task ReplaceForDate(DateOnly date, GridDefinition grid); // fails if HasBeenPlayed
Task<IReadOnlyList<IAnimeRestriction>> GetRestrictionsUsedSince(DateOnly since);
```

Add a unique index on `DailyChallenges.GridDefinitionId` so one grid can't be used on two days.

### Admin API (role `create`)

```
POST /admin/daily/{date}/generate   generate and assign if the date is empty
GET  /admin/daily/{date}            preview: restrictions plus PossibleMatches per cell
PUT  /admin/daily/{date}/replace    new grid, 409 if already played
GET  /admin/daily?from=&to=         list scheduled dates
```

The existing `GridDefinitionController.Generate` becomes the generate-for-date endpoint. `GetById` stays for admins.

### Player API

`GET /DailyAnimeGrid` and `GET /GridDefinition/DefinitionOfTheDay` use `IPuzzleClock.Today` when no date is given. Requests for future dates return 404 for non-admins.

## Tasks

1. **Options.** Add `DailyPuzzleOptions` with validation (size >= 1, min < max).
2. **Clock.** `IPuzzleClock` on `TimeProvider`. Replace every `DateTime.UtcNow` in the controllers. Tests with a fake `TimeProvider` across the boundary.
3. **Generation options.** Refactor `Generate` to take `GridGenerationOptions`. Keep the existing tests passing. Add tests for cooldown exclusion and the tag cap.
4. **Repository.** `AssignToDate`, `HasBeenPlayed`, `ReplaceForDate`, `GetRestrictionsUsedSince`. Unique index plus a migration.
5. **Scheduler.** `DailyGridScheduler` and the on-demand fallback for today. Tests: fills gaps, never overwrites, survives a generation failure.
6. **Admin endpoints.** As above, with the preview showing `PossibleMatches` per cell.
7. **Block future dates** for non-admins.

## Done when

- A fresh deploy has grids for today and the next 7 days within a minute of starting.
- No restriction repeats within the cooldown window.
- Replacing a played grid returns 409.
- Changing `DailyPuzzle:TimeZone` or `GridSize` in config takes effect without code changes.
