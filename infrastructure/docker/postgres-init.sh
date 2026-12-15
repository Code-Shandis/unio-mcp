#!/bin/sh
# Runs once on first boot of an empty data directory.
# unio_admin (superuser) owns the schema and runs migrations; unio_app is the least-privilege runtime role
# (NOSUPERUSER, NOBYPASSRLS) so Row-Level Security is actually enforced for the application.
set -e
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<SQL
CREATE ROLE unio_app LOGIN PASSWORD '${UNIO_APP_PASSWORD}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
GRANT CONNECT ON DATABASE ${POSTGRES_DB} TO unio_app;
GRANT USAGE ON SCHEMA public TO unio_app;
CREATE EXTENSION IF NOT EXISTS pg_stat_statements;
SQL
