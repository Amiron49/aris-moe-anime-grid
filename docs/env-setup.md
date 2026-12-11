# Filling in `.env`, step by step

Start with a copy of the template, in the repository folder:

```powershell
Copy-Item deploy/.env.example deploy/.env
```

`deploy/.env` is ignored by git. Fill it in with the sections below, then upload it as the `DEPLOY_ENV` secret
(last section). Only `ADMIN_API_KEY` is required; everything else can stay empty and that feature stays off.

## `SITE_ADDRESS`

Already `anime-grid.aris.moe`. Leave it, as long as the domain's A (and AAAA) record points at the server. Caddy gets
the HTTPS certificate for this name.

## `ADMIN_API_KEY` (required)

1. Make a long random value in PowerShell:
   ```powershell
   -join ((1..32) | ForEach-Object { '{0:x2}' -f (Get-Random -Maximum 256) })
   ```
2. Paste it after `ADMIN_API_KEY=`, and also into your password manager.
3. After the first deployment: sign in on the site, open `/admin` and enter the key. That makes your account the first
   admin. From then on you manage admins in the admin page; the key is only for the first one.

## `LITESTREAM_*` (replicated database copy on Cloudflare R2)

Without these the database lives only on the server's disk. With them, Litestream streams it to R2.

1. Sign in at [dash.cloudflare.com](https://dash.cloudflare.com) and open **R2 Object Storage** in the sidebar. The
   first time, Cloudflare asks you to enable R2 (it asks for a payment method; the free tier covers this app).
2. **Create bucket**:
   - Name: `anime-grid`.
   - Location: choose **Specify jurisdiction** and pick **European Union (EU)**. The privacy page says the copy is in
     the EU, so this matters. It cannot be changed later.
   - Create it.
3. Copy your **Account ID**. It is on the R2 overview page (right side), or in the dashboard URL
   `dash.cloudflare.com/<account-id>/...`.
4. Set:
   ```
   LITESTREAM_REPLICA_URL=s3://anime-grid/db
   LITESTREAM_ENDPOINT=https://<account-id>.eu.r2.cloudflarestorage.com
   LITESTREAM_REGION=auto
   ```
   Note the `.eu.` in the endpoint: buckets with the EU jurisdiction are only reachable there.
5. Back on the R2 overview: **Manage API tokens** (under "Account details", or the `{ } API` button), then
   **Create Account API token** (or User API token):
   - Name: `anime-grid litestream`.
   - Permissions: **Object Read & Write**.
   - Specify bucket(s): **Apply to specific buckets only**, pick `anime-grid`.
   - TTL: forever.
   - Create it.
6. The result page shows the token once. Copy:
   - **Access Key ID** into `LITESTREAM_ACCESS_KEY_ID`
   - **Secret Access Key** into `LITESTREAM_SECRET_ACCESS_KEY`

   (Ignore the "token value" and the endpoints shown there; the EU endpoint from step 4 is the one to use.)
7. After the first deployment, the bucket gets a `db/` folder within a few minutes.

## `ALERT_DISCORD_WEBHOOK_URL` (optional: alerts to a Discord channel)

With this set, the app posts to a Discord channel when something needs you. Without it, nothing is sent.

1. In Discord, pick a channel only you (or your admins) can see, ideally on a private server.
2. **Edit Channel** (the gear) > **Integrations** > **Webhooks** > **New Webhook**. Name it "Anime Grid alerts".
3. **Copy Webhook URL** and paste it after `ALERT_DISCORD_WEBHOOK_URL=`. Treat it like a password: anyone with it can
   post to the channel.

It alerts on:

- a failed anime-offline-database update or AniList popularity refresh (the data in use stays),
- Litestream problems: failed uploads to R2, sync errors, a full disk, changes that haven't been uploaded for 10
  minutes, or its metrics no longer answering,
- every error the app logs, unhandled request exceptions included,
- the database passing 500 MB (`Limits__DatabaseAlertSizeMb`), and passing 1 GB (`Limits__DatabaseMaxSizeMb`), from
  which on no new players are created. Existing players keep playing.

Each kind of alert is sent at most once an hour (`Alerts__Cooldown`); the next one says how many were held back.
Alerts never contain secrets or anything about a player: errors show the log message template and the exception type,
not the values or the exception's message.

These alerts come from the app, so they can't tell you when the whole server is down. For that, add a free uptime
check, for example [Healthchecks.io](https://healthchecks.io) or [UptimeRobot](https://uptimerobot.com), on
`https://anime-grid.aris.moe/health` every 5 minutes, with its own Discord or e-mail notification.

### Abuse limits

These caps keep the database, and with it the R2 bill, bounded. Change them by adding the setting to the `app`
service's `environment` in `deploy/compose.yaml`.

| Setting | Default | |
| --- | --- | --- |
| `Limits__NewPlayersPerIpPerDay` | `50` | New guest players one address (an IPv6 /64) may create per UTC day. Counted in memory, so a restart resets it. `0`: off. |
| `Limits__MaxGuessesPerGrid` | `2000` | Guesses one grid takes, right or wrong. `0`: off. |
| `Limits__DatabaseAlertSizeMb` | `500` | Alert from this size (database file plus WAL). |
| `Limits__DatabaseMaxSizeMb` | `1024` | No new players from this size on. |
| `TemporaryGrids__MaxPracticeGridsPerPlayer` | `10` | Practice grids one player can have at once. `0`: off. |
| `TemporaryGrids__MaxPracticeGrids` | `2000` | Practice grids all players together can have at once; new ones are refused past it (also when the database is full). `0`: off. |
| `TemporaryGrids__PracticeLifetime` | `1.00:00:00` | How long a practice grid lasts before it is deleted with every play of it. |
| `TemporaryGrids__PracticeEnabled` | `true` | `false` stops new practice grids; existing ones stay playable until they expire. |
| `RateLimiting__PracticeGridsPerMinute` | `5` | New practice grids per minute from one address. |

Litestream uploads changes every 10 seconds (`LITESTREAM_SYNC_INTERVAL`, default `10s`) instead of every second,
which cuts R2 write operations about tenfold. At most the last 10 seconds of changes are lost if the server dies.

## `DISCORD_*` (optional: the Discord bot)

1. Open the [Discord Developer Portal](https://discord.com/developers/applications) and click **New Application**.
   Name it (for example "Anime Grid") and accept the terms.
2. On **General Information**, copy:
   - **Application ID** into `DISCORD_APPLICATION_ID`
   - **Public Key** into `DISCORD_PUBLIC_KEY`
3. On **Bot**: click **Reset Token**, confirm, and copy the token into `DISCORD_BOT_TOKEN`. It is shown only once. No
   privileged gateway intents are needed; leave them all off.
4. Set `DISCORD_ENABLED=true`.
5. Upload `.env` and deploy (last section), so the site answers Discord. Then, back on **General Information**:
   - **Interactions Endpoint URL**: `https://anime-grid.aris.moe/discord/interactions`. Discord tests the URL when you
     save, which only works once the bot is enabled on the live site.
   - Optional, under **Webhooks** (on the same page or its own **Webhooks** tab): Endpoint URL
     `https://anime-grid.aris.moe/discord/events`, turn **Events** on and subscribe to **Application Deauthorized**.
     Then a user who removes the app also loses their link on the site.
6. On **Installation**: under **Guild Install**, add the scopes `bot` and `applications.commands`, and the permissions
   **View Channels**, **Send Messages**, **Attach Files** and **Embed Links**. Use the **Install Link** shown there to
   add the bot to a server. The slash command registers itself when the app starts.

## `ANILIST_*` (optional: "Sign in with AniList")

1. Open [anilist.co/settings/developer](https://anilist.co/settings/developer) (signed in) and click
   **Create New Client**.
2. Name: `Anime Grid`. Redirect URL: `https://anime-grid.aris.moe/signin-anilist`. Save.
3. Copy:
   - **ID** into `ANILIST_CLIENT_ID`
   - **Secret** into `ANILIST_CLIENT_SECRET`

The login button appears once both are set.

## `MAL_*` (optional: "Sign in with MyAnimeList")

1. Open [myanimelist.net/apiconfig](https://myanimelist.net/apiconfig) (signed in) and click **Create ID**.
2. Fill in:
   - App Name: `Anime Grid`
   - App Type: **web**
   - App Description: a sentence about the game
   - App Redirect URL: `https://anime-grid.aris.moe/signin-myanimelist`
   - Homepage URL: `https://anime-grid.aris.moe`
   - Commercial / Non-Commercial: **non-commercial**
   - Name/Company Name and Purpose of Use: yourself, "hobby project"
   - Accept the license and submit.
3. Open the new entry (**Edit**) and copy:
   - **Client ID** into `MAL_CLIENT_ID`
   - **Client Secret** into `MAL_CLIENT_SECRET`

The login button appears once both are set.

## Upload and deploy

1. Upload the file as the `DEPLOY_ENV` secret:
   ```powershell
   Get-Content -Raw deploy/.env | gh secret set DEPLOY_ENV -R Amiron49/aris-moe-anime-grid
   ```
   GitHub never shows it back, so keep `deploy/.env` (and the values in your password manager).
2. Deploy: push to `dev`, or start **Deploy** by hand under the repository's **Actions** tab.
3. Whenever you change `.env` later, run step 1 again and redeploy.
