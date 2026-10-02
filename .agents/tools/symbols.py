#!/usr/bin/env python3
"""Find where a symbol is defined and where it is used.

    python3 .agents/tools/symbols.py grid.insert       # definitions, then uses
    python3 .agents/tools/symbols.py insert --defs     # definitions only
    python3 .agents/tools/symbols.py --outline src/core/grid.py

Run from the repository root. This answers the question `.agents/INDEX.md`
deliberately does not: the index says which files a feature lives in, and this
says where a name is defined and who calls it. Nothing is cached, so it cannot
go stale -- the tree is scanned on each run, which costs milliseconds at the
size of project this is meant for.

Most languages have several ways to declare a function, so a definition is
recognized in each of the forms `project_conventions.DEFINITION_PATTERNS` lists.
A name written `grid.insert` at a call site is matched against a definition of
`insert` in `grid.py` by comparing the qualifier to the file's stem, which
assumes modules are referred to by their filename.
"""

import argparse
import pathlib
import re
import sys
import typing

import source_tree
from project_conventions import DEFINITION_PATTERNS, IGNORED_DEFINITION_NAMES

PROJECT_ROOT = pathlib.Path(__file__).resolve().parent.parent.parent

QUALIFIER_SEPARATORS = re.compile(r"[.:]")


class Definition(typing.NamedTuple):
    file: str
    line: int
    name: str
    text: str

    def module(self):
        return pathlib.Path(self.file).stem

    def member(self):
        return QUALIFIER_SEPARATORS.split(self.name)[-1]

    def __str__(self):
        return f"{self.file}:{self.line}: {self.text.strip()}"


def definitions_in(text, path):
    """Every symbol the given file declares, in the forms the language allows."""
    found = []
    for number, line in enumerate(text.splitlines(), start=1):
        for pattern in DEFINITION_PATTERNS:
            match = pattern.match(line)
            if match:
                found.append(Definition(path, number, match.group(1), line))
                break
    return found


def outline(text, path, ignored=IGNORED_DEFINITION_NAMES):
    """A file's declarations in source order, minus the framework entry points."""
    return [
        definition
        for definition in definitions_in(text, path)
        if definition.member() not in ignored
    ]


def resolves(query, definition):
    """Whether a name written at a call site refers to this definition."""
    if not QUALIFIER_SEPARATORS.search(query):
        return query == definition.member() or query == definition.name
    parts = QUALIFIER_SEPARATORS.split(query)
    return parts[-1] == definition.member() and parts[0] == definition.module()


class Reference(typing.NamedTuple):
    file: str
    line: int
    text: str

    def __str__(self):
        return f"{self.file}:{self.line}: {self.text.strip()}"


def reference_lines(query, text, path):
    """Lines mentioning the symbol, excluding names that merely contain it."""
    member = QUALIFIER_SEPARATORS.split(query)[-1]
    word = re.compile(rf"(?<!\w){re.escape(member)}(?!\w)")
    return [
        Reference(path, number, line)
        for number, line in enumerate(text.splitlines(), start=1)
        if word.search(line)
    ]


def _scan(query):
    listed = source_tree.listed_paths(PROJECT_ROOT)
    definitions, references = [], []
    for relative in sorted(source_tree.source_files(listed)):
        text = (PROJECT_ROOT / relative).read_text(errors="replace")
        definitions.extend(
            definition
            for definition in definitions_in(text, relative)
            if resolves(query, definition)
        )
        references.extend(reference_lines(query, text, relative))
    defined_at = {(definition.file, definition.line) for definition in definitions}
    return definitions, [
        reference
        for reference in references
        if (reference.file, reference.line) not in defined_at
    ]


def _print_section(heading, rows):
    print(f"\n{heading} ({len(rows)})")
    for row in rows:
        print(f"  {row}")


def _print_outline(path):
    text = pathlib.Path(path).read_text(errors="replace")
    for definition in outline(text, path):
        print(f"  {definition.line:5d}  {definition.name}")
    return 0


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("query", nargs="?", help="a symbol, bare or module-qualified")
    parser.add_argument("--defs", action="store_true", help="definitions only")
    parser.add_argument("--outline", metavar="FILE", help="list one file's symbols")
    arguments = parser.parse_args(argv)

    source_tree.require_configured()
    if arguments.outline:
        return _print_outline(arguments.outline)
    if not arguments.query:
        parser.error("give a symbol to look up, or --outline FILE")

    definitions, references = _scan(arguments.query)
    _print_section("defined", definitions)
    if not arguments.defs:
        _print_section("referenced", references)
    return 0 if definitions else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
