# Gameplay and scoring

## Goal

Define the rules of a round (how guesses are counted, when it ends) and give each finished grid a score that rewards picking rare, lesser-known anime.

## Depends on

- Data and ops: stable IDs, correct scores and `Top`, and the AniList client (`IAnimePopularity`).
- Daily puzzle: `IPuzzleClock`, grids per date.
- Anime search: `PossibleMatches`, and the frontend needs search to submit guesses.

## Current state

- `AnimeGrid.TrySet` validates bounds, duplicates, and both restrictions, then writes the cell. Players can overwrite a filled cell. Nothing is counted.
- `AnimeGrid.Grade()` throws `NotImplementedException`.
- `DailyAnimeGridController` loads or creates the player's grid on every call, and `SetCell` returns only `ResultResponse` (success plus error message).
- `GET /DailyAnimeGrid` returns the domain `AnimeGrid`, which serializes restriction objects and full `AnimeInfo` (tags, studios, score). That leaks hints and needs replacing with a DTO.
- Errors reach the player through `UserFacingError` and `ResultResponse`.

## Decisions

- **Guesses:** no limit. Every guess, wrong ones included, is counted and shown as a metric next to the score.
- **Rarity:** based on how rare the anime itself is, **not** on how other players guessed.
- **Wrong guesses:** recorded.
- **Unfinished grids:** don't count toward any aggregate (stats, streaks).

## Design

### Round rules

- A guess is one `SetCell` call with a valid index and an existing anime ID. Out-of-bounds indexes and unknown IDs are rejected without counting (they're client bugs, not guesses).
- Every counted guess increments `GuessCount`, right or wrong.
- A correct guess fills and **locks** the cell. Locked cells can't be changed.
- Using an anime that's already in the grid is a wrong guess and counts.
- The round ends when every cell is filled, or when the player gives up. A finished grid rejects further guesses.
- Giving up leaves the empty cells empty. They score 0.

### Rarity score

Rarity comes from AniList popularity (how many people have the anime on their list). See the restrictions plan for the source and the terms.

For a picked anime, `obscurity` (0 = everyone knows it, 1 = almost nobody does):

1. **In the AniList top 500** (weekly list, in memory): `obscurity = 0.5 * (rank - 1) / 499`. So the most popular anime is 0 and #500 is 0.5.
2. **Not in the top 500:** look it up with one request, `Media(idMal: X, type: ANIME) { popularity rankings { rank type allTime } }` (or by AniList `id` for anime without a MAL ID). Then `obscurity = 0.5 + 0.5 * (1 - ln(1 + popularity) / ln(1 + P500))`, where `P500` is the popularity count of #500. Clamp to 0.5 to 1. Lookups are cached in memory for 7 days.
3. **AniList unavailable or rate-limited:** fall back to the score-based proxy: `0.7 * Top-rank percentile + 0.3 * inverted sources-count percentile`.

Per filled cell: `cellScore = round(MinCellScore + (MaxCellScore - MinCellScore) * obscurity)`, from 25 to 75 by default (squeezed on 2026-12-10 so obvious picks aren't worth almost nothing and rare picks don't dominate). Empty cells and the missing-anime placeholder score 0.

The cell score is calculated **once, when the guess is accepted**, and stored on the entry. So a grid's score never changes when popularity shifts, and no AniList data is kept beyond the caches. (The stored number is our own score, not AniList's popularity value.) After a scoring change an admin can recalculate every stored score from the admin overview (`POST /admin/scores/recalculation`): it runs in the background, per distinct anime in batches, and leaves an anime unchanged when AniList can't answer for it.

Lookups only happen for correct guesses outside the top 500, and are cached, so the load stays far below AniList's limit (90 requests per minute normally, 30 while degraded).

Total score = sum of cell scores. Higher is better. For a 3x3 grid the maximum is 675.

Rarity tiers (used by the UI and the share emoji) follow rarity = `round(100 * obscurity)`, worked back from the stored cell score, so they don't move when the point range changes:

| Tier | rarity | cellScore (25-75) | Emoji |
|---|---|---|---|
| Common | 0-39 | 25-44 | 🟩 |
| Uncommon | 40-69 | 45-59 | 🟨 |
| Rare | 70-89 | 60-69 | 🟥 |
| Very rare | 90-100 | 70-75 | 💎 |
| Empty | none | ⬜ |

