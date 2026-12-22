#!/usr/bin/env bash
# PLT-211: the committed OpenAPI snapshot is the reviewed API contract.
#
# 1. regenerate the document from the real host into a temp file;
# 2. fail when it differs from contracts/openapi/v1.json, unless the reviewer set
#    API_CHANGE_APPROVED=true (the PR then shows the diff for approval);
# 3. fail when an operation has no summary or no x-permission (scripts/ci/check_openapi_rules.py).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"

SNAPSHOT="$REPO_ROOT/contracts/openapi/v1.json"
ALLOWLIST="$REPO_ROOT/scripts/ci/openapi.allowlist"
GENERATED="$(mktemp "${TMPDIR:-/tmp}/construction-openapi-check.XXXXXX.json")"

cleanup() {
  rm -f "$GENERATED"
}
trap cleanup EXIT

if [[ ! -f "$SNAPSHOT" ]]; then
  echo "error: $SNAPSHOT is missing. Run scripts/ci/generate-openapi.sh and commit the snapshot." >&2
  exit 1
fi

bash "$SCRIPT_DIR/generate-openapi.sh" "$GENERATED" > /dev/null

if ! diff -u "$SNAPSHOT" "$GENERATED"; then
  if [[ "${API_CHANGE_APPROVED:-false}" != "true" ]]; then
    echo "error: the OpenAPI contract changed. Review the diff above and set API_CHANGE_APPROVED=true" >&2
    echo "       after the change is approved, then commit the regenerated snapshot." >&2
    exit 1
  fi
  echo "warning: OpenAPI change approved via API_CHANGE_APPROVED=true."
fi

PYTHON_BIN="$(bash "$SCRIPT_DIR/../lib/python.sh" || true)"
if [[ -z "$PYTHON_BIN" ]]; then
  echo "error: python3 is required for the OpenAPI inventory rules." >&2
  exit 1
fi

"$PYTHON_BIN" "$SCRIPT_DIR/check_openapi_rules.py" "$SNAPSHOT" "$ALLOWLIST"

# Breaking-change detection against the snapshot on the base branch (set OPENAPI_BASE_REF, e.g. origin/main).
if [[ -n "${OPENAPI_BASE_REF:-}" ]]; then
  BASE_COPY="$(mktemp "${TMPDIR:-/tmp}/construction-openapi-base.XXXXXX.json")"
  if git -C "$REPO_ROOT" show "$OPENAPI_BASE_REF:contracts/openapi/v1.json" > "$BASE_COPY" 2>/dev/null; then
    "$PYTHON_BIN" "$SCRIPT_DIR/check_openapi_breaking.py" "$BASE_COPY" "$SNAPSHOT"
  else
    echo "warning: no base snapshot at $OPENAPI_BASE_REF; skipping breaking-change check." >&2
  fi
  rm -f "$BASE_COPY"
fi

echo "OpenAPI contract gate passed."
