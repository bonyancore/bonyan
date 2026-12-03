#!/usr/bin/env bash
# PLT-211: generate the OpenAPI document from the real host and store it as a reviewable snapshot.
#
# The host is started in Development on a loopback port, the document is downloaded and normalised
# (sorted keys, 2-space indent) so a re-run on another machine produces the same bytes, and the
# process is always stopped — including when waiting or downloading fails.
#
# Usage: scripts/ci/generate-openapi.sh [output-path]
# Requires: a prior `dotnet build backend/Construction.sln` (the script runs the built host).
# Environment: OPENAPI_CONNECTION_STRING overrides the database connection used at startup
#              (the document is generated from the route table; nothing is read from the database).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"

OUTPUT="${1:-$REPO_ROOT/contracts/openapi/construction.v1.json}"
CONFIGURATION="${CONFIGURATION:-Debug}"
PORT="${OPENAPI_PORT:-5199}"
BASE_URL="http://127.0.0.1:${PORT}"
HOST_DLL="$REPO_ROOT/backend/src/Host/Construction.Api/bin/${CONFIGURATION}/net10.0/Construction.Api.dll"
HOST_DIR="$(dirname "$HOST_DLL")"
CONNECTION_STRING="${OPENAPI_CONNECTION_STRING:-Host=127.0.0.1;Port=5432;Database=construction;Username=app;Password=app_dev_pw}"
LOG_FILE="$(mktemp "${TMPDIR:-/tmp}/construction-openapi-host.XXXXXX.log")"
RAW_FILE="$(mktemp "${TMPDIR:-/tmp}/construction-openapi.XXXXXX.json")"
HOST_PID=""

cleanup() {
  if [[ -n "$HOST_PID" ]] && kill -0 "$HOST_PID" 2>/dev/null; then
    kill "$HOST_PID" 2>/dev/null || true
    for _ in $(seq 1 20); do
      kill -0 "$HOST_PID" 2>/dev/null || break
      sleep 0.5
    done
    kill -9 "$HOST_PID" 2>/dev/null || true
  fi
  rm -f "$RAW_FILE"
}
trap cleanup EXIT

if [[ ! -f "$HOST_DLL" ]]; then
  echo "error: $HOST_DLL not found. Run: dotnet build backend/Construction.sln" >&2
  exit 1
fi

echo "Starting Construction.Api on ${BASE_URL} (Development) ..."
# The content root is the host directory: appsettings.Development.json lives there, not in the
# caller's working directory.
(
  cd "$HOST_DIR"
  exec env \
    ASPNETCORE_ENVIRONMENT=Development \
    DOTNET_ENVIRONMENT=Development \
    ASPNETCORE_URLS="$BASE_URL" \
    ConnectionStrings__Default="$CONNECTION_STRING" \
    dotnet "Construction.Api.dll" --urls "$BASE_URL"
) > "$LOG_FILE" 2>&1 &
HOST_PID=$!

ready="false"
for _ in $(seq 1 120); do
  if ! kill -0 "$HOST_PID" 2>/dev/null; then
    echo "error: the host exited before serving /openapi/v1.json. Log: $LOG_FILE" >&2
    tail -40 "$LOG_FILE" >&2 || true
    exit 1
  fi
  if curl -fsS --max-time 2 "$BASE_URL/health" > /dev/null 2>&1; then
    ready="true"
    break
  fi
  sleep 0.5
done

if [[ "$ready" != "true" ]]; then
  echo "error: the host did not become healthy in time. Log: $LOG_FILE" >&2
  tail -40 "$LOG_FILE" >&2 || true
  exit 1
fi

curl -fsS --max-time 60 "$BASE_URL/openapi/v1.json" -o "$RAW_FILE"

mkdir -p "$(dirname "$OUTPUT")"
PYTHON_BIN="$(bash "$SCRIPT_DIR/../lib/python.sh" || true)"
if [[ -n "$PYTHON_BIN" ]]; then
  "$PYTHON_BIN" - "$RAW_FILE" "$OUTPUT" <<'PY'
import json
import sys

source, destination = sys.argv[1], sys.argv[2]
with open(source, encoding="utf-8") as handle:
    document = json.load(handle)
with open(destination, "w", encoding="utf-8", newline="\n") as handle:
    json.dump(document, handle, indent=2, sort_keys=True, ensure_ascii=False)
    handle.write("\n")
PY
else
  cp "$RAW_FILE" "$OUTPUT"
  echo "warning: no Python interpreter found, the snapshot is not key-sorted" >&2
fi

echo "Wrote $OUTPUT"
