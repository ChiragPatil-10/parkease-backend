#!/usr/bin/env bash
# Proves that a backup can be restored. Run it every month, on a computer that has the private key:
#
#   ./verify-restore.sh /path/to/daily/2026-12-25T021500Z
#
# Each file is restored into a new, empty database named parkease_restorecheck_..., checked and dropped again.
# Use a PostgreSQL server that is NOT the production one (PGHOST, PGUSER; the user may create databases).
# Write down the date and the result in docs/BACKUPS.md.
set -euo pipefail

folder=${1:?Usage: verify-restore.sh <backup folder>}
(cd "$folder" && sha256sum --check --quiet SHA256SUMS)

check_db=""
cleanup() { [ -z "$check_db" ] || dropdb --if-exists "$check_db"; }
trap cleanup EXIT

for file in "$folder"/*.dump.gpg; do
  name=$(basename "$file" .dump.gpg)
  check_db="parkease_restorecheck_${name}_$$"
  createdb "$check_db"
  gpg --batch --quiet --decrypt "$file" | pg_restore --exit-on-error --no-owner --no-privileges --dbname="$check_db"

  tables=$(psql -XAtd "$check_db" -c "select count(*) from pg_tables where schemaname = 'public'" | tr -d '\r')
  migration=$(psql -XAtd "$check_db" -c 'select max("MigrationId") from "__EFMigrationsHistory"' | tr -d '\r')
  [ "$tables" -gt 1 ] && [ -n "$migration" ] || { echo "$name: restored, but it has no tables"; exit 1; }
  echo "$name: ok, $tables tables, last migration $migration"

  dropdb "$check_db"
  check_db=""
done
echo "All backups in $folder can be restored."
