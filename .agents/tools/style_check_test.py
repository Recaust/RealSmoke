"""Tests for the comment-density check.

The fixtures are built from `project_conventions.COMMENT_PREFIXES` and
`STYLE_SUFFIXES` rather than from a hard-coded `#` and `.py`, so that adapting
the scaffold to another language does not silently leave this file testing a
language the project no longer writes.
"""

import contextlib
import io
import pathlib
import tempfile
import unittest

import style_check
from project_conventions import COMMENT_PREFIXES, STYLE_SUFFIXES

PREFIX = COMMENT_PREFIXES[0]
SUFFIX = STYLE_SUFFIXES[0]
STYLED = f"RealSmoke/src/Gas/Smoke/EntitySmoke{SUFFIX}"
UNSTYLED = ["readme.md", "RealSmoke/assets/realsmoke/lang/en.json"]


def source(code_lines, comment_lines, prefix=PREFIX):
    lines = [f"{prefix} explanation {number}" for number in range(comment_lines)]
    lines += [f"var value_{number} = {number};" for number in range(code_lines)]
    return "\n".join(lines) + "\n"


class LineCountsTest(unittest.TestCase):
    def test_counts_a_comment_line_and_a_code_line_apart(self):
        self.assertEqual(style_check.comment_and_code_line_counts(source(3, 2)), (2, 3))

    def test_ignores_blank_lines_entirely(self):
        text = f"\n\n{PREFIX} a\n\nvar x = 1;\n"
        self.assertEqual(style_check.comment_and_code_line_counts(text), (1, 1))

    def test_counts_a_trailing_comment_as_code_because_the_line_does_something(self):
        self.assertEqual(
            style_check.comment_and_code_line_counts(f"var x = 1;  {PREFIX} why\n"), (0, 1)
        )

    def test_recognises_the_comment_token_the_project_configured(self):
        lua = "-- explanation\nlocal x = 1\n"
        self.assertEqual(style_check.comment_and_code_line_counts(lua, prefixes=("--",)), (1, 1))


class DensityReportTest(unittest.TestCase):
    def test_reports_a_file_whose_comments_outgrew_the_limit(self):
        report = style_check.density_report(STYLED, source(100, 30))
        self.assertIn(STYLED, report)
        self.assertIn("30", report)

    def test_stays_quiet_when_the_comments_are_within_the_limit(self):
        self.assertEqual(style_check.density_report(STYLED, source(100, 10)), "")

    def test_stays_quiet_about_a_short_file_where_the_ratio_means_nothing(self):
        dense_but_tiny = source(10, 9)
        self.assertEqual(style_check.density_report(STYLED, dense_but_tiny), "")

    def test_treats_the_limit_itself_as_acceptable(self):
        exactly_at_the_limit = source(100, 15)
        self.assertEqual(style_check.density_report(STYLED, exactly_at_the_limit), "")


class CheckedFilesTest(unittest.TestCase):
    def test_keeps_a_file_whose_suffix_the_project_styles(self):
        self.assertEqual(style_check.checked_files([STYLED]), [STYLED])

    def test_drops_a_file_the_style_rules_do_not_cover(self):
        self.assertEqual(style_check.checked_files(UNSTYLED), [])


def quietly(*arguments, **keywords):
    """`style_check.main`, without its report landing in the test runner's output.

    The report is the point of the command and noise in a suite, where a passing
    run that prints a complaint reads like a failing one."""
    with contextlib.redirect_stdout(io.StringIO()):
        return style_check.main(*arguments, **keywords)


class InspectsNothingTest(unittest.TestCase):
    """A style check that read no files passes for the wrong reason."""

    def test_fails_when_the_configured_suffixes_matched_no_file(self):
        self.assertEqual(quietly([], present=[]), 1)

    def test_fails_when_every_candidate_was_filtered_out_by_suffix(self):
        self.assertEqual(quietly([], present=UNSTYLED), 1)

    def test_succeeds_when_it_actually_read_something_clean(self):
        with tempfile.TemporaryDirectory() as directory:
            clean = pathlib.Path(directory) / f"Clean{SUFFIX}"
            clean.write_text(source(20, 1))
            self.assertEqual(quietly([], present=[str(clean)]), 0)


class ExitStatusTest(unittest.TestCase):
    def test_succeeds_when_nothing_is_reported(self):
        self.assertEqual(style_check.exit_status([]), 0)

    def test_fails_when_a_file_was_reported(self):
        self.assertEqual(style_check.exit_status([f"{STYLED} is 30 to 100"]), 1)


if __name__ == "__main__":
    unittest.main()
