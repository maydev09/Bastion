# Bastion

## Where Bastion came from

Bastion grew out of two tools I built for myself to automate my own searches:

- **JobOffersFinder** (Python) collected job offers from several job boards. It ran on my home server and genuinely helped me land a job.
- **FlatFinder** (C#) did the same for apartment listings.

Both did their job well, but they shared one limitation: no user interface. I browsed the data directly with SQL queries. That gave me full control, but it didn't surface the most interesting part — the patterns and trends you can't see by looking at individual records.

Bastion is the next step:

- **One platform** instead of two separate projects in different tech stacks.
- **A frontend** that clearly presents the insights hidden in the collected data.
- **A modular architecture** where the scrapers are just the first modules. The long-term goal is a personal headquarters: a hub of tools that automate everyday tasks for a single person.

## Running locally

**Requirements**
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 24 LTS](https://nodejs.org/) with npm 12 (`npm install -g npm@12`)
- A VPN for live scraping (Proton, WireGuard or any tunnel)
- Database (Linux): [Docker Engine](https://docs.docker.com/engine/install/) with the Compose plugin
  (tested with Compose 5.7), `secret-tool` (Debian: `apt install libsecret-tools`) with a running
  desktop keyring, and `openssl`. PostgreSQL and dbmate run in containers, nothing else to install.

**First run** (repository root)

```bash
npm install
dotnet build Bastion.slnx
```

Playwright Firefox, needed for live scraping (the User-Agent is read from it):

```bash
scripts/install-playwright-firefox.sh
```

**Database**

```bash
scripts/dev-up.sh
```

Starts PostgreSQL 18 on `127.0.0.1:5432` (database `bastion`) and applies all migrations.
It is safe to run again: applied migrations are skipped. On the first run it generates random
passwords for the roles `postgres`, `bastion_owner` (migrations) and `bastion_app` (application)
and keeps them in your keyring (`secret-tool lookup service Bastion account db-app-password`).
It also stores the backend's connection string in the .NET user secrets of `Bastion.Host`
(`dotnet user-secrets list --project src/Host/Bastion.Host`), which the backend reads in Development.

- Stop: `docker compose stop`. Delete the database: `docker compose down -v`.
- Recreate it from scratch (all data lost, local raw captures too): `scripts/dev-reset-db.sh`. Useful to check that the
  migrations alone build the schema you expect, e.g. after renaming tables in an unmerged migration.
- Copy the production data here: `scripts/dev-restore-prod.sh <user>@<server>`.
- In Development jobs run only from the UI (`[Jobs] Scheduled = false`).
- Roles and privileges come from `db/init/01-roles.sh`, which PostgreSQL runs only when it
  creates an empty database. After changing it, delete the database and run `scripts/dev-up.sh` again.
- Migrations: plain SQL files in each module's Infrastructure project
  (`src/Modules/Housing/Bastion.Modules.Housing.Infrastructure/Migrations/`), named
  `YYYYMMDDHHMMSS_description.sql` with `-- migrate:up` and `-- migrate:down` sections.
  They are found automatically; the schema is the module folder name in snake_case
  (`src/Modules/Housing` → `housing`), and each schema has its own `schema_migrations` table.

**Run**

| What | Command | URL |
|---|---|---|
| Backend | `dotnet run --project src/Host/Bastion.Host` | http://localhost:5000 (Swagger: `/swagger`) |
| UI with hot reload | `npm run dev` | http://localhost:3000 |
| UI served by the backend | `npm run build`, then the backend | http://localhost:5000 |

Without a connection string the backend stops at startup and says to run `scripts/dev-up.sh`.
In containers the same key comes from the file `/run/secrets/ConnectionStrings__Bastion`.

In Rider: run configuration **API + Web** starts both.

**Tests**: `dotnet test Bastion.slnx` and `npm test`; lint: `npm run lint`. Backend tests need
a running Docker: database tests start their own PostgreSQL with Testcontainers, set up the roles
and run the migrations exactly as Compose does (same images, read from `compose.yaml`).

**Raw data**: every page fetched by an import is kept, with personal data anonymized as `***`, as a Zstandard file for 30 days, locally in
`src/Host/Bastion.Host/data/raw/housing/<day>/<id>.zst` (git-ignored; open with `zstd -dc <id>.zst`).
The folder is `[Modules.Housing.RawCaptures] Path` in the configuration.

**Configuration**: `src/Host/Bastion.Host/bastion.toml` (not `appsettings.json`); per environment
`bastion.Development.toml` (local runs) and `bastion.Production.toml` (the container); local overrides
in the git-ignored `bastion.local.toml`; environment variables win, e.g. `Modules__JobOffers__Enabled=false`.

**Windows** is not documented or tested. Bastion can run there too, but the scripts (bash,
`secret-tool`) would have to be rewritten (e.g. PowerShell with the Windows Credential Manager),
or run in WSL 2 with a Secret Service such as `gnome-keyring`. Live scraping also needs the VPN
check (`ip route`) to see the VPN interface, which WSL 2 does not by default.

## Running on a server

For now Bastion is meant to run in a home lab: a small server with Debian (no desktop, SSH only),
started by systemd, in the same local network as the developer machine. The tooling assumes that
network: updates, backups and `scripts/dev-restore-prod.sh` reach the server over SSH there.
Its scraping traffic goes through a VPN container (ADR 0019); secrets are encrypted with
`systemd-creds` (ADR 0010).

1. Clone the repository to `/opt/bastion` and run `sudo scripts/server-setup.sh`. It installs
   Docker, turns on automatic Debian security updates, asks for the WireGuard private key of
   your VPN provider and starts the `bastion` service. Docker, reboots and Bastion are updated by hand.
2. Open `http://<server>:8080` from the home network. Do not forward the port to the internet:
   Bastion has no login. **On a new, empty database**, on the data collection page, run "Fetch the place
   dictionary" (a minute or two), then "Sync the whole database with the portal" by hand instead of waiting for
   01:00: it stores the whole listing (about half an hour) and starts on the detail pages. The imports of the day after
   fetch the rest of them, newest first, so all offers have their details after a day or so.
3. **Update:** after a merge to `master`, run one script on the server:

   ```bash
   sudo /opt/bastion/deploy/update.sh
   ```

   It waits until CI has published the images (app and database) for the newest commit (the
   server never builds one; until then nothing changes), backs up the database, updates the checkout, runs the setup
   again (installs changed units, restarts Bastion) and waits until Bastion answers and runs the
   new image; otherwise it fails and prints how to roll back. It decides by the image the app runs,
   not by the checkout, so it also finishes an update after a manual `git pull`. When
   Bastion is not running, the backup is skipped: the newest dump is the nightly one.

   **Break glass, while GitHub is down:** when GitHub Actions or its container registry is down
   and a change cannot wait, the local `master` on your machine (Docker, .NET SDK and Node) is the
   trunk: squash each change into it as a pull request would, then deploy it from there:

   ```bash
   scripts/break-glass.sh deploy <user>@<server>
   ```

   It runs CI's checks (`scripts/check.sh`) on a clean copy of the local `master`, builds the image as
   CI does, sends the commit and the image (about 2 GB) over SSH and runs `deploy/update.sh --local
   <commit>` on the server: the same update, without GitHub. Once GitHub works again, run
   `scripts/break-glass.sh push`: it switches the `protect-master` ruleset off for that one push and
   on again. Until then the normal update refuses to run, so it cannot drop the deployed commit.
   See [docs/disaster-recovery.md](docs/disaster-recovery.md), section D.
4. **Roll back:** `sudo git checkout <older commit>` and `sudo systemctl restart bastion`; the next
   update returns to `master`. A commit from before the database image with PostGIS (ADR 0022) runs a
   database without it, which cannot read the stored surroundings (even the nightly backup fails); to go
   back that far, restore the dump made before the update instead
   ([docs/disaster-recovery.md](docs/disaster-recovery.md), section A).
5. **Logs:** `sudo journalctl -u bastion -f`. When a container exits, the whole stack restarts;
   after 3 failed retries it stays stopped. Fix the cause, then
   `sudo systemctl reset-failed bastion && sudo systemctl start bastion`.
6. **Backups:** the server dumps the database every night at 03:00 to `/var/backups/bastion`
   and keeps 30 dumps (ADR 0020). Copy them off the server regularly, from any machine with
   SSH access: `scripts/backup-pull.sh <user>@<server>` (to `~/bastion-backups`, or
   `$BASTION_BACKUP_DIR`). To restore a dump or test a backup, see
   [docs/disaster-recovery.md](docs/disaster-recovery.md).
7. **Ask Claude about the data:** Bastion serves read-only MCP tools at `/mcp` (ADR 0021), from wherever the
   UI opens. Add them to Claude Code once on your machine, with the address you open the UI with:

   ```bash
   claude mcp add --transport http bastion http://<server>:8080/mcp
   ```

## License

Bastion is free software licensed under the [GNU Affero General Public License v3.0](LICENSE).
You may use, modify and host it. If you run a modified version for other people over a
network, you must make your source code available to them under the same license.
