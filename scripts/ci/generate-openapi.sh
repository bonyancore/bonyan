#!/usr/bin/env bash
# Generates the OpenAPI document from the real API host (Development, no database needed).
# usage: scripts/ci/generate-openapi.sh <output.json>
# The port is fixed so the `servers` entry matches the committed snapshot.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
OUT="${1:?usage: generate-openapi.sh <output.json>}"
PORT=5045
PROJECT="$REPO_ROOT/backend/src/Host/Construction.Api/Construction.Api.csproj"

if [[ "${SKIP_BUILD:-false}" != "true" ]]; then
  dotnet build "$PROJECT" -c Release --nologo -v q >&2
fi

ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://127.0.0.1:$PORT" \
  dotnet run --project "$PROJECT" -c Release --no-build --no-launch-profile >/dev/null 2>&1 &
HOST_PID=$!
trap 'kill "$HOST_PID" 2>/dev/null || true; wait "$HOST_PID" 2>/dev/null || true' EXIT

for _ in $(seq 1 60); do
  if curl -fsS "http://127.0.0.1:$PORT/openapi/v1.json" -o "$OUT" 2>/dev/null; then
    echo "wrote $OUT"
    exit 0
  fi
  sleep 2
done

echo "error: API host did not serve /openapi/v1.json within 120s" >&2
exit 1
