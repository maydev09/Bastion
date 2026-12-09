#!/bin/sh
set -eu

# DB_NAME: scripts/dev-restore-prod.sh migrates its copy before swapping it in.
database="db:5432/${DB_NAME:-bastion}?sslmode=disable"

# The platform's migrations (/platform = db/migrations): what the whole database needs, such as enabling extensions,
# which only the superuser may do.
platform() {
  echo "== platform"
  DATABASE_URL="postgres://postgres:$(cat /run/secrets/db_postgres_password)@$database" \
    dbmate --migrations-dir /platform --migrations-table public.schema_migrations --no-dump-schema "$@"
}

# Each module's migrations, as the owner role:
# /modules/Housing/Bastion.Modules.Housing.Infrastructure/Migrations -> schema housing
modules() {
  for dir in /modules/*/*.Infrastructure/Migrations/; do
    [ -d "$dir" ] || continue
    module="$(echo "$dir" | cut -d/ -f3)"
    schema="$(echo "$module" | sed -E 's/([a-z0-9])([A-Z])/\1_\2/g' | tr '[:upper:]' '[:lower:]')"
    echo "== $schema"
    DATABASE_URL="postgres://bastion_owner:$(cat /run/secrets/db_owner_password)@$database" \
      dbmate --migrations-dir "$dir" --migrations-table "$schema.schema_migrations" --no-dump-schema "$@"
  done
}

# Modules build on the platform (a module's table may use a PostGIS type), so the platform comes first on the way up
# and last on the way down.
if [ "${1:-up}" = up ]; then
  platform "$@"
  modules "$@"
else
  modules "$@"
  platform "$@"
fi
