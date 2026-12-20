#!/usr/bin/env python3
"""Breaking-change detection for the OpenAPI snapshot.

usage: check_openapi_breaking.py <old.json> <new.json>

Fails when an operation present in <old> is removed or renamed (operationId), or when a previously
required request parameter/body requirement is added. Additions are always allowed.
"""
from __future__ import annotations

import json
import sys

METHODS = {"get", "put", "post", "delete", "patch"}


def ops(doc: dict) -> dict[tuple[str, str], dict]:
    return {
        (m.upper(), p): v
        for p, item in doc.get("paths", {}).items()
        for m, v in item.items()
        if m in METHODS and isinstance(v, dict)
    }


def required_params(op: dict) -> set[tuple[str, str]]:
    return {(p.get("in", ""), p.get("name", "")) for p in op.get("parameters", []) if isinstance(p, dict) and p.get("required")}


def main() -> int:
    old, new = (json.load(open(a, encoding="utf-8")) for a in sys.argv[1:3])
    o, n = ops(old), ops(new)
    problems = []
    for key in sorted(set(o) - set(n)):
        problems.append(f"removed operation: {key[0]} {key[1]}")
    for key in sorted(set(o) & set(n)):
        if o[key].get("operationId") != n[key].get("operationId"):
            problems.append(f"operationId changed: {key[0]} {key[1]}: {o[key].get('operationId')} -> {n[key].get('operationId')}")
        added = required_params(n[key]) - required_params(o[key])
        if added:
            problems.append(f"new required parameter(s) on {key[0]} {key[1]}: {sorted(added)}")
        if (not (o[key].get("requestBody") or {}).get("required")) and (n[key].get("requestBody") or {}).get("required"):
            problems.append(f"request body became required: {key[0]} {key[1]}")
    if problems:
        print("OpenAPI breaking changes:", file=sys.stderr)
        print("\n".join(problems), file=sys.stderr)
        return 1
    print(f"No breaking OpenAPI changes ({len(n)} operations, {len(set(n) - set(o))} added).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
