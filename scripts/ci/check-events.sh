#!/usr/bin/env bash
# PLT-211: event contract gate.
#
# Every contracts/events/*.schema.json must be valid JSON, be named
# <module>.<aggregate>.<past_verb>.v<N>.schema.json, and use only keywords that the PLT-201
# JsonSchemaValidator enforces (an unenforced keyword silently validates everything).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"

PYTHON_BIN="$(bash "$SCRIPT_DIR/../lib/python.sh" || true)"
if [[ -z "$PYTHON_BIN" ]]; then
  echo "error: python3 is required for the event contract gate." >&2
  exit 1
fi

"$PYTHON_BIN" "$SCRIPT_DIR/check_events.py" "$REPO_ROOT/contracts/events"
