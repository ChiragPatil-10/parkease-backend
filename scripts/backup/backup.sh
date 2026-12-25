#!/usr/bin/env bash
# Backs up every ParkEase database: one pg_dump file each, encrypted before it is written to disk.
#
#   BACKUP_DIR=/var/backups/parkease BACKUP_GPG_RECIPIENT=<key id> ./backup.sh
#
# Keeps 7 daily backups, and Sunday's for 4 weeks. Copy BACKUP_DIR to storage in another place afterwards, for example
# with BACKUP_UPLOAD_COMMAND: a backup on the database's own server does not survive that server.
#
# Sign-in: the usual PostgreSQL variables PGHOST, PGPORT, PGUSER, and a ~/.pgpass file (chmod 600) for the password.
# Use a role that may only read (GRANT pg_read_all_data TO parkease_backup).
# Encryption: only the public key is on this server. Keep the private key somewhere else, or nobody can restore.
#
# Cron, every night at 02:15:
#   15 2 * * *  /opt/parkease/scripts/backup/backup.sh >> /var/log/parkease-backup.log 2>&1 || <send an alert>
set -euo pipefail
umask 077

: "${BACKUP_DIR:?Set BACKUP_DIR}"
: "${BACKUP_GPG_RECIPIENT:?Set BACKUP_GPG_RECIPIENT to the key the backups are encrypted for}"
DATABASES=${DATABASES:-"parkease_auth parkease_parkinglot parkease_spots parkease_vehicles parkease_bookings parkease_payments parkease_notification"}
KEEP_DAILY=${KEEP_DAILY:-7}
KEEP_WEEKLY=${KEEP_WEEKLY:-4}

stamp=$(date -u +%Y-%m-%dT%H%M%SZ)
unfinished="$BACKUP_DIR/.unfinished-$stamp"
mkdir -p "$BACKUP_DIR/daily" "$BACKUP_DIR/weekly" "$unfinished"
trap 'rm -rf -- "$unfinished"' EXIT

for db in $DATABASES; do
  pg_dump --format=custom --no-owner --no-privileges --dbname="$db" \
    | gpg --batch --yes --trust-model always --encrypt --recipient "$BACKUP_GPG_RECIPIENT" \
          --output "$unfinished/$db.dump.gpg"
  echo "$stamp $db: $(wc -c < "$unfinished/$db.dump.gpg") bytes"
done
(cd "$unfinished" && sha256sum -- *.dump.gpg > SHA256SUMS)

# A backup appears under its final name only when every database is in it.
mv -- "$unfinished" "$BACKUP_DIR/daily/$stamp"
if [ "$(date -u +%u)" = 7 ]; then
  cp -r -- "$BACKUP_DIR/daily/$stamp" "$BACKUP_DIR/weekly/$stamp"
fi

# Removes the oldest, only after a complete new backup, and only folders this script named.
prune() {
  find "$1" -mindepth 1 -maxdepth 1 -type d -name '20??-??-??T??????Z' | sort -r | tail -n +"$(($2 + 1))" |
    while IFS= read -r old; do rm -rf -- "$old"; echo "$stamp removed $old"; done
}
prune "$BACKUP_DIR/daily"  "$KEEP_DAILY"
prune "$BACKUP_DIR/weekly" "$KEEP_WEEKLY"

if [ -n "${BACKUP_UPLOAD_COMMAND:-}" ]; then
  BACKUP_PATH="$BACKUP_DIR/daily/$stamp" bash -c "$BACKUP_UPLOAD_COMMAND"
fi
echo "$stamp done"
