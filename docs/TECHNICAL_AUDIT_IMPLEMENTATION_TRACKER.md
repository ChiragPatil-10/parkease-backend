# Technical audit: implementation tracker

State on 25 December 2026. "Automated tests" means tests, builds and scans. **Nothing was tested live**: the LT numbers point to [deferred-live-testing.md](deferred-live-testing.md). TD numbers point to the [pending decisions](TECHNICAL_AUDIT_PENDING_DECISIONS.md).

B is `parkease-backend`, F is `parkease-frontend`. File names are shortened to the ones that matter.

| Status | Count | Items |
|---|---|---|
| Completed | 17 | 1, 6, 8, 11, 12, 13, 14, 15, 16, 17, 18, 19, 21, 24, 25, 27, 29 |
| Partially Completed | 11 | 5, 7, 10, 20, 22, 23, 26, 28, 30, 31, 32 |
| Deferred | 1 | 9 |
| Not Required | 3 | 2, 3, 4 |
| Blocked | 0 | none |

"Partially Completed" mostly means: the code is ready, and hosting or a decision is missing.

| # | Requirement | Audit | Now | Repo | Main files | Commits | Automated tests | Remaining work | Live test | Needs from outside |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Redis caching | Partial | Completed | B | ParkingLotService.cs | ab56397 | Existing tests | Cache lots only if measurements ask for it | none | none |
| 2 | Debounced search | Not applicable | Not Required | - | - | - | - | none | none | none |
| 3 | Lazy loading images | Not applicable | Not Required | - | - | - | - | none | none | none |
| 4 | WebP conversion | Not applicable | Not Required | - | - | - | - | none | none | none |
| 5 | API pagination | Partial | Partially Completed | B, F | BookingService.cs, BulkCreateSpotRequestValidator.cs, driver-my-bookings.ts | B c76d952, F 7f5523e | DriverBookingsPageTests, BulkSpotLimitTests, driver-my-bookings.spec | The admin list of pending lots has no pages. It is short today | LT-61, LT-62 | none |
| 6 | N+1 query prevention | Partial | Completed | B | AuthManagerNameResolver.cs, auth.proto, repositories | ab56397, c76d952 | AuthManagerNameResolverTests | none | LT-63 | none |
| 7 | Compression | Missing | Partially Completed | B | deploy/nginx/parkease.conf | 26dfe45 | nginx checks the file in CI | Active only once the website runs behind that nginx or a CDN | LT-64 | Hosting (TD-01) |
| 8 | Skeleton loaders | Partial | Completed | F | shared/components/skeleton, seven pages | F 88cbbe5 | skeleton.spec and page specs | none | LT-65 | none |
| 9 | Optimistic UI | Missing | Deferred | - | - | - | - | Needs a "set to open" endpoint; see the pending decisions | none | none |
| 10 | Layout shifts | Partial | Partially Completed | F | styles.css, the seven pages | F a80f311, 88cbbe5 | Build only | CLS was not measured | LT-65 | A running page and Lighthouse |
| 11 | Responsive layouts | Partial | Completed | F | driver-lot-detail, driver-my-vehicles, manager-lots, manager-spots | F 88cbbe5 | Page specs; the look itself is not tested | Look at it at 360 px | LT-66 | none |
| 12 | Empty states | Partial | Completed | F | driver-lots.html, manager-spots.html | F 88cbbe5 | driver-lots.spec, manager-spots.spec | none | LT-66 | none |
| 13 | Page transitions | Missing | Completed | F | app.config.ts, styles.css | F a80f311 | Build only | No view transitions, on purpose | LT-67 | none |
| 14 | Password hashing | Partial | Completed | B | PasswordHasher.cs, validators | 82e69fc | PasswordLengthTests | none. Argon2id is not required | none | none |
| 15 | Server-side API keys | Implemented | Completed | B | (unchanged) | - | Existing tests | Choose the secret store | none | TD-03 |
| 16 | Role-based access | Implemented | Completed | B | ParkingLotController.cs, ParkingLotService.cs | ab56397 | LotVisibilityTests, BookingApiRolesTests | none | LT-68 | none |
| 17 | SQL injection, vulnerable packages | Implemented | Completed | B, F | Project files, package-lock.json | B ac01703, 26dfe45, F 3320fc6 | Scans: 0 known in both repositories | none | none | none |
| 18 | Rate limiting | Partial | Completed | B | Gateway Program.cs, LoginThrottle, LoginFailures | 82e69fc | GatewayApiTests, AuthServiceTests | Limits in Redis when a second Gateway starts | LT-59, LT-60 | Address of the proxy |
| 19 | Secure cookies | Missing | Completed | B, F | RefreshCookie.cs, AuthService.cs, auth.service.ts, auth.interceptor.ts, nginx CSP | B 82e69fc, F b63fbb1 | SessionCookieTests, AuthApiTests, auth.interceptor.spec, guard specs | none in code | LT-56 to LT-58, LT-64 | HTTPS and domain (TD-02) |
| 20 | Horizontal scaling | Partial | Partially Completed | B, F | ServiceEndpoints.cs, ServiceDatabase.cs, generate-env.mjs | B 389b964, F b63fbb1 | ServiceDefaultsTests | More than one instance per service | LT-69 | Load that needs it |
| 21 | Background jobs | Partial | Completed | B | BookingOutbox.cs, Auth outbox, NotificationService.cs | 316deda, 4199b8e, 82e69fc | BookingOutboxTests, NotificationServiceTests, AuthDatabaseTests | none | LT-70, LT-71 | none |
| 22 | Stateless servers | Partial | Partially Completed | B | ServiceLogging.cs | 389b964 | Build only | Limits in Redis before a second Gateway | none | Log collector (TD-04) |
| 23 | Load balancing | Partial | Partially Completed | B | ServiceHealth.cs, Gateway settings | 389b964 | GatewayApiTests (health of the Gateway) | A second instance of each service | LT-72 | Hosting (TD-01) |
| 24 | Circuit breakers | Partial | Completed | B | ServiceResilience.cs, RazorpayOrderClient.cs, PaymentRetry.cs | 316deda | PaymentConsumerTests | none | LT-71 | none |
| 25 | Idempotency keys | Partial, defect | Completed | B | IdempotencyFilter.cs, consumers | 389b964 | MessageIdempotencyTests | Run the read-only check in IDEMPOTENCY_INCIDENT.md if real payments ever ran | LT-73 | none |
| 26 | Automated backups | Missing | Partially Completed | B | scripts/backup, BACKUPS.md | 26dfe45 | Backup and restore tried on a throw-away database | No production backup runs | LT-74 | Storage (TD-01) |
| 27 | Structured logging | Partial | Completed | B | ServiceLogging.cs, eight Program.cs files | 389b964, 82e69fc | JwtLoggingTests (no tokens in logs); the rest build only | none | LT-75 | Log collector (TD-04) |
| 28 | OpenTelemetry | Missing | Partially Completed | B | ServiceTelemetry.cs | 389b964 | Build only | No collector receives the data | LT-75 | Collector (TD-04) |
| 29 | Timeouts | Partial | Completed | B | ServiceResilience.cs, gRPC clients, Gateway settings | 389b964, 316deda | ServiceDefaultsTests | none | LT-72 | none |
| 30 | Integration tests | Partial | Partially Completed | B, F | Test/, spec files | all | See below | One test through all services with real Redis and RabbitMQ; browser tests | LT-01 to LT-75 | none |
| 31 | Pipeline and rollback | Missing | Partially Completed | B, F | .github/workflows, Dockerfile, docker-compose.production.yml, DEPLOYMENT.md | B 26dfe45, bd3d432, F eef3371 | Backend CI and image builds passed on GitHub | Publishing images and deploying | LT-69 | Registry, hosting (TD-01, TD-05) |
| 32 | p95 monitoring | Missing | Partially Completed | B | ServiceTelemetry.cs, deploy/monitoring/alerts.yml | 389b964, 26dfe45 | Build only | Dashboards and alerts are not connected | LT-75 | Collector (TD-04) |

