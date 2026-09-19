"""Tests for the design document's implemented/planned markers.

SETUP.md describes the live class to add back once the destination project has a
real PLAN.md, so that an unmarked section fails the suite.
"""

import unittest

import plan_check


DOCUMENT = """\
# A project

## 1. Vision

Prose with no status of its own.

### Theme

**Status:** implemented

Words.

### Appearance

**Status:** partial — the export pass is not built.

More words.

### Someday

**Status:** planned

Words.
"""


class SectionsTest(unittest.TestCase):
    def test_reads_every_heading_that_needs_a_status(self):
        self.assertEqual(
            [section.heading for section in plan_check.sections(DOCUMENT)],
            ["## 1. Vision", "### Theme", "### Appearance", "### Someday"],
        )

    def test_reads_the_status_a_section_declares(self):
        found = {section.heading: section.status for section in plan_check.sections(DOCUMENT)}
        self.assertEqual(found["### Theme"], "implemented")
        self.assertEqual(found["### Appearance"], "partial")
        self.assertEqual(found["### Someday"], "planned")

    def test_reports_no_status_for_a_section_that_declares_none(self):
        found = {section.heading: section.status for section in plan_check.sections(DOCUMENT)}
        self.assertIsNone(found["## 1. Vision"])

    def test_ignores_the_document_title(self):
        self.assertNotIn("# A project", [s.heading for s in plan_check.sections(DOCUMENT)])

    def test_ignores_a_heading_deeper_than_a_section(self):
        deeper = DOCUMENT + "\n#### A sub-heading\n\nWords.\n"
        self.assertNotIn("#### A sub-heading", [s.heading for s in plan_check.sections(deeper)])

    def test_only_reads_a_status_before_the_next_heading(self):
        leaky = "## One\n\nWords.\n\n## Two\n\n**Status:** implemented\n"
        found = {section.heading: section.status for section in plan_check.sections(leaky)}
        self.assertIsNone(found["## One"])


class ProblemsTest(unittest.TestCase):
    def test_accepts_a_document_where_every_section_declares_one(self):
        self.assertEqual(plan_check.problems(plan_check.sections(DOCUMENT)[1:]), [])

    def test_reports_a_section_with_no_status_at_all(self):
        problems = plan_check.problems(plan_check.sections(DOCUMENT))
        self.assertEqual(len(problems), 1)
        self.assertIn("## 1. Vision", problems[0])

    def test_reports_a_status_that_is_not_one_of_the_four(self):
        odd = "## One\n\n**Status:** mostly done\n"
        self.assertIn("mostly done", plan_check.problems(plan_check.sections(odd))[0])

    def test_accepts_a_section_that_describes_no_feature(self):
        framing = "## Open questions\n\n**Status:** reference\n"
        self.assertEqual(plan_check.problems(plan_check.sections(framing)), [])

    def test_requires_a_partial_section_to_say_what_is_missing(self):
        bare = "## One\n\n**Status:** partial\n"
        self.assertIn("what is missing", plan_check.problems(plan_check.sections(bare))[0])

    def test_accepts_a_partial_section_that_explains_itself(self):
        explained = "## One\n\n**Status:** partial — the importer is not built.\n"
        self.assertEqual(plan_check.problems(plan_check.sections(explained)), [])


class TemplateTest(unittest.TestCase):
    """RealSmoke's own PLAN.md must pass the check, so a section that stops saying
    whether it is built fails the suite."""

    def test_the_shipped_template_declares_a_status_everywhere(self):
        problems = plan_check.check_project()
        self.assertEqual(problems, [], "\n".join(["PLAN.md template:", *problems]))


if __name__ == "__main__":
    unittest.main()
