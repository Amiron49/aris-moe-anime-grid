# Anime Grid: Project Plan

## Vision

A daily anime puzzle in the style of "immaculate grid" games, at `anime-grid.aris.moe`. Every day, everyone gets the same square grid. Each column and each row has a restriction (studio, tag, decade, rating, format, source material, top rank). To fill a cell, the player names an anime that matches both its column and its row. Picking rarer, lesser-known anime scores more, and players can share a spoiler-free result.

## Where we are (Dec 2026)

The backend core exists:

- `GridDefinition.Generate` builds solvable square grids from the anime-offline-database, keeping every intersection between 50 and 1000 matching anime.
- `AnimeGrid.TrySet` validates a guess against the cell's restrictions and blocks duplicates.
- `DailyAnimeGridController` serves the grid for a date and accepts `SetCell`. Anonymous players are identified by a cookie.
- Persistence uses EF Core, with SQLite in memory for dev and Postgres in prod. *(Since 2026-12-08 prod is a SQLite file backed up by Litestream; see `docs/deploy.md`.)*
- Tests use TUnit and NSubstitute, covering Core and the offline DB loader.

Missing: daily scheduling, scoring (`Grade()` throws), search by name (`IAnimeSearch` has no implementation), any frontend, sharing, stats, and production readiness (no EF migrations, unstable fallback IDs, an outdated score mapping, template leftovers).

## Feature sets

| # | Feature set | Summary | Plan |
|---|---|---|---|
| 1 | Data and ops | Stable IDs, safe data updates, migrations, Docker, cleanup | [data-ops/plan.md](data-ops/plan.md) |
| 2 | Anime search | Autocomplete that shows only title, cover and year | [anime-search/plan.md](anime-search/plan.md) |
| 3 | Daily puzzle | One grid per day, scheduled ahead, configurable | [daily-puzzle/plan.md](daily-puzzle/plan.md) |
| 4 | Gameplay and scoring | Unlimited counted guesses, locking, give up, rarity score | [gameplay-scoring/plan.md](gameplay-scoring/plan.md) |
| 5 | Frontend | Angular (pnpm, Kiota client), black and white MVP | [frontend/plan.md](frontend/plan.md) |
| 6 | Sharing | Date + rarity emoji grid, link previews | [sharing/plan.md](sharing/plan.md) |
| 7 | Restrictions catalog | Quality filter, no redundant rules, readable labels, AniList popularity | [restrictions/plan.md](restrictions/plan.md) |
| 8 | Players and progress | Stats, streaks, archive, privacy, admin access, accounts | [players/plan.md](players/plan.md) |
| 9 | Discord bot | Daily announcement and spoiler-marked result posts in Discord servers | [discord/plan.md](discord/plan.md) |

Every sub plan has the same sections: Goal, Depends on, Current state, Decisions, Design, Tasks, Done when.

## Build order

**Phase 1: playable MVP.** Someone can open the site, see today's grid, type anime names, and get a score.

1. Data and ops, tasks 1 to 9 and 13 (IDs, scores, safe updates, migration, cleanup, Dockerfile, AniList popularity client)
2. Restrictions, tasks 1 to 3 (duplicate tags, quality filter, families), so the first scheduled grids are sensible
3. Daily puzzle (all tasks)
4. Anime search (all tasks)
5. Gameplay and scoring (all tasks)
6. Frontend (can start in parallel with 3 to 5 against mocked DTOs)

**Phase 2: public launch.**

7. Players, tasks 1 to 3 and 6 (cookie, players table, admin key, privacy and deletion). Required before the site is public, since it's EU-hosted.
8. Sharing
9. Data and ops, tasks 10 to 12, 14 and 15 (compose, health, DataAccess tests, DigitalOcean deploy)
10. Restrictions, tasks 4 to 7 (weights, labels, config, `Popular` restriction)

**Phase 3: come back tomorrow.**

11. Players, tasks 4, 5, 7, 8 (stats, streaks, stats page, archive)
12. Restrictions, new types
13. Players, accounts (passkeys, AniList, MAL) and leaderboards
14. Discord bot (all tasks). Needs Players tasks 1 to 3 and 6 and Sharing from phase 2, so it can move up to right after them if you want it at launch.

## Dependencies

```
data-ops ──► restrictions (core) ──► daily-puzzle ──► gameplay-scoring ──► sharing
    │                                     │                  │
    │                                     ▼                  ▼
    └──────────────► anime-search ──► frontend ◄────────── players (stats, streaks)
```

## Cross-cutting decisions

- **Grid size:** configurable, 3x3 by default.
- **Day boundary:** UTC midnight, configurable.
- **Grid curation:** fully automatic, with admin endpoints to generate, preview and replace grids. No admin UI. Played grids can't be replaced.
- **Difficulty band:** 50 to 1000 matches per cell is a placeholder, configurable, tuned later.
- **Scoring:** based on how rare the anime itself is (AniList popularity), not on other players' picks. Unlimited guesses, and every guess (wrong ones included) is counted as a metric. Unfinished grids don't count toward stats.
- **Search:** searches the whole database and shows only title, cover and year. The year is hidden when the grid has a date-related restriction.
- **Restrictions:** automatic tag filtering. Format, original work, tag, decade and top are preferred.
- **Popularity data:** AniList GraphQL. Top 500 by popularity (10 requests), refreshed weekly, plus cached single lookups for picked anime. Only short-lived caching, never mirrored or stored long term, per AniList's terms.
- **Frontend:** Angular with pnpm, API client generated with Kiota, served by ASP.NET, plain black and white MVP.
- **Hosting:** Docker, probably on DigitalOcean.
- **Sharing:** date plus rarity emoji, at `anime-grid.aris.moe`.
- **Accounts (later):** AniList, MAL, and passkeys. GDPR deletion and privacy note required. Archive plays count toward stats and streaks.

## Assumptions to confirm

These are choices made while filling in details. Each is easy to change.

- Rarer picks score **higher** (0 to 100 per cell, 900 max on 3x3). The top 500 map to 0 to 50, everything else to 50 to 100 on a log scale of AniList popularity. Formula and tier cut-offs are a first guess and configurable (gameplay plan).
- A cell's score is stored when the guess is accepted, so it doesn't change when popularity shifts (gameplay plan).
- Using an anime that's already in the grid counts as a wrong guess (gameplay plan).
- Archive plays can fill gaps in a streak (players plan).
- Admin access uses an API key until passkeys exist (players plan).
