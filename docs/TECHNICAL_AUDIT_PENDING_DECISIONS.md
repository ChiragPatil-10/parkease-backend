# Technical audit: decisions that are yours

Everything that could be prepared without these answers is done. Nothing here was decided silently.

| ID | Decision | Recommendation | Blocks |
|---|---|---|---|
| TD-01 | Where the application runs, and where backups are kept | One server or a managed container platform, with a managed PostgreSQL that has daily backups and point-in-time recovery. Otherwise run `scripts/backup/backup.sh` every day and copy the files to a second machine | Item 26, first release |
| TD-02 | Production domain and HTTPS certificate | One domain for the website and the API, as in `deploy/nginx/parkease.conf`. With two unrelated domains the `SameSite=Strict` cookie does not work; that would need `RefreshCookie__SameSite=None` and gives weaker protection | Item 19, first release |
| TD-03 | Where production secrets live (JWT, internal key, database, Razorpay, SMTP) | The secret store of the hosting platform. On one server: an env file that only the service user can read | First release |
| TD-04 | Where traces, metrics and logs go | Grafana Cloud or a self-hosted Grafana stack. Set `OTEL_EXPORTER_OTLP_ENDPOINT` and load `deploy/monitoring/alerts.yml` | Items 28 and 32 |
| TD-05 | Image registry and deployment | GitHub Container Registry. The `Images` workflow builds the images and publishes nothing today. Deployment stays manual until TD-01 is known | Item 31 |
| TD-06 | .NET 8 support ended in November 2026 | Move to .NET 10 as its own task, after the live tests. Without it there are no more security fixes for the runtime | Security after release |
| TD-07 | How long to keep old rows (refresh tokens, audit logs, notification logs, finished bookings) | Refresh tokens: 30 days after they end. Notification logs: 6 months. Audit logs and payments: ask your accountant, often several years. **Nothing is deleted today** | none |
| TD-08 | The open weaknesses in the audit report. Both repositories are public | `TECHNICAL_AUDIT_REPORT.md` is not committed. Commit it once this work is live, or make the backend repository private | none |
| TD-09 | One internal key opens every service | Keep it for now: the services are reachable only on the internal network. A key per pair of services is a later step | none |

## Changes that need attention at the first deployment

| Change | Effect |
|---|---|
| Refresh token moved to a cookie | **Backend and frontend must be deployed together.** Everyone signs in once more |
| `GET /api/bookings/my` returns 20 rows at most by default | An old frontend shows only the newest 20 |
| New tables for the outbox (Booking, Auth) and session columns (Auth) | Migrations only add. They were applied to throw-away databases, never to yours |
| `docker-compose.yml` has a named RabbitMQ volume and local-only ports | The next `docker compose up` recreates the local RabbitMQ and Redis containers. Messages still waiting in the old RabbitMQ container are not carried over |

## Left out on purpose

| Item | Reason |
|---|---|
| Debounced search, lazy images, WebP, Argon2id | The audit says Not Required. Nothing changed that |
| Optimistic open and close of a lot | The API flips the state instead of setting it. After a lost answer, the page could show the opposite of the truth. The button already shows progress. It would need a "set to open" endpoint first |
| Redis rate limits, second instances, saga partitioning | Consider When Scaling. Today's load does not need them. `docs/DEPLOYMENT.md` says what must change first |
| View transitions between pages | No clear gain, and one more thing to go wrong on older phones |
