# RealSmoke

Design and architecture plan for RealSmoke, a Vintage Story mod that replaces the game's
decorative smoke particles with smoke that is simulated, moves through the world, and can be
vented, trapped or breathed.

This document is the source of truth for design intent and technical structure. Where it
conflicts with the code, one of the two is wrong, and they should be brought back into line
deliberately. For "where is X implemented," see [INDEX.md](INDEX.md) — this file is about design
intent and constraints, not file/line pointers.

---

Every `##` and `###` section below opens with a **Status:** line saying whether it is
`implemented`, `partial`, `planned`, or `reference` for a section that describes no feature at
all. A `partial` section names the part that is missing. This document describes the project as
intended, so without those markers a reader cannot tell a system that ships today from one that
exists only as an idea — and an agent reading it will write code against behaviour that has no
implementation, or rebuild something that is already there. `.agents/tools/plan_check.py` runs in
the test suite and fails when a section has no status, uses a word outside those four, or claims
`partial` without saying what is missing. Change a section's status in the same change that makes
it true.

> Provenance note: the sections marked `implemented` below were reconstructed by reading the
> code, not transcribed from an existing design document. They are accurate about what the code
> does; where they state *why*, a maintainer should confirm the reasoning is the real one. The
> spiral-particle section came from the repository's own design write-up and is the author's.

---

## 1. Vision

**Status:** reference

Vanilla Vintage Story draws smoke as a particle effect attached to a block. It has no volume, no
temperature, and no relationship with the building around it: a firepit in a sealed cellar looks
exactly like one under an open sky, and a chimney is decoration.

RealSmoke makes smoke a thing in the world. It is produced by fires in quantities that depend on
what is burning, it rises and pools and seeks a way out, it leaks through gratings and fences but
not through stone, it cools as it travels, and it chokes anyone standing in it. A chimney becomes
functional architecture rather than a cosmetic block, because the smoke actually has to get out.

What it deliberately is not: a general atmospheric gas simulation. Smoke is the only gas that
exists, and the abstractions that look general (see 3.2) are there because the domain has more
than one gas in view, not because a second one ships.

## 2. Core systems

**Status:** reference

Each subsection below carries its own status.

### 2.1 Gas as an entity

**Status:** implemented

A parcel of gas is an entity, not a block and not a particle. That is the founding decision and
everything else follows from it.

Entities move continuously, collide with geometry, persist across chunk boundaries, and are
already ticked and networked by the engine. Blocks would have quantized smoke to the block grid
and made a cellar fill in visible steps; particles cannot interact with anything. The cost is
that entity count is the hard limit on the whole system, which is why so much of the design is
about keeping that count down (2.2, 3.3).

Each gas entity carries amount, temperature and pressure, and knows how to transfer gas to
another parcel, diffuse, compress, and gain or lose heat. Physical behaviour that depends on the
substance — buoyancy, drag, density, specific heat — is a property of the subclass. Behaviour
that depends on what the gas *does* to the world — whether it ignites, corrodes, explodes, or
asphyxiates — is a set of hooks the subclass answers.

Smoke is currently the only subclass. Temperature drives buoyancy, so hot smoke climbs fast and
spreads as it cools, and cold smoke sinks and lingers; that single coupling produces most of the
behaviour players notice.

### 2.2 Keeping the entity count survivable

**Status:** implemented

Every gas parcel is an entity, so the simulation is bounded by how many entities the server can
tick, not by how much arithmetic each one does. Four mechanisms hold the line, and they are
load-bearing rather than optimizations:

- A fixed global budget on live smoke entities. When it is reached, emitters stop producing.
- Merging. Two adjacent parcels combine into one carrying the sum, so a dense plume collapses
  toward a smaller number of larger parcels over time rather than growing without bound.
- Dissipation. Every parcel loses substance on a timer and despawns below a threshold, which
  guarantees termination even if nothing else applies.
- Pooling. Despawned entities are recycled rather than reallocated, because at steady state the
  spawn/despawn churn is continuous.

A density query that walks chunks directly, rather than a per-entity distance scan, is what
emitters use to decide whether the area already has enough smoke. Emitters also skip work
entirely when no player is nearby: smoke nobody can see is smoke nobody needs simulated.

### 2.3 Movement, collision and porosity

**Status:** implemented

Gas moves under buoyancy, drag, wind and a random walk, with buoyancy derived from its own
temperature against the ambient.

