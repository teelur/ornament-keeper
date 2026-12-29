#!/usr/bin/env bash
# Copies the database and photos to the backup storage, encrypted.
#   deploy/backup.sh                  back up now. Run this nightly.
#   deploy/backup.sh --if-requested   back up only if an admin asked in the app. Run every minute.
set -euo pipefail
cd "$(dirname "$0")/.."
umask 077
mkdir -p backup

# Keeps the Backups page up to date. See BackupRun.cs.
sql() { docker compose exec -T db psql -U ornament_keeper -d ornament_keeper -qtAX -v ON_ERROR_STOP=1 "$@"; }
# A backup still matters when it cannot be written down, for example before the app has been updated.
record() { sql "$@" || echo "Could not record this backup for the Backups page." >&2; }

# Runs everything below a second time, to record how it went whatever stops it.
if [[ ${1:-} != --work ]]; then
  requested=${1:-}
  [[ -z $requested || $requested == --if-requested ]] || { echo "Unknown option: $requested" >&2; exit 2; }
  unfinished() { sql -c 'SELECT 1 FROM "BackupRuns" WHERE "FinishedAt" IS NULL LIMIT 1'; }
  if [[ -n $requested ]]; then
    waiting=$(unfinished)
    [[ -n $waiting ]] || exit 0
  fi

  # One at a time. Linux has flock; without it, as on a Mac, nothing stops two at once.
  if command -v flock > /dev/null; then
    exec 9> backup/lock
    if [[ -n $requested ]]; then
      flock -n 9 || exit 0
    else
      flock -w 3600 9
    fi
  fi

  # Nothing else is running, so a backup that started and never finished was cut off.
  record <<'SQL'
UPDATE "BackupRuns" SET "FinishedAt" = now(), "Succeeded" = false, "Error" = 'The backup was interrupted.'
WHERE "StartedAt" IS NOT NULL AND "FinishedAt" IS NULL;
SQL
  if [[ -n $requested ]]; then
    waiting=$(unfinished)
    [[ -n $waiting ]] || exit 0
  fi
  record <<'SQL'
UPDATE "BackupRuns" SET "StartedAt" = now() WHERE "StartedAt" IS NULL;
INSERT INTO "BackupRuns" ("Id", "RequestedAt", "StartedAt")
SELECT gen_random_uuid(), now(), now()
WHERE NOT EXISTS (SELECT 1 FROM "BackupRuns" WHERE "FinishedAt" IS NULL);
SQL

  rm -f backup/stored-bytes
  succeeded=true
  error=
  "$0" --work 2>&1 | tee backup/backup.log || succeeded=false
  # Without Docker's lines about containers, which would crowd out the reason.
  [[ $succeeded == true ]] || error=$(grep -v '^ *Container ' backup/backup.log | tail -n 5 | tail -c 2000 || true)
  stored=$(cat backup/stored-bytes 2> /dev/null || true)
  record -v succeeded="$succeeded" -v stored="$stored" -v error="$error" <<'SQL'
UPDATE "BackupRuns"
SET "FinishedAt" = now(), "Succeeded" = :'succeeded'::boolean,
    "StoredBytes" = NULLIF(:'stored', '')::bigint, "Error" = NULLIF(:'error', '')
WHERE "StartedAt" IS NOT NULL AND "FinishedAt" IS NULL;
SQL
  [[ $succeeded == true ]]
  exit
fi

# Pauses the app, so that no photo is replaced or deleted between copying the database and copying
# the photos. Visitors wait instead of getting an error.
resume() { docker compose unpause app; }
if [[ -n $(docker compose ps --quiet --status running app) ]]; then
  trap resume EXIT
  docker compose pause app
fi

# The record of backups is left out, so that restoring does not bring back an old one.
docker compose exec -T db pg_dump -U ornament_keeper -d ornament_keeper -Fc \
  --exclude-table-data='"BackupRuns"' > backup/database.dump.new
mv backup/database.dump.new backup/database.dump

restic() { docker compose run --rm -T backup "$@"; }
restic backup /database/database.dump /photos
if [[ -n $(trap -p EXIT) ]]; then
  trap - EXIT
  resume
fi

restic forget --keep-daily 7 --keep-weekly 5 --keep-monthly 12 --prune
# Reads back a small part of the stored data, to notice damage before it is needed.
restic check --read-data-subset=5%
# Only for show on the Backups page, so failing to measure does not fail the backup.
restic stats --mode raw-data --json | sed -n 's/.*"total_size":\([0-9]*\).*/\1/p' > backup/stored-bytes || true

ping_url=$(sed -n 's/^BACKUP_PING_URL=//p' .env)
if [[ -n $ping_url ]]; then
  curl --fail --silent --show-error --max-time 20 --retry 3 --output /dev/null "$ping_url" ||
    echo "The backup was made, but BACKUP_PING_URL could not be reached." >&2
fi
echo "Backup finished."
