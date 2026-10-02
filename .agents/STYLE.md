
- Extract static utility functions where possible.
- Follow DRY (Don't Repeat Yourself) principles.
- Avoid "Magic numbers" in code; keep such numbers as tuneable parameters/vars at the top of the file.
- Keep functions concise.
- Code should be as self-documenting as possible. Use descriptive names without being too verbose.
- Avoid writing comments unless the logic is non-obvious. When you're tempted to write a comment
  explaining what a block does or why, look first for a small, well-named function or variable
  that could carry that meaning instead — restructure the code rather than documenting it. A file
  where comments outnumber the code they describe needs better decomposition, not just shorter
  prose. Only keep a comment when the reasoning genuinely can't be expressed through naming or
  structure (an external spec reference, a truly non-obvious numeric constant).

## Comments and naming: do's and don'ts

- **Push "why" into names, not header comments.** If you need a comment to explain why a value is
  safe or a design choice was made, first try to make the code state that fact structurally — a
  named constant, an assertion, or a function name. Only fall back to a comment for the part that
  truly can't be expressed in code.
- **Never comment on what the next line obviously does.** A comment reading "if the pool is
  positive" above `if remaining_chance > 0` adds nothing; don't write it.
- **Comment at decision points, not as summaries.** Only comment where a reader could reasonably
  make a wrong assumption, or where a design tradeoff isn't visible from the code itself (e.g.
  "we intentionally exclude 0 and 100 here because X breaks otherwise"). Don't summarize what a
  function does above the function — the signature and body should already do that.
- **Names must carry context on their own.** Do not lean on the file or module name to supply the
  meaning a function/variable name is missing. `count`, `pool`, and `triggers` read fine only
  because they sit inside the file they sit in; if pasted elsewhere they'd say nothing. Prefer
  `trigger_count`, `remaining_chance` — names specific enough to be understood out of context.
- **Order for readability, not just for the compiler.** Prefer defining the primary/public
  function first and any supporting helper below it, since a reader wants the entry point before
  the details. Where the language forces a helper to be declared before its use, use whatever
  forward declaration it offers rather than reordering for the compiler's sake. If a helper is
  only one line, prefer inlining it over inventing a name for it.
- **`.agents/tools/style_check.py` measures the one part of this that is mechanical**: the ratio
  of whole-line comments to code. It fails a file whose comments pass 15% of its code lines,
  ignoring files too short for the ratio to mean anything. Passing it is not the same as
  following the rules above; failing it always means one of them was broken.

## Testing

- **Don't assert the value of a constant.** A test like `assert_equal(CARD_HEIGHT, 64)` breaks the
  moment the constant is tuned and proves nothing about behavior. Assert derived, observable
  behavior instead — the layout a size produces, the outcome a threshold gates — so tuning a
  number doesn't require also updating the test that pins it.
- **This applies to authored content and configuration just as much as to code constants.** A
  tuning value in a data file is a dial, and a test that repeats its value fails the next time it
  is tuned while catching no real defect. Feed the definition through the system that consumes it
  and assert what the content makes the software *do*: that a higher setting produces a faster
  result than a lower one, that an output stays inside its stated bounds.
- **Prefer relational and shape assertions over exact ones.** "This is greater than that", "this
  stays between its endpoints", "every entry resolves to a real id" survive tuning; an equality
  against a tuned literal does not. Reserve exact equality for values the test itself supplies,
  for identity (ids, names, ordering), and for arithmetic with a single correct answer.
- **A test that has to be edited whenever a number is tuned is the bug.** When a tuning change
  turns a test red, do not update the literal — replace the assertion with the behavior the
  number was standing in for.
- **Build the objects a test needs through a shared fixture, not by hand.** When every test
  constructs its subject itself, a system that starts reading a new field sends every test file
  back for repairs. One fixture that produces what production produces costs far less.
- **Compare floats through one shared assertion**, not a hand-rolled absolute-difference check:
  one place decides how close is close enough, and a failure reports the values rather than just
  `false`.
- **State a result as a relation, not as a coordinate.** An assertion that says what the behavior
  is actually about survives a change to the representation underneath it; one that pins
  arithmetic derived from the old representation does not.
- **Enforce the rules of this section in a test that reads the test sources.** Adding a rule to
  such a test is cheaper than repeating a review comment, and it is the only version of these
  rules that cannot be forgotten.

# One reason to change, one place to change it

A change should touch as few files as possible. When you add something, count the files a reviewer
would have to open to see the whole change — if that number grows with every future addition of the
same kind, the abstraction is wrong and fixing it is part of the task, not a follow-up.

