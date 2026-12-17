#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
GATE="$REPO_ROOT/scripts/quality-gate.sh"
FIXTURES="$REPO_ROOT/scripts/tests/quality-gate"

cd "$REPO_ROOT"

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

assert_fails_with_rule() {
  local file="$1"
  local expected_rule="$2"
  local out
  if out="$(bash "$GATE" --allowlist /dev/null --files "$file" 2>&1)"; then
    fail "$file should have failed with rule '$expected_rule', but passed"
  fi
  if ! echo "$out" | grep -q ": $expected_rule\$"; then
    fail "$file failed, but output did not contain '$expected_rule': $out"
  fi
  echo "OK: $file -> $expected_rule"
}

assert_fails_with_rule "scripts/tests/quality-gate/bad-clock.cs" "no-system-clock"
assert_fails_with_rule "scripts/tests/quality-gate/bad-sleep.cs" "no-thread-sleep"
assert_fails_with_rule "scripts/tests/quality-gate/bad-console.cs" "no-console-write"
assert_fails_with_rule "scripts/tests/quality-gate/bad-sync.cs" "no-sync-over-async"
assert_fails_with_rule "scripts/tests/quality-gate/bad-async-void.cs" "no-async-void"
assert_fails_with_rule "scripts/tests/quality-gate/bad-skip.cs" "no-skipped-tests"
assert_fails_with_rule "scripts/tests/quality-gate/bad-pragma.cs" "no-pragma-warning-disable"
assert_fails_with_rule "scripts/tests/quality-gate/bad-todo.cs" "todo-requires-ticket-id"
assert_fails_with_rule "scripts/tests/quality-gate/bad-catch.cs" "no-empty-catch"
assert_fails_with_rule "scripts/tests/quality-gate/bad-sql.cs" "no-interpolated-sql"
assert_fails_with_rule "scripts/tests/quality-gate/bad-anon.cs" "no-allow-anonymous"
assert_fails_with_rule "scripts/tests/quality-gate/bad-random.cs" "no-system-random"
assert_fails_with_rule "scripts/tests/quality-gate/bad-cpm.csproj" "no-cpm-bypass"

# Clean file must pass
bash "$GATE" --allowlist /dev/null --files "scripts/tests/quality-gate/clean.cs"
echo "OK: clean.cs passed"

# Allowlisted file must fail without allowlist and pass with allowlist
assert_fails_with_rule "scripts/tests/quality-gate/allowlisted.cs" "no-system-clock"
bash "$GATE" --allowlist "$FIXTURES/test.allowlist" --files "scripts/tests/quality-gate/allowlisted.cs"
echo "OK: allowlisted.cs suppressed by allowlist"

# Diff mode only scans changed files (unchanged violating fixtures do not fail diff mode)
bash "$GATE"
echo "OK: diff mode only scans changed files"

echo "All quality-gate fixture tests passed."
