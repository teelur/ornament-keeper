#!/usr/bin/env bash
# Copies the database and photos to the backup storage, encrypted.
#   backup schedule   back up nightly, and when an admin asks in the app. The service runs this.
#   backup now        back up now.
#   backup test       check that the latest backup can be restored. The live site is not touched.
set -euo pipefail
umask 077
state=${STATE_DIR:-/state}
mkdir -p "$state" /database

# Keeps the Backups page up to date. See BackupRun.cs.
sql() { psql -qtAX -v ON_ERROR_STOP=1 "$@"; }
record() { sql "$@" || echo "Could not record this backup for the Backups page." >&2; }
unfinished() { [[ -n $(sql -c 'SELECT 1 FROM "BackupRuns" WHERE "FinishedAt" IS NULL LIMIT 1') ]]; }

# The photo files that the dumped database refers to.
expected_photos() {
  pg_restore --data-only --table=Ornaments -f - "$1" | awk -F'\t' '
    /^COPY / { list = $0; sub(/^[^(]*\(/, "", list); sub(/\).*/, "", list); n = split(list, name, ", ")
               for (i = 1; i <= n; i++) if (name[i] == "\"PhotoId\"") col = i; rows = 1; next }
    /^\\\.$/ { rows = 0 }
    rows && col && $col != "\\N" { id = $col; gsub(/-/, "", id)
      print "/photos/" id "-full.webp"; print "/photos/" id "-thumbnail.webp" }
    END { if (!col) { print "Found no photo column in the dump, so the photos cannot be checked." > "/dev/stderr"; exit 1 } }
  ' | sort
}

configured() {
  [[ -n ${RESTIC_REPOSITORY:-} && -n ${RESTIC_PASSWORD:-} ]] ||
    { echo "Backups are not set up: RESTIC_REPOSITORY and RESTIC_PASSWORD are needed in .env."; return 1; }
}

# Loads the latest backup into a database of its own, beside the live one, and checks that it has
# every photo it refers to. Then reads back all the stored data.
verify() {
  configured
  restic unlock
  local scratch=${PGDATABASE}_restore_test dump=/database/test.dump ornaments missing
  # One may be left over from an interrupted test.
  dropdb --force --if-exists "$scratch"
  trap "rm -f $dump; dropdb --force --if-exists $scratch" EXIT
  restic dump latest /database/database.dump > "$dump"
  createdb "$scratch"
  pg_restore -d "$scratch" --no-owner --exit-on-error "$dump"
  ornaments=$(sql -d "$scratch" -c 'SELECT count(*) FROM "Ornaments"')
  expected_photos "$dump" > "$state/expected"
  restic ls latest /photos > "$state/listing"
  missing=$(comm -23 "$state/expected" <(sort "$state/listing"))
  if [[ -n $missing ]]; then
    echo "$(wc -l <<< "$missing") photo files are not in the latest backup."
    return 1
  fi
  restic check --read-data
  # Each photo is stored as two files.
  echo "$ornaments $(($(wc -l < "$state/expected") / 2))" > "$state/counts"
  echo "The latest backup can be restored."
}

work() {
  configured

  # Sets up new storage by itself. Any error other than "there is nothing here" stops the backup.
  local status=0
  restic cat config > /dev/null 2> "$state/storage.log" || status=$?
  if [[ $status == 10 ]]; then
    restic init
  elif [[ $status != 0 ]]; then
    cat "$state/storage.log"
    return "$status"
  fi
  restic unlock

  # A new server must be restored first, or an empty site would become the latest backup.
  if [[ $(sql -c 'SELECT count(*) FROM "AspNetUsers"') == 0 && $(restic snapshots --json) != "[]" ]]; then
    echo "This site has no accounts, but there are backups. Restore one first."
    return 1
  fi

  # The app keeps running. A photo replaced or deleted between the dump and the copy would be
  # missing, so each backup is checked against its own dump, and made again if one is.
  local attempt snapshot missing
  for attempt in 1 2 3; do
    # The record of backups is left out, so that restoring does not bring back an old one.
    pg_dump -Fc --exclude-table-data='"BackupRuns"' -f /database/database.dump
    status=0
    restic backup --json /database/database.dump /photos > "$state/backup.json" || status=$?
    # 3 means a file could not be read, such as one deleted meanwhile. The check below decides.
    [[ $status == 0 || $status == 3 ]] || return "$status"
    snapshot=$(sed -n 's/.*"snapshot_id":"\([0-9a-f]*\)".*/\1/p' "$state/backup.json")
    [[ -n $snapshot ]] || { echo "restic made no snapshot."; return 1; }
    # Through files, so that a failure to make either list stops the backup.
    expected_photos /database/database.dump > "$state/expected"
    restic ls "$snapshot" /photos > "$state/listing"
    missing=$(comm -23 "$state/expected" <(sort "$state/listing"))
    [[ -n $missing ]] || break
    echo "Attempt $attempt: photos changed during the backup, or are missing from the disk:"
    head -n 3 <<< "$missing"
    # The last attempt is kept, as the best there is, but counts as a failure.
    if [[ $attempt == 3 ]]; then
      echo "The backup was kept, but $(wc -l <<< "$missing") photo files are not in it."
      return 1
    fi
    restic forget "$snapshot"
  done

  restic forget --keep-daily 7 --keep-weekly 5 --keep-monthly 12 --prune
  # Reads back a small part of the stored data, to notice damage before it is needed.
  restic check --read-data-subset=5%
  restic stats --mode raw-data --json | sed -n 's/.*"total_size":\([0-9]*\).*/\1/p' > "$state/stored-bytes" || true

  if [[ -n ${BACKUP_PING_URL:-} ]]; then
    curl --fail --silent --show-error --max-time 20 --retry 3 --output /dev/null "$BACKUP_PING_URL" ||
      echo "The backup was made, but BACKUP_PING_URL could not be reached." >&2
  fi
  echo "Backup finished."
}

# Runs one backup or restore test and records how it went, whatever stops it.
#   run backup|test        now.
#   run --if-requested     whichever the app asked for first, if anything.
run() {
  exec 9> "$state/lock"
  flock -w 3600 9
  record <<'SQL'
UPDATE "BackupRuns" SET "FinishedAt" = now(), "Succeeded" = false, "Error" = 'It was interrupted.'
WHERE "StartedAt" IS NOT NULL AND "FinishedAt" IS NULL;
SQL
  local kind=$1 test=false
  if [[ $kind == --if-requested ]]; then
    case $(sql -c 'SELECT "IsTest" FROM "BackupRuns" WHERE "FinishedAt" IS NULL ORDER BY "RequestedAt" LIMIT 1') in
      t) kind=test ;;
      f) kind=backup ;;
      *) flock -u 9; return 0 ;;
    esac
  fi
  [[ $kind != test ]] || test=true
  record -v test="$test" <<'SQL'
