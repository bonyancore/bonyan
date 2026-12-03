#!/usr/bin/env bash
# Prints the first working Python 3 interpreter path, or nothing when none is usable.
#
# Git Bash on Windows resolves `python3` to the Microsoft Store stub, which exists on PATH but only
# prints "Python was not found". A candidate therefore counts only when it can actually run code.
set -euo pipefail

for candidate in python3 python py; do
  if command -v "$candidate" > /dev/null 2>&1; then
    if "$candidate" -c "import sys; sys.exit(0 if sys.version_info.major == 3 else 1)" > /dev/null 2>&1; then
      command -v "$candidate"
      exit 0
    fi
  fi
done

exit 0
