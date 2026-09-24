#!/usr/bin/env python3
"""Which files belong to this project, answered once for every tool.

Three separate answers to this question is how a misconfiguration becomes a
green check: one tool matching only a path's first segment while another walks
the same value as a real path means a nested directory covers half of what it
should, silently. Everything that needs to know what the project's source is
asks here.

The listing comes from git rather than from a directory walk, so build output,
dependencies and anything else the project ignores stay out of it without every
such directory having to be named. Files that are merely new -- written but not
yet staged -- are included: a module added today is exactly what the index check
exists to notice.
"""

import subprocess

from project_conventions import (
    CONFIGURED,
    INDEXED_DIRECTORIES,
    SOURCE_SUFFIXES,
)

# Tracked files plus new ones, minus everything .gitignore and friends exclude.
GIT_LISTING = ["git", "ls-files", "--cached", "--others", "--exclude-standard"]

UNCONFIGURED = """\
.agents/tools/project_conventions.py still holds the placeholder values this scaffold
ships with, so these checks would inspect nothing and pass for the wrong reason. Fill it
in for this project and set CONFIGURED = True. SETUP.md steps 2 and 3 walk through it."""

NOTHING_INSPECTED = """\
no file matched INDEXED_DIRECTORIES and SOURCE_SUFFIXES, so this check covered nothing.
Correct them in .agents/tools/project_conventions.py: a check that inspects no files
reports success no matter what the code does, which is worse than having no check."""


def require_configured(configured=CONFIGURED):
    """Stop rather than run a check whose settings are still the shipped placeholders."""
    if not configured:
        raise SystemExit(UNCONFIGURED)
    return None


def inspects_nothing(inspected):
    """The complaint to raise when a rule turned out to cover no files at all."""
    return [] if inspected else [NOTHING_INSPECTED]


def inside_indexed_directory(path, directories=INDEXED_DIRECTORIES):
    """Whether a path lies under one of the directories the index is responsible for.

    An entry may name a nested directory, as in `Mod/src`, and must match whole
    path segments, so that `src` does not claim `srcgen/`."""
    return any(
        path == directory or path.startswith(directory.rstrip("/") + "/")
        for directory in directories
    )


def source_files(paths, directories=INDEXED_DIRECTORIES, suffixes=SOURCE_SUFFIXES):
    """The files the index is expected to account for."""
    return [
        path
        for path in paths
        if path.endswith(tuple(suffixes)) and inside_indexed_directory(path, directories)
    ]


def listed_paths(root):
    """Every file in the repository that the project does not ignore."""
    listing = subprocess.run(
        GIT_LISTING, cwd=root, capture_output=True, text=True, check=True
    )
    return [
        path for path in dict.fromkeys(listing.stdout.splitlines())
        if (root / path).exists()
    ]
