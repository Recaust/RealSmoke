#!/usr/bin/env python3
"""Check that the design document says what is built and what is only designed.

    python3 .agents/tools/plan_check.py

Run from the repository root. `.agents/PLAN.md` describes the project as
intended, so without an explicit marker a reader cannot tell a system that ships
today from one that exists only as an idea. An agent reading it will otherwise
write code against described behaviour that has no implementation, or rebuild
something that is already there.

Every `##` and `###` section therefore declares its status on a line of its own:
`implemented`, `partial`, `planned`, or `reference` for a section that describes
no feature at all -- the vision, the file layout, the open questions. A `partial`
section names the part that is missing in the same breath, since "partial" on its
own tells a reader nothing they can act on.
"""

import pathlib
import re
import sys
import typing

from project_conventions import AGENT_DIRECTORY

PROJECT_ROOT = pathlib.Path(__file__).resolve().parent.parent.parent
PLAN = PROJECT_ROOT / AGENT_DIRECTORY / "PLAN.md"

SECTION_PATTERN = re.compile(r"^(#{2,3})\s+\S")
STATUS_PATTERN = re.compile(r"^\*\*Status:\*\*\s*(.+)$")

IMPLEMENTED, PARTIAL, PLANNED, REFERENCE = "implemented", "partial", "planned", "reference"
ALLOWED = (IMPLEMENTED, PARTIAL, PLANNED, REFERENCE)


class Section(typing.NamedTuple):
    heading: str
    status: typing.Optional[str]
    detail: str


def sections(text):
    """Every section of the document, with whatever status it declares."""
    found = []
    for line in text.splitlines():
        if SECTION_PATTERN.match(line):
            found.append(Section(line.strip(), None, ""))
            continue
        status = STATUS_PATTERN.match(line.strip())
        if status and found and found[-1].status is None:
            word, _, detail = status.group(1).partition(" ")
            found[-1] = found[-1]._replace(
                status=word.strip().lower(), detail=detail.strip()
            )
    return found


def problems(parsed):
    """A line per section whose status is missing, unrecognised, or unusable."""
    reported = []
    for section in parsed:
        if section.status is None:
            reported.append(f"{section.heading} — no **Status:** line")
        elif section.status not in ALLOWED:
            declared = " ".join(part for part in (section.status, section.detail) if part)
            reported.append(
                f"{section.heading} — status {declared!r} is not one of " + ", ".join(ALLOWED)
            )
        elif section.status == PARTIAL and not section.detail:
            reported.append(f"{section.heading} — partial without saying what is missing")
    return reported


def check_project():
    return problems(sections(PLAN.read_text()))


def main():
    reported = check_project()
    for problem in reported:
        print(f"  {problem}")
    if reported:
        print(f"\n{len(reported)} section(s) do not say whether they are built")
        return 1
    print("PLAN.md marks the status of every section")
    return 0


if __name__ == "__main__":
    sys.exit(main())
