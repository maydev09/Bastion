# Disaster recovery

How to get the production data back from a dump, and how to test that a dump can be restored
(ADR 0020). Sections A and B run on the server, from `/opt/bastion`, as the admin who set it up;
do not start an import while you restore. Sections C and D run on another machine.

## Which dump

- Dumps are in `/var/backups/bastion` on the server and on every machine that copied them
  with `scripts/backup-pull.sh` (by default `~/bastion-backups`), named `bastion-<date>-<time>.dump`.
- After a bad deployment: the dump made by the update command just before it (README).
- Otherwise: the newest one.

## A. A deployment or a migration broke the data

The server is fine, only the data or the schema is wrong.

```bash
cd /opt/bastion
dump=/var/backups/bastion/bastion-YYYYMMDD-HHMMSS.dump   # the dump you chose

# 1. Freeze the app, so it neither writes nor exits while its database is replaced. Stopping it
#    would make systemd restart the whole stack, database included (bastion.service).
sudo docker pause bastion-app-1

# 2. Replace the database with the dump (drops the current one, including newer tables).
sudo docker exec bastion-db-1 dropdb --username postgres --force bastion
sudo docker exec -i bastion-db-1 pg_restore --username postgres --create --dbname postgres < "$dump"

# 3. Run the code that matches the dump: the commit that was deployed before.
sudo docker unpause bastion-app-1
sudo git checkout <commit before the deployment>
sudo systemctl restart bastion
```

Later, to update again: `sudo git checkout master`, then the normal update from README.

## B. The server is gone (dead disk, new machine)

1. Install Debian and run the setup from README ("Running on a server"). It creates new
   passwords; a dump holds no passwords, so old ones are not needed. Get a new WireGuard
   key from the VPN provider.
2. Wait until Bastion runs (`sudo docker ps`: app, vpn and db are up). It starts with an
   empty database.
3. From the machine that holds the copies, send the newest dump to the server:

   ```bash
   scp ~/bastion-backups/bastion-YYYYMMDD-HHMMSS.dump <user>@<server>:/tmp/
   ```

4. On the server, restore it as in A, steps 1 and 2 (with `dump=/tmp/bastion-…dump`), then
   `sudo docker unpause bastion-app-1 && sudo systemctl restart bastion`. You lose what changed after that dump.

## Check after A or B

Open the UI: the offers and the audit are back. `sudo journalctl -u bastion -n 50` shows
the migrations ran without errors.

## C. Test a backup

A backup counts only once it has been restored. Restore a dump on a machine with Docker and a
checkout of this repository, in a separate Compose project, and run the image the server runs.
Do it after changes to backups, migrations or the database version, and from time to time.

Needs bash (not fish or zsh syntax), port 5432 free on localhost, and the dump on that machine
(`scripts/backup-pull.sh <user>@<server>`). Run all steps in one shell: the passwords exist only
there, and the roles keep the passwords they were created with.

```bash
dump=~/bastion-backups/bastion-YYYYMMDD-HHMMSS.dump
git checkout <commit checked out in /opt/bastion on the server>
export DB_POSTGRES_PASSWORD=$(openssl rand -hex 24) DB_OWNER_PASSWORD=$(openssl rand -hex 24) \
  DB_APP_PASSWORD=$(openssl rand -hex 24)

# The same restore as in A, step 2, then the migrations of that commit.
docker compose -p bastion-restore up --detach --wait db
docker exec bastion-restore-db-1 dropdb --username postgres --force bastion
docker exec -i bastion-restore-db-1 pg_restore --username postgres --create --dbname postgres < "$dump"
docker compose -p bastion-restore run --rm migrate

docker run --rm --network bastion-restore_default -p 127.0.0.1:8081:8080 \
  -e ConnectionStrings__Bastion="Host=db;Port=5432;Database=bastion;Username=bastion_app;Password=$DB_APP_PASSWORD" \
  ghcr.io/maydev09/bastion:$(git rev-parse HEAD)
```

Passed when `http://localhost:8081` shows the offers and
`curl -s localhost:8081/api/housing/offers` reports the same `totalCount` as production.
Imports fail there: the machine has no VPN container.

Clean up: stop the app (`Ctrl+C`), then `docker compose -p bastion-restore down --volumes`.
Always with `-p bastion-restore`: without it the command deletes the local development database.

## D. Break glass: GitHub is down and a change cannot wait

The normal way needs GitHub: a pull request, CI's checks and image, the registry. When GitHub
Actions or the registry is down (check https://www.githubstatus.com) and a change cannot wait,
break the glass (ADR 0001). Otherwise wait and use the normal way.

On your machine, with Docker, the .NET SDK and Node:

1. Bring the local `master` up to date while GitHub still answers: `git switch master && git merge origin/master`.
2. Make each change on its own branch, cut from the local `master` as it is now (after the
   previous squash), and review it locally. Then squash it into the local `master`, as "Squash and
   merge" of a pull request would (see "The local squash" below).
3. Deploy the local `master`: `scripts/break-glass.sh deploy <user>@<server>`. It runs CI's checks
   and builds CI's image on this machine, then runs the normal update on the server (backup
   included) with that image. Repeat 2 and 3 for every further change.
4. Once GitHub works again (Actions included): `scripts/break-glass.sh push`. It switches the
   ruleset `protect-master` off, pushes the local `master` to GitHub and switches the ruleset on
   again, also when the push fails. CI then checks the same commits and publishes the image of the
   commit the server already runs, so there is nothing to deploy. Check that CI is green.

Until step 4, `deploy/update.sh` without `--local` refuses to run: the server runs a commit that is
not on GitHub's `master`, and updating would drop it. To drop it on purpose, roll back as the
refusal says. The deployed commit is kept on the server as `refs/deploy/<commit>` in `/opt/bastion`.

If `push` ends with "Could not switch protect-master on again", switch it on by hand at the link it
prints: GitHub, repository settings, Rules, Rulesets, `protect-master`, Enforcement status Active.

### The local squash

GitHub's "Squash and merge" turns all commits of a pull request into one new commit on `master`,
titled with the pull request's title. Locally:

```bash
git switch master
git merge --squash fix-<name>   # stages the sum of the branch's changes; no commit, no merge commit
git commit                      # one commit; the editor lists the squashed commits
git branch -D fix-<name>        # -D: after a squash, git does not see the branch as merged
```

The commit's title is what the pull request's title would be, in Conventional Commits
(`fix(housing): show prices in euro`); the list of squashed commits may stay in its body, as GitHub
keeps it. It has no `(#N)`, because there is no pull request, so the UI shows its version without
one. A branch cut from the local `master` after the previous squash always squashes in without
conflicts, as a pull request that is up to date with `master` does.