The system does not use the engine's collision tester. Smoke has to distinguish three kinds of
obstacle where the engine sees two: solid, porous (passes freely — a grating, a fence), and
semiporous (passes slowly — coal, a forge). A forked tester adds that distinction. Which vanilla
blocks are porous is declared in a JSON patch rather than in C#, so the list can grow without a
rebuild.

Two failure modes get explicit defensive code, because both are far more visible to a player
than any inaccuracy in the physics: a parcel wedged inside geometry and never escaping, and a
parcel oscillating against a wall. The anti-trapping and wall-avoidance logic probes for a free
direction and pushes the parcel out. It is not physically motivated — it is there because being
stuck is worse than being slightly wrong.

### 2.4 Production and venting

**Status:** implemented

An emitter is a behaviour attached to a vanilla block by a JSON patch. The patch, not the code,
decides which blocks smoke and how much: production rate, carbon content, moisture content, and
which faces may vent. Adding a modded forge to the system is a patch, not a code change.

An emitter accumulates smoke while lit and releases it in parcels when enough has built up.
Release looks for somewhere to put it, in preference order: up a chimney if one is found above,
out the front, out the sides, or nowhere — in which case the smoke stays in the block and the
fire backs up. The chimney search is expensive, so it is cached and rechecked on an interval;
the consequence is that a chimney built over a lit fire is noticed within seconds rather than
immediately, which is an accepted trade.

Carbon and moisture content are not simulation inputs so much as appearance inputs: they decide
how dark and how steamy the resulting smoke looks.

### 2.5 Chimneys as gas pumps

**Status:** implemented

A chimney is not a modelled flue. It is a stack of blocks, each carrying a behaviour that takes
gas in from one side and pushes it out another. A chimney course is a pump pointing up; so is a
stick layer, with a smaller throughput.

This is why chimneys work at any height and any shape, and why the mod does not need to know
what a chimney *is*. It also means a pump can be pointed sideways or used for something other
than a chimney later without new machinery.

### 2.6 Asphyxiation

**Status:** implemented

Smoke that cannot hurt anyone is scenery. A behaviour attached to the player entity tracks time
spent in smoke, makes the player cough, and eventually does damage. It is attached
unconditionally and gated at runtime by config, so a server can turn it off without the client
and server disagreeing about which behaviours exist.

### 2.7 Rendering

**Status:** implemented

The gas entity is invisible. What a player sees is particles spawned from the entity's position
each tick, with the entity's temperature and composition deciding their colour, size, lifetime
and rate. Decoupling the two means the simulation can run at a rate that suits physics while the
visuals run at a rate that suits the eye, and a client can be told to draw fewer particles
without changing what the server simulates.

The plume is drawn by the mod's own sphere particle system (2.10) rather than by the engine's
particle manager. Embers are the exception and are still stock glowing cube particles, because an
ember is a bright speck rather than an alpha-blended puff and the engine already draws that well.

Running a parallel system means the appearance knobs the engine used to supply for free — colour,
opacity over life, size growth, per-particle variance, bounce, dying in water — are the mod's to
provide. They live in one pure, tested place rather than spread across the renderer, which is what
makes the plume tunable without a running game.

### 2.8 Vanilla smoke suppression

**Status:** implemented

Replacing smoke means removing the original, and the original arrives by three different routes
that each need their own answer: particle declarations in block JSON (removed by patch), the
vanilla chimney block behaviour (removed by patch), and particles emitted from compiled game
code, where there is no JSON to edit (Harmony transpilers that branch around the emitting IL).

The transpilers are the mod's most fragile surface. They match on an opcode sequence inside a
vanilla method, so a game update can silently stop them applying — the symptom is vanilla smoke
reappearing alongside ours. They are the first thing to check after a version bump.

### 2.9 Per-block configuration

**Status:** implemented

A behaviour's JSON `properties` block is compiled once into a reusable configurator and cached
by key, so a thousand firepits share one compiled config rather than each re-reading JSON.

Part of what a patch can specify is not a value but a *name*: `"isSmoking": "IsBurning"` means
"ask the block entity its `IsBurning` property". Reflection resolves those names at load. This
is what lets a patch attach an emitter to a block the mod has never heard of, and it is also the
sharpest edge in the codebase — a renamed vanilla member produces no compile error and no load
error, just a block that never smokes.

### 2.10 Spiraling sphere particles

