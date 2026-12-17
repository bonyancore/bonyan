#!/usr/bin/env python3
"""PLT-211: event contract gate.

Checks every contracts/events/*.schema.json:
  * it is valid JSON;
  * its name is `<module>.<aggregate>.<past_verb>.v<N>.schema.json`;
  * it only uses keywords the PLT-201 JsonSchemaValidator actually enforces.

The validator (backend/src/Shared/Construction.Messaging/JsonSchemaValidator.cs) understands
`type`, `enum`, `format` (uuid, date-time), `properties`, `required`, `additionalProperties` and
`items`. A schema that relies on `$ref`, `allOf`, `pattern`, `minimum`, ... would silently pass
validation for every payload, so such a keyword is a gate failure rather than a warning.
"""
from __future__ import annotations

import json
import os
import re
import sys

SCHEMA_NAME = re.compile(
    r"^(?P<module>[a-z][a-z0-9]*)\.(?P<aggregate>[a-z][a-z0-9_]*)\.(?P<verb>[a-z][a-z0-9_]*)"
    r"\.v(?P<version>[1-9][0-9]*)\.schema\.json$"
)

SUPPORTED = {
    "$schema",
    "$id",
    "title",
    "description",
    "default",
    "examples",
    "type",
    "enum",
    "format",
    "properties",
    "required",
    "additionalProperties",
    "items",
}

UNSUPPORTED_BUT_COMMON = [
    "$ref",
    "$defs",
    "definitions",
    "allOf",
    "anyOf",
    "oneOf",
    "not",
    "pattern",
    "minLength",
    "maxLength",
    "minimum",
    "maximum",
    "exclusiveMinimum",
    "exclusiveMaximum",
    "multipleOf",
    "minItems",
    "maxItems",
    "uniqueItems",
    "const",
    "contains",
    "prefixItems",
    "patternProperties",
    "propertyNames",
    "if",
    "then",
    "else",
    "dependencies",
    "dependentRequired",
    "dependentSchemas",
    "unevaluatedProperties",
    "unevaluatedItems",
]


def find_keywords(node: object, path: str, found: list[tuple[str, str]]) -> None:
    """Collects every keyword that appears where a keyword can appear."""
    if isinstance(node, dict):
        for key, value in node.items():
            found.append((f"{path}/{key}" if path else f"/{key}", key))
            if key in ("properties", "$defs", "definitions", "patternProperties", "dependentSchemas"):
                if isinstance(value, dict):
                    for child_name, child in value.items():
                        find_keywords(child, f"{path}/{key}/{child_name}", found)
                continue
            if key in ("items", "additionalProperties", "not", "if", "then", "else", "contains"):
                find_keywords(value, f"{path}/{key}", found)
                continue
            if key in ("allOf", "anyOf", "oneOf", "prefixItems"):
                if isinstance(value, list):
                    for index, child in enumerate(value):
                        find_keywords(child, f"{path}/{key}/{index}", found)
    elif isinstance(node, list):
        for index, child in enumerate(node):
            find_keywords(child, f"{path}/{index}", found)


def check_schema(path: str) -> list[str]:
    problems: list[str] = []
    name = os.path.basename(path)

    if not SCHEMA_NAME.match(name):
        problems.append(
            f"{name}: name must be <module>.<aggregate>.<past_verb>.v<N>.schema.json "
            "(lowercase, dot-separated, version suffix)"
        )

    try:
        with open(path, encoding="utf-8") as handle:
            schema = json.load(handle)
    except (OSError, json.JSONDecodeError) as error:
        problems.append(f"{name}: invalid JSON ({error})")
        return problems

    if not isinstance(schema, dict):
        problems.append(f"{name}: the schema root must be a JSON object")
        return problems

    if schema.get("type") != "object":
        problems.append(f"{name}: event payloads must describe an object (type: 'object')")

    found: list[tuple[str, str]] = []
    find_keywords(schema, "", found)
    for location, keyword in found:
        if keyword not in SUPPORTED and keyword in UNSUPPORTED_BUT_COMMON:
            problems.append(
                f"{name}: keyword '{keyword}' at {location or '/'} is not supported by "
                "JsonSchemaValidator and would not be enforced"
            )
        elif keyword not in SUPPORTED and keyword in ("$comment",):
            continue

    return problems


def main() -> int:
    if len(sys.argv) < 2:
        print("usage: check_events.py <contracts/events directory>", file=sys.stderr)
        return 2

    directory = sys.argv[1]
    if not os.path.isdir(directory):
        print(f"error: {directory} does not exist", file=sys.stderr)
        return 1

    schemas = sorted(
        os.path.join(directory, entry)
        for entry in os.listdir(directory)
        if entry.endswith(".schema.json")
    )

    problems: list[str] = []
    for schema_path in schemas:
        problems.extend(check_schema(schema_path))

    if problems:
        print(f"Event contract gate failed with {len(problems)} problem(s):", file=sys.stderr)
        for problem in problems:
            print(problem, file=sys.stderr)
        return 1

    print(f"Event contract gate passed ({len(schemas)} schema(s) checked).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
