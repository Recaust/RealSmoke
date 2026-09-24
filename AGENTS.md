# AGENTS.md

Instructions for any coding agent working in this repository. `AGENTS.md` is read by agents
generally; if a particular tool looks for its own filename instead, point that file here rather
than copying these rules into it, so there is one version to keep true.

RealSmoke is a Vintage Story 1.22 mod that replaces the game's decorative smoke particles with a
simulated gas: smoke is a server-side entity that rises, spreads, seeps through porous blocks,
pools under ceilings, vents through chimneys and chokes players who stand in it.

## Code style

The full rules are in [.agents/STYLE.md](.agents/STYLE.md). They are restated here because they
must be applied without being looked up:

- Code should be as self-documenting as possible; comments are for reasoning that genuinely
  cannot be expressed in a name or a structure.
- Never comment what the next line obviously does, and never summarise a function above it.
- Names must read correctly out of context — prefer `trigger_count` to `count`.
- No magic numbers: hoist tuneable values to named constants at the top of the file.
- Extract shared logic rather than repeating it; keep functions short.
- Define the public function before the helpers it uses.

`python3 .agents/tools/style_check.py`, run from the repository root, fails a file whose
whole-line comments have passed 15% of its code lines.

## Workflow

**Test-driven development, within the scope set below.** Write the failing test first and run it
to watch it fail (red), write the smallest implementation that makes it pass (green), then clean
up while keeping it passing (refactor). Do not write the implementation first and backfill tests.

**What that means here.** Nearly every type in `RealSmoke/src/` derives from a Vintage Story
engine type — block entities, entity behaviours, renderers — and cannot be constructed without a
running world, so "always write the test first" would be a rule abandoned on the first task. The
honest scoping:

- The Python tooling under `.agents/tools/` is written test-first, without exception. It is plain
  code with no engine dependency, and it already has a suite to add to.
- Pure logic in the mod — arithmetic, thresholds, search and selection — is factored out of the
  engine-bound class into a static method or a plain type so that it *can* be tested, and is then
  tested. `GasUtils` and `SmokeUtils` are where that logic already lives; prefer adding to them
  over adding a private method to a block entity.
- Code that genuinely cannot run outside the game is written without a test, and the change
  description says so plainly rather than implying the whole change is covered.
- `RealSmoke.Tests/` is where the mod's own tests live. It covers what runs without a world;
  see PLAN.md 3.5 for what is deliberately out of reach.

Where code genuinely cannot be unit tested, factor the pure logic out so that as much of it as
possible stays testable, and say plainly which parts went untested rather than implying the whole
change is covered.

**Test behaviour and crash conditions, not constants.** A test asserting that a default is 0.75
proves only that the number was typed twice, and it fails on every deliberate retune. Test what
the code does, and test the inputs that would make it divide by zero, produce `NaN`, or hand the
renderer a value outside the range it assumes.

**Every test lives in the repository and runs from one command.** A test that exists only in a
scratch file, or that someone has to drive by hand step by step, is not a test. It must be a
committed file that the project's runner picks up, and it must run to completion on its own and
report a pass or a fail.

**Raise a concern before acting on the request, not in the summary afterwards.** If the task as
specified looks wrong, say so in a sentence or two first, then proceed. A concern raised after
the work is done costs the user a second round of work.

**Do structural work now.** Prefer fixing an abstraction, a layering violation or a performance
problem at the point it is noticed over filing it as a follow-up. Deferred structural work
compounds, and the cheapest moment to do it is the moment the code is already open.

**Enforce a standing rule mechanically.** When a rule turns out to matter, prefer adding a check
that fails the suite over writing another paragraph into this file. A rule a person has to
remember to read is a rule that will be broken.

**State the directory every command is run from.** Every command written into documentation says
where it runs, because a command that works from the repository root and silently does the wrong
thing elsewhere is worse than no command at all.

The rules in this Workflow section are also in [.agents/rules/](.agents/rules/), one plain
markdown file each, with the reasoning behind them and any scoping this project has applied.
Those files are canonical. An assistant that keeps its own persistent-rule store has a copy of
them, transcribed once; changing a rule here means updating that copy deliberately, since no
script does it.

## Keeping the documents true

- [.agents/INDEX.md](.agents/INDEX.md) answers *where a feature lives*. A change that adds a
  module, adds or renames a file an existing entry points at, or changes what a documented
  feature does (not just how) needs an INDEX.md edit before the task is done.
