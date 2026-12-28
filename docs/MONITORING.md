# Monitoring

## What the services provide

| What | Where |
|---|---|
| Logs | Console, one JSON object per line outside Development, with `Service` and the trace id `@tr`. No email addresses, tokens or payment data |
| Trace id | The same in every service that handles one request, over HTTP, gRPC and RabbitMQ. Search the logs for it |
| Traces and metrics | OpenTelemetry. Off until `OTEL_EXPORTER_OTLP_ENDPOINT` names a collector |
| Health | `/health/live` (the process answers), `/health/ready` (the database answers, used by the Gateway), `/health` (every dependency by name) |

Redis and RabbitMQ show as `Degraded` in `/health`. They do not make a service "not ready", because the services keep working without them.

## What to watch

| Question | Metric |
|---|---|
| p50, p95, p99 and error rate per route | `http.server.request.duration`, by `http.route` and `http.response.status_code` |
| Booking creation | The same, `POST api/bookings` |
| Payment confirmation | The same, `api/payments/verify` |
| Refunds and orders that failed | `parkease.payment.refunds_failed`, `parkease.payment.orders_failed` |
| Emails that failed | `parkease.notification.failed` |
| Failed logins, reused session tokens | `parkease.auth.logins_failed`, `parkease.auth.refresh_tokens_reused` |
| Queue lengths, error queues | RabbitMQ's plugin: `rabbitmq-plugins enable rabbitmq_prometheus` (port 15692) |
| Database pool | The `Npgsql` meter |

[deploy/monitoring/alerts.yml](../deploy/monitoring/alerts.yml) has the alert rules for these.

## Still to set up (needs a decision)

1. A collector, and a place for logs, traces and metrics: a hosted service, or the OpenTelemetry Collector with Prometheus, Loki, Tempo and Grafana.
2. Alertmanager or the hosted equivalent, and who receives the alerts.
3. An external check of the public address, so that you also hear about it when the whole server is down.

The limits in the rules are starting points. Adjust them after two weeks of real traffic.

## When an alert arrives

- **RefundFailed:** find the payment with status `RefundFailed`. ParkEase already looked for the refund at Razorpay and did not find it, or could not ask. Look it up in the Razorpay Dashboard first: it may have appeared later. Refund by hand only when it does not. Nothing retries a refund automatically, on purpose.
- **MessagesInErrorQueue:** read the exception in the message headers in RabbitMQ, fix the cause, then move the message back with "Move messages". Consumers tolerate a message that arrives twice.
