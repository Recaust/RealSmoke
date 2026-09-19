#!/usr/bin/env python3
"""The project's standing rules, in a form no particular agent owns.

    python3 .agents/tools/rules.py            # list them
    python3 .agents/tools/rules.py --check    # fail if any is malformed

Run from the repository root. `.agents/rules/` holds one markdown file per
standing rule -- how work is done here, rather than how code is written, which is
STYLE.md's job. They are plain markdown with two lines of metadata, so any agent
can read them directly and a person can read them without a tool at all.

These files are canonical. An assistant that keeps its own persistent-rule store
holds a copy of them, written once by hand; if a rule here changes, that copy has
to be updated deliberately. There is no script that rewrites it, because one that
runs unattended would overwrite whatever else lives alongside it.
"""

import pathlib
import sys
import typing

from project_conventions import AGENT_DIRECTORY

PROJECT_ROOT = pathlib.Path(__file__).resolve().parent.parent.parent
RULES = PROJECT_ROOT / AGENT_DIRECTORY / "rules"

SUMMARY_WORD_LIMIT = 30

FRONT_MATTER = "---"
TRUTHY = ("true", "yes", "1")


class Rule(typing.NamedTuple):
    title: str
    summary: str
    always_apply: bool
    body: str


def _split_front_matter(text):
    lines = text.splitlines()
    if not lines or lines[0].strip() != FRONT_MATTER:
        return {}, text
    closing = lines.index(FRONT_MATTER, 1)
    fields = {}
    for line in lines[1:closing]:
        key, _, value = line.partition(":")
        fields[key.strip()] = value.strip()
    return fields, "\n".join(lines[closing + 1 :])


def parse(text):
    """One rule file, read into its title, its index line, and its reasoning."""
    fields, remainder = _split_front_matter(text)
    title, body = "", []
    for line in remainder.splitlines():
        if not title and line.startswith("# "):
            title = line[2:].strip()
            continue
        body.append(line)
    return Rule(
        title=title,
        summary=fields.get("summary", ""),
        always_apply=fields.get("always_apply", "").lower() in TRUTHY,
        body="\n".join(body).strip(),
    )


def problems(name, text):
    """Why this rule could not be handed to an agent as it stands."""
    rule = parse(text)
    reported = []
    if not rule.title:
        reported.append(f"{name} — no `# ` heading saying what the rule is")
    if not rule.summary:
        reported.append(f"{name} — no `summary:` line to index it by")
    elif len(rule.summary.split()) > SUMMARY_WORD_LIMIT:
        reported.append(
            f"{name} — the summary is {len(rule.summary.split())} words; it is an index"
            f" line, not the rule itself (limit {SUMMARY_WORD_LIMIT})"
        )
    if not rule.body:
        reported.append(f"{name} — a heading and a summary, but no rule")
    return reported


def load_all(directory=RULES):
    """Every rule file, as (name, text), in the order a reader would see them."""
    if not directory.is_dir():
        return []
    return [(path.stem, path.read_text()) for path in sorted(directory.glob("*.md"))]


def check_project():
    return [problem for name, text in load_all() for problem in problems(name, text)]


def main(argv):
    reported = check_project()
    if "--check" in argv:
        for problem in reported:
            print(f"  {problem}")
        if reported:
            print(f"\n{len(reported)} rule file(s) are not usable as written")
            return 1
        print(f"all {len(load_all())} rule files are well formed")
        return 0

    for name, text in load_all():
        rule = parse(text)
        always = " (always)" if rule.always_apply else ""
        print(f"  {name}{always} — {rule.summary}")
    return 1 if reported else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
