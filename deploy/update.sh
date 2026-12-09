#!/usr/bin/env bash
# Updates the server to the newest master in one step: waits for the image CI publishes for it,
# backs up the database, moves the checkout and restarts Bastion, then waits until it answers and
# runs that image. Run with sudo from /opt/bastion. Until the new image exists nothing changes.
#
# Usage: deploy/update.sh                   the newest master and the image CI published for it
#        deploy/update.sh --local <commit>  a commit and its image already on this server, without
#                                           GitHub (sent by scripts/break-glass.sh deploy)
set -euo pipefail

usage="Usage: deploy/update.sh [--local <commit>]"
case "${1:-}" in
  "") local_commit="" ;;
  --local) local_commit="${2:?$usage}" ;;
  *) echo "$usage" >&2; exit 1 ;;
esac

repo=/opt/bastion
url=http://localhost:8080/api/platform/database
[[ $EUID -eq 0 ]] || { echo "Run with sudo." >&2; exit 1; }
cd "$repo"

# The image of the running app container (empty when it is not running). Decides instead of the
# checkout: after a manual `git pull` the checkout is new while the app still runs the old image.
# One-off containers (`compose.sh run app ...`) carry the same service label, so they are left out.
read_running_image() {
  docker ps \
    --filter label=com.docker.compose.project=bastion \
    --filter label=com.docker.compose.service=app \
    --filter label=com.docker.compose.oneoff=False \
    --format '{{.Image}}'
}

if [[ -n "$local_commit" ]]; then
  target="$(git rev-parse --verify --quiet "$local_commit^{commit}")" ||
    { echo "No commit $local_commit in $repo; the server was not changed." >&2; exit 1; }
else
  git fetch --quiet origin master
  target="$(git rev-parse origin/master)"
fi
image="ghcr.io/maydev09/bastion:$target"
# The database image of the same commit (db/Dockerfile); CI publishes both.
db_image="ghcr.io/maydev09/bastion-db:$target"
running="$(read_running_image)"
# While the stack restarts itself (migrations, or the pause after a container exited) there is no
# app container for a moment; that is not an outdated server, so wait for it first.
for attempt in $(seq 1 24); do
  [[ -z "$running" && "$(systemctl is-active bastion || true)" == activating ]] || break
  (( attempt == 1 )) && echo "Bastion is restarting; waiting for it (up to 2 minutes)..." >&2
  sleep 5
  running="$(read_running_image)"
done
if [[ "$running" == "$image" && "$(git rev-parse HEAD)" == "$target" ]]; then
  echo "Already at $target." >&2
  exit 0
fi
# A break-glass deploy (scripts/break-glass.sh) runs a commit that may not be on GitHub's master yet;
# updating to master would drop it.
running_commit="${running##*:}"
if [[ -z "$local_commit" && -n "$running" ]] && git cat-file -e "$running_commit^{commit}" 2>/dev/null &&
  ! git merge-base --is-ancestor "$running_commit" "$target"; then
  echo "Bastion runs ${running_commit:0:7}, which is not on master yet; updating would drop it." >&2
  echo "Push it first on the machine that deployed it: scripts/break-glass.sh push" >&2
  echo "To drop it on purpose: git checkout $target && systemctl restart bastion" >&2
  exit 1
fi
echo "Running: ${running:-nothing}; updating to $image." >&2

if [[ -n "$local_commit" ]]; then
  for required in "$image" "$db_image"; do
    docker image inspect "$required" >/dev/null 2>&1 ||
      { echo "No image $required on this server; the server was not changed." >&2; exit 1; }
  done
else
  # CI publishes the images a few minutes after a merge; pulling them now also shortens the restart.
  echo "Waiting for $image and $db_image (up to 20 minutes)..." >&2
  for attempt in $(seq 1 40); do
    if docker pull --quiet "$image" >/dev/null 2>&1 && docker pull --quiet "$db_image" >/dev/null 2>&1; then
      break
    fi
    if (( attempt == 40 )); then
      echo "No image for $target after 20 minutes; the server was not changed. Check CI on GitHub." >&2
      exit 1
    fi
    sleep 30
  done
fi

rollback="Roll back: cd $repo && git checkout ${running##*:} && systemctl restart bastion"
[[ -n "$running" ]] || rollback="Nothing ran before this update, so there is nothing to roll back to."
# From here on the server changes; a failing step stops the update and says how to go back.
trap 'echo "The update stopped. Logs: journalctl -u bastion -f" >&2; echo "$rollback" >&2' ERR

# The backup needs the running database; when Bastion is down, the newest dump is the nightly one.
if systemctl is-active --quiet bastion; then
  systemctl start bastion-backup
else
  echo "Bastion is not running; skipping the backup (the nightly dump is the newest)." >&2
fi

if [[ -n "$local_commit" ]]; then
  # The commit may not be on master yet, so it is checked out by itself and master stays where it
  # was; the next update without --local returns to master.
  git checkout --quiet --detach "$target"
else
  # Also leaves a rollback (a checked-out older commit) and returns to master.
  git checkout --quiet master
  git merge --quiet --ff-only "$target"
fi
"$repo/scripts/server-setup.sh"
trap - ERR

# Migrations run before the app starts, so the first answer means the update is complete.
echo "Waiting for Bastion to answer (up to 5 minutes)..." >&2
for attempt in $(seq 1 60); do
  if curl --silent --fail --output /dev/null "$url"; then
    started="$(read_running_image || true)"
    if [[ "$started" == "$image" ]]; then
      echo "Bastion ${target:0:7} is running: http://$(hostname):8080" >&2
      exit 0
    fi
    echo "Bastion answers, but the app runs ${started:-no image}, not $image." >&2
    echo "Logs: journalctl -u bastion -f" >&2
    if [[ -n "$started" && "$started" == "$running" ]]; then
      echo "The restart did not take effect; try: systemctl restart bastion" >&2
    else
      echo "$rollback" >&2
    fi
    exit 1
  fi
  sleep 5
done

echo "Bastion did not answer within 5 minutes." >&2
echo "Logs: journalctl -u bastion -f" >&2
echo "$rollback" >&2
exit 1
