#!/usr/bin/env bash
# Copies the database and photos to the backup storage, encrypted. Run nightly.
set -euo pipefail
cd "$(dirname "$0")/.."
umask 077
mkdir -p backup

# Pauses the app, so that no photo is replaced or deleted between copying the database and copying
# the photos. Visitors wait instead of getting an error.
resume() { docker compose unpause app; }
if [[ -n $(docker compose ps --quiet --status running app) ]]; then
  trap resume EXIT
  docker compose pause app
fi

docker compose exec -T db pg_dump -U ornament_keeper -d ornament_keeper -Fc > backup/database.dump.new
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

ping_url=$(sed -n 's/^BACKUP_PING_URL=//p' .env)
if [[ -n $ping_url ]]; then
  curl --fail --silent --show-error --max-time 20 --retry 3 --output /dev/null "$ping_url"
fi
echo "Backup finished."
