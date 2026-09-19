#!/usr/bin/env python3
"""Check that the feature index still describes the files that exist.

    python3 .agents/tools/index_check.py            # report
    python3 .agents/tools/index_check.py --accept   # rebuild the baseline

Run from the repository root. `.agents/INDEX.md` maps a feature to the several
files that implement it, which is what makes it worth keeping and also what
makes it impossible to generate: the groupings are the point. Nothing about
that prose can be checked mechanically, but its paths can, and paths are what
rot when a module is renamed or moved.

Three things are enforced. Every path the index names must still resolve to a
file. Every backticked name the index uses -- a function, a field, a constant --
must still appear somewhere in the tree, so a renamed or deleted symbol cannot
go on being described. And every source file must be named somewhere in the
index -- except for the ones the baseline already excuses, because an index
adopted partway through a project's life has never covered the whole tree and
demanding that retroactively would report hundreds of files at once. The
baseline only ever shrinks: adding a file to the index and running --accept
drops it, while a newly added module is reported the moment it lands.

The symbol rule checks existence, not location: it cannot tell that an entry
points at the wrong file, only that it points at nothing at all.

--accept rewrites the baseline from the current tree, so run it only when the
files it will record are genuinely ones you do not intend to index yet.

Everything project-specific lives in project_conventions.py.
"""

import fnmatch
import os
import pathlib
import re
import sys
import typing

import source_tree
from project_conventions import (
    AGENT_DIRECTORY,
    FILE_EXTENSIONS,
    NAMES_WITHOUT_CODE,
    SYMBOL_SEARCH_SUFFIXES,
    UNSEARCHED_DIRECTORIES,
)

PROJECT_ROOT = pathlib.Path(__file__).resolve().parent.parent.parent
INDEX = PROJECT_ROOT / AGENT_DIRECTORY / "INDEX.md"
BASELINE = PROJECT_ROOT / AGENT_DIRECTORY / "index_baseline.txt"

# A trailing `.*` is how an entry names a set of sibling files, as in
# `src/render/spikes.*`. It has to carry a directory to count, so that a
# backticked `sys.*` stays prose about a namespace.
REFERENCE_PATTERN = re.compile(
    r"`([\w./*-]+\.(?:" + "|".join(FILE_EXTENSIONS) + r"))`"
    r"|`((?:[\w.*-]+/)+[\w*-]+\.\*)`"
)

# A backticked name with no dots, or a dotted call like `stats.get`. A path is
# excluded by requiring no slash and by rejecting a final segment that is one of
# the file extensions above, so `grid.py` stays a path and `grid.query` a call.
SYMBOL_PATTERN = re.compile(r"`([A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*)`")
IDENTIFIER_PATTERN = re.compile(r"[A-Za-z_][A-Za-z0-9_]*")


class Report(typing.NamedTuple):
    dangling: list
    unindexed: list
    stale_baseline: list
    stale_symbols: list
    unneeded_excuses: list
    inspects_nothing: list

    def failed(self):
        return bool(
            self.dangling
            or self.unindexed
            or self.stale_baseline
            or self.stale_symbols
            or self.unneeded_excuses
            or self.inspects_nothing
        )


def referenced_paths(index_text):
    """Every file the index names, in the backticked form its entries use."""
    return [
        (extension_form or glob_form).removeprefix("./")
        for extension_form, glob_form in REFERENCE_PATTERN.findall(index_text)
    ]


def referenced_symbols(index_text):
    """Every function, field or constant the index names, in first-seen order."""
    named = (
        symbol
        for symbol in SYMBOL_PATTERN.findall(index_text)
        if symbol.rsplit(".", 1)[-1] not in FILE_EXTENSIONS
    )
    return list(dict.fromkeys(named))


# Every identifier the tree contains, gathered once: the index names hundreds
# of symbols, and searching each one across every file separately is what makes
# this rule slow enough to notice.
def _identifiers_in(source_texts):
    found = set()
    for text in source_texts.values():
        found.update(IDENTIFIER_PATTERN.findall(text))
    return found


def stale_symbols(symbols, source_texts, excused=NAMES_WITHOUT_CODE):
    """Names the index uses that no file in the tree carries any more."""
    present = _identifiers_in(source_texts)
    forgiven = set(excused)
    return [
        symbol
        for symbol in dict.fromkeys(symbols)
        if symbol not in forgiven and symbol.rsplit(".", 1)[-1] not in present
    ]


def unneeded_excuses(source_texts, excused=NAMES_WITHOUT_CODE):
    """Excused names the code has since grown, so the excuse now hides a rename."""
    present = _identifiers_in(source_texts)
    return [name for name in excused if name.rsplit(".", 1)[-1] in present]


