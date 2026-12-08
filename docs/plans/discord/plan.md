# Discord bot

## Goal

Bring the daily puzzle into Discord servers. The bot announces each new puzzle in a channel, and when a player finishes their grid it posts their result there: score and mistake count in plain text, plus a picture of their filled grid hidden behind a spoiler.

## Depends on

- Gameplay and scoring: finished grids, per-cell score and tier, guess count, `GridStateDto`.
- Daily puzzle: `IPuzzleClock` (rollover time), the scheduler that creates each day's grid.
- Players: the `Players` table, the `ExternalLogins` table (Discord becomes one more provider), and the privacy work (export, delete, privacy page).
- Sharing: the share text and tier emoji are reused in the bot's messages.
- Data and ops: config secrets and Docker (the image renderer needs native Skia libraries in the container).

## Current state

Nothing yet. Players are anonymous cookie users, so there is no link between a web player and a Discord user.

## Decisions

- **Posts:** a "new puzzle" announcement, and a result post when a player finishes (the person's ask).
- **Result post:** score and mistake count visible, screenshot of the grid spoiler-marked (the person's ask).
- **Share text:** date plus rarity emoji, same as the sharing plan.
- **Accounts later:** AniList, MAL, passkeys. Discord linking must work for anonymous cookie players today and carry over when accounts arrive.

## Design

### Bot, not webhooks

A Discord application with a bot user, installed to a server, is needed because:

- slash commands are the only way to know which Discord user someone is without making them log in on the site,
- one bot can post to many servers without each admin pasting a webhook URL somewhere.

The bot uses **HTTP interactions** (Discord calls `POST /discord/interactions` on our site, signed with Ed25519) and posts through the **REST API** with the bot token. No gateway websocket, so it fits the single container and needs no privileged intents. Library: NetCord (`NetCord.Hosting.AspNetCore` supports HTTP interactions in ASP.NET Core and checks the signature). Plain `HttpClient` plus an Ed25519 package is the fallback if NetCord's beta status becomes a problem.

Install scopes: `bot` and `applications.commands`. Bot permissions: View Channel, Send Messages, Attach Files, Embed Links. Nothing else.

### Linking a web player to a Discord user

One-time link, started from Discord:

1. The player runs `/animegrid link` in any server with the bot (or in a DM with it).
2. The bot replies ephemerally (only they see it) with a button to `https://anime-grid.aris.moe/link/discord?token=...`. The token is a data-protection-signed payload of Discord user ID, username and expiry (10 minutes), so nothing is stored until it's used.
3. They open it in the browser they play in. The page shows "Link Discord account @name to this browser's player?" and a confirm button.
4. Confirm writes an `ExternalLogins` row (`Provider = "discord"`, `Subject = <Discord user ID>`) on the cookie's player. One Discord user maps to one player; linking again moves the link.

This works for anonymous players today and needs no OAuth. When accounts arrive, Discord OAuth2 login can be added as a provider on the same `ExternalLogins` row, and the existing merge rules apply.

`/animegrid unlink` removes the row. Deleting the player (`DELETE /players/me`) removes it too.

### Where it posts

Per server, configured with slash commands that need the Manage Server permission:

- `/animegrid channel #channel`: where the bot posts. Required before it posts anything.
- `/animegrid announce on|off` and optional `/animegrid announce-role @role`: daily announcement, and whether to ping a role (off by default).
- `/animegrid results on|off`: whether finished grids are posted in this server at all (on by default).

Per player, opt-in per server, so nobody's results show up in a server they didn't choose:

- `/animegrid-autopost on|off` in a server: post my results here when I finish. It is a separate top-level command because Discord sets command permissions per command, not per subcommand: server owners can limit who may use it (Server Settings, Integrations) without limiting the rest of `/animegrid`. Open to everyone by default.
- `/animegrid result [date]`: post my result for today (or an archive date) here, once.

Results are posted only for today's puzzle automatically. Archive plays are posted only on request.

### Messages

Daily announcement, right after rollover:

```
Anime Grid 2026-12-09 is out!
Columns: Studio: MAPPA · 2010s · Movie
Rows: Manga · Isekai · Top 100
https://anime-grid.aris.moe
```

The restriction labels are the puzzle, not answers, so they aren't spoilers. A server can turn them off (`/animegrid announce-labels off`) if they'd rather just get the link.

Result post when a player finishes:

```
@Mir finished Anime Grid 2026-12-08
Score 412 · 2 mistakes · 11 guesses
🟥🟩🟨
🟩💎🟩
⬜🟨🟩
[SPOILER image: grid-2026-12-08.png]
```

- The mention uses `allowed_mentions: { parse: [] }`, so the player isn't pinged.
- Mistakes = wrong guesses = `guessCount` minus correct guesses. Add `mistakeCount` to `GridStateDto` so web and bot agree.
- "(gave up)" is added like in the share text.
- The image is a file attachment named `SPOILER_grid-2026-12-08.png`, which Discord blurs until clicked.

### Result image

Rendered server-side with **SkiaSharp** (MIT, stable 4.x), in a new `Aris.Moe.Anime.Grid.Rendering` project with one entry point:

```csharp
public interface IGridImageRenderer
{
    Task<byte[]> RenderPng(GridStateDto grid, CancellationToken ct);
}
```

Layout for 3x3 (scales with grid size), about 1000x1100 px, plain black and white like the MVP:

- Column labels on top, row labels on the left.
- Each cell: cover image, title (two lines, ellipsis), cell score in a pill coloured by tier. Empty cells grey with "-".
- Footer: date, total score, mistakes, `anime-grid.aris.moe`.

Covers come from the picture URLs in the anime-offline-database and are cached on disk for 30 days (they're the source sites' images, not AniList data). A failed cover falls back to a title-only cell, so rendering never fails because of one image.

Fonts: bundle Noto Sans and Noto Sans JP (OFL) in the project, since titles can be Japanese. The Docker image needs `SkiaSharp.NativeAssets.Linux.NoDependencies`.

The same renderer can later produce a per-result `og:image` for the share link, but that's not in scope here.

### Sending

Finishing a grid must not wait on Discord. A `DiscordOutbox` table holds pending posts (`Id`, `Kind` (Announcement or Result), `GuildId`, `ChannelId`, `PayloadJson`, `Attempts`, `NextAttemptAt`, `SentAt`).

- When a grid finishes, the game code raises `GridFinished(playerId, date)`. A handler looks up the player's Discord link and autopost servers and writes one outbox row per server.
- `DailyGridScheduler` writes announcement rows for every server with announcements on, at `IPuzzleClock.NextRollover`.
- `DiscordOutboxSender : BackgroundService` sends rows, renders the image at send time, respects Discord's rate-limit headers, retries with backoff up to 5 times, then gives up and logs.
- A 403 or 404 for a channel (bot removed or lost permission) disables that server's config. Discord's `APPLICATION_DEAUTHORIZED` webhook event also cleans up.

### Data model

- `DiscordGuilds`: `GuildId` (key), `ChannelId?`, `AnnounceEnabled`, `AnnounceRoleId?`, `AnnounceLabels`, `ResultsEnabled`, `UpdatedAt`.
- `DiscordAutopost`: `PlayerId`, `GuildId` (composite key).
- `ExternalLogins` row with `Provider = "discord"` (from the players plan).
- `DiscordOutbox` as above. Sent rows older than 7 days are deleted.

### Config

```json
"Discord": {
  "Enabled": false,
  "ApplicationId": "",
  "PublicKey": "",
  "BotToken": ""
}
```

Secrets come from environment variables in production. With `Enabled = false` the interactions endpoint returns 404 and nothing is queued.

### Privacy

- The privacy page adds: Discord user ID and username when you link, which servers you turned autopost on in, and that your result picture is posted there.
- `GET /players/me/export` includes the Discord link and autopost servers. `DELETE /players/me` removes them.
- Already-posted Discord messages stay in Discord. The privacy page says so, and that you can delete them in Discord.

## Tasks

1. **Discord app and endpoint.** Register the application, add `DiscordOptions`, wire NetCord's HTTP interactions at `POST /discord/interactions`, register the slash commands on startup. Tests: bad signature is 401, ping is answered, disabled config is 404.
2. **Data model.** `DiscordGuilds`, `DiscordAutopost`, `DiscordOutbox`, the `discord` provider on `ExternalLogins`. Migration.
3. **Linking.** `/animegrid link` and `unlink`, the signed token, the `/link/discord` page and confirm endpoint. Tests: expired token, tampered token, relinking moves the link, unlink.
4. **Server setup commands.** `channel`, `announce`, `announce-role`, `announce-labels`, `results`, with the Manage Server check. Tests for each, including a non-admin being refused.
5. **Mistake count.** Add `mistakeCount` to `GridStateDto` and the share text. Tests.
6. **Renderer.** `Aris.Moe.Anime.Grid.Rendering` with SkiaSharp, bundled fonts, cover cache with fallback. Tests: renders 3x3 and 4x4, full, gave up, missing cover, Japanese title. Snapshot test on image size and a few pixel checks, not a byte-for-byte compare.
7. **Outbox and sender.** `GridFinished` handler, announcement rows from the scheduler, `DiscordOutboxSender` with rate limits, retries and channel disabling. Tests with a fake Discord REST client.
8. **Player commands.** `autopost on|off` and `result [date]`. Tests: unlinked user gets a "link first" reply, result for an unfinished grid is refused, archive date works.
9. **Docker.** Native Skia assets and fonts in the image. Check the renderer runs in the container.
10. **Privacy.** Privacy page text, export and delete include Discord data, deauthorize event handling.

## Done when

- A server admin adds the bot, picks a channel, and the channel gets a post at every rollover.
- A player links Discord from a slash command without logging in anywhere, turns on autopost, finishes today's grid, and within a minute the channel shows their score and mistakes with a spoiler-blurred picture of the grid.
- Discord being down or slow never delays or breaks finishing a grid.
- Removing the bot from a server, unlinking, or deleting your data stops all posts for you or that server.
