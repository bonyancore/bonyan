#!/usr/bin/env python3
"""PLT-211: OpenAPI inventory rules.

Every operation must declare:
  * a non-empty `summary` (an operator has to be able to read the inventory), and
  * an `x-permission` (the permission policy it enforces, `authenticated`, or `anonymous`).

Existing gaps are listed in scripts/ci/openapi.allowlist as `<METHOD> <path>|<rule>|<reason>`.
The allowlist records debt; it never approves a new endpoint without a permission.
"""
from __future__ import annotations

import json
import sys

HTTP_METHODS = {"get", "put", "post", "delete", "patch", "head", "options", "trace"}
RULES = ("summary", "x-permission")


def load_allowlist(path: str) -> set[tuple[str, str, str]]:
    entries: set[tuple[str, str, str]] = set()
    try:
        with open(path, encoding="utf-8") as handle:
            for raw in handle:
                line = raw.strip()
                if not line or line.startswith("#"):
                    continue
                parts = line.split("|")
                if len(parts) < 3:
                    print(f"error: malformed allowlist line: {line}", file=sys.stderr)
                    sys.exit(2)
                operation, rule = parts[0].strip(), parts[1].strip()
                method, _, route = operation.partition(" ")
                entries.add((method.upper(), route.strip(), rule))
    except FileNotFoundError:
        pass
    return entries


def main() -> int:
    if len(sys.argv) < 2:
        print("usage: check_openapi_rules.py <openapi.json> [allowlist]", file=sys.stderr)
        return 2

    document_path = sys.argv[1]
    allowlist_path = sys.argv[2] if len(sys.argv) > 2 else "scripts/ci/openapi.allowlist"

    with open(document_path, encoding="utf-8") as handle:
        document = json.load(handle)

    allowlist = load_allowlist(allowlist_path)
    problems: list[str] = []
    checked = 0

    for route, item in sorted(document.get("paths", {}).items()):
        for method, operation in sorted(item.items()):
            if method.lower() not in HTTP_METHODS or not isinstance(operation, dict):
                continue
            checked += 1
            operation_id = f"{method.upper()} {route}"

            if not str(operation.get("summary") or "").strip():
                if (method.upper(), route, "summary") not in allowlist:
                    problems.append(f"{operation_id}: rule summary (no summary)")

            permission = str(operation.get("x-permission") or "").strip()
            if not permission:
                if (method.upper(), route, "x-permission") not in allowlist:
                    problems.append(f"{operation_id}: rule x-permission (no x-permission)")

    if problems:
        print(f"OpenAPI inventory gate failed with {len(problems)} problem(s):", file=sys.stderr)
        for problem in problems:
            print(problem, file=sys.stderr)
        return 1

    print(f"OpenAPI inventory gate passed ({checked} operation(s)).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
