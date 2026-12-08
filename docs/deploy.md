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

Measured with the full anime database, 300 simulated players at once (about 300 to 400 requests a second) on one
CPU core, with the app's memory capped at 300 MB:

- Idle: about 260 MB resident, 180 MB private. Under load: up to about 345 MB resident, 250 MB private.
- The weekly anime data update while under that load also fits, but it is the tightest moment: about 1 request in
  50,000 failed for lack of memory while the new search index was built. At 250 MB the update fails (and is retried
  at the next check, the old data stays in use).

Next to the OS (about 150 MB) and Litestream (20 to 50 MB) that is tight on a 512 MB droplet. If you use one:

1. Add a swap file (1 GB), so the short peak during the data update pages out instead of failing.
2. Give the container a memory limit, for example `mem_limit: 320m` in compose.yaml. .NET sizes its heap to
   the limit (75 % of it by default) and collects harder near it, instead of growing until the kernel kills something.
3. Leave the GC settings alone: Server and Workstation GC behaved the same here.

A 1 GB server avoids all of this.
