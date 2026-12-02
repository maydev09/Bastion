#!/usr/bin/env bash
# The checks of CI's jobs (.github/workflows/ci.yml), one job per argument. scripts/break-glass.sh runs
# the same, so a deploy without GitHub passes exactly what CI would. Works on a copy without .git.
# Usage: scripts/check.sh backend|frontend|api-types...
set -euo pipefail

usage="Usage: scripts/check.sh backend|frontend|api-types..."
(($#)) || { echo "$usage" >&2; exit 1; }
cd "$(dirname "$0")/.."

committed="$(mktemp -d)"
trap 'rm -rf "$committed"' EXIT

for job in "$@"; do
  echo "Checking $job..." >&2
  case "$job" in
    backend)
      dotnet build Bastion.slnx
      dotnet test Bastion.slnx --no-build
      ;;
    frontend)
      npm ci
      npm audit signatures
      npm audit --omit=dev --audit-level=high
      npm run lint
      npm test
      npm run build
      ;;
    api-types)
      # The build writes the OpenAPI document; both generated files must equal the committed ones.
      cp -r src/Web/Shared/api "$committed/"
      dotnet build src/Host/Bastion.Host
      npm ci
      npm run api
      diff -r "$committed/api" src/Web/Shared/api || {
        echo "OpenAPI document or schema.ts is out of date. Run 'dotnet build' and 'npm run api', then commit both." >&2
        exit 1
      }
      ;;
    *)
      echo "$usage" >&2
      exit 1
      ;;
  esac
done
