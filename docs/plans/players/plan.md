# Players and progress

## Goal

Give players reasons to come back: personal stats, streaks, and optional accounts so progress isn't tied to one browser. Also cover admin access and data privacy.

## Depends on

- Gameplay and scoring: finished grids, scores, guess counts.
- Daily puzzle: `IPuzzleClock` for streaks.

## Current state

- `GetOrCreateUserId` creates an anonymous Guid and signs it into an auth cookie (scheme "Cookies", default options). Grids are linked to that owner through `DbAnimeGridOwner`.
- The admin endpoints require role `create`, but nothing can grant that role yet.
- `AddSession()` and `AddDistributedMemoryCache()` are registered but nothing uses session state.

## Decisions

- **Login options:** AniList, MyAnimeList, and our own passkey login.
- **Privacy:** GDPR-style data deletion and a privacy note are required.
- **Archive plays:** count toward stats and streaks.

## Design

### Players

New `Players` table: `Id` (the existing owner Guid), `CreatedAt`, `LastSeenAt`, `IsAdmin`, `DisplayName?`. A row is created the first time an anonymous cookie is issued. Later, linked logins hang off it.

### Cookie

- Name `ag_player`, `HttpOnly`, `Secure`, `SameSite=Lax`, sliding expiry of 400 days (the browser maximum).
- This is a strictly necessary cookie (it holds your game), so no consent banner is needed. The privacy page explains it.

### Stats

Only finished grids count.

```
GET /players/me/stats
{
  "played": 42, "finished": 40, "completionRate": 0.95,
  "averageScore": 388, "bestScore": 701, "averageGuesses": 12.4,
  "currentStreak": 6, "bestStreak": 14,
  "tierCounts": { "Common": 120, "Uncommon": 90, "Rare": 60, "VeryRare": 15 }
}
```

### Streaks

A streak is a run of consecutive **puzzle dates** with a finished grid. Because archive plays count, finishing a past puzzle can fill a gap. (My reading of "archive plays count toward stats and streaks". If you'd rather streaks only count puzzles finished on their own day, it's a one-line change.)

`currentStreak` counts back from today, or from yesterday if today isn't finished yet.

### Archive

- `GET /DailyAnimeGrid?date=` already accepts a date. Allow any past date that has a grid (future dates stay blocked).
- `GET /archive?from=&to=` lists past dates with the player's status (not started, in progress, finished, score).

### Accounts (later)

- **Passkeys:** ASP.NET Core Identity in .NET 10 has built-in passkey (WebAuthn) support. Use it for "our own" login. No passwords.
- **AniList:** OAuth2 authorization code flow.
- **MyAnimeList:** OAuth2 with PKCE.
- Tables: Identity tables, plus `ExternalLogins` (`PlayerId`, `Provider`, `Subject`).
- **Merging:** when someone logs in with an anonymous history, move the anonymous player's grids to the account. If both have a grid for the same date, keep the finished one, or the higher score if both are finished. Then delete the anonymous player.

### Admin access

- Until passkeys exist: an `Admin:ApiKey` setting. Requests with the `X-Admin-Key` header matching it get the `create` role. Never enabled when the key is empty.
- After passkeys: players with `IsAdmin = true` get the `create` role, and the API key is removed.

### Privacy

- `/privacy` page: what's stored (player ID cookie, grids, guesses, linked login IDs), why, how long, who runs the site, how to delete.
- `DELETE /players/me`: deletes the player, their grids, entries, guesses, and linked logins, then clears the cookie. Requires a confirm in the UI.
- `GET /players/me/export`: JSON download of the same data (GDPR access right).
- Anonymous players inactive for 2 years are deleted by a cleanup job.

## Tasks

1. **Cookie hardening.** Configure the cookie options above. Remove the unused session registration.
2. **Players table.** Create on first visit. Update `LastSeenAt` at most daily. Migration.
3. **Admin API key.** Handler that grants `create` from `X-Admin-Key`. Tests: missing, wrong, right, empty config.
4. **Stats.** Query and `GET /players/me/stats`. Tests.
5. **Streaks.** Calculation using `IPuzzleClock`. Tests: gaps, archive fill-in, today not yet played.
6. **Privacy.** `/privacy` page, `DELETE /players/me`, `GET /players/me/export`, inactive cleanup job.
7. **Stats page** in the frontend (`/stats`).
8. **Archive.** Allow past dates, `GET /archive`, archive list page.
9. **Later: passkeys** with ASP.NET Core Identity.
10. **Later: AniList and MAL login**, merging anonymous history.
11. **Later: leaderboards** (needs accounts and display names).

## Done when

- A returning player sees correct stats and streaks.
- An admin can call the admin endpoints with the API key, and nobody else can.
- A player can export and delete all their data, and the privacy page explains what's stored.
