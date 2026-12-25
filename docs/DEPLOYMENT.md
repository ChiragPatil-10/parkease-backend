# Deployment

**Nothing is deployed, and these steps have not been run on a real server yet.** They describe what the code is ready for.

## The parts

- One `Dockerfile` builds all eight services. [docker-compose.production.yml](../docker-compose.production.yml) is an example for one server.
- [deploy/nginx/parkease.conf](../deploy/nginx/parkease.conf): HTTPS, compression, security headers, the website, and `/api` to the Gateway.
- [deploy/production.env.example](../deploy/production.env.example): every setting. Keep the filled file out of Git.
- [deploy/postgres/create-roles.sql](../deploy/postgres/create-roles.sql): database sign-ins without superuser rights.

## Rules

1. **One address for website and API.** The refresh cookie is `SameSite=Strict`. With two different sites, for example `parkease.example` and `parkease-api.other.example`, nobody can stay signed in. Two subdomains of one domain work.
2. **HTTPS is required.** Browsers only store the cookie over HTTPS (or on localhost).
3. **Only nginx is public.** The services trust each other over plain HTTP inside one private network, with a shared key. Never publish ports 8080 and 8081, Redis, RabbitMQ or PostgreSQL.
4. **`PROXY_NETWORK` must be right.** The Gateway believes `X-Forwarded-For` only from there. Without it all visitors share one rate limit; too wide, and a visitor can fake an address.
5. **Do not use `guest` for RabbitMQ**, and do not mount `rabbitmq.conf` in production.

## First deployment

1. Decide the open points in [the pending decisions](TECHNICAL_AUDIT_PENDING_DECISIONS.md): hosting, domain, registry.
2. Create the seven databases and run `create-roles.sql` for each.
3. Fill in the environment file.
4. Publish the images: set the repository variable `IMAGE_PREFIX`, then push a tag such as `v1.0.0`.
5. Run the migrations, one service after another. If one fails, stop: nothing is running yet.

   ```bash
   C="docker compose -f docker-compose.production.yml --env-file /etc/parkease/production.env"
   for s in auth parkinglot spot vehicle booking payment notification; do $C --profile migrate run --rm migrate-$s || break; done
   $C up -d
   ```
6. In the Razorpay Dashboard, set the webhook to `https://<domain>/api/payments/webhook` with your webhook secret.
7. Build the website with `API_BASE_URL=` empty and `RAZORPAY_KEY_ID` set, and copy `dist/parkease_frontend/browser` to the server.
8. Set up [backups](BACKUPS.md) and [monitoring](MONITORING.md) before real customers arrive.

## Every next version

1. Make a backup.
2. Run the migrations with the new `VERSION`, then `up -d`. A service refuses to start while a migration is missing.
3. Deploy the backend before the website.

**The version with the refresh cookie signs everyone out once.** Old websites that are still open must be reloaded.

## Going back

Set `VERSION` to the previous number and run `up -d`. The older service starts with the newer database, because migrations only add things. Two rules keep this true:

- Never remove or rename a column in the same version that stops using it. Do it one version later.
- Do not run "down" migrations in production. If a migration damaged data, restore the backup.

Image versions are never overwritten, so the old number is always the old code.

## More than one copy of a service

The code no longer prevents it, but these points come first. They are not needed for one server.

| Point | Why |
|---|---|
| Rate limits in the Gateway are in memory | Two Gateways allow twice as much. Needs a Redis-based limiter |
| Nominatim allows one request per second | The limit is per process. Run one ParkingLot service, or use a paid geocoder |
| Background sweeps in Booking and Spot run in every copy | They are safe to repeat, only wasteful |
| The booking saga | Uses optimistic concurrency with retry, so two copies are safe. Many retries under load would be the sign to partition by booking |
| Database connections | 12 per service. Copies × 7 × 12 must stay below the server's limit |
