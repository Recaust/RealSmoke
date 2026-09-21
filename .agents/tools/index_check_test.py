"""Tests for the feature index's freshness check.

The fixtures are written in this project's own shape -- C# under `RealSmoke/src`
and JSON assets beside it -- so that a failure here reads like a failure about
this repository rather than about the scaffold's Python placeholders. Once
INDEX.md is the project's own, add the live class described in SETUP.md step 8
so that a stale entry fails the suite.
"""

import unittest

import index_check
import project_conventions


REPO = [
    "RealSmoke/src/Gas/Smoke/EntitySmoke.cs",
    "RealSmoke/src/Gas/GasUtils.cs",
    "RealSmoke/src/Config/ConfigManager.cs",
    "RealSmoke/assets/realsmoke/patches/tag-porous.json",
]


class ReferencedPathsTest(unittest.TestCase):
    def test_reads_a_backticked_path_out_of_prose(self):
        text = "- **Smoke entity** — `RealSmoke/src/Gas/Smoke/EntitySmoke.cs`. PLAN.md 3.3."
        self.assertEqual(
            index_check.referenced_paths(text), ["RealSmoke/src/Gas/Smoke/EntitySmoke.cs"]
        )

    def test_reads_every_path_on_a_line_that_names_several(self):
        text = "`RealSmoke/src/Gas/GasUtils.cs` and `RealSmoke/src/Config/ConfigManager.cs`"
        self.assertEqual(
            index_check.referenced_paths(text),
            ["RealSmoke/src/Gas/GasUtils.cs", "RealSmoke/src/Config/ConfigManager.cs"],
        )

    def test_ignores_backticked_prose_that_is_not_a_path(self):
        text = "written through `WatchedAttributes.SetFloat` rather than a plain field"
        self.assertEqual(index_check.referenced_paths(text), [])

    def test_ignores_a_backticked_namespace(self):
        text = "the only file allowed to touch `Vintagestory.API.*`"
        self.assertEqual(index_check.referenced_paths(text), [])

    def test_strips_the_leading_dot_slash_of_a_command_line_path(self):
        self.assertEqual(index_check.referenced_paths("run it as `./build.sh`"), ["build.sh"])

    def test_ignores_a_markdown_link_to_a_sibling_document(self):
        self.assertEqual(index_check.referenced_paths("See [PLAN.md](PLAN.md) for why."), [])


class DanglingTest(unittest.TestCase):
    def test_accepts_a_reference_that_names_a_real_path(self):
        self.assertEqual(index_check.dangling(["RealSmoke/src/Gas/GasUtils.cs"], REPO), [])

    def test_reports_a_reference_to_a_file_that_has_moved_away(self):
        self.assertEqual(
            index_check.dangling(["RealSmoke/src/GasUtils.cs"], REPO),
            ["RealSmoke/src/GasUtils.cs"],
        )

    def test_accepts_a_bare_filename_used_as_shorthand_in_prose(self):
        self.assertEqual(index_check.dangling(["EntitySmoke.cs"], REPO), [])

    def test_reports_a_bare_filename_no_file_in_the_repository_carries(self):
        self.assertEqual(index_check.dangling(["EntitySteam.cs"], REPO), ["EntitySteam.cs"])

    def test_accepts_a_glob_that_still_matches_something(self):
        self.assertEqual(index_check.dangling(["RealSmoke/src/Gas/*.cs"], REPO), [])

    def test_accepts_a_glob_standing_in_for_a_pair_of_extensions(self):
        repo = REPO + [
            "RealSmoke/assets/realsmoke/shaders/disc.vsh",
            "RealSmoke/assets/realsmoke/shaders/disc.fsh",
        ]
        self.assertEqual(
            index_check.dangling(["RealSmoke/assets/realsmoke/shaders/disc.*"], repo), []
        )

    def test_reports_a_glob_left_matching_nothing(self):
        self.assertEqual(
            index_check.dangling(["RealSmoke/src/Gone/*.cs"], REPO), ["RealSmoke/src/Gone/*.cs"]
        )