**Status:** partial — the spheres are built and are now the smoke plume, but they do not spiral.
Missing: the spiral path itself, which is the fallback spike below and the parameters it is meant
to validate. A puff today rises under buoyancy, drifts with the parcel's motion, grows, fades and
spins about its own axis; it does not follow the helical path the section is named for.

A new particle shape — a sphere shaded as a volume, tumbling as it rises — following an upward spiral, spawned
and simulated off the main thread. The renderer, the simulation thread, the pooling, the
soft-particle depth fade and the appearance layer are built, and `EntitySmoke` draws its plume
through them. The spiral is deliberately still absent, because its parameters are meant to be
tuned against the fallback spike rather than guessed through a renderer nobody has verified.

**Why not Harmony.** The stock particle renderer is closed by construction rather than by
accessibility. The renderer holds its pools as fixed-length-2 arrays indexed by
`EnumParticleModel`, which has exactly `Quad = 0` and `Cube = 1` and is used as an array index
throughout; the pool interface is internal; and the stock quad shader hard-billboards by
overwriting the modelview basis, exposing a single scale float and no usable orientation channel.
Widening that means patching a constructor's array allocation, the render loop, the pool's vertex
layout and the buffer update, plus overriding the game's shared quad shader program — four
brittle patch sites against internal types, and the shader override would affect every quad
particle in the game.

**Why a parallel system instead.** The engine already ships the blueprint: its own entity
particle system is a complete parallel particle system built entirely on public API, with its own
ModSystem and renderer, a dedicated simulation thread, an instanced mesh layout, and a shader
program registered under its own asset domain. It already carries a free per-particle angle
channel. Copying that shape costs more lines but uses only public API, so it survives patch
releases.

