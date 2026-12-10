#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SPEC_PATH="${ROOT_DIR}/contracts/openapi/v1.json"
OUT_PATH="${ROOT_DIR}/contracts/openapi/v1.d.ts"

npx --yes openapi-typescript "${SPEC_PATH}" -o "${OUT_PATH}"

if [[ "${1:-}" == "--check" ]]; then
  git -C "${ROOT_DIR}" diff --exit-code -- "${OUT_PATH}"
fi