class UnindexedTest(unittest.TestCase):
    def test_stays_quiet_about_a_file_the_index_names(self):
        self.assertEqual(
            index_check.unindexed(
                ["RealSmoke/src/Gas/GasUtils.cs"], ["RealSmoke/src/Gas/GasUtils.cs"], []
            ),
            [],
        )

    def test_counts_a_bare_filename_reference_as_indexing_that_file(self):
        self.assertEqual(
            index_check.unindexed(
                ["EntitySmoke.cs"], ["RealSmoke/src/Gas/Smoke/EntitySmoke.cs"], []
            ),
            [],
        )

    def test_counts_an_extension_glob_as_indexing_each_file_it_covers(self):
        self.assertEqual(
            index_check.unindexed(
                ["RealSmoke/assets/realsmoke/shaders/disc.*"],
                [
                    "RealSmoke/assets/realsmoke/shaders/disc.vsh",
                    "RealSmoke/assets/realsmoke/shaders/disc.fsh",
                ],
                [],
            ),
            [],
        )

    def test_reports_a_new_module_nobody_added_to_the_index(self):
        self.assertEqual(
            index_check.unindexed([], ["RealSmoke/src/Gas/GasUtils.cs"], []),
            ["RealSmoke/src/Gas/GasUtils.cs"],
        )

    def test_forgives_a_file_the_baseline_already_carries(self):
        self.assertEqual(
            index_check.unindexed(
                [], ["RealSmoke/src/Gas/GasUtils.cs"], ["RealSmoke/src/Gas/GasUtils.cs"]
            ),
            [],
        )

    def test_reports_the_one_new_file_beside_baselined_neighbours(self):
        self.assertEqual(index_check.unindexed([], REPO[:2], [REPO[0]]), [REPO[1]])


SOURCE = {
    "RealSmoke/src/Gas/Smoke/EntitySmoke.cs": "    public void SpawnSmokeParticles()\n",
    "RealSmoke/src/Gas/GasUtils.cs": "    public static float BuoyancyOf(float temperature)\n",
}


class ReferencedSymbolsTest(unittest.TestCase):
    def test_reads_a_backticked_function_name_out_of_prose(self):
        self.assertEqual(
            index_check.referenced_symbols("emitted through `SpawnSmokeParticles` each tick"),
            ["SpawnSmokeParticles"],
        )

    def test_reads_a_qualified_call(self):
        self.assertEqual(
            index_check.referenced_symbols("written through `GasUtils.BuoyancyOf`"),
            ["GasUtils.BuoyancyOf"],
        )

    def test_ignores_a_backticked_path(self):
        self.assertEqual(
            index_check.referenced_symbols("`RealSmoke/src/Gas/Smoke/EntitySmoke.cs`"), []
        )

    def test_ignores_backticked_prose_of_several_words(self):
        self.assertEqual(index_check.referenced_symbols("`smoke rises until it cools`"), [])


class StaleSymbolsTest(unittest.TestCase):
    def test_reports_a_name_no_source_file_defines_any_more(self):
        self.assertEqual(
            index_check.stale_symbols(["CollectMotes"], SOURCE, excused=()),
            ["CollectMotes"],
        )

    def test_accepts_a_name_some_source_file_still_carries(self):
        self.assertEqual(
            index_check.stale_symbols(["SpawnSmokeParticles"], SOURCE, excused=()), []
        )

    def test_matches_a_qualified_call_on_its_last_segment(self):
        self.assertEqual(
            index_check.stale_symbols(["GasUtils.BuoyancyOf"], SOURCE, excused=()), []
        )

    def test_excuses_a_name_for_a_feature_that_is_only_designed(self):
        self.assertEqual(
            index_check.stale_symbols(["SpiralDisc"], SOURCE, excused=("SpiralDisc",)), []
        )

    def test_reports_an_excused_name_that_the_code_has_since_grown(self):
        self.assertEqual(
            index_check.stale_symbols(
                ["SpawnSmokeParticles"], SOURCE, excused=("SpawnSmokeParticles",)
            ),
            [],
        )
        self.assertEqual(
            index_check.unneeded_excuses(SOURCE, excused=("SpawnSmokeParticles", "SpiralDisc")),
            ["SpawnSmokeParticles"],
        )


class SymbolSearchSuffixesTest(unittest.TestCase):
    """The shaders are the one place a name lives that no compiler checks.

    A GLSL function mirroring a C# one -- the occlusion bit assignment is the
    standing example -- can only be kept honest by the index naming both, which
    requires the shaders to be searched for identifiers like any other source.
    """

    def test_searches_the_shaders_for_the_names_the_index_mentions(self):
        self.assertIn(".vsh", project_conventions.SYMBOL_SEARCH_SUFFIXES)
        self.assertIn(".fsh", project_conventions.SYMBOL_SEARCH_SUFFIXES)


class ProjectIndexTest(unittest.TestCase):
    """The check applied to this repository, so a stale entry fails the suite."""

    def test_the_index_is_still_true_of_the_tree(self):
        report = index_check.check_project()
        self.assertEqual(report.dangling, [], "paths that no longer exist")
        self.assertEqual(report.unindexed, [], "in neither INDEX.md nor the baseline")
        self.assertEqual(report.stale_baseline, [], "rerun index_check.py --accept")
        self.assertEqual(report.stale_symbols, [], "names code that no longer exists")
        self.assertEqual(report.inspects_nothing, [], "this check covered no files")


if __name__ == "__main__":
    unittest.main()
