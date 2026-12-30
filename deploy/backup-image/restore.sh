#!/usr/bin/env bash
# Replaces the database and photos with a backup. Stop the app and the backup service first.
#   restore             the latest backup
#   restore <snapshot>  an older one, from: restore list
set -euo pipefail
umask 077
[[ ${1:-} != list ]] || exec restic snapshots
snapshot=${1:-latest}
project=${PROJECT:?}

# Any answer at all means the app is running.
if curl --silent --max-time 5 --output /dev/null http://app:8080/api/health; then
  echo "The app is running. Stop the app and backup services first. Nothing was changed."
  exit 1
fi
exec 9> "${STATE_DIR:-/state}/lock"
flock -n 9 || { echo "A backup is running. Nothing was changed."; exit 1; }

echo "This replaces ALL ornaments, accounts and photos in '$project' with backup '$snapshot'."
read -r -p "Type the name '$project' to continue: " answer
[[ $answer == "$project" ]] || { echo "Nothing was changed."; exit 1; }

# "latest" could change meanwhile, so look up which one it is now.
snapshot=$(restic snapshots --json "$snapshot" | grep -oE '"id":"[0-9a-f]{64}"' | tail -n 1 | cut -d '"' -f 4)
echo "Using backup ${snapshot:0:8}."

# Check the backup before removing anything.
dump=/tmp/restore.dump
restic dump "$snapshot" /database/database.dump > "$dump"
pg_restore --list "$dump" > /dev/null

dropdb --force --if-exists "$PGDATABASE"
createdb "$PGDATABASE"
pg_restore -d "$PGDATABASE" --no-owner --exit-on-error "$dump"
restic restore "$snapshot:/photos" --target /photos --delete
echo "Restored. Start the app, sign in and check that everything is there."
