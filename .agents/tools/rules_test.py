"""Tests for the standing-rule files and the formats they are rendered into."""

import unittest

import rules


RULE = """\
---
summary: Write the failing test first.
always_apply: true
---

# Test-driven development

Add the failing test and watch it fail, then write the code that passes it.

## Scope this to the project

Edit this before relying on it.
"""


class ParseTest(unittest.TestCase):
    def test_reads_the_title_from_the_heading(self):
        self.assertEqual(rules.parse(RULE).title, "Test-driven development")

    def test_reads_the_one_line_summary(self):
        self.assertEqual(rules.parse(RULE).summary, "Write the failing test first.")

    def test_reads_whether_the_rule_applies_to_every_task(self):
        self.assertTrue(rules.parse(RULE).always_apply)

    def test_treats_a_rule_as_situational_unless_it_says_otherwise(self):
        without = RULE.replace("always_apply: true\n", "")
        self.assertFalse(rules.parse(without).always_apply)

    def test_keeps_the_body_whole_including_later_headings(self):
        body = rules.parse(RULE).body
        self.assertIn("## Scope this to the project", body)
        self.assertNotIn("summary:", body)

    def test_leaves_the_title_out_of_the_body(self):
        self.assertNotIn("# Test-driven development", rules.parse(RULE).body)


class ProblemsTest(unittest.TestCase):
    def test_reports_a_rule_that_never_says_what_it_is_about(self):
        self.assertNotEqual(rules.problems("nameless", RULE.replace("# Test-driven development", "")), [])

    def test_reports_a_rule_with_no_summary_to_index_it_by(self):
        self.assertNotEqual(
            rules.problems("x", RULE.replace("summary: Write the failing test first.\n", "")), []
        )

    def test_reports_a_summary_that_ran_on_into_a_paragraph(self):
        wordy = RULE.replace("Write the failing test first.", "A " + "very " * 40 + "long one.")
        self.assertNotEqual(rules.problems("x", wordy), [])

    def test_accepts_a_well_formed_rule(self):
        self.assertEqual(rules.problems("tdd", RULE), [])


class ShippedRulesTest(unittest.TestCase):
    """Every rule the scaffold ships must be renderable into any agent's format."""

    def test_the_directory_holds_at_least_one_rule(self):
        self.assertNotEqual(rules.load_all(), [])

    def test_every_shipped_rule_is_well_formed(self):
        self.assertEqual(rules.check_project(), [])


if __name__ == "__main__":
    unittest.main()
