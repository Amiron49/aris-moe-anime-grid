#!/bin/sh
# Starts Anime Grid. With LITESTREAM_REPLICA_URL set, the SQLite database is first restored from the backup if the
# file is missing (a new server, a lost volume), and then the app runs under Litestream, which streams every change
# to the replica. Without it the app runs on its own and nothing is backed up.
set -eu

DATABASE_PATH="${DATABASE_PATH:-/app/data/anime-grid.db}"
export ConnectionStrings__DefaultConnection="${ConnectionStrings__DefaultConnection:-Data Source=$DATABASE_PATH}"

if [ -z "${LITESTREAM_REPLICA_URL:-}" ]; then
    echo "LITESTREAM_REPLICA_URL is not set: running without backups."
    exec dotnet Aris.Moe.Anime.Grid.dll
fi

# Cloudflare shows the bucket's S3 API address with the bucket at the end (https://<account>.r2.cloudflarestorage.com/
# <bucket>). The bucket already comes from the replica URL, so drop it from the endpoint, or every request misses.
BUCKET="${LITESTREAM_REPLICA_URL#s3://}"
BUCKET="${BUCKET%%/*}"
LITESTREAM_ENDPOINT="${LITESTREAM_ENDPOINT:-}"
LITESTREAM_ENDPOINT="${LITESTREAM_ENDPOINT%/}"
LITESTREAM_ENDPOINT="${LITESTREAM_ENDPOINT%/"$BUCKET"}"

# The config is written here so optional settings are only present when they're set. Credentials are read by
# Litestream from LITESTREAM_ACCESS_KEY_ID and LITESTREAM_SECRET_ACCESS_KEY.
CONFIG=/tmp/litestream.yml
LITESTREAM_METRICS_PORT="${LITESTREAM_METRICS_PORT:-9090}"
export Litestream__MetricsUrl="http://127.0.0.1:$LITESTREAM_METRICS_PORT/metrics"
{
    # The replica keeps at most a day of history, so deleted players are gone from it within 24 hours (the privacy
    # page says so). These are Litestream's defaults, written out so they don't change under us.
    echo "snapshot:"
    echo "  interval: 24h"
    echo "  retention: 24h"
    # Prometheus metrics, only inside the container. The app reads them to alert on replication errors
    # (Alerts/LitestreamMonitor.cs).
    echo "addr: \"127.0.0.1:$LITESTREAM_METRICS_PORT\""
    echo "dbs:"
    echo "  - path: $DATABASE_PATH"
    echo "    replica:"
    echo "      url: $LITESTREAM_REPLICA_URL"
    if [ -n "${LITESTREAM_ENDPOINT:-}" ]; then echo "      endpoint: $LITESTREAM_ENDPOINT"; fi
    if [ -n "${LITESTREAM_REGION:-}" ]; then echo "      region: $LITESTREAM_REGION"; fi
    # Upload changes every 10 seconds instead of every second: about a tenth of the R2 write operations, and at most
    # 10 seconds of changes lost if the server dies.
    echo "      sync-interval: ${LITESTREAM_SYNC_INTERVAL:-10s}"
} > "$CONFIG"

# Does nothing if the database exists, or if the replica is still empty (the very first start).
litestream restore -config "$CONFIG" -if-db-not-exists -if-replica-exists "$DATABASE_PATH"

exec litestream replicate -config "$CONFIG" -exec "dotnet Aris.Moe.Anime.Grid.dll"
