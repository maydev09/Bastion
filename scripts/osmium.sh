#!/usr/bin/env bash
# Runs osmium from the Dockerfile's `osmium` stage, so developer machines and CI use the version production has.
# Takes the same arguments as `osmium`; paths must lie inside the repository (it is mounted at the same path).
# Usage: scripts/osmium.sh fileinfo src/Host/Bastion.Host/data/osm/poland-latest.osm.pbf
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
image="bastion-osmium"

# Cached after the first build; rebuilt only when the stage changes. Its output shows only when it fails, so osmium's own
# messages are the only ones a caller reads.
if ! build="$(docker build --quiet --target osmium --tag "$image" "$root" 2>&1)"; then
  echo "$build" >&2
  exit 1
fi

exec docker run --rm --user "$(id -u):$(id -g)" --volume "$root:$root" --workdir "$PWD" "$image" osmium "$@"
