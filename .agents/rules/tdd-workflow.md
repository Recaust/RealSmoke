---
summary: Test-driven development is required for the Python tooling and for logic liftable out of engine types; test behaviour and crash conditions, never constants.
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
world. `RealSmoke.Tests/` covers what survives outside a world; everything reached through
`OnGameTick` is still verified by running the game.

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

Run the C# tests with `dotnet test RealSmoke.Tests/RealSmoke.Tests.csproj` from the repository
root, with `VINTAGE_STORY` exported as the mod build already requires. `./build.sh` runs them too.
In Codex's filesystem sandbox, request escalation for this command immediately: VSTest opens a
local loopback socket, which the sandbox otherwise rejects.

## What is worth a test

Test behaviour, and test the conditions under which the code would crash or produce a value the
rest of the mod cannot use. Do not write a test that restates a constant: asserting that a
default is 0.75 tests nothing except that the line was typed twice, and it fails on every
deliberate retune. A test earns its place when it would catch a real defect.

The crash conditions this codebase actually produces are worth naming, because they recur:
division by a quantity that can be zero, `NaN` reaching a value the renderer or physics consumes,
a value escaping the range its consumer assumes, and reflection into engine internals that a game
update can remove. Each of those has already happened here at least once.