- [.agents/PLAN.md](.agents/PLAN.md) answers *why it works this way*, and every section declares
  whether it is `implemented`, `partial`, `planned` or `reference`. Change a section's status in
  the same change that makes it true.
- Both are enforced by the test suite, so a stale document is a failing build rather than a
  reviewer's job to notice.

## Tools

Run each from the repository root:

| Command | Answers |
| --- | --- |
| `python3 .agents/tools/symbols.py NAME` | where a name is defined and who calls it |
| `python3 .agents/tools/symbols.py --outline FILE` | what one file declares, without opening it |
| `python3 .agents/tools/index_check.py` | is INDEX.md still true of the tree |
| `python3 .agents/tools/plan_check.py` | does every PLAN.md section say whether it is built |
| `python3 .agents/tools/style_check.py` | has any file's comment density run away |
| `python3 .agents/tools/rules.py` | what standing rules this project has |
| `python3 .agents/tools/check.py` | all of the above at once, non-zero if any failed |

Everything project-specific those tools rely on lives in
[.agents/tools/project_conventions.py](.agents/tools/project_conventions.py). They refuse to run
while its `CONFIGURED` flag is `False`, and report a failure rather than a pass when their
settings match no files at all — a check that inspects nothing is worse than no check.

## Project structure

- `RealSmoke/src/Gas/` — anything true of gas in general: the entity base, physics, collision,
  pooling, the pump.
- `RealSmoke/src/Gas/Smoke/` — anything true only of smoke: the entity, emitters, venting,
  particles, the Harmony patches that suppress vanilla smoke.
- `RealSmoke/src/Config/` — mod-wide settings read from a file on disk. Not to be confused with
  per-block configuration, which is JSON compiled by `SmokeConfigTranslator.cs` and lives with
  the smoke code.
- `RealSmoke/assets/realsmoke/` — every asset. `patches/` is the one that matters: it holds every
  point at which this mod touches a vanilla block.
- `RealSmoke.Tests/` — the mod's own tests, one file per area of behaviour.
- `CakeBuild/` — the build.

The rule for a new file: if a second gas would need it, it goes in `Gas/`; if only smoke would,
`Gas/Smoke/`. When in doubt choose `Gas/Smoke/` — generalizing a specific thing later is easier
than discovering a smoke assumption baked into a general one. A change to a vanilla block is a
JSON patch, not a new C# file; see the architecture invariants in
[.agents/STYLE.md](.agents/STYLE.md).

## Testing

From the repository root:

```
./build.sh                 # Linux and macOS
.\build.ps1                # Windows
```

runs everything: the agent documentation checks, JSON asset validation, the mod build, the C#
tests, and packaging into `Releases/`. The checks run first, so a stale INDEX.md fails the build
before anything is compiled, and a failing test stops the release from being packaged.

To run only the checks, which is what you want while editing documents:

```
python3 -m unittest discover -s .agents/tools -t .agents/tools -p '*_test.py'
```

also from the repository root, with `py -3` in place of `python3` on Windows. The build resolves
the interpreter itself and tries all three names, so `./build.sh` needs no change per platform;
it fails loudly if no Python is found, rather than skipping the checks. `--skipAgentChecks=true`
turns them off deliberately.

Test files are discovered by the `*_test.py` suffix in `.agents/tools/` and need no registering.
There is deliberately no `__init__.py` there; the `-t` flag puts the directory on `sys.path` so
the tests can `import index_check` directly. Two of those tests are live checks against this
repository rather than fixtures — `ProjectIndexTest` in `index_check_test.py` and `TemplateTest`
in `plan_check_test.py` — which is what makes a stale document a failing build.

To run only the mod's own tests, also from the repository root:

```
dotnet test RealSmoke.Tests/RealSmoke.Tests.csproj
```

`VINTAGE_STORY` must be exported first, as it must be to build the mod at all; the test project
fails with that as its error message otherwise. `--skipTests=true` turns the test run off in
`./build.sh`.

In Codex's filesystem sandbox, `dotnet test` needs escalated permission on its first invocation:
the VSTest host opens a local loopback socket and the sandbox rejects it. Request escalation for the
test command directly; do not first run it unsandboxed and report the expected socket failure.

**The C# tests cover only what runs without a world.** Thermodynamics, content mixing, the reuse
pool, drag, block-side selection, the vented-fuel formula and the particle descriptions are
tested. Everything reached through `OnGameTick` — chunk lookup, block accessors, climate, the
Harmony patches — is not, and is still verified by running the game. Do not report a change to
that code as tested.
