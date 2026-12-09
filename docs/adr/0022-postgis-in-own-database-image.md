# 0022. PostGIS for geometry, in our own database image

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

The housing module shows what is around an offer: the nearest supermarket, stop, park or forest, from OpenStreetMap
(about 650 000 objects in Poland, forests and parks as areas). Distances to an area must go to its edge, and every
collecting run measures new offers. A first version did this in C#: areas as points along their outline every 100 m
(7.1 million points, 90% forests) in a grid index kept in the application's memory. It worked (all offers in about 9 s
on a desktop), but the application held the index between runs and its process grew from about 150 MB to about 1 GB,
the table stored arrays no index can search, and an edge was only as exact as the points placed on it.

PostgreSQL has no spatial index of its own; the PostGIS extension adds geometry types, functions (distance to a polygon,
the nearest point on it, simplification, transformation between coordinate systems) and an R-tree index (GiST) that
finds the nearest object without reading the rest. The official `postgres` image does not contain PostGIS; the extension's
files must be installed in the image before `CREATE EXTENSION` can enable them, and only a superuser may enable it.

## Decision

The database uses **PostGIS**, installed in **our own image** `db/Dockerfile`: the official `postgres:18` plus the package
`postgresql-18-postgis-3` from the PostgreSQL apt repository (PGDG) the official image installs PostgreSQL from. Every build
takes the newest PostgreSQL 18 and PostGIS 3 (December 2026: 18.7 and 3.7.0).

- **Where it is built:** Compose builds it locally (`build: db`, image `bastion-db`; `scripts/dev-up.sh` passes `--build`),
  the integration tests build the same Dockerfile through Testcontainers, CI builds it and publishes
  `ghcr.io/maydev09/bastion-db:<commit>` next to the app's image, and the server only pulls it (`deploy/compose.server.yaml`,
  `deploy/update.sh`); the server never builds. Break glass builds and sends it with the app's image.
- **Platform migrations:** `db/migrations` holds what the whole database needs, run by `db/migrate.sh` before the modules'
  migrations (after them on the way down), as the superuser `postgres`, into `public.schema_migrations`. The first one
  enables `postgis` and `btree_gist`, lets `bastion_owner` and `bastion_app` use schema `public`, where their types and
  functions live (still no `CREATE` there), and lets `bastion_app` create temporary tables: a bulk import loads into one,
  checks it and only then replaces the real data, so the application never holds a whole import in memory. This is the one exception to ADR 0006's rule that migrations never run as
  `postgres`: enabling an extension needs it. Module migrations stay with `bastion_owner`.
- **Coordinates:** geometries are stored in the Polish national grid PUWG 1992 (EPSG:2180), whose units are metres; for
  Poland its scale error is below 0.1%, so a distance needs no conversion and a GiST index orders by real distance.
  Offers' points and points sent to the UI stay longitude and latitude (EPSG:4326); PostGIS transforms between them.
- **What PostGIS does:** geometry and the nearest-object search. Statistics stay Application handlers in C# (AGENTS.md:
  a statistic is never computed only in SQL), also when they use distances (comparables, rent estimates).

## Alternatives considered

- **Keep C# and the in-memory index:** fastest for measuring all offers at once (about 9 s against about 33 s), but the
  application holds about 1 GB, edges are approximated by points, and the data cannot be searched by SQL.
- **Image `postgis/postgis`:** the PostGIS project's ready image. Its rebuilds lag behind PostgreSQL's releases (December
  2026: PostgreSQL 18.6 and PostGIS 3.6, while the official image had 18.7 and PGDG PostGIS 3.7), so the server would go
  back a minor version and wait for fixes.
- **PostGIS as a separately mounted extension image** (PostgreSQL 18 `extension_control_path`, Docker image mounts): the
  most modular, and what CloudNativePG recommends on Kubernetes, but not an established pattern in plain Docker Compose;
  it needs the extension's paths and libraries set by hand and Docker and Testcontainers support for image mounts. Worth
  another look when it becomes common outside Kubernetes.
- **A grid or `latitude`/`longitude` columns with B-tree indexes:** no new dependency, but a B-tree orders by one value,
  so "nearest" becomes a box search grown by hand, and distances to areas still need their outline as points.

## Consequences

- The database image is ours to build: about 1.0 GB instead of 0.67 GB, and CI publishes two images per commit.
- A new PostgreSQL or PostGIS version arrives with the next build; a new PostgreSQL major version still needs an upgrade
  of the data (as before).
- Restoring a dump needs this image (the dump contains `CREATE EXTENSION postgis`); `pg_dump` and backups work as before.
- The existing data needs nothing but the first platform migration: the image keeps PostgreSQL 18 and Debian 13, so the
  data directory and its collations are unchanged.
- Measured on the desktop with the extract of Poland (2026-12-09): import 147 s through a temporary table (C# version
  78 s); table 224 MB when filled once, about 450 MB from the second import on (the replaced rows' space is reused, not
  given back; dumps hold only live rows); all 27 171 offers measured in about 33 s (C# about 9 s), a run with only new
  offers as quick as before; the application keeps no index and holds one batch of an import (process at most about
  0.65 GB instead of about 1.9 GB during an import and 1.1 GB after); one nearest search 0.3 ms through the index.
