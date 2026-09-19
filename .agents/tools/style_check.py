#!/usr/bin/env python3
"""Report files whose comments have outgrown the code they describe.

    python3 .agents/tools/style_check.py                    # the whole project
    python3 .agents/tools/style_check.py src/core/grid.py   # named files only

Run from the repository root. `.agents/STYLE.md` asks for explanation to be
pushed into names and structure rather than prose, and a file where comments
have crept past a small fraction of the code has almost always stopped doing
that -- it is narrating, or it needs decomposing. Neither is something a checker
can judge, so this measures the one proxy that is mechanical and leaves the
reading to a person.

The ratio is meaningless in a short file, where three lines of preamble are a
large fraction of nothing, so files under a floor of code lines are exempt.
"""

import pathlib
import sys

import source_tree
from project_conventions import COMMENT_PREFIXES, INDEXED_DIRECTORIES, STYLE_SUFFIXES

PROJECT_ROOT = pathlib.Path(__file__).resolve().parent.parent.parent

COMMENT_DENSITY_LIMIT = 0.15
DENSITY_MEANINGLESS_BELOW_CODE_LINES = 40

DENSITY_REPORT = (
    "{path}: {comments} comment lines to {code} code lines ({percent:.0f}%), over the "
    "{limit:.0f}% this project tolerates. That density is almost always narration or a "
    "decomposition problem. Re-read the file and remove or restructure the comments that "
    "do not earn their place."
)


def comment_and_code_line_counts(source, prefixes=COMMENT_PREFIXES):
    """Whole-line comments and everything else, blank lines counting as neither.

    A trailing comment counts as code, because the line still does something."""
    comments = 0
    code = 0
    for line in source.splitlines():
        stripped = line.strip()
        if not stripped:
            continue
        if stripped.startswith(tuple(prefixes)):
            comments += 1
        else:
            code += 1
    return comments, code


def density_report(path, source):
    """A line naming the file, or empty when its comments are within the limit."""
    comments, code = comment_and_code_line_counts(source)
    if code < DENSITY_MEANINGLESS_BELOW_CODE_LINES:
        return ""
    if comments <= code * COMMENT_DENSITY_LIMIT:
        return ""
    return DENSITY_REPORT.format(
        path=path,
        comments=comments,
        code=code,
        percent=100.0 * comments / code,
        limit=100.0 * COMMENT_DENSITY_LIMIT,
    )


def checked_files(paths):
    """The given paths the style rules actually cover."""
    return [path for path in paths if str(path).endswith(STYLE_SUFFIXES)]


def exit_status(reports):
    return 1 if reports else 0


def _project_files():
    listed = source_tree.listed_paths(PROJECT_ROOT)
    return [path for path in listed if source_tree.inside_indexed_directory(path)]


def main(argv, present=None):
    inspected = checked_files(argv or (_project_files() if present is None else present))
    reports = list(source_tree.inspects_nothing(inspected))
    for path in inspected:
        try:
            source = pathlib.Path(path).read_text(encoding="utf-8", errors="ignore")
        except OSError:
            continue
        report = density_report(path, source)
        if report:
            reports.append(report)

    for report in reports:
        print(f"  {report}")
    if not reports:
        print(f"comment density is within the limit across {len(inspected)} file(s)")
    return exit_status(reports)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
