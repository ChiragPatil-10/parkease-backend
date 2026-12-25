-- Two sign-ins per service instead of the "postgres" superuser:
--   parkease_<name>_owner  owns the tables; only the migration job uses it
--   parkease_<name>_app    reads and writes rows; the running service uses it and cannot change the schema
--
-- Run it once per service, as an administrator, connected to that service's database:
--   psql "<admin connection to parkease_auth>" -v name=auth -v owner_password="$OWNER" -v app_password="$APP" -f create-roles.sql
-- Names: auth, parkinglot, spots, vehicles, bookings, payments, notification.
--
-- It is safe for a database that already has tables: they get the new owner, and no row is changed.
-- Take a backup first and stop the service while it runs.
\set ON_ERROR_STOP on
\set owner 'parkease_' :name '_owner'
\set app   'parkease_' :name '_app'

BEGIN;

CREATE ROLE :"owner" LOGIN PASSWORD :'owner_password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE ROLE :"app"   LOGIN PASSWORD :'app_password'   NOSUPERUSER NOCREATEDB NOCREATEROLE;

SELECT format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database()) \gexec
SELECT format('GRANT CONNECT ON DATABASE %I TO %I, %I', current_database(), :'owner', :'app') \gexec

REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO :"owner";
GRANT USAGE ON SCHEMA public TO :"app";

-- Existing tables. Sequences that belong to an identity column follow their table.
SELECT format('ALTER TABLE public.%I OWNER TO %I', tablename, :'owner') FROM pg_tables WHERE schemaname = 'public' \gexec
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO :"app";
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO :"app";

-- Tables of later migrations.
SET LOCAL ROLE :"owner";
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO :"app";
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO :"app";
RESET ROLE;

-- The service may read the migration history, never change it.
SELECT format('REVOKE INSERT, UPDATE, DELETE ON public."__EFMigrationsHistory" FROM %I', :'app')
  WHERE to_regclass('public."__EFMigrationsHistory"') IS NOT NULL \gexec

COMMIT;
