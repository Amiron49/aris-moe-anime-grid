# Deploying

Anime Grid runs as one container with one SQLite database file. Litestream, inside the same container, streams every
change to S3-compatible object storage, so the backup is seconds behind at most. There is no database server.

## What's on the data volume

`/app/data` (the `anime-data` volume in `compose.yaml`) holds:

- `anime-grid.db` (plus `-wal` and `-shm` while running): players, grids, accounts, Discord settings, and the Data
  Protection keys that encrypt the player cookie.
- `.anime-grid.db-litestream/`: Litestream's own bookkeeping.
- `anime-offline-database.jsonl`, the AniList popularity cache and cached cover images. All of these are downloaded
  again when missing.

Use a named Docker volume, not a folder bind-mounted from Windows or macOS: SQLite's WAL mode needs a real Linux
filesystem.

## Backups with Litestream

Set these (in a `.env` file next to `compose.yaml`, or the environment):

| Variable | Example | |
| --- | --- | --- |
| `LITESTREAM_REPLICA_URL` | `s3://anime-grid-backup/db` | Bucket and path. Leave empty to run without backups. |
| `LITESTREAM_ENDPOINT` | `https://fsn1.your-objectstorage.com` | For non-AWS storage (Hetzner, R2, B2, MinIO). |
| `LITESTREAM_REGION` | `fsn1` | If the provider needs one. |
| `LITESTREAM_ACCESS_KEY_ID` | | Access key for the bucket. |
| `LITESTREAM_SECRET_ACCESS_KEY` | | Its secret. |

On start, `docker-entrypoint.sh`:

1. writes `/tmp/litestream.yml` from those variables,
2. runs `litestream restore -if-db-not-exists -if-replica-exists`, which restores the database only when the file is
   missing and a backup exists (a new server, a lost volume), and
3. starts the app under `litestream replicate -exec`, so Litestream replicates while the app runs and does a final
   sync when the container stops (`stop_grace_period: 30s`).

The app sets WAL mode, `busy_timeout = 5000` and `synchronous = NORMAL`, as Litestream recommends.

Only one running container may replicate to a given bucket path. Don't point a staging copy at the production path.

### Restore somewhere else

To get a copy of the live database without touching the server (for a look, or before a risky migration):

```sh
docker run --rm -v "$PWD:/out" \
  -e LITESTREAM_ACCESS_KEY_ID -e LITESTREAM_SECRET_ACCESS_KEY \
  litestream/litestream:0.5.19 restore -o /out/anime-grid.db s3://anime-grid-backup/db
```

Add `-timestamp 2026-12-08T12:00:00Z` to go back to a point in time.

### Start over from the backup on the server

Stop the container, delete `anime-grid.db`, `anime-grid.db-wal`, `anime-grid.db-shm` **and**
`.anime-grid.db-litestream/` from the volume, and start it again. The entrypoint restores the latest backup.

The replica keeps 24 hours of history (`snapshot.retention` in the entrypoint), so a deleted player is gone from it within a day; the privacy page promises that, so change both together.

## Production with Caddy

