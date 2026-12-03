#!/usr/bin/env bash
set -euo pipefail

# PLT-211 Quality Gate
# Scans changed files (or --all / --files ...) for clean-code rule violations.
# Exit 1 with "<file>:<line>: <rule>" lines if any non-allowlisted violation is found.

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
ALLOWLIST_FILE="${QUALITY_GATE_ALLOWLIST:-$REPO_ROOT/scripts/quality-gate.allowlist}"
BASE_REF="${QUALITY_GATE_BASE:-origin/main}"

MODE="diff"
EXPLICIT_FILES=()

while [[ $# -gt 0 ]]; do
  case "$1" in
    --all)
      MODE="all"
      shift
      ;;
    --files)
      MODE="files"
      shift
      while [[ $# -gt 0 && "$1" != --* ]]; do
        EXPLICIT_FILES+=("$1")
        shift
      done
      ;;
    --allowlist)
      ALLOWLIST_FILE="$2"
      shift 2
      ;;
    --base)
      BASE_REF="$2"
      shift 2
      ;;
    *)
      echo "Unknown argument: $1" >&2
      exit 2
      ;;
  esac
done

cd "$REPO_ROOT"

declare -A ALLOW_MAP
if [[ -f "$ALLOWLIST_FILE" ]]; then
  while IFS= read -r line || [[ -n "$line" ]]; do
    line="${line%$'\r'}"
    [[ -z "$line" || "$line" == \#* ]] && continue
    IFS='|' read -r al_path al_rule al_reason <<< "$line"
    al_path="${al_path//\\//}"
    al_path="${al_path#./}"
    if [[ -n "$al_path" && -n "$al_rule" ]]; then
      ALLOW_MAP["$al_path|$al_rule"]="$al_reason"
    fi
  done < "$ALLOWLIST_FILE"
fi

is_allowlisted() {
  local file="$1"
  local rule="$2"
  file="${file//\\//}"
  file="${file#./}"
  [[ -n "${ALLOW_MAP["$file|$rule"]+x}" ]]
}

FILES=()
if [[ "$MODE" == "files" ]]; then
  FILES=("${EXPLICIT_FILES[@]}")
elif [[ "$MODE" == "all" ]]; then
  while IFS= read -r f; do
    FILES+=("$f")
  done < <(git ls-files)
else
  if git rev-parse --verify "$BASE_REF" >/dev/null 2>&1; then
    while IFS= read -r f; do
      FILES+=("$f")
    done < <(git diff --name-only --diff-filter=ACMRTUXB "$BASE_REF...HEAD")
  else
    while IFS= read -r f; do
      FILES+=("$f")
    done < <(git diff --name-only --diff-filter=ACMRTUXB HEAD~1..HEAD)
  fi
fi

VIOLATIONS=0

report_violation() {
  local file="$1"
  local line_no="$2"
  local rule="$3"
  if is_allowlisted "$file" "$rule"; then
    return 0
  fi
  echo "$file:$line_no: $rule"
  VIOLATIONS=$((VIOLATIONS + 1))
}

scan_regex() {
  local file="$1"
  local rule="$2"
  local pattern="$3"
  local match
  while IFS= read -r match; do
    [[ -z "$match" ]] && continue
    local line_no="${match%%:*}"
    report_violation "$file" "$line_no" "$rule"
  done < <(grep -nE "$pattern" "$file" || true)
}

for raw_file in "${FILES[@]}"; do
  file="${raw_file//\\//}"
  file="${file#./}"
  [[ -f "$file" ]] || continue

  # Never scan quality-gate internals or test fixtures during repo/diff scans
  if [[ "$MODE" != "files" ]]; then
    case "$file" in
      scripts/quality-gate.sh|scripts/quality-gate.allowlist|scripts/tests/quality-gate/*|scripts/tests/run-quality-gate-tests.sh)
        continue
        ;;
    esac
  fi

  case "$file" in
    *.cs)
      # 1. System clock usage outside Construction.Kernel
      if [[ "$file" != backend/src/Shared/Construction.Kernel/* ]]; then
        scan_regex "$file" "no-system-clock" '\b(DateTime|DateTimeOffset)\.(UtcNow|Now)\b'
      fi

      # 2. Thread.Sleep
      scan_regex "$file" "no-thread-sleep" '\bThread\.Sleep\s*\('

      # 3. Console.Write / WriteLine
      scan_regex "$file" "no-console-write" '\bConsole\.Write(Line)?\s*\('

      # 4. Blocking async (.Result / .Wait())
      scan_regex "$file" "no-sync-over-async" '(\.Result\b|\.Wait\s*\()'

      # 5. async void
      scan_regex "$file" "no-async-void" '\basync\s+void\b'

      # 6. Skipped / Ignored tests
      scan_regex "$file" "no-skipped-tests" '(\bSkip\s*=|\[Ignore\b)'

      # 7. #pragma warning disable
      scan_regex "$file" "no-pragma-warning-disable" '^\s*#pragma\s+warning\s+disable\b'

      # 8. TODO / FIXME / HACK without ticket id (<PROJECT>-<NUMBER>)
      while IFS= read -r match; do
        [[ -z "$match" ]] && continue
        line_no="${match%%:*}"
        content="${match#*:}"
        if ! echo "$content" | grep -qE '\b(TODO|FIXME|HACK)\s*\([A-Z]+-[0-9]+\)'; then
          report_violation "$file" "$line_no" "todo-requires-ticket-id"
        fi
      done < <(grep -nE '\b(TODO|FIXME|HACK)\b' "$file" || true)

      # 9. Empty catch (Exception ...) { }
      scan_regex "$file" "no-empty-catch" 'catch\s*\(\s*Exception[^)]*\)\s*\{\s*\}'

      # 10. Interpolated SQL
      while IFS= read -r match; do
        [[ -z "$match" ]] && continue
        line_no="${match%%:*}"
        content="${match#*:}"
        if echo "$content" | grep -qE '\$"'; then
          report_violation "$file" "$line_no" "no-interpolated-sql"
        fi
      done < <(grep -nE '\b(FromSqlRaw|ExecuteSqlRaw|CommandText)\b' "$file" || true)

      # 11. [AllowAnonymous]
      scan_regex "$file" "no-allow-anonymous" '\[AllowAnonymous\b'

      # 12. new Random(
      scan_regex "$file" "no-system-random" '\bnew\s+Random\s*\('
      ;;

    *.csproj)
      # 13. Central Package Management bypass
      scan_regex "$file" "no-cpm-bypass" '(<ManagePackageVersionsCentrally>|<PackageReference[^>]*\bVersion\s*=)'
      ;;
  esac
done

if [[ $VIOLATIONS -gt 0 ]]; then
  echo "Quality gate failed with $VIOLATIONS violation(s)." >&2
  exit 1
fi

echo "Quality gate passed (0 violations across ${#FILES[@]} file(s))."