UPDATE "BackupRuns" SET "StartedAt" = now() WHERE "StartedAt" IS NULL AND "IsTest" = :'test'::boolean;
INSERT INTO "BackupRuns" ("Id", "IsTest", "RequestedAt", "StartedAt")
SELECT gen_random_uuid(), :'test'::boolean, now(), now()
WHERE NOT EXISTS (SELECT 1 FROM "BackupRuns" WHERE "FinishedAt" IS NULL AND "IsTest" = :'test'::boolean);
SQL
  rm -f "$state/stored-bytes" "$state/counts"
  local succeeded=true error= stored ornaments= photos= step=work
  [[ $kind != test ]] || step=verify
  "$0" "$step" 2>&1 | tee "$state/backup.log" || succeeded=false
  [[ $succeeded == true ]] || error=$(tail -n 5 "$state/backup.log" | tail -c 2000)
  stored=$(cat "$state/stored-bytes" 2> /dev/null || true)
  [[ ! -f $state/counts ]] || read -r ornaments photos < "$state/counts"
  record -v succeeded="$succeeded" -v stored="$stored" -v error="$error" \
    -v ornaments="$ornaments" -v photos="$photos" <<'SQL'
UPDATE "BackupRuns"
SET "FinishedAt" = now(), "Succeeded" = :'succeeded'::boolean,
    "StoredBytes" = NULLIF(:'stored', '')::bigint, "Error" = NULLIF(:'error', ''),
    "Ornaments" = NULLIF(:'ornaments', '')::int, "Photos" = NULLIF(:'photos', '')::int
WHERE "StartedAt" IS NOT NULL AND "FinishedAt" IS NULL;
SQL
  flock -u 9
  [[ $succeeded == true ]]
}

schedule() {
  trap 'exit 0' TERM INT
  local at=${BACKUP_TIME:-03:30} today
  [[ $at =~ ^([01][0-9]|2[0-3]):[0-5][0-9]$ ]] || { echo "BACKUP_TIME must be HH:MM, such as 03:30." >&2; exit 2; }
  echo "Backing up every day at $at ($(date +%Z)), and when asked in the app."
  # On a new server, the app has to create the tables first.
  until sql -c 'SELECT "IsTest" FROM "BackupRuns" LIMIT 0' 2> /dev/null; do sleep 5 & wait $!; done
  while true; do
    today=$(date +%F)
    # Also catches up after a restart that was down at the usual time.
    if [[ ! $(date +%H:%M) < $at && $(cat "$state/last-nightly" 2> /dev/null) != "$today" ]]; then
      echo "$today" > "$state/last-nightly"
      run backup || echo "The nightly backup failed." >&2
    elif unfinished; then
      run --if-requested || echo "The requested backup or restore test failed." >&2
    fi
    sleep "${POLL_SECONDS:-60}" & wait $!
  done
}

case ${1:-schedule} in
  schedule) schedule ;;
  now) run backup ;;
  test) run test ;;
  work) work ;;
  verify) verify ;;
  *) echo "Unknown command: $1" >&2; exit 2 ;;
esac