- **Declare a cross-cutting fact once and derive every use of it.** When a set of related flags,
  kinds or capabilities exists, it should exist as one table, with the storage layout, the
  serialized form and every behavioral branch derived from it. Adding a member is then one line.

  *Don't:* add the new member to each consumer's field list, then to the snapshot type, then to
  the copy function, then as a branch in the caller. That is the same fact restated in five
  files, and the sixth member will forget one of them.

- **New content is a data entry, never a new branch in a system.** If adding a variant requires
  editing a system, the system's abstraction is wrong — fix the abstraction.

- **Wiring belongs in a registry, not spread through the caller.** Keep a subsystem's hookups
  together in one place, so adding a variant touches its own module and the registry — not a
  dozen scattered `if kind == ...` sites throughout the caller.

- **Put the knowledge next to the thing it describes.** A variant's tuning and behavior belong in
  that variant's module or data entry, not in a shared table every variant has to be listed in. A
  shared table is only right when the value genuinely is shared — one rule applied to all of them,
  rather than per-variant tuning gathered in one file for convenience.

- **Prefer widening an existing seam to adding a parallel one.** If a new case almost fits an
  existing abstraction, extend that abstraction so the new case flows through it. Two
  near-identical paths that must be kept in step are worse than one path with a parameter.

# Architecture invariants

Project-wide rules. Breaking one is a design change, not an implementation detail — raise it
rather than working around it.

- **Authoritative simulation is server-side.** `SmokeController` advances parcels and owns their
  mutable state. The client receives replicas and simulates only visual particles. A render path
  that mutates authoritative state desynchronizes clients. Canonical file:
  `RealSmoke/src/Server/Simulation/SmokeController.cs`.

- **The parcel authority owns the live parcel budget.** Emitters and pumps use `SmokeController`
  to create or move parcels; `SmokeParcelAuthority` enforces capacity. Bypassing that boundary
  would lose the cap and spatial-index consistency. Canonical files:
  `RealSmoke/src/Server/Simulation/SmokeController.cs` and
  `RealSmoke/src/Server/Simulation/SmokeParcelAuthority.cs`.

- **Source placement follows runtime ownership.** `Server/` contains authoritative behavior,
  `Client/` contains visual behavior, and `Shared/` contains common or mixed-side files. Keep
  mixed-side `ModSystem.cs` at the source root. A new gas type does not need a speculative
  directory until a second concrete implementation exists.

- **Vanilla blocks are modified by JSON patch, never by editing behavior into C#.** Everything
  this mod attaches to a vanilla block — emitters, pumps, asphyxiation, porosity tags, the
  removal of vanilla's own smoke — lives in `RealSmoke/assets/realsmoke/patches/`. Harmony is the
  exception granted only where vanilla emits from compiled code with no JSON to patch, which is
  why there are exactly two transpilers. Adding a third is a signal to look for the patch point
  first.

- **A name that crosses into JSON is load-bearing and the compiler will not check it.** The
  behavior class names registered in `RealSmoke/src/ModSystem.cs`, and the vanilla
  member names resolved by `ReflectionHelper` from `properties` blocks, are matched by string at
  world load. Renaming one is a two-file change; get it wrong and the mod loads silently doing
  nothing rather than failing the build.

- **Porosity is a block tag, not a list in code.** `RealSmoke/assets/realsmoke/patches/tag-porous.json`
  decides which blocks smoke can seep through, and `RSCollisionTester` in
  `RealSmoke/src/Server/Simulation/CollisionDetection.cs` is the fork of the engine tester that reads those
  tags. Hard-coding a block name into the collision path puts the same fact in two places and
  makes the tag file a lie.

- **The server config is authoritative; client settings are visual preferences.** Server values are
  mirrored into world config so the client reads the server's numbers rather than its own. The
  exceptions are `ClientSmokeThickness` and `SquareSmokeParticles`, which change only local
  visuals. A client-owned setting must not alter authoritative simulation; new preferences need
  their reason stated in PLAN.md. Canonical files: `RealSmoke/src/Shared/Config/ConfigManager.cs` and
  `RealSmoke/src/Client/Config/ClientConfigManager.cs`.

- **Disabling the mod is a runtime gate, not an unregistration.** `/realsmoke disable` flips
  `RealSmokeConfig.Instance.Enabled`, and each behavior checks it and returns early; nothing is
  unpatched or unregistered. A behavior that skips that check keeps running for a server that
  has asked it to stop.