def _resolves(reference, repo_files):
    if "*" in reference:
        return any(fnmatch.fnmatch(path, reference) for path in repo_files)
    if "/" in reference:
        return reference in repo_files
    return any(path.rsplit("/", 1)[-1] == reference for path in repo_files)


def dangling(references, repo_files):
    """References the repository no longer has a file for."""
    return [
        reference
        for reference in dict.fromkeys(references)
        if not _resolves(reference, repo_files)
    ]


def _names(reference, path):
    if "*" in reference:
        return fnmatch.fnmatch(path, reference)
    if "/" in reference:
        return reference == path
    return path.rsplit("/", 1)[-1] == reference


def unindexed(references, source_paths, baseline):
    """Source files the index never names and the baseline does not excuse."""
    excused = set(baseline)
    return [
        path
        for path in source_paths
        if path not in excused
        and not any(_names(reference, path) for reference in references)
    ]


# The index may name a file git does not list at all -- these tools' own
# directory is often ignored yet committed -- so "does this path still exist" is
# a question for the filesystem. "Should this file have been indexed" is the
# opposite question, and source_tree answers it from git.
def _present_paths():
    found = []
    for directory, subdirectories, filenames in os.walk(PROJECT_ROOT):
        subdirectories[:] = [
            name for name in subdirectories if name not in UNSEARCHED_DIRECTORIES
        ]
        relative = pathlib.Path(directory).relative_to(PROJECT_ROOT)
        found.extend(str(relative / name) for name in filenames)
    return found


def _read_baseline():
    if not BASELINE.exists():
        return []
    return [
        line.strip()
        for line in BASELINE.read_text().splitlines()
        if line.strip() and not line.startswith("#")
    ]


# The agent directory is left out: the index describes the project, and these
# tools' own NAMES_WITHOUT_CODE would otherwise count as the code carrying
# those names.
def _source_texts():
    texts = {}
    for path in _present_paths():
        if path.startswith(AGENT_DIRECTORY + "/"):
            continue
        if path.endswith(SYMBOL_SEARCH_SUFFIXES):
            texts[path] = (PROJECT_ROOT / path).read_text(
                encoding="utf-8", errors="ignore"
            )
    return texts


def check_project():
    sources = source_tree.source_files(source_tree.listed_paths(PROJECT_ROOT))
    index_text = INDEX.read_text()
    references = referenced_paths(index_text)
    baseline = _read_baseline()
    excusable = set(unindexed(references, sources, []))
    texts = _source_texts()
    return Report(
        dangling=dangling(references, _present_paths()),
        unindexed=unindexed(references, sources, baseline),
        stale_baseline=[path for path in baseline if path not in excusable],
        stale_symbols=stale_symbols(referenced_symbols(index_text), texts),
        unneeded_excuses=unneeded_excuses(texts),
        inspects_nothing=source_tree.inspects_nothing(sources),
    )


BASELINE_HEADER = """\
# Source files not yet named in .agents/INDEX.md, recorded so that the index
# check reports newly added files rather than the whole backlog. This list is
# meant to shrink: index a file, then rerun
# `python3 .agents/tools/index_check.py --accept` from the repository root.
"""


def _write_baseline():
    listed = source_tree.listed_paths(PROJECT_ROOT)
    references = referenced_paths(INDEX.read_text())
    missing = unindexed(references, source_tree.source_files(listed), [])
    BASELINE.write_text(BASELINE_HEADER + "\n".join(sorted(missing)) + "\n")
    return missing


def _print_section(heading, paths):
    if not paths:
        return
    print(f"\n{heading}")
    for path in paths:
        print(f"  {path}")


def main(argv):
    source_tree.require_configured()
    if "--accept" in argv:
        recorded = _write_baseline()
        print(f"baseline rewritten: {len(recorded)} files not yet indexed")
        return 0

    report = check_project()
    _print_section("INDEX.md points at paths that no longer exist:", report.dangling)
    _print_section("not named in INDEX.md and not in the baseline:", report.unindexed)
    _print_section(
        "baseline entries that are no longer needed (rerun with --accept):",
        report.stale_baseline,
    )
    _print_section(
        "INDEX.md names code that no longer exists anywhere in the tree:",
        report.stale_symbols,
    )
    _print_section(
        "NAMES_WITHOUT_CODE excuses names the tree now defines:",
        report.unneeded_excuses,
    )
    _print_section("this check covered no files:", report.inspects_nothing)
    if report.failed():
        return 1
    print("INDEX.md is consistent with the tree")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
