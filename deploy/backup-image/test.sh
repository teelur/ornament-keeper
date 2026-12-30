#!/usr/bin/env bash
# Backs up and restores a throwaway copy of the site, built from this source.
#   deploy/backup-image/test.sh
# Uses port 8099, and removes everything it created when it ends.
set -euo pipefail
cd "$(dirname "$0")/../.."
work=$(mktemp -d)
cat > "$work/env" <<'ENV'
POSTGRES_PASSWORD=backup-test
DOMAIN=localhost
APP_PORT=8099
RESTIC_REPOSITORY=/repo
RESTIC_PASSWORD=backup-test
BACKUP_TIME=23:59
ORNAMENT_KEEPER_IMAGE=ornament-keeper:backup-test
ORNAMENT_KEEPER_BACKUP_IMAGE=ornament-keeper-backup:backup-test
ENV

dc() {
  docker compose -p backup-test --env-file "$work/env" -f compose.yml -f compose.prod.yml \
    -f compose.build.yml -f compose.build.prod.yml -f deploy/backup-image/compose.test.yml "$@"
}
cleanup() {
  status=$?
  [[ $status == 0 ]] || dc logs app backup | tail -n 60
  dc --profile tools down --volumes > /dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT
fail() { echo "FAILED: $*" >&2; exit 1; }
sql() { dc exec -T db psql -U ornament_keeper -d ornament_keeper -qtAX -v ON_ERROR_STOP=1 -c "$1"; }
api() { curl --fail --silent --show-error -b "$work/cookies" -c "$work/cookies" -H 'X-Ornament-Keeper: 1' "http://127.0.0.1:8099/api$1" "${@:2}"; }
json=(-H 'Content-Type: application/json')
# --wait only sees that the app's container runs, which is before the app answers.
answering() { api /health --retry 30 --retry-delay 1 --retry-all-errors > /dev/null; }

dc build app backup
dc up -d --wait db app
answering
dc up -d backup

printf 'backup-test-password\nbackup-test-password\n' |
  dc exec -T app dotnet OrnamentKeeper.Api.dll create-account tester
echo "--- A backup before there is anything in the collection"
dc exec -T backup backup now

api /auth/sign-in "${json[@]}" -d '{"username":"tester","password":"backup-test-password"}'
id=$(api /ornaments "${json[@]}" -d '{"name":"Kept"}' | sed -n 's/.*"id":"\([0-9a-f-]*\)".*/\1/p')
api "/ornaments/$id/photo" -X PUT --data-binary @server/OrnamentKeeper.Tests/Files/sideways-with-location.heic > /dev/null
photo=$(sql 'SELECT "PhotoId" FROM "Ornaments"')
api "/photos/$photo/full" -o "$work/before.webp"

echo "--- Back up now"
dc exec -T backup backup now

echo "--- A request, as the button makes"
sql 'INSERT INTO "BackupRuns" ("Id", "IsTest", "RequestedAt") VALUES (gen_random_uuid(), false, now())'
for _ in $(seq 60); do
  [[ $(sql 'SELECT count(*) FROM "BackupRuns" WHERE "Succeeded"') == 3 ]] && break
  sleep 2
done
[[ $(sql 'SELECT count(*) FROM "BackupRuns" WHERE "Succeeded"') == 3 ]] || fail "the request was not picked up"

echo "--- A restore test, as the button makes"
sql 'INSERT INTO "BackupRuns" ("Id", "IsTest", "RequestedAt") VALUES (gen_random_uuid(), true, now())'
for _ in $(seq 60); do
  [[ $(sql 'SELECT count(*) FROM "BackupRuns" WHERE "IsTest" AND "FinishedAt" IS NOT NULL') == 1 ]] && break
  sleep 2
done
[[ $(sql 'SELECT "Succeeded", "Ornaments", "Photos" FROM "BackupRuns" WHERE "IsTest"') == 't|1|1' ]] ||
  fail "the restore test did not pass"
[[ $(sql "SELECT count(*) FROM pg_database WHERE datname LIKE '%_restore_test'") == 0 ]] || fail "the test database was left behind"

echo "--- Restore is refused while the app runs"
echo backup-test | dc run --rm -T restore && fail "restored under a running app"

echo "--- Lose the ornament and its photo, then restore"
api "/ornaments/$id" -X DELETE
dc stop app backup
echo backup-test | dc run --rm -T restore
dc up -d --wait app
answering
[[ $(sql 'SELECT "Name" FROM "Ornaments"') == Kept ]] || fail "the ornament did not come back"
api "/photos/$photo/full" -o "$work/after.webp"
cmp "$work/before.webp" "$work/after.webp" || fail "the photo differs"
api "/ornaments/$id/photo" -X DELETE || fail "the app cannot change restored photos"

echo "Backup and restore work."