**Shape of the implementation.** A client-only ModSystem and renderer registered on the OIT
stage (the puffs are alpha-blended, unlike the engine's opaque cubes). A once-subdivided
icosphere, uploaded once and drawn instanced. Per-instance buffers carrying
position, scale, spiral axis and spin angle, with the spin angle riding in the axis vector's
unused fourth slot. Particles subclass the public particle base class and pool through the
public fast pool, so steady state does not allocate. Simulation runs on a dedicated thread over
the lock-free block accessor, handing results to the render thread through a ring of update
buffers — the same handoff the engine's own system uses.

**Soft particles.** Billboards intersecting terrain show a hard cut line, because the transparent
pass runs with depth test on and depth write off, and the stock particle shaders do no softening
at all. The fix is one depth-texture fetch per fragment, fading alpha as the fragment approaches
the depth behind it; there is in-engine precedent for sampling the primary depth texture during
the OIT stage itself, which is what makes the read safe. A mitigation comes nearly free alongside
it: passing the puff's radius as the collision size keeps particles from settling half-inside a
block to begin with.

The fetch alone is not enough. `fogandlight.fsh` only *defaults* `zNear` and `zFar`, the engine
keeps its own copies out of reach of a mod, and the player can retune the far plane at runtime,
so a shader that does not upload them measures its fade in the wrong units and clamps straight to
"nothing behind me" — the hard cut line comes back with the fade apparently working.
`SphereParticleDepth` reads the two planes back out of the projection matrix the renderer already
holds. The same include samples `liquidDepth` whether or not the shader asked for underwater
effects, so that sampler, `cameraUnderwater` and `waterMurkColor` have to be bound too, or an
unbound sampler reads whatever texture happens to be on its unit.

**Puff appearance.** A flat disc reads as flat however it is shaded: orbit the camera and a
world-oriented disc sweeps through edge-on, where it has no area at all. The particle is a
sphere instead, and the fragment shader treats that sphere as a volume rather than a surface.

Ray marching a volume per fragment is the usual way to do this and is too expensive for a plume
that fills the screen, so the sphere's own geometry supplies most of the answer for free. On the
unit sphere a view ray entering at a front-facing surface point leaves again at `-2 dot(ray,
surface)` along itself, so the thickness of smoke behind any fragment is a dot product: full
through the middle of the puff, tapering to nothing at the silhouette, which is what makes the
edge soft without a rim term. Five samples of one octave of the engine's gradient noise along
that chord turn the even thickness into wisps and holes, and Beer's law converts the accumulated
density into alpha. Each particle indexes its own slice of the noise field, the slice drifts with
time, and the whole field tumbles with the particle's spin, so the pattern is unique per puff and
churns as the puff rises. The seed rides in a scale channel that a uniformly scaled sphere does
not otherwise use, rather than widening the vertex layout.

Lighting the sphere evenly would give back the ball it is. The shader darkens the underside
against the top, which is the cue the eye reads as a shape with a near side and a far side.

Back faces are culled, so each puff contributes one shaded layer rather than two. None of this
describes the puff once the camera is inside it: the front and back surfaces swap, the near plane
slices triangles, and the analytical chord no longer measures what is being looked through. The
fragment shader fades a puff out over a span measured in its own radii as the camera approaches,
so it is gone before it can be entered.

Where the surface ends the immersion fog begins, and a puff is drawn as one or the other, never
both. Inside that radius the vertex stage stops drawing a sphere: it flattens the puff's own
vertices onto the near plane, where they cover the screen, and hands the fragment stage the view
ray through each pixel. The fragment stage then measures the length of that ray lying inside the
puff's sphere and in front of whatever the depth buffer holds, and Beer's law turns that length
into opacity. Being a real path length rather than a flat tint, the fog thins over a wall an arm's
length away and deepens down an open corridor, and it fades in exactly as the surface fades out,
so no radius leaves the puff undrawn. Puffs the camera is inside several of at once stack, which
is what makes the middle of a plume denser than its edge.

**Known costs.** Roughly 600–800 lines, a thread and GL state of our own to get right, and — the
one that will actually bite — the stock particle budget settings do not apply to a parallel
system. Client settings must be read and the pool sized manually, or puffs keep rendering after
a player has turned particles down.

**Fallback.** Stock quad particles with a sinusoidal velocity evolve on X and a cosinusoidal one
on Z, plus constant rise, produce a genuine spiral path with no renderer code at all. It cannot
show shape or spin, but it is a thirty-line spike that validates the motion parameters before any
of the above is built, and it is the first verification step regardless.

**What is built, and what it does not yet do.** A client-only `ModSystem` registered on the OIT
stage owns an icosphere uploaded once and drawn instanced, a ring of five update
buffers handed between a dedicated simulation thread and the render thread, a free list that
recycles particles so steady state does not allocate, and a live cap read from the client's own
`particleLevel` setting — the stock particle budget does not reach a parallel system, so it is
read and applied by hand. Per-instance data is the ten floats the engine's own cube particles
use: position, a three-component scale, and a four-component vector carrying the spiral axis with
the spin angle in its fourth slot.

What it does not do is spiral. `SphereParticle.TickNow` ages the puff, grows it, fades it, spins it
about its own axis and integrates buoyancy and velocity — but its path is a drifting rise, not a
helix. That is deliberate, and the verification order below says why.

Replacing the stock quad plume meant rebuilding the appearance knobs the engine used to supply:
colour with hue and saturation, opacity rising and falling across a life, quadratic size growth,
per-particle variance in size and lifespan, bounce, and dying in water. Those live in
`SphereSmokeParticles` as pure arithmetic, which is what lets the plume be tuned and tested without
a running game. Embers stayed on stock cube particles, since a bright speck is what the engine's
opaque cube pass is already good at.

**Verification order.** Motion first via the fallback spike; then static puffs to confirm
orientation, spin, and that OIT compositing is correct (wrong blend weights show up as particles
that vanish or blow out against other transparents); then depth fade against a wall and a floor,
checked at both SSAA 1 and 2, since a wrong frame-size uniform only misbehaves when SSAA is not
1; then threading under fast flight across chunk borders; then budget saturation.

## 3. Technical architecture

**Status:** reference

### 3.1 The C#–JSON seam

**Status:** reference

Behaviour names, the entity class name, and the vanilla member names used in `properties` blocks
are all strings that cross from JSON into C# and are resolved at load time or by reflection. None
of them are checked by the compiler.

The rule that follows: a rename on either side of that seam is a two-file change, and the build
will not tell you if you get it wrong. The build validates that asset JSON *parses*; it cannot
validate that a name in it resolves.

### 3.2 Generality that is not yet earned

**Status:** reference

The gas base class, the pump, and the configuration layer are all written for a general case that
has exactly one instance: smoke. This is deliberate — the domain plainly has more gases in it —
but it means the abstractions have never been tested against a second implementation and should
be expected to bend when one arrives.

A previous attempt to lift the configuration layer into a namespace of its own was abandoned
half-finished and has now been deleted. The lesson recorded here: it was invisible for months
because it compiled and shipped while being unreachable. A generalization that nothing consumes
is indistinguishable from dead code.

### 3.3 Cost model

**Status:** reference

The scarce resource is live parcel count, followed by per-step world access and client bandwidth.
The packed store and one-block spatial index bound work to existing parcels; environment readings are
shared by parcels in the same block for one step, structural mutations share one maintenance pass, and
per-client replication sends only changed interest state. Merging, dissipation and the global cap remain
the hard bounds and should not be removed without a replacement.

Rendering is the client's problem and is deliberately decoupled, so particle count can be tuned
without touching the simulation.

### 3.4 Sides

**Status:** reference

Simulation is server-side. The client receives revisioned parcel deltas and draws particles from a
visual replica store; it does not receive smoke entities. The server transmits the effective interest
distance, which the client also uses for render culling and nearest-first queue admission. Smoke
thickness remains the one client-owned preference.

### 3.5 What is tested, and what cannot be

**Status:** implemented

`RealSmoke.Tests/` exists and runs as part of the build. It covers the logic that survives outside a
running world: packed parcel operations, spatial queries and deferred maintenance, per-step environment
caching, replication revisions/deltas/interest, allocation gates, gas-side selection, vented-fuel
arithmetic and particle descriptions.

Most of the mod is still not covered, and the reason is structural rather than neglectful.
Anything reached through `OnGameTick` needs a world: chunk lookup, block accessors, climate,
the Harmony patches. Two rules follow from that, and they are the useful part of this section:

- When new logic is arithmetic, a threshold, a search or a selection, it goes in a static helper
  — `GasUtils`, `SmokeUtils` — and is tested. Leaving it as a private method on a block entity
  is choosing not to test it.
- A change to the engine-bound code is reported as untested, because it is.

There used to be a test different in kind: a reflection into the engine's particle internals that
failed on a game update rather than on a code change. It went when the quad plume it supported was
replaced by the spheres, and nothing has taken its place. That is a real loss — it was the nearest
thing this repository had to the startup assertion section 6 wishes the Harmony patches had, and
the sphere shaders are now an engine coupling of the same kind with no canary at all. A shader that
a game update stops compiling means no smoke, not degraded smoke.

Tests compile against the game assemblies, so `VINTAGE_STORY` must point at an installation.
There is no way around that: the code under test refers to engine types in its signatures.

## 4. File layout

**Status:** reference

- `RealSmoke/src/Gas/` — anything true of gas in general: the entity base, physics, collision,
  pooling, the pump.
- `RealSmoke/src/Gas/Smoke/` — anything true only of smoke: the entity, emitters, venting,
  the vanilla-suppression patches.
- `RealSmoke/src/Gas/Smoke/Particles/` — how smoke is drawn: the sphere particle system and
  everything it is built from, plus the stock ember particles it does not draw.
- `RealSmoke/src/Config/` — mod-wide settings loaded from disk. Not to be confused with per-block
  configuration, which lives with the smoke code.
- `RealSmoke/assets/realsmoke/patches/` — every point at which this mod touches a vanilla block.
- `RealSmoke.Tests/` — the tests, one file per area of behaviour.
- `CakeBuild/` — the build.

The rule for a new file: if a second gas would need it, it belongs in `Gas/`; if only smoke would,
it belongs in `Gas/Smoke/`. When in doubt, put it in `Gas/Smoke/` — it is easier to generalize a
specific thing later than to notice that a general thing has a smoke assumption baked into it.

## 5. Roadmap

**Status:** reference

1. Spiraling sphere particles (2.10), starting with the motion spike.
2. A second gas, which is what would finally test whether the abstractions in 3.2 hold.
3. Continued tuning of particle appearance, which is where most of the recent released changes
   have gone.

## 6. Open questions

**Status:** reference

- Should the gas base class stay general, or should it be collapsed into the smoke entity until
  a second gas actually arrives? 3.2 is an argument for either answer.
- Is there a way to make the Harmony transpilers (2.8) fail loudly on a game update rather than
  silently? A startup assertion that the expected opcode sequence was found would turn a subtle
  visual regression into a log line.
- The reflection-resolved names in per-block configuration (2.9) have the same problem. Whether
  to validate them at load and warn, rather than silently producing an emitter that never fires.
- How much further can the untested majority (3.5) be pulled out of the engine-bound classes? The
  venting search and the chimney walk are the two worth trying, and both need a block accessor
  stood up in a test before they can be reached.
