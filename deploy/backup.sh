#!/usr/bin/env bash
# Copies the database and photos to the backup storage, encrypted. Run nightly.
set -euo pipefail
cd "$(dirname "$0")/.."
umask 077
mkdir -p backup

# The database goes first. A photo added in between is then only an extra file in the backup.
docker compose exec -T db pg_dump -U ornament_keeper -d ornament_keeper -Fc > backup/database.dump.new
mv backup/database.dump.new backup/database.dump

restic() { docker compose run --rm -T backup "$@"; }
restic backup /database/database.dump /photos
restic forget --keep-daily 7 --keep-weekly 5 --keep-monthly 12 --prune
# Reads back a small part of the stored data, to notice damage before it is needed.
restic check --read-data-subset=5%

ping_url=$(sed -n 's/^BACKUP_PING_URL=//p' .env)
if [[ -n $ping_url ]]; then
  curl --fail --silent --show-error --max-time 20 --retry 3 --output /dev/null "$ping_url"
fi
echo "Backup finished."
