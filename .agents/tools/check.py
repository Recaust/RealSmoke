#!/usr/bin/env python3
"""Run every check this scaffold provides, in one command.

    python3 .agents/tools/check.py

Run from the repository root. Exits non-zero if any check failed, so a project
with no test runner of its own can still attach the whole thing to a build step
or a CI job. Where the project does have a test runner, prefer discovering the
`*_test.py` files beside this one instead -- the failure then arrives in the same
report as every other test, which is where people look.
"""

import sys

import index_check
import plan_check
import rules
import source_tree
import style_check

CHECKS = (
    ("INDEX.md", lambda: index_check.main([])),
    ("PLAN.md", lambda: plan_check.main()),
    ("comment density", lambda: style_check.main([])),
    ("standing rules", lambda: rules.main(["--check"])),
)


def exit_status(results):
    """Non-zero if anything failed, and also if nothing ran at all."""
    if not results:
        return 1
    return 1 if any(status for _, status in results) else 0


def summary(results):
    failed = [name for name, status in results if status]
    if not failed:
        return f"all {len(results)} checks passed"
    return "failed: " + ", ".join(failed)


def main():
    source_tree.require_configured()
    results = []
    for name, run in CHECKS:
        print(f"\n=== {name} ===")
        results.append((name, run()))
    print(f"\n{summary(results)}")
    return exit_status(results)


if __name__ == "__main__":
    sys.exit(main())
