#!/bin/sh
# Runs once on first boot of an empty data directory.
# unio_admin (superuser) owns schemas and runs migrations. Two least-privilege runtime roles (NOSUPERUSER, NOBYPASSRLS):
#   unio_app     -> Control plane (schema public)
#   unio_runtime -> Runtime plane (schema runtime ONLY; the runtime migration grants it nothing in public)
set -e
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<SQL
CREATE ROLE unio_app LOGIN PASSWORD '${UNIO_APP_PASSWORD}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
CREATE ROLE unio_runtime LOGIN PASSWORD '${UNIO_RUNTIME_PASSWORD}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
GRANT CONNECT ON DATABASE ${POSTGRES_DB} TO unio_app, unio_runtime;
GRANT USAGE ON SCHEMA public TO unio_app;
CREATE EXTENSION IF NOT EXISTS pg_stat_statements;
SQL
