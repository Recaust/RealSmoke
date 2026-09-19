"""Tests for the entry point that runs every check in one command."""

import unittest

import check


class ExitStatusTest(unittest.TestCase):
    def test_succeeds_when_every_check_passed(self):
        self.assertEqual(check.exit_status([("index", 0), ("plan", 0)]), 0)

    def test_fails_when_any_check_failed(self):
        self.assertEqual(check.exit_status([("index", 0), ("plan", 1)]), 1)

    def test_fails_on_an_empty_run_rather_than_reporting_success(self):
        self.assertEqual(check.exit_status([]), 1)


class SummaryTest(unittest.TestCase):
    def test_names_each_check_that_failed(self):
        summary = check.summary([("index", 1), ("plan", 0), ("style", 1)])
        self.assertIn("index", summary)
        self.assertIn("style", summary)

    def test_says_so_plainly_when_everything_passed(self):
        self.assertIn("passed", check.summary([("index", 0)]))


if __name__ == "__main__":
    unittest.main()