## Other risks from section 8 of the audit

| Risk | Now | Commit |
|---|---|---|
| No HTTPS | nginx example with HTTPS and HSTS. **Not active anywhere**: needs TD-02 | B 26dfe45 |
| Redis and RabbitMQ open, messages not on a volume | Local ports only, named volume, optional Redis password | B 26dfe45 |
| Production build points to localhost | `API_BASE_URL`, empty means the website's own address | F b63fbb1 |
| No production CORS origin | Read from settings. Not needed with one domain | B 82e69fc |
| Swagger in production | Development only in every service | B 389b964 |
| Services use the superuser | `deploy/postgres/create-roles.sql`: one limited user per database | B 26dfe45 |
| Login gives hints | Same message and the same work for unknown and Google-only accounts | B 82e69fc |
| Two refreshes at the same time | Safe, tested against a real PostgreSQL | B 82e69fc |
| Manager registration in two steps | One transaction | B 82e69fc |
| Internal key comparison | Constant time | B 389b964 |
| Copied infrastructure code | One library, `ParkEase.ServiceDefaults` | B 389b964 |
| Tables only grow | Open: TD-07. Nothing is deleted | - |
| Old API documentation | [changes-2026-12.md](https://github.com/ChiragPatil-10/parkease-frontend/blob/develop/docs/api/changes-2026-12.md) lists what changed. The older files were left alone | F eef3371 |

## Automated checks

| Check | Result |
|---|---|
| Backend build | 0 errors |
| Backend tests, with a real PostgreSQL | 906 passed, 0 failed, 0 skipped |
| Backend packages | 0 known vulnerabilities |
| Backend CI and images on GitHub | Passed for bd3d432 |
| Frontend build | Passed |
| Frontend tests | 1071 passed |
| Frontend packages | 0 known vulnerabilities |
| Not run | Browser tests, real Razorpay, real email, load, RabbitMQ and Redis in containers |