`deploy/` has everything for the server: `compose.yaml` runs the app behind [Caddy](https://caddyserver.com), which
gets and renews the Let's Encrypt certificate by itself, and `Caddyfile` sends `anime-grid.aris.moe` to the app.

1. Point the domain's A (and AAAA) record at the server, and open ports 80 and 443.
2. Install Docker with the compose plugin, clone the repository, and `cd deploy`.
3. `cp .env.example .env` and fill it in (admin key, R2 bucket, optional Discord and logins).
4. `docker compose up -d --build`. Caddy fetches the certificate on the first request.
5. Update later with `git pull && docker compose up -d --build`.

The app has no published port; only Caddy reaches it, over a private network with the fixed subnet
`172.30.0.0/24`. The app trusts `X-Forwarded-For` from that subnet only, so rate limits see each visitor's
address. Caddy writes no access log (the Caddyfile has no `log` directive), as the privacy page says.

The `compose.yaml` in the repository root is for trying the image locally on port 8080.

## What the privacy page promises

The privacy page names netcup as the host and Cloudflare R2 (EU jurisdiction) for the replica, and says there are
no access logs. Keep it true:

- Sign netcup's data processing agreement (AVV) in the customer control panel, and accept Cloudflare's DPA.
- Create the R2 bucket with the **EU** jurisdiction; its endpoint then looks like
  `https://<account-id>.eu.r2.cloudflarestorage.com`, which goes in `LITESTREAM_ENDPOINT`.
- Leave the reverse proxy's access log off (Caddy has none unless you add a `log` directive). If you turn it on,
  update the "Every visit" section of the privacy page.

## First start checklist

1. Set `ADMIN_API_KEY`, then sign in on the site, open `/admin` and enter the key to become the first admin.
2. Set `REVERSE_PROXY_NETWORK` to the proxy's network (for example the Docker network of Caddy or Traefik), so rate
   limits see real client IPs.
3. Set the Litestream variables above, and check the bucket fills up after a few minutes.
4. Optional: Discord (`DISCORD_*`) and AniList/MyAnimeList logins (`ANILIST_*`, `MAL_*`).

The Litestream binary comes from the `litestream/litestream:0.5.19` image. Check that the image is published for your
server's architecture before deploying on ARM.

## Server dashboard

Admin > Server shows CPU, memory and disk IO live, a sample every 2 seconds, streamed as server-sent events from
`/admin/metrics/stream`. "This app" is the .NET process; "container" comes from the cgroup v2 files in
`/sys/fs/cgroup` (so Litestream counts too) and "host" from `/proc`. Docker provides both by default. Outside Linux
only the app's own CPU and memory and the free space on the data volume are shown.

Behind nginx, the stream sets `X-Accel-Buffering: no`; other proxies must not buffer `text/event-stream` responses.
Settings live under `ServerMetrics__*` (`Interval`, `History`, `StreamDuration`, `Enabled`).

## Small servers (512 MB)

Measured on Windows with the full anime database and 300 simulated players at once (about 250 to 300 requests a
second) on one CPU core. The app's memory was capped with a job object, which limits private (committed) memory the
way a container limit does; RSS is higher than the cap because it also counts the shared runtime and app files. The
weekly anime data update was triggered a minute in, while the players were playing.

| | Cap | Idle RSS | Peak RSS under load | Peak RSS during update | Requests/s | Failed requests | Update |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Before (commit b04dd41) | 300 MB | 259 MB | 338 MB | 338 MB | 239 | 1 of 39,519 | ok |
| | 250 MB | 258 MB | 337 MB | 337 MB | 299 | 0 of 50,100 | out of memory, 3 tries |
| Streaming load | 300 MB | 189 MB | 337 MB | 336 MB | 246 | 0 of 40,946 | ok |
| | 250 MB | 191 MB | 308 MB | 308 MB | 245 | 1 of 40,724 | ok |
| | 200 MB | 201 MB | 304 MB | 304 MB | 283 | 0 of 47,499 | out of memory, 3 tries |
| Streaming + GC settings | 300 MB | 196 MB | 345 MB | 345 MB | 252 | 0 of 42,176 | ok |
| | 250 MB | 197 MB | 307 MB | 302 MB | 250 | 1 of 41,864 | ok |
| | 200 MB | 199 MB | 289 MB | 289 MB | 275 | 1 of 46,100 | out of memory, 2 tries |

- The streaming load (anime data parsed line by line from bytes, URLs kept only as hashes) is what moved the update
  from 300 to 250 MB, and it lowers memory after start by about 65 MB.
- The GC settings (workstation, non-concurrent, `ConserveMemory=5`) made no measurable difference on one core, where
  server GC has a single heap anyway. On a server with more cores, server GC would keep one heap per core, so they
  are set in the app's runtimeconfig. `DOTNET_gcServer`, `DOTNET_gcConcurrent` and `DOTNET_GCConserveMemory`
  override them if needed.
- At 200 MB the update still fails: the old data and its search index, the new data and the requests of 300 players
  don't fit together. A failed update leaves the old data in use and is retried at the next check. The one failed
  request per run is a search that ran out of memory while the new search index was built.

Next to the OS (about 150 MB) and Litestream (20 to 50 MB), a 512 MB droplet has about 310 to 340 MB for the app.
With a 250 MB cap the app peaked at about 310 MB RSS, so the update now fits without swap, with little to spare. If you
use one:

1. Give the container a memory limit, for example `mem_limit: 300m` in compose.yaml. .NET sizes its heap to the limit
   (75 % of it by default) and collects harder near it, instead of growing until the kernel kills something.
2. A swap file (1 GB) is still a good safety net for spikes beyond what was measured here, but is no longer needed for
   the update.

A 1 GB server avoids all of this.
