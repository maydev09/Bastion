#!/usr/bin/env bash
# Break glass: ships changes while GitHub is down (ADR 0001, docs/disaster-recovery.md D). The local
# master is the trunk meanwhile: each change is squashed into it as a pull request would be.
#
#   scripts/break-glass.sh deploy <user@server>
#     Deploys the local master. This machine does what CI does: CI's checks (scripts/check.sh) and its
#     image on a clean copy of the commit. Then it sends the commit and the image (about 2 GB) over SSH
#     and runs deploy/update.sh --local there: backup, setup, waiting for the app, rollback hint.
#   scripts/break-glass.sh push
#     Once GitHub works again: pushes the local master to GitHub's master. The ruleset protect-master
#     is switched off only for that push and always switched on again. CI then checks the same commits
#     and publishes the image of the one the server runs, so nothing is deployed twice.
#
# Needs Docker, the .NET SDK and Node; push also the GitHub CLI. deploy asks for the sudo password on the server.
set -euo pipefail

usage="Usage: scripts/break-glass.sh deploy <user@server> | push"
repo="$(cd "$(dirname "$0")/.." && pwd)"
server_checkout=/opt/bastion
# The values CI uses (.github/workflows/ci.yml, job image).
repository=maydev09/Bastion
image_name=ghcr.io/maydev09/bastion
db_image_name=ghcr.io/maydev09/bastion-db
ruleset_name=protect-master

# Runs on the server: <folder with the sent files> <commit>. The commit gets a ref of its own, so a
# rollback to it works also after the next update moved on.
server_deploy=$(cat <<'REMOTE'
set -euo pipefail
dir="$1" commit="$2"
sudo git -C /opt/bastion fetch --quiet "$dir/commit.bundle" "master:refs/deploy/$commit"
echo "Loading the images..." >&2
sudo docker load --quiet --input "$dir/image.tar" >/dev/null
rm -rf "$dir"
sudo /opt/bastion/deploy/update.sh --local "$commit"
REMOTE
)

fail() {
  echo "$*" >&2
  exit 1
}

temp="$(mktemp -d "${XDG_CACHE_HOME:-$HOME/.cache}/bastion-break-glass.XXXXXX")"
server="" server_dir="" ruleset_id=""
# Runs on every exit, also after Ctrl+C: switches the ruleset on again first, then removes what this run left.
cleanup() {
  if [[ -n "$ruleset_id" ]]; then
    if gh api --method PUT "repos/$repository/rulesets/$ruleset_id" --input "$temp/ruleset.json" >/dev/null; then
      echo "$ruleset_name is on again." >&2
    else
      echo "Could not switch $ruleset_name on again. Do it now: https://github.com/$repository/settings/rules/$ruleset_id" >&2
    fi
  fi
  if [[ -n "$server_dir" ]]; then ssh "$server" "rm -rf $server_dir" || true; fi
  rm -rf "$temp"
}
trap cleanup EXIT
trap 'exit 1' INT TERM HUP

deploy() {
  [[ -z "$(git status --porcelain)" ]] ||
    fail "There are uncommitted changes; commit them to master first, or stash them."
  local commit image db_image
  commit="$(git rev-parse --verify --quiet master)" || fail "No local master."
  image="$image_name:$commit"
  db_image="$db_image_name:$commit"
  # GitHub's master as last fetched; the push afterwards needs the local master to contain it.
  git merge-base --is-ancestor origin/master master ||
    fail "GitHub's master has commits the local master lacks; bring them in first: git switch master && git merge origin/master"
  # Older servers have an update.sh without --local; they need one normal update first.
  ssh "$server" "grep -q -e --local $server_checkout/deploy/update.sh" ||
    fail "Cannot reach $server, or its deploy/update.sh has no --local yet (update it the normal way first)."

  # 1. CI's checks on a clean copy of the commit, never on the working folder.
  echo "Checking master (${commit:0:7}) as CI does..." >&2
  mkdir "$temp/copy"
  git archive "$commit" | tar --extract --directory "$temp/copy"
  "$temp/copy/scripts/check.sh" backend frontend api-types

  # 2. The images, as CI's image job builds them.
  docker build --tag "$image" \
    --build-arg SOURCE_REVISION="$commit" \
    --build-arg SOURCE_REVISION_DATE="$(git show --no-patch --format=%cI "$commit")" \
    --build-arg PULL_REQUEST_NUMBER="$(git show --no-patch --format=%s "$commit" | sed -nE 's/.*\(#([0-9]+)\)$/\1/p')" \
    --build-arg REPOSITORY_URL="https://github.com/$repository" \
    "$temp/copy"
  docker build --tag "$db_image" "$temp/copy/db"

  # 3. Send the commit and the image to a folder of the SSH user, then deploy them with sudo.
  #    /var/tmp, not /tmp: on Debian /tmp is in memory, too small for the image.
  git bundle create --quiet "$temp/commit.bundle" master
  server_dir="$(ssh "$server" "mktemp -d /var/tmp/bastion-break-glass.XXXXXX")"
  ssh "$server" "cat > $server_dir/commit.bundle" <"$temp/commit.bundle"
  echo "Sending $image and $db_image to $server..." >&2
  docker save "$image" "$db_image" | ssh "$server" "cat > $server_dir/image.tar"
  ssh -t "$server" "bash -c $(printf '%q' "$server_deploy") deploy $(printf '%q ' "$server_dir" "$commit")"

  if [[ "$commit" != "$(git rev-parse origin/master)" ]]; then
    echo "The server runs ${commit:0:7}, which is not on GitHub yet. Once GitHub works: scripts/break-glass.sh push" >&2
  fi
}

push() {
  command -v gh >/dev/null || fail "Needs the GitHub CLI (gh)."
  git fetch --quiet origin master
  git merge-base --is-ancestor origin/master master ||
    fail "GitHub's master has commits the local master lacks; bring them in first: git switch master && git merge origin/master"
  if [[ "$(git rev-parse master)" == "$(git rev-parse origin/master)" ]]; then
    echo "GitHub's master already has everything." >&2
    return
  fi
  echo "Commits to push to GitHub's master:" >&2
  git log --oneline origin/master..master >&2

  local id
  id="$(gh api "repos/$repository/rulesets" --jq ".[] | select(.name == \"$ruleset_name\") | .id")"
  [[ -n "$id" ]] || fail "No ruleset $ruleset_name on GitHub."
  # The whole ruleset is saved and put back as it was, so nothing else in it changes.
  gh api "repos/$repository/rulesets/$id" \
    --jq '{name, target, enforcement, bypass_actors, conditions, rules}' >"$temp/ruleset.json"
  [[ "$(jq -r .enforcement "$temp/ruleset.json")" == active ]] ||
    fail "$ruleset_name is not active; look at it first: https://github.com/$repository/settings/rules/$id"
  jq '.enforcement = "disabled"' "$temp/ruleset.json" >"$temp/disabled.json"

  read -r -p "Switch $ruleset_name off for this push? [y/N] " answer
  [[ "$answer" == y ]] || fail "Nothing was changed."
  # From here on cleanup switches the ruleset on again when the script ends, also when the push fails.
  ruleset_id="$id"
  gh api --method PUT "repos/$repository/rulesets/$id" --input "$temp/disabled.json" >/dev/null
  git push origin master
  echo "CI: https://github.com/$repository/actions?query=branch%3Amaster" >&2
}

cd "$repo"
case "${1:-}" in
  deploy)
    server="${2:?$usage}"
    deploy
    ;;
  push) push ;;
  *) fail "$usage" ;;
esac
