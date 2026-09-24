"""Tests for the one place that decides which files belong to this project.

Three tools used to answer that question separately and disagreed about it: one
matched only the first path segment while the others walked the value as a real
path, so a nested directory half-worked and a misconfiguration looked like a
clean run. It is answered here once.
"""

import pathlib
import subprocess
import tempfile
import unittest

import source_tree


class InsideIndexedDirectoryTest(unittest.TestCase):
    def test_matches_a_file_directly_inside_one(self):
        self.assertTrue(source_tree.inside_indexed_directory("src/grid.py", ("src",)))

    def test_matches_a_file_nested_several_levels_down(self):
        self.assertTrue(source_tree.inside_indexed_directory("src/core/hash/grid.py", ("src",)))

    def test_matches_a_file_under_a_directory_named_by_a_nested_path(self):
        self.assertTrue(source_tree.inside_indexed_directory("Mod/src/Grid.cs", ("Mod/src",)))

    def test_rejects_a_sibling_whose_name_merely_starts_the_same(self):
        self.assertFalse(source_tree.inside_indexed_directory("srcgen/grid.py", ("src",)))

    def test_rejects_a_file_outside_every_indexed_directory(self):
        self.assertFalse(source_tree.inside_indexed_directory("tests/grid_test.py", ("src",)))

    def test_matches_a_file_under_any_one_of_several(self):
        self.assertTrue(source_tree.inside_indexed_directory("tools/build.py", ("src", "tools")))


class SourceFilesTest(unittest.TestCase):
    def test_keeps_the_files_the_index_is_responsible_for(self):
        listed = ["src/core/grid.py", "src/nova.py"]
        self.assertEqual(source_tree.source_files(listed, ("src",), (".py",)), listed)

    def test_drops_a_file_outside_the_indexed_directories(self):
        self.assertEqual(source_tree.source_files(["tests/grid_test.py"], ("src",), (".py",)), [])

    def test_drops_a_file_whose_suffix_is_not_source(self):
        self.assertEqual(source_tree.source_files(["src/config.json"], ("src",), (".py",)), [])

    def test_keeps_a_file_under_a_nested_indexed_directory(self):
        listed = ["Mod/src/Grid.cs"]
        self.assertEqual(source_tree.source_files(listed, ("Mod/src",), (".cs",)), listed)


class GitListingTest(unittest.TestCase):
    """What the index holds itself responsible for: everything but ignored files."""

    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        root = pathlib.Path(self.directory.name)
        subprocess.run(["git", "init", "-q"], cwd=root, check=True)
        (root / ".gitignore").write_text("generated.py\n")
        (root / "committed.py").write_text("x = 1\n")
        (root / "brand_new.py").write_text("y = 2\n")
        (root / "generated.py").write_text("z = 3\n")
        subprocess.run(["git", "add", "committed.py", ".gitignore"], cwd=root, check=True)
        self.root = root

    def tearDown(self):
        self.directory.cleanup()

    def test_lists_a_committed_file(self):
        self.assertIn("committed.py", source_tree.listed_paths(self.root))

    def test_lists_a_file_that_has_never_been_staged(self):
        self.assertIn("brand_new.py", source_tree.listed_paths(self.root))

    def test_leaves_out_a_file_the_project_ignores(self):
        self.assertNotIn("generated.py", source_tree.listed_paths(self.root))

    def test_lists_each_path_once(self):
        listed = source_tree.listed_paths(self.root)
        self.assertEqual(len(listed), len(set(listed)))

    def test_leaves_out_a_staged_file_deleted_from_the_worktree(self):
        deleted = self.root / "deleted.py"
        deleted.write_text("gone = True\n")
        subprocess.run(["git", "add", "deleted.py"], cwd=self.root, check=True)
        deleted.unlink()

        self.assertNotIn("deleted.py", source_tree.listed_paths(self.root))


class RequireConfiguredTest(unittest.TestCase):
    """A check that silently covers nothing is worse than no check at all."""

    def test_refuses_to_run_while_the_conventions_are_still_placeholders(self):
        with self.assertRaises(SystemExit) as refused:
            source_tree.require_configured(configured=False)
        self.assertIn("project_conventions.py", str(refused.exception))

    def test_runs_once_the_project_has_filled_the_conventions_in(self):
        self.assertIsNone(source_tree.require_configured(configured=True))


class InspectsNothingTest(unittest.TestCase):
    def test_reports_a_configuration_that_matched_no_file_at_all(self):
        self.assertNotEqual(source_tree.inspects_nothing([]), [])

    def test_names_the_settings_to_look_at(self):
        self.assertIn("INDEXED_DIRECTORIES", source_tree.inspects_nothing([])[0])

    def test_stays_quiet_when_at_least_one_file_matched(self):
        self.assertEqual(source_tree.inspects_nothing(["src/grid.py"]), [])


if __name__ == "__main__":
    unittest.main()
