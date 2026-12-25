# Backups

**Status: the scripts exist and were tried on a throw-away local database. No production backup runs yet.** It needs a server or a managed database first ([pending decisions](TECHNICAL_AUDIT_PENDING_DECISIONS.md)).

## Recommended: managed PostgreSQL with point-in-time recovery

Point-in-time recovery loses minutes, a nightly dump loses up to a day. For paid bookings, minutes matter. Choose a provider that offers it, keep at least 7 days, and still make the dumps below: they protect against a lost account.

## Nightly dumps

[scripts/backup/backup.sh](../scripts/backup/backup.sh) dumps all seven databases, encrypts each file and keeps 7 daily and 4 weekly backups. Its header explains the settings and the cron line.

1. Create a key pair on **your own** computer, not on the server, and store the private key in two safe places: `gpg --quick-gen-key parkease-backup`.
2. Copy only the public key to the server (`gpg --export`, `gpg --import`).
3. Create a role that may only read: `CREATE ROLE parkease_backup LOGIN PASSWORD '...'; GRANT pg_read_all_data TO parkease_backup;` and put the password in `~/.pgpass`.
4. Set `BACKUP_UPLOAD_COMMAND` so that a copy leaves the server, to storage where the server can add but not delete.
5. Send an alert when the job fails.

The databases are dumped one after another, so they can differ by a few seconds. After a restore, compare paid bookings with Razorpay.

Not covered: Redis (only a cache) and RabbitMQ (events that are not sent yet are in the databases). Keep the secrets (JWT key, service key, Razorpay, SMTP) in a password manager, or a restored system cannot start.

## Monthly restore check

A backup that was never restored is a guess. Once a month, on a test server with the private key:

```bash
PGHOST=<test server> PGUSER=<user> ./scripts/backup/verify-restore.sh <backup folder>
```

| Date | Backup | Result | Who |
|---|---|---|---|
| | | Not done yet | |

## After a disaster

1. Stop all services, so that nothing writes.
2. Create empty databases, and restore each file: `gpg --decrypt parkease_auth.dump.gpg | pg_restore --exit-on-error --no-owner --dbname=parkease_auth`.
3. Run [create-roles.sql](../deploy/postgres/create-roles.sql) for each database if the server is new.
4. Start the version that was running at that time, then check `/health`.
5. Compare payments since the backup with the Razorpay Dashboard.
