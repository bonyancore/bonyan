#!/usr/bin/env python3
"""PLT-211: database tests must actually run.

The live-PostgreSQL suites opt out when their environment flag is absent (`LIVE_PG_ENABLED`,
`INTEGRATION_TESTS_ENABLED`). A green run where every database test was skipped proves nothing, so
this gate fails when:
  * a live-database test is reported as NotExecuted, or
  * the number of executed live-database tests is below the floor recorded in docs/runbooks/ci.md.

A test counts as live-database when its fully qualified name mentions Live/LivePostgreSql/Docker or
PostgreSql — the naming the suites already use (LiveDatabaseFactAttribute, DockerFactAttribute,
*PostgreSql*Tests).

Usage:
  assert-no-skipped.py <results directory or .trx file> [--min N]
"""
from __future__ import annotations

import argparse
import glob
import os
import re
import sys
import xml.etree.ElementTree as ElementTree

TRX_NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
LIVE_PATTERN = re.compile(r"(live|postgre|dockerfact)", re.IGNORECASE)
CI_RUNBOOK = "docs/runbooks/ci.md"
FLOOR_MARKER = "LIVE_DB_MIN"


def collect_trx_files(target: str) -> list[str]:
    if os.path.isdir(target):
        return sorted(glob.glob(os.path.join(target, "**", "*.trx"), recursive=True))
    return [target] if os.path.isfile(target) else []


def read_floor(override: int | None, runbook: str) -> int:
    if override is not None:
        return override
    try:
        with open(runbook, encoding="utf-8") as handle:
            for line in handle:
                match = re.search(rf"{FLOOR_MARKER}\s*[:=]\s*(\d+)", line)
                if match:
                    return int(match.group(1))
    except FileNotFoundError:
        pass
    return 0


def test_names(root: ElementTree.Element) -> dict[str, str]:
    """Maps testId to its fully qualified class.name."""
    names: dict[str, str] = {}
    for test in root.findall(".//t:TestDefinitions/t:UnitTest", TRX_NS):
        test_id = test.get("id")
        method = test.find("t:TestMethod", TRX_NS)
        if test_id is None or method is None:
            continue
        class_name = method.get("className") or ""
        method_name = method.get("name") or ""
        names[test_id] = f"{class_name}.{method_name}".strip(".")
    return names


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("target", help="results directory or a single .trx file")
    parser.add_argument("--min", dest="minimum", type=int, default=None)
    parser.add_argument("--runbook", default=CI_RUNBOOK)
    args = parser.parse_args()

    trx_files = collect_trx_files(args.target)
    if not trx_files:
        print(f"error: no .trx result files found at {args.target}.", file=sys.stderr)
        return 1

    executed = 0
    skipped: list[str] = []
    failed = 0

    for trx in trx_files:
        try:
            root = ElementTree.parse(trx).getroot()
        except ElementTree.ParseError as error:
            print(f"error: {trx} is not valid TRX XML ({error}).", file=sys.stderr)
            return 1

        names = test_names(root)
        for result in root.findall(".//t:Results/t:UnitTestResult", TRX_NS):
            name = names.get(result.get("testId") or "", result.get("testName") or "")
            is_live = bool(LIVE_PATTERN.search(name))
            outcome = (result.get("outcome") or "").lower()

            if outcome == "failed":
                failed += 1
            if not is_live:
                continue
            if outcome in ("notexecuted", "skipped"):
                skipped.append(f"{name} ({os.path.basename(trx)})")
            elif outcome == "passed":
                executed += 1

    floor = read_floor(args.minimum, args.runbook)

    if skipped:
        print(f"Live-database tests were skipped ({len(skipped)}):", file=sys.stderr)
        for name in skipped:
            print(f"  {name}", file=sys.stderr)
        print(
            "A skipped live-database test means the run proves nothing about PostgreSQL. "
            "Set D2_TEST_PG/LIVE_PG_ENABLED or fix the suite.",
            file=sys.stderr,
        )
        return 1

    if floor and executed < floor:
        print(
            f"error: only {executed} live-database test(s) executed, floor is {floor} "
            f"({FLOOR_MARKER} in {args.runbook}).",
            file=sys.stderr,
        )
        return 1

    print(f"Database gate passed ({executed} live-database test(s) executed, {failed} failed overall).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
