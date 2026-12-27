#!/usr/bin/env bash
# Replaces the database and photos with a backup.
#   deploy/restore.sh             the latest backup
#   deploy/restore.sh <snapshot>  an older one, from: docker compose run --rm backup snapshots
#
# To rehearse next to the running site without touching it:
#   COMPOSE_PROJECT_NAME=rehearsal APP_PORT=8090 deploy/restore.sh
set -euo pipefail
cd "$(dirname "$0")/.."
umask 077
snapshot=${1:-latest}
project=$(docker compose config --format json | sed -n 's/^  "name": "\(.*\)",$/\1/p')

echo "This replaces ALL ornaments, accounts and photos in '$project' with backup '$snapshot'."
read -r -p "Type the name '$project' to continue: " answer
[[ -n $project && $answer == "$project" ]] || { echo "Nothing was changed."; exit 1; }

restic() { docker compose run --rm -T backup "$@"; }

# "latest" could become another backup halfway through, so look up which one it is now.
snapshot=$(restic snapshots --json "$snapshot" | grep -oE '"id":"[0-9a-f]{64}"' | tail -n 1 | cut -d '"' -f 4)
echo "Using backup ${snapshot:0:8}."

mkdir -p backup
dump=backup/restore.dump
trap 'rm -f "$dump"' EXIT

# Check the backup before removing anything.
restic dump "$snapshot" /database/database.dump > "$dump"
docker compose up -d --wait db
docker compose exec -T db pg_restore --list < "$dump" > /dev/null

docker compose stop app
docker compose exec -T db dropdb -U ornament_keeper --force --if-exists ornament_keeper
docker compose exec -T db createdb -U ornament_keeper ornament_keeper
docker compose exec -T db pg_restore -U ornament_keeper -d ornament_keeper --no-owner --exit-on-error < "$dump"
restic restore "$snapshot:/photos" --target /photos --delete

docker compose up -d --wait app
echo "Restored. Sign in and check that everything is there."
