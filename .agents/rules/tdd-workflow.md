---
summary: Test-driven development is required for the Python tooling and for logic that can be lifted out of engine types; the rest of this mod is verified by running the game.
always_apply: true
---

# Test-driven development is the required workflow

Work on this project follows test-driven development wherever a test is possible: write the test
first, and only then the implementation that makes it pass. This is the "red, green, refactor"
cycle. What "wherever possible" means in RealSmoke is scoped below, and the scope is narrow — read
it before assuming the rule applies to the file you are editing.

In practice this means: add the failing test and observe it fail (red), write the minimum
implementation to make it pass (green), then clean up the implementation while keeping the tests
passing (refactor). Do not write implementation code first and backfill tests afterwards, and do
not skip the step of actually running the test in its failing state — seeing it fail is what
proves the test is meaningful.

## What this means in RealSmoke

RealSmoke is a Vintage Story mod. Nearly every type in `RealSmoke/src/` derives from a game engine
type — block entities, entity behaviours, renderers — and cannot be constructed without a running
world. There is no C# test project, and the mod's own code is verified by running the game.

The rule therefore applies in three degrees:

- **The Python tooling under `.agents/tools/` is written test-first, without exception.** It is
  plain code with an existing suite, run by
  `python3 -m unittest discover -s .agents/tools -t .agents/tools -p '*_test.py'` from the
  repository root. There is no excuse available here.
- **Pure logic in the mod is factored out so that it can be tested, and then is.** Arithmetic,
  thresholds, search and selection belong in a static helper — `GasUtils`, `SmokeUtils` — rather
  than as a private method on a block entity. Choosing the testable shape is the part of this rule
  that survives into engine-bound code.
- **Code that genuinely cannot run outside the game is written without a test, and the change
  description says so.** Say which parts went untested rather than implying the whole change is
  covered.

Adding a C# test project would move the second bullet from aspiration to practice, and is the
highest-value structural change available in this repository. Until it exists, do not report a C#
change as tested.