The weights and tier cut-offs live in config (`Scoring` section) so they can be tuned without code changes. The fallback proxy is also used in tests so they don't call AniList.

### Data model

- `AnimeGrids`: add `GuessCount int`, `FinishedAt DateTimeOffset?`, `GaveUp bool`.
- New `Guesses` table: `Id`, `AnimeGridId` (FK, cascade), `CellIndex`, `AnimeId`, `IsCorrect`, `CreatedAt`. Index on `AnimeGridId`.
- `AnimeGridEntries`: add `CellScore int` (stored when the guess is accepted).

### Domain

```csharp
public class AnimeGrid
{
    public int GuessCount { get; }
    public bool IsFinished { get; }
    public Result TrySet(int index, AnimeInfo anime);   // counts, locks, finishes
    public Result GiveUp();
    public GridScore Grade(IAnimeRarity rarity);         // per-cell + total
}

public interface IAnimeRarity
{
    Task<double> Obscurity(AnimeInfo anime, CancellationToken ct);   // 0..1, uses IAnimePopularity, falls back to the proxy
    RarityTier Tier(int cellScore);
}
```

`TrySet` returns the guess outcome so the caller can record it in `Guesses`.

### API

All endpoints use the player cookie and `IPuzzleClock.Today` when no date is given.

```
GET  /DailyAnimeGrid?date=          -> GridStateDto
POST /DailyAnimeGrid/SetCell        body { index, animeId, date? } -> SetCellResponse
POST /DailyAnimeGrid/GiveUp         body { date? } -> GridStateDto
GET  /DailyAnimeGrid/Reveal?date=   -> RevealDto   (403 until the player's grid is finished)
```

```jsonc
// GridStateDto
{
  "date": "2026-12-08",
  "size": 3,
  "columns": [{ "label": "Studio: MAPPA", "description": "..." }],
  "rows":    [{ "label": "2010s", "description": "..." }],
  "cells": [
    { "index": 0, "anime": { "id": 1, "title": "...", "coverUrl": "..." }, "score": 72, "tier": "Rare" },
    { "index": 1, "anime": null, "score": null, "tier": null }
  ],
  "guessCount": 11,
  "isFinished": false,
  "gaveUp": false,
  "totalScore": 412
}

// SetCellResponse
{ "success": false, "errorMessage": "'X' does not match the row requirement 2010s.", "grid": { /* GridStateDto */ } }

// RevealDto: per cell, a few valid answers to show after the round
{ "cells": [{ "index": 0, "possibleMatches": 143, "examples": [{ "id": 1, "title": "...", "coverUrl": "...", "score": 12 }] }] }
```

Reveal examples per cell: the 3 most popular valid answers (from the top 500 list, or the proxy) and 2 obscure ones (by the proxy, to avoid extra AniList calls).

A missing anime (removed after a DB update) shows as the placeholder with score 0.

## Tasks

1. **Domain rules.** Add `GuessCount`, `IsFinished`, `GaveUp` to `AnimeGrid`. Rework `TrySet` (count, lock, duplicate counts as wrong, finish when full). Add `GiveUp`. Unit tests for every rule above.
2. **Rarity.** `AnimeRarity : IAnimeRarity` with the three cases above and `ScoringOptions` (weights, tier cut-offs). Tests with a fake `IAnimePopularity`: in top 500, outside, AniList down.
3. **Grade.** Compute the cell score when a guess is accepted and store it. `Grade()` sums the stored scores. Tests.
4. **Persistence.** New columns and `Guesses` table, migration, repository support for recording guesses.
5. **DTOs.** `GridStateDto`, `SetCellResponse`, `RevealDto`. Stop returning domain objects from the controller.
6. **Endpoints.** Update `Get` and `SetCell`, add `GiveUp` and `Reveal`. Extract the shared "load or create the player's grid" code.
7. **Controller tests.** A web test project (`Aris.Moe.Anime.Grid.Tests` using `WebApplicationFactory` and SQLite) covering a full round: wrong guess, right guess, locked cell, give up, reveal before and after.

## Done when

- A player can fill a grid with any number of guesses, and every guess is stored.
- Finished grids show a total score, per-cell score and tier, and the guess count.
- The API never returns tags, studios, or scores of anime the player hasn't picked, except in the reveal after finishing.
- Scoring keeps working (with the proxy) when AniList is unreachable.
