# The database: the official PostgreSQL image with PostGIS added from the PostgreSQL apt repository (PGDG) the image itself
# installs PostgreSQL from, so both stay current with every build (ADR 0022). PostGIS is only installed here; the platform
# migrations in db/migrations enable it in the database.
FROM postgres:18
RUN apt-get update && apt-get install --yes --no-install-recommends postgresql-18-postgis-3 \
    && rm -rf /var/lib/apt/lists/*
