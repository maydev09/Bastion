-- migrate:up
-- PostGIS (geometries and spatial indexes) and btree_gist (one GiST index over a category and a geometry), for every
-- module. The image installs them (db/Dockerfile, ADR 0022); only the superuser may enable them. Their types and
-- functions live in schema public, which the roles may use but not create in.
CREATE EXTENSION IF NOT EXISTS postgis;
CREATE EXTENSION IF NOT EXISTS btree_gist;
GRANT USAGE ON SCHEMA public TO bastion_owner, bastion_app;

-- Temporary tables for the application: a bulk import loads into one, checks it and only then replaces the real data.
-- They live only in their own transaction and are never part of a schema. The database's name differs on a restored copy.
DO $$
BEGIN
    EXECUTE format('GRANT TEMPORARY ON DATABASE %I TO bastion_app', current_database());
END
$$;

-- migrate:down
DO $$
BEGIN
    EXECUTE format('REVOKE TEMPORARY ON DATABASE %I FROM bastion_app', current_database());
END
$$;
REVOKE USAGE ON SCHEMA public FROM bastion_owner, bastion_app;
DROP EXTENSION btree_gist;
DROP EXTENSION postgis;
