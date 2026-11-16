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
exists only as an idea — and an agent reading it will write code against behavior that has no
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

### 2.1 Gas as a parcel

**Status:** implemented

A parcel of smoke lives in the server's packed store, not the engine entity list. It has a continuous
position, velocity, amount, temperature and composition. One controller advances all parcels and
replicates nearby state to clients for rendering. This keeps smoke independent of engine entity
save/load behavior and avoids per-entity physics and networking work. The store exists only for the
current server session.

### 2.2 Keeping the parcel count survivable

**Status:** implemented

The simulation is bounded by the number of live parcels. Three mechanisms hold the line:

- A fixed global budget on live smoke parcels. When it is reached, emitters stop producing.
- Merging. Two adjacent parcels combine into one carrying the sum, so a dense plume collapses
  toward a smaller number of larger parcels over time rather than growing without bound. A parcel
  must have gone a few seconds without spreading before it merges, so a split is not undone at
  once. Crowded parcels are kept from spreading by holding that timer at settled rather than
  restarting it: restarted every pass, it kept any parcel with a neighbor from ever merging, so
  dense smoke piled up as tens of small parcels. Parcels in semiporous blocks, which spread
  without waiting, do not merge, so spreading there is not undone in a loop.
- Dissipation. Every parcel loses substance on a timer and is removed below a threshold, which
  guarantees termination even if nothing else applies.

A query through the smoke spatial index is what emitters use to decide whether the area already has
enough smoke. Emitters also skip work
entirely when no player is nearby: smoke nobody can see is smoke nobody needs simulated.

### 2.3 Movement, collision and porosity

**Status:** implemented

Gas moves under buoyancy, drag, wind and a random walk, with buoyancy derived from its own
temperature against the ambient. Wind is not a force on the smoke: it moves the air, and drag
pulls the parcel toward the air's velocity, so smoke the wind carries rises as freely as smoke in
still air instead of being braked by its own sideways travel. Smoke crowding into a cell next to denser smoke is pushed away
from it: each parcel feels the amount of smoke in the six neighboring cells, read from the
spatial index, rather than repelling every nearby parcel pairwise. A closed side face pushes back
as if it held as much smoke as the parcel's own cell; pushed only by open neighbors, smoke was
driven into walls and gathered in corners, which no gas does. A ceiling or floor pushes back only
with the smoke beyond what one block of ceiling layer holds: below that, how far smoke sits from it
is the ceiling layer's job, but the layer never rests outside its own cell, so without the push the
top row of cells under a ceiling filled until the push from them could hold off rising smoke, which
for fire-hot smoke is several full parcels to a block. A sub-cell version, pushing each parcel from
the amount-weighted center of its own and its neighbors' smoke, was tried and removed: pushing away
from a center drives everything in a cell outward, and diagonal cells cannot see each other, so
parcels gathered in groups at block corners.

Smoke with no way out (buoyant, with no flow) settles: it is damped toward rest, so it waits for an
exit instead of milling about. Merely stagnant smoke is left free, since a slow queue toward an
exit, once damped, would stay stagnant and so stay damped. Dissipation does not depend on speed,
since settling takes speed away: every parcel clears at a base rate, raised under open sky (rain reaching
its block), so smoke outside clears sooner than smoke under cover.

Wind weakens with each block between the smoke and open sky, so the inside of a hood or chimney
is not blown as hard as the roof above it. Smoke steered out from under a lip moves sideways only
by the share of its buoyancy the lip stops, which is weaker than ordinary wind, so wind could pin
it under a chiseled funnel or vent hood indefinitely. A parcel that is escaping yet has hardly
moved for a second is taken out of the wind for a fixed three seconds. The fixed time, rather than
shelter until it gets free, still lets a strong wind hold smoke under a hood, releasing it in bursts
as a real hood backdrafts. Parcels split off inherit the shelter, since they sit in the same trap.

A parcel is an abstraction of a blob of gas, not a body, so it is *relocated* rather than
collided. Its velocity decides how far it travels in a step; whole block cells, gated at their
faces, decide where it may go. A face is sealed exactly where the engine would stop a liquid, so
doors, trapdoors and slabs treat smoke as they treat water. Chiseled blocks are the exception:
the engine calls a chiseled face watertight with up to an eighth of it open, which shut smoke out
of holes plainly visible in a funnel, so their faces are judged from their voxels and sealed only
when filled completely; the passage tables below find the opening within the face. The `porous` and
`semiporous` tags (applied by a JSON patch, so the list can grow without a rebuild) open every
face; semiporous blocks also slow smoke down.

Physics alone made smoke stick: buoyancy only pushes up, so a parcel under a ceiling found an
opening only by random walk, and a chimney with a sideways jog was almost never climbed. Each
cell therefore carries a flow: the face that starts the shortest path climbing a few cells,
moving only sideways or with buoyancy, never against it, and a direction aimed two cells along
that path. The direction never points into a closed face of the cell, and a path that leaves
sideways keeps no buoyant component, since passing over the face overhead usually means a dead
end there. A flow that rises first leaves the rise untouched and adds only a fraction of it sideways along
the path, a lean toward the way out that never costs height. Under a
sideways flow, a parcel still rises freely until it nears the surface that closes its cell, and
only the buoyant travel that surface stops is turned along the flow, with its length kept, so
smoke runs along a ceiling toward the way out as fast as it would have risen rather than leaving
a block below it. Where the face overhead is open but the flow is sideways, the dead end above is
skipped by turning all of the buoyant travel. A sealed room simply pools.

"Nears the surface" means the parcel's resting depth in the ceiling layer, not a fixed clearance;
with a fixed one, every parcel under a ceiling lay on the same plane two voxels below it. The layer
is as deep as the smoke in the cell would be spread over its one-block ceiling, so it deepens as
smoke pools, and a parcel rests higher in it the hotter it is. One found above its depth, because
the layer grew or it cooled, is eased back down. Sinking smoke settles over floors by the same rule.
When layer settling and surface clearance both correct vertically in the same direction, the larger
correction wins instead of adding both and doubling the settling speed. Regression cases cover
ceiling and floor symmetry and deep-layer overshoot; execution is left to the user for this change.
A parcel is trapped when its cell has no flow out, or when it is stagnant: it has stayed within a
block of an anchor point for a few seconds, which catches smoke backed up in a room whose exit is
too slow for it. A pair of trapped parcels may merge up to the largest parcel rather than half of
it: fine parcels exist to spread, and trapped smoke has nowhere to spread to. The anchor is a point
rather than a block so smoke jittering across a block boundary does not reset it, and its time is
the physics step it was set at, compared against the step counter, so no per-parcel timer ticks.
Requiring a climb of several cells, rather than one open cell overhead, keeps smoke from settling
into a shallow recess beside the real exit. Following the flow never costs smoke its rise: under an
open dead end the steered share is added sideways, and only travel a closed face stops is turned. How
much of it follows the flow is the `SmokeDisplacement.BuoyancyToFlowConversion` constant.

A cell is not always one space. A voxel wall through the middle of a chiseled block seals none of
its faces, so whole-cell flow aimed smoke straight through it. Each chiseled block's empty voxels
are therefore split into regions no path of empty voxels joins, each known by the faces it
reaches; the search treats each region as a cell of its own, and a parcel takes the flow of the
region it is in. Only spaces reaching a face count, and past eight regions the rest are merged,
which can only let smoke through, never wall it in. Stepping into a working pump through the face
toward its intake ends the search as a way out, however little it has climbed, even though that
face is sealed: the flow leads smoke to the intake, where it waits against the pump to be pumped.

Everything a step needs about a block is gathered once into a per-block record: the face mask,
the voxel boxes within the clearance (including a neighbor's, moved into the block's own
coordinates), the flow, and the passage tables below. A parcel's step is then one dictionary
lookup instead of about thirty, and open air skips the geometry entirely. Records and cell
readings are kept for as long as smoke reads them and are never re-read on a timer: an earlier
version expired them every second, and re-reading every block around the smoke (collision boxes,
six liquid-barrier probes, a new record) cost the minimum framerate far more than its work
suggested. The engine reports changes instead: `ChunkDirty` for blocks set and chunks loaded,
`ChunkColumnUnloaded`, and a Harmony postfix on `ServerWorldMap.MarkBlockEntityDirty` for doors
and chiseling, which raise no public event. A reported block entity whose cell reads the same is
dropped, since a burning firepit marks itself dirty constantly. One that changed is re-read with
the cells a door or gate can span around it: only a door's lower half has a block entity to report,
and its upper half, read through it, otherwise kept the reading from when the door was open, so
smoke went on passing through a closed door. A change is remembered for one
lifetime, during which each record within reach of its flow search is visited once, spread over
the steps by slice; one whose seven cells read the same (the engine hands back the same box
array until a block changes) keeps its tables and only finds its flow again. A change is noticed
within about a second, and a record near nothing that changed reads nothing at all. Cells,
records and remembered changes share one visit interval (three seconds): a record must be visited
while a change is still remembered, so the record cache takes its interval from the change list.
A record nobody reads is evicted at the first visit after five seconds idle, so smoke drifting back
over the same blocks finds their records still built. Passage tables are shared between blocks
whose columns rasterize alike, and voxel regions are kept per engine box array, so a rebuilt record
allocates only its own small shell rather than geometry that would outlive a young collection.

Whole-cell flow cannot see the lips of stairs, slabs and chiseled blocks: the lip's cell is open,
so rising smoke climbs into the lip, is pushed back out, and does so every step, worst in a
corner under two lips. So for the face it is leaving by, each block keeps a table of which voxel
columns run cleanly out, with a neighbor's lip within the clearance counting as blocking. A
parcel in a blocked column has its travel out through that face held rather than lost, and spent
moving it across the face to the nearest column a clearance past every lip and closed side, or
to the clearest column when the passage is narrower than that. The same rule ducks smoke under a
lintel. Tables are built only for blocks with boxes, only for faces smoke leaves by, and each
depth level's detours the first time a parcel there needs one, shared by every depth that blocks
the same columns, so smoke pooled under a lip costs a table read per step.

Smoke left to itself rides flush against whatever stopped it, and a surface it rides has lips
and edges to catch under, which chiseled voxels can put anywhere in a cell. So on every axis, a
parcel within two voxels of a closed face or
a voxel box straight along that axis loses its travel toward it and is eased back out to that
clearance. It is not pulled any further, so it does not snap to the middle of a cell. The easing
moves position only; as momentum, the weak drag would carry it on across the room. A gap narrower
than two clearances holds smoke to its middle rather than shutting it out, and only boxes straight
along an axis count, so a crack one voxel wide stays open. Open air has nothing to trigger any of
this, so plumes keep their shape.

Collision boxes stop travel exactly as closed faces do, a margin short of the box, so a parcel
does not end a step inside a door or a voxel wall. Before this it did, and the push-out below
could as easily put it on the far side, which let smoke through closed doors and chiseled walls.
The box test on the other two axes is half-open, so the seam between two stacked boxes is covered
while a crack between boxes that do not touch stays open, and a box the parcel is already inside
does not hold it. Merge obstruction uses the same walk.

A parcel can still find itself inside geometry when a block is placed on it, so after moving it
is pushed out of any partial-block geometry in its cell. A chiseled face is
sealed only when every voxel on it is filled, so smoke can drift into a mostly solid
chiseled block; when no single move clears its voxels, or the cell is sealed on every face, the
parcel is ejected into whichever neighboring cell will accept it, judged by that neighbor's face
alone since the parcel's own cell is what trapped it. That is what keeps
the client from drawing smoke on the wrong side of a wall: particle spawn sites are rejected when
the line to them from the parcel crosses a collision box, which only works while the parcel itself
is outside every box. Positions stop short of a sealed face by more than the wire's quantization
step for the same reason.

### 2.4 Production and venting

**Status:** implemented

An emitter is a behavior attached to a vanilla block by a JSON patch. The patch, not the code,
decides which blocks smoke and how much: production rate, carbon content, moisture content, and
which faces may vent. Adding a modded forge to the system is a patch, not a code change.

An emitter accumulates smoke while lit and releases it in parcels when enough has built up.
Release looks for somewhere to put it, in preference order: up a chimney if one is found above,
out the front, out the sides, or nowhere — in which case the smoke stays in the block and the
fire backs up. Smoke vented upward starts above whatever is solid in the block beneath its
target. That is the source itself, or the block over it when `ventAbove` reaches higher. A block
with no collision box is measured by its selection box. Where a model reaches past its boxes, as
a torch's flame or the boiler's pipe do, the patch names an `emitFrom` point instead, and the smoke
starts at that point. Smoke vented sideways starts one voxel past the shared face, inside the
target block, since a point on the face belongs to the emitter when the target lies west or north. A charcoal
pit vents into the first open cell above it, past however much soil covers it. A vent counts as full when the smoke of every parcel in the half of the target block on the
emitter's side adds up to more than a quarter parcel; multi-vents obey it too. Reaching the whole
block or past it let smoke that had already risen away from the vent keep blocking it. Judged by the nearest parcel
alone, and with multi-vents exempt, smoke always moving about kept opening gaps in a full room, so
a fire never backed up. The chimney search is expensive, so it is cached and rechecked on an interval;
the consequence is that a chimney built over a lit fire is noticed within seconds rather than
immediately, which is an accepted trade.

Carbon and moisture content are not simulation inputs so much as appearance inputs: they decide
how dark and how steamy the resulting smoke looks.

### 2.5 Chimneys as gas pumps

**Status:** implemented

A chimney is not a modeled flue. It is a stack of blocks, each carrying a behavior that takes
gas in from one side and pushes it out another. A chimney course is a pump pointing up; so is a
stick layer, with a smaller throughput.

This is why chimneys work at any height and any shape, and why the mod does not need to know
what a chimney *is*. The flow search knows only which faces of a block lead to its pump's intake,
whichever way the pump draws, and only while the pump can pump: it is working, has a positive
limit and has an output that is open and not crowded. That state lives on the block entity, so a
cell is read from it, and the cell's three-second reading lifetime picks up a change, including a
block entity that did not exist yet when smoke first read the block. A pump can therefore be
pointed sideways or used for something other than a chimney without new machinery.

### 2.6 Asphyxiation

**Status:** implemented

Smoke that cannot hurt anyone is scenery. A behavior attached to the player entity tracks time
spent in smoke, makes the player cough, and eventually does damage. It is attached
unconditionally and gated at runtime by config, so a server can turn it off without the client
and server disagreeing about which behaviors exist.

### 2.7 Rendering

**Status:** implemented

The parcel is invisible. What a player sees is particles spawned locally from its replicated position
at the visual cadence, with its temperature and composition deciding their color, size, lifetime
and count. Decoupling the two means the simulation can run at a rate that suits physics while the
visuals run at a rate that suits the eye, and a client can be told to draw fewer particles
without changing what the server simulates.

The plume is drawn by the mod's own sphere particle system (2.10) rather than by the engine's
particle manager. Embers are the exception and are still stock glowing cube particles, because an
ember is a bright speck rather than an alpha-blended particle and the engine already draws that well.

Running a parallel system means the appearance knobs the engine used to supply for free — color,
opacity over life, size growth, per-particle variance, bounce, dying in water — are the mod's to
provide. They live in one pure, tested place rather than spread across the renderer, which is what
makes the plume tunable without a running game.

### 2.8 Vanilla smoke suppression

**Status:** implemented

Replacing smoke means removing the original, and the original arrives by three different routes
that each need their own answer: particle declarations in block JSON (removed by patch), the
vanilla chimney block behavior (removed by patch), and particles emitted from compiled game
code, where there is no JSON to edit (Harmony transpilers that branch around the emitting IL).

The transpilers are the mod's most fragile surface. They match on an opcode sequence inside a
vanilla method, so a game update can silently stop them applying — the symptom is vanilla smoke
reappearing alongside ours. They are the first thing to check after a version bump.

### 2.9 Per-block configuration

**Status:** implemented

A behavior's JSON `properties` block is compiled once into a reusable configurator and cached
by key, so a thousand firepits share one compiled config rather than each re-reading JSON.

Part of what a patch can specify is not a value but a *name*: `"isSmoking": "IsBurning"` means
"ask the block entity its `IsBurning` property". Reflection resolves those names at load. This
is what lets a patch attach an emitter to a block the mod has never heard of, and it is also the
sharpest edge in the codebase — a renamed vanilla member produces no compile error and no load
error, just a block that never smokes.

### 2.10 Spiraling sphere particles

**Status:** partial — the spheres are built and are now the smoke plume, but they do not spiral.
Missing: the spiral path itself, which is the fallback spike below and the parameters it is meant
to validate. A particle today rises under buoyancy, drifts with the parcel's motion, grows, fades and
rolls along its traveled path with random variation; it does not follow the helical path the section is named for.

A new particle shape — a sphere shaded as a volume, tumbling as it rises — following an upward spiral, spawned
and simulated off the main thread. The renderer, the simulation thread, the pooling, the
soft-particle depth fade and the appearance layer are built, and client parcel replicas feed the plume.
The spiral is deliberately still absent, because its parameters are meant to be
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
stage (the particles are alpha-blended, unlike the engine's opaque cubes). A once-subdivided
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
it: passing the particle's radius as the collision size keeps particles from settling half-inside a
block to begin with.

The fetch alone is not enough. `fogandlight.fsh` only *defaults* `zNear` and `zFar`, the engine
keeps its own copies out of reach of a mod, and the player can retune the far plane at runtime,
so a shader that does not upload them measures its fade in the wrong units and clamps straight to
"nothing behind me" — the hard cut line comes back with the fade apparently working.
`SphereParticleDepth` reads the two planes back out of the projection matrix the renderer already
holds. `liquidDepth`, `cameraUnderwater`, `waterMurkColor` and the shadow maps need no help: the
engine's `Use()` binds them for any program including their files, on units numbered from the
program's 2D samplers in declaration order. Binding a texture of the mod's own onto one of those
units replaces what the engine put there. Shader mods can inject additional samplers and bind
the highest units themselves, so fixed slots are not safe. Komet's distant-shadow hook assigns
`kometDistantMap` (`sampler2DShadow`) to unit 15, which was also smoke's fixed `sampler3D` noise
unit. Different sampler types on one unit invalidate the draw even though both textures can be
bound to their separate targets. Komet injects this sampler through the shared shadow includes,
so it reaches `particlessphere` without replacing that shader asset. See
[Komet's binding hook](https://github.com/xToast-dev/Komet/blob/dcf3e3e56e24b6ea10691e5277c7bc5715262c5d/Komet/Rendering/DistantShadows.cs)
and [its shader injection](https://github.com/xToast-dev/Komet/blob/dcf3e3e56e24b6ea10691e5277c7bc5715262c5d/Komet/Rendering/DistantShadows.Glsl.cs).
`SmokeShaderTextures` caches the
linked program's active sampler locations, including array elements, and reads their assignments
after each `Use()` before choosing unused units for smoke's textures. The assignments cannot be
cached across draws: a mod can change them with sunlight or other runtime conditions. This adds
CPU-side OpenGL state queries, with no shader-source or GPU-workload change. Texture bindings,
sampler objects and the active texture unit are preserved; if there are not enough free units,
that draw is skipped with one warning rather than binding conflicting samplers. This protects
smoke's bindings, not arbitrary shader-source changes or conflicts between injected samplers.
Selection and exhaustion run in the C# tests; shader introspection and state restoration require
in-game verification.

**Particle appearance.** A flat disc reads as flat however it is shaded: orbit the camera and a
world-oriented disc sweeps through edge-on, where it has no area at all. The particle is a
sphere instead, and the fragment shader treats that sphere as a volume rather than a surface.

**Baked sphere tuning (implemented).** The user's tested appearance values are shader constants.
Per-layer noise tuning is baked too: contrast is 0.05/0.2/0.15 for soot/tar/steam, structure scale
0.2/0.5/0.75, and medium-field speed 10/1/1. These scale the noise away from its 0.5 midpoint, set
each layer's feature size, and scale the medium field's drift respectively. Temporary `Sphere*`
client settings and their polling comparisons are removed; old JSON keys are ignored.
`ClientSmokeThickness` still defaults to 5 and the square-particle option remains available.
`ConfigPollingTest` covers the retained particle preferences. Shader compilation and the resulting
appearance still require in-game verification.

**Square particle preference (implemented).** `SquareSmokeParticles` in
`RealSmokeClient.json` selects flat, screen-aligned square particles and reloads through the existing
client config poll. This second client preference changes only rendering, so clients may choose
different styles without disagreeing about authoritative smoke or asphyxiation. The vertex shader
passes view-space surface positions, center and radius; the fragment shader projects onto the
camera-facing plane through the center and clips to the tunable `SquareHalfWidthInRadii`.
Its alpha fades across the outer tenth of the square with rounded corners, the same edge
vanilla's quad particles draw, so the two styles sit together.
The carrier still tumbles, but the mask does not. Its coarse silhouette may clip square corners
at some angles; the half-width is a shader constant for manual tuning. Square mode mixes soot and
pale colors uniformly, using their existing crease shading factors to darken the flat tint,
and skips noise, grazing fades and terrain soft fading. Reconstructed plane
positions drive neighbor-block clipping, fragment depth testing and OIT depth weights instead
of the curved carrier surface. Proximity fades and fog remain. Writing fragment depth may cost
early depth rejection on GPUs; sphere mode explicitly retains its original fragment depth.
Wisps and immersion retain their existing look.
Players who do not edit config files switch styles with the client commands `.realsmoke square`
and `.realsmoke round`, which save the choice to `RealSmokeClient.json`; client commands take a
`.` prefix because `/` goes to the server, whose `/realsmoke` requires `controlserver`.
Config reload behavior is unit tested; actual shader rendering requires in-game verification.

**Particle visibility and thickness (implemented).** The particle's base alpha already accounts for
matter, dilution, evaporation and age. Applying another extinction calculation in the shader
made some visible square particles nearly invisible as particles. Internal procedural structure now
varies alpha around that base with named bounded multipliers, clamped at output; pale
matter is no longer given a separate opacity reduction. A particle is not drawn below a two-percent
alpha; once drawn it stays until its alpha drops below one percent, and its drawn alpha holds a
two-percent floor in between. The latch lives in the particle because a shader has no memory of the
previous frame, and a single cutoff would toggle as alpha hovered at the edge; the engine's OIT
compositing dithers at very low alpha. Procedural outlines, grazing fades,
terrain fades and camera fades remain. Each particle indexes its own slice of the noise field,
which drifts with time and tumbles with the particle's spin. The seed rides in a spare scale
channel rather than widening the vertex layout.
`ClientSmokeThickness` scales release frequency around the default setting of 5, rather than
scaling parcel matter. Individual particle opacity, size and lifetime therefore stay independent of
that preference. Invalid release rates and time steps leave the spawn clock unchanged. Spawn
arithmetic is unit tested; shader appearance still requires in-game checks for soot, steam and
mixed smoke, including switching styles and checking wispy edges.

**Shared particle density and billow shading (implemented).** Two static domain-warp samples feed broad
and medium noise fields. The medium field alone supplies interior density; only the unsharpened
broad field displaces the outline.
Noise is anchored in the particle's local surface coordinates, so camera rotation does not move the
field through the particle; projected radius supplies only the outer envelope. A broad alpha feather
softens the silhouette. Small particles taper from the center rather than retaining a solid interior
up to a narrow rim. Their quintic feather retains more central opacity and reduces the outer
fringe relative to the previous cubic fade. Radius smoothly blends it into the existing cubic
rim fade for larger particles. Noise cannot reduce the opacity multiplier below one at the center;
this protection fades smoothly to zero at the local boundary radius, while noise-driven
increases remain. Base alpha and the terrain, camera and life fades still determine visibility.
Shape frequency is 2.2 with unit-amplitude warp, so a particle spans several noise cells rather than
one broad gradient. The warp has no time drift, so its animation terms are removed; the medium
field retains independent drift and frequency 1.8. Density uses
the medium sample directly rather than blending it with broad density. The density smoothstep
spans 0.30–0.70; opacity multipliers range from 0.354 to 1.207 with center protection retained
across the full boundary radius. Boundary lobe reach is 0.249; soot/pale edge widths are
0.245/0.204. Ripple lighting strength is 0.533. Pale/soot mixing uses the particle's material
share directly, with no density-dependent color separation.
Using sharpened multi-octave density and fine erosion to displace the boundary produced pointed
notches, so only broad density shapes the outline.

**Per-content noise layers (implemented).** The noise volume bakes a separate gradient field for
soot, tar and steam into the texture's RGB channels, and a particle reads only the layer of whichever
content dominates its parcel's matter. The dominant content is chosen once in `PlanSpheres`, so a
batch from one parcel shares a structure family while each particle keeps its own seed offset. The
three fields share the lattice period but salt the lattice hash differently, so they are
unrelated fields rather than shifted views of one, and each is sampled at its own baked feature
size: soot at 0.2, tar at 0.5 and steam at 0.75, with per-layer contrast and medium-field speed
constants. Square mode returns before any noise
is sampled and is unchanged. Wisps and the immersion pass still read the red soot layer, because
their data carries color but not composition. Reading all three channels in one fetch keeps the
shader at five noise reads; only the one-time bake and the texture's memory triple.

One additional broad-density sample 0.01 units toward world-up approximates billow lighting.
Directional strength is 4.0, ambient light is 0.899, soot/pale density darkening is 1.0/0.208,
and lighting remains clamped to 0–1. The small nonzero offset still contributes. The vertex
stage transforms world-up into the particle's frame so illumination does not tumble with the noise.
This is a local density difference, not ray marching or self-shadowing; engine lighting and
shadows still apply. Surviving fragments retain five noise reads from one RGB texture, with
terrain-fade rejection before noise and the shading sample after outline rejection. There are no
extra passes, textures or instances. Appearance, shader compilation and GPU performance require in-game
verification; fewer texture reads alone do not establish a frame-time improvement.

Back faces are culled, so each particle contributes one shaded layer rather than two. None of this
describes the particle once the camera is inside it: the front and back surfaces swap, the near plane
slices triangles, and the exterior shading no longer describes the view. The
fragment shader fades a particle out over a span measured in its own radii as the camera approaches,
so it is gone before it can be entered.

A particle near the eye draws nothing; one full-screen pass stands in for all of them. Measured in
game, the frame rate in a plume was bound by fill rate: with the fragment shader reduced to a flat
color it was as slow as ever, a lower render resolution recovered it, and clipping every particle in
the vertex stage removed the cost entirely. Each particle within about 1.6 radii of the eye covers the
whole screen with six blended OIT writes, and a plume stacks dozens. The proximity fade therefore
starts at 3 radii, where a particle covers about a tenth of the screen, and ends at 2. The client
gathers up to 32 of the particles the fade has removed most of, and after the transparent pass has
merged, one full-screen pass draws them where they are: each pixel sums its view ray's chord
through every gathered sphere, cut short by the eye and by the depth buffer's first solid surface,
weighted by how much of that particle's silhouette the fade removed and by world-anchored rising noise,
and blends smoke lit as the engine lights the particles. A first version turned the faded particles into a
uniform fog around the eye instead; since the fade reaches three radii, that fogged the whole view
while the eye was still well outside any particle. Particles do not write depth, so a particle seen through
the immersion pass is dimmed as if it stood at the terrain behind it.

Once the eye is inside particles, the smoke around it hides most particles further off, so the client
remembers how deep the eye sits, thickening over a quarter second and thinning over a second after
it leaves so particles drifting across the eye do not flash it. From that it works out the distance at
which smoke of typical density lets through under 5% of the light, and the vertex stage clips every
particle whose nearest surface lies beyond it, thinning them over the last 30% so none pops. Smoke too
thin to hide anything within ten blocks culls nothing.

**Known costs.** Roughly 600–800 lines, a thread and GL state of our own to get right, and — the
one that will actually bite — the stock particle budget settings do not apply to a parallel
system. Client settings must be read and the pool sized manually, or particles keep rendering after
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

What it does not do is spiral. `SphereParticle.TickNow` ages the particle, grows it, fades it, rolls it
along its actual displacement. Parcel particles loosely follow replicated transport; standalone
inspection particles retain independent buoyancy and velocity. Neither follows a helix.

**Baked following tuning (implemented).** User-tested tuning is stored in named constants:
transport response 3.5 seconds, drift decay 2 seconds, minimum slack 2 blocks, correction response
2 seconds, maximum correction speed 0.3 blocks per second and maximum excess separation 3.5 blocks.
Temporary `Following*` client settings and per-step config capture are removed; leftover JSON keys
are ignored and omitted when saving. Config regression coverage checks this compatibility; following
behavior tests derive scenarios from thresholds rather than asserting fixed tuning values.
Tests and in-game verification are left to the user.

**Loose parcel following (implemented).** Each particle retains its full source handle and original
spawn offset. Complete accepted replication revisions publish through three reusable lookup buffers.
One replication producer fills its private buffer, then swaps it with the pending buffer under a
short lock. The simulation consumer swaps pending with current once per step; its lookup remains
unchanged until its next swap. Unconsumed revisions are replaced by the newest. Dictionary capacity
is retained, and indexed source reads avoid boxed enumerators. Only initialization and capacity
growth allocate; copying and per-particle lookup stay outside the lock. Nonfinite source motion is
rejected once when filling a snapshot, rather than rechecked by every particle each tick.
Transport approaches the source velocity over 3.5 seconds, and randomized local drift decays over 2 seconds. The two exponential factors
are calculated once per simulation step. Attached particles do not add independent buoyancy.

Spawn ordinals distribute particles across `SphereParticleFollowStep.UpdateGroupCount` (four) stable
groups. One group refreshes parcel lookups, extrapolation, separation and positional correction
per simulation tick; publication and particle removal do not restart the group cycle. Each particle
retains its last target velocity and correction between refreshes, initialized from spawn transport
with zero correction. Velocity smoothing, drift decay, collision, aging, rendering and fading out
fades still run every tick. Snapshot-age expiry also remains immediate. Missing sources and changed
positions can take up to three additional ticks to be observed. The cycle pauses with simulation
backpressure or game pause and performs no catch-up bursts. This quarters target refresh frequency
without new per-tick allocations; actual CPU savings and appearance remain unprofiled.

Targets retain each particle's spawn offset rather than gathering every particle at the parcel center.
Inside the greater of 2 blocks (the minimum slack) or the current particle radius there is no positional attraction.
Beyond that slack, excess separation supplies a 2-second correction capped at 0.3 blocks
per second. Source velocity extrapolates position for at most 0.2 seconds between snapshots.
Snapshot age advances with the particle simulation and pauses with it. Squared-distance checks
handle slack and fading out; only particles outside slack that need correction calculate a square root.

The engine clips requested movement against terrain, but its bouncing and velocity damping are
bypassed for attached particles. Velocity smoothing continues each step against the cached parcel
velocity, so contact cannot permanently erase upward transport. Losing more than half the requested movement while more than one
block beyond slack starts a blocked timer; clear movement resets it. Unobstructed movement skips
collision-length calculations; collisions compare squared lengths against the squared share threshold.
After 0.3 seconds blocked,
the particle stops and fades over 0.4 seconds. Invalid positional targets and separation more than
3.5 blocks beyond slack fade out the same way. Missing or rejected sources instead make the particle
drift: it fades over its own spawn-time length of 1.75 ± 0.5 seconds while its velocity gives way to
buoyancy. Indoors its sideways speed brakes over a 0.5-second decay; outdoors, where a parcel's
sideways speed is mostly wind, the heading is kept, since the client samples no wind of its own and
the replica's `IsOutside` stands in for cover. Snapshots older than one second cannot tell a missing parcel from late data, so they only
permanently switch the particle to extrapolating: retain its current transport
including the last correction, clear positional attraction, continue drift decay and terrain clipping,
and leave age, lifetime and normal fade untouched. Extrapolating never reattaches or starts a blocked
fade-out; particles born at different times finish independently.
Fading out multiplies normal opacity, never reattaches, and all following state resets on reuse.
Normal spawning supplies replacements without bursts or client pathfinding; embers are unchanged.

`SphereParticleFollowingTest` contains arithmetic, lifecycle, snapshot ownership and warmed
publication allocation regressions, plus blocked-share boundaries, returning inside slack and
snapshot rejection of invalid motion, staggered refreshes, initial transport, smoothing between
refreshes, extrapolating outside the active group, per-particle fade lengths and buoyant drifting after source loss. Tests and builds
were not run for this change at the user's request. Engine collision behavior and appearance
remain unverified: check ceiling exits, chimney turns, chiseled lips, sealed rooms, delayed
updates and source removal in-game, watching for retained spacing and gradual fading out.

**Render scratch storage (implemented).** Sphere, wisp and immersion renderers reuse their
frame-size, render-origin, camera-position, noise-origin and eye-light vectors. `CameraPosition`
and `LightAtEye` accept caller-owned output vectors; omitted output preserves allocating usage.
Eye lighting uses scalar arithmetic instead of temporary vector operators. Regression checks
cover output reuse, clearing stale results and allocation-free warmed helper calls. Tests, builds
and in-game profiling are left to the user; engine-owned allocation is not measured here.

**Particle roll speed (implemented).** Spawned particles use a narrower, slower random roll multiplier,
centered on `RollMultiplier` with `RollMultiplierVariance`, through the existing `Vary` helper.
Attached particles derive their horizontal spawn axis tangentially from their final X/Z offset around
the parcel: opposite sides curl in opposite directions around a unit horizontal axis. Side-based
roll replaces vertical spin rather than adding a small tilt to it; particle radius does not attenuate
the effect. Exactly centered or invalid offsets fall back to an upright axis.
Each particle retains its spawn axis throughout its lifetime, so turns and stops cannot
reorient the noise field abruptly. The travel-derived axis and its reference vector were removed.
Travel speed still drives rotation, but `MaximumRollRadiansPerSecond` caps angular travel per elapsed
tick after the multiplier is applied. Small radii therefore cannot produce arbitrarily fast spin,
and invalid elapsed time produces no rotation. Regression cases in `SphereParticlesTest` cover
saturation, subdivided ticks, extreme finite inputs, invalid time and retention of the spawn axis
when a particle starts fading out. `SphereParticleFollowingTest` covers opposite-side tangential axes
and centered or invalid offsets. Execution and visual
validation are left to the user for this change.

**Particle drift variation (implemented).** Each spawn draws independent velocity offsets on
X, Y and Z around the parcel's planned motion. One full spread range is calculated as
`0.3 + 0.006 * parcel amount`, planned once per parcel as `SphereParticlePlan.DriftSpread`. It
follows the smoke the parcel holds rather than the particle count, since the count drops wherever
visibility thins the particles out, and a faint parcel would otherwise spread less than a dense one
of the same amount. The thickness preference controls spawn frequency only. `BaseDriftSpread` and
`DriftSpreadPerAmount` tune that formula. Where particles start follows the amount too: the 3×3×3
grid of spawn sites is spaced at the parcel's `ParcelRadius` (`0.1 × ∛amount`), with jitter up to half
a spacing, so a full parcel places particles up to 0.6 blocks out and a small one stays tight. The
spacing never drops below one voxel, so a near-empty parcel does not stack its particles on one
point. `SpawnSiteSpacingPerParcelRadius` and `SphereSpawnSites.MinimumSiteSpacing` tune it.
Each axis draws independently within plus or minus half that range. Separate draws remove the diagonal correlation and shared rise speed that
kept a batch moving together. Attached particles preserve these offsets as decaying local drift around
replicated velocity rather than the planned buoyant rise. Spawn variation has
regression coverage; these changes have not been run, and visible separation and collision behavior
still require in-game verification.

Replacing the stock quad plume meant rebuilding the appearance the engine used to supply, and
it is rebuilt as a model of how smoke actually looks rather than as a set of fade curves. Each particle
carries a fixed amount of visible matter, set by its parcel's amount rather than by what the smoke is
made of: only water vapor hotter than it can condense is left out, since it carries nothing to see.
The constituents decide how that matter evolves: soot and unburnt tar persist, and condensed steam
evaporates. A particle's size follows its parcel's: the start radius and the radial growth both scale
with the cube root of the amount, since a parcel's volume grows with its amount, and the start radius
widens further with how far the parcel has climbed. A parcel's matter is shared out as count × start
radius² × start depth, so whatever widens a particle also thins it. Because its matter is fixed, the depth through it falls with its
cross-section, and a particle thins by spreading, not on a timer. Where that spreading would end a particle
within four seconds, `GrowthForMinimumLife` reduces its radial growth until it lasts that long, so
the minimum life also guarantees a minimum fade-in. A particle is not one color: its body
is the soot and its highlight the pale tar and steam, carried as a second per-instance color
with the pale share of the particle's depth. The fragment shader favors pale color in low-density
regions and soot in dense billows, with stronger density shading for soot. Neither material has
a fixed radial mask, avoiding a central dark spot surrounded by a pale ring. A particle takes its color
once, when it is spawned, scaling each content's channels by an independent random multiplier
between 0.6 and 1.33 so particles released together do not share one flat tint; steam evaporation
thins it without recoloring it, so the plume's color changes only through successive particles as the
parcel's composition evolves. Its structure follows the noise layer of its dominant content, so
soot, tar and steam break up differently as well. A parcel's matter is shared out over its particles by
count times cross-section, so the number of particles sets only how fine-grained the smoke looks;
count is a tenth of the amount, independent of particle size and height climbed,
and drops wherever each particle would be too faint to be worth a pool slot,
but always plans at least one particle, including extremely faint and uncondensed parcels. Spawn-site
obstruction, distance culling and particle budgets still govern admission,
and a particle lives until it would be invisible. The result is fewer particles for the same density,
which matters at the 60,000 live particles a busy base reaches. The per-tick arithmetic uses rational
stand-ins for the exponentials, because it runs for every live particle 64 times a second. All of it
lives in `SphereSmokeParticles` and `SphereParticleMotion` as pure arithmetic, which is what lets
the plume be tuned and tested without a running game. The per-parcel appearance is kept separate
from the sphere sizing so that a sheet-shaped particle for widely spread smoke can take the same
matter later. Embers stayed on stock cube particles, since a bright speck is what the engine's
opaque cube pass is already good at.

**Verification order.** Motion first via the fallback spike; then static particles to confirm
orientation, spin, and that OIT compositing is correct (wrong blend weights show up as particles
that vanish or blow out against other transparents); then depth fade against a wall and a floor,
checked at both SSAA 1 and 2, since a wrong frame-size uniform only misbehaves when SSAA is not
1; then threading under fast flight across chunk borders; then budget saturation.

### 2.11 Decorative wisps

**Status:** implemented

Vanilla's smoke quads over fires are patched out (2.8), and the parcel plume they give way to only
starts a little above the flame. Up close, a lit fire needs the thin wisps that rise straight off it.
They are decoration, not gas: they carry no smoke, need no server and ignore parcels, so a fire
draws them purely because it is lit.

Each wisp is one instance of a shared ribbon mesh. The CPU says only where a ribbon starts, how
tall and wide it is, and its seed; the vertex shader sways and billboards it, and the fragment
shader breaks it up with the plume's own noise volume streaming upward. A fire's seeds come from
its block position, so its wisps keep their shape from frame to frame.

A wisp stops below the first collision box above its origin, measured on its first draw and then
once a second, so a wisp under a ceiling is shortened rather than drawn through it.

Candles and chandeliers are always lit but have no block entity, so they have no lifecycle to
register from. The engine already visits every such block near the player with client particle
ticks, so those ticks report the block and a block that stops being reported expires; breaking
it, or walking away, removes its wisps within a couple of seconds.

Which fires draw wisps is per-block JSON, like emission (2.9), and uses the same lit tests. That
test is a *name* resolved by reflection, so it carries the same risk: a renamed vanilla member
leaves a fire that never draws wisps. Where a wisp starts is authored for a north-facing block and
turned by the block's facing variant.

### 2.12 Smoke from carried items

**Status:** partial — built and unit tested, not yet checked in game; held placement, worn placement
and landed projectiles are unverified.

A torch in a hand, a burning helmet or a firebomb lying where it landed gives off smoke like a fire
does. The source is the entity, not a block: `realsmokecarried` ticks through the emitter schedule,
keeps one stored-smoke counter per hand, gear slot or ground stack, so two torches give two plumes,
and releases at a point rather than into a block above. A carried source never goes out, so its
backlog is capped at one parcel instead of building without limit while its vent stays crowded.
Like every emitter it runs whenever its chunk is fully loaded, whoever is watching. Smoke leaves with half the carrier's
velocity, so a running torchbearer's plume trails the torch rather than being dropped dead behind
it, without coasting on past a carrier that has stopped: quadratic drag barely slows smoke at
walking speed, and a parcel is released only every second or two. On top of that it gets the same upward
kick a fire's vent gives (`SmokeUtils.VentVerticalSpeed`), and it starts a little above the emitting
point so it does not begin inside the item's model.

The point is authored once, in the item's own model coordinates, and moved through the same
transforms the client draws the item with: hand transform and attachment point, the body element a
wearable is step-parented to, or the ground transform. The server frees those transforms once it
has sent them to clients, so each smoking item's are kept on its compiled config at asset finalize. A carrier the server does not pose emits at
eye height instead. A player's body yaw is the one its client reports, since the server never turns
a player's body itself. Only body yaw is reproduced, and a wearable's offset inside its own shape is not,
so a long item worn on the back emits from the element it hangs on. Slot-specific parent overrides
(saddle-style attachable slots) are internal to the engine and are not followed; the attribute's
`element` names a parent explicitly.

### 2.13 Smoke from moving entities

**Status:** partial — built and unit tested, not yet checked in game.

A locomotive, a steam cart or any other mod's entity can smoke on its own, without carrying a
smoking item: `realsmokeemitter` is the entity counterpart of the block emitter. It shares carried
smoke's source model, because both are a point that moves: a backlog capped at one parcel, release
at a point with half the source's velocity, and the vent's upward kick. Production and temperature
may be constants or members read every tick, since an engine's output varies with its throttle and
firebox. A member is looked up on the entity first and then on each of its behaviors, since a mod
is as likely to keep that state in a behavior as on its entity class; the lookup waits for
`AfterInitialized`, because a behavior listed after this one does not exist yet in `Initialize`.
A bad property or a member that cannot be found logs one warning per entity code and silences
that entity, rather than throwing, because a throw in an entity behavior breaks that entity
spawning at all.

`emitFrom` is authored in the entity's own shape coordinates and placed through the client's
entity model matrix, including pitch and roll about the middle of the selection box, so a train
on a slope vents from its stack. Mounting, climbing and swimming bob are not reproduced; nor is
the pose of an animated element.

### 2.14 Other mods reading smoke

**Status:** partial — built and unit tested, not yet checked in game; publishing into the object cache
runs only in a live server.

Another mod reads smoke through two delegates RealSmoke puts in `ICoreAPI.ObjectCache`, not through a
RealSmoke type. A direct reference makes the caller fail to load when RealSmoke is missing and fail at the
call when an older RealSmoke lacks a method; a keyed lookup with a type check turns both into an empty
result, and keeps the caller from having to isolate RealSmoke types from the JIT. A key's delegate type is
fixed for good, so a changed signature is a new key. That also rules out optional parameters, which a
plain `Func` cannot carry: `isSmokeNear` takes its minimum explicitly, and treats one below 1 as 1 so that
0 does not mean "always".

The query is a sphere, the shape a caller means by "within", rather than the cylinder asphyxiation and
pumps use. Its radius is clamped so a mistaken call cannot walk the whole index, non-finite input reports no
smoke instead of reaching the index, and a call off the server main thread throws, since the parcel store
is mutated there without locks. The amounts are the same smoke units every emitter uses; the API document
gives reference points rather than a derived density.

## 3. Technical architecture

**Status:** reference

### 3.1 The C#–JSON seam

**Status:** reference

Behavior names, the entity class name, and the vanilla member names used in `properties` blocks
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
The packed store and one-block spatial index bound work to existing parcels; environment readings,
cell faces, flows and passage tables are cached per block while read, so a parcel's movement
costs one record lookup and some arithmetic rather than a walk of nearby collision boxes, and the
flow search runs only when a block's record has expired and table builds only when its geometry
has changed; structural mutations share one maintenance pass, and
replication encodes each parcel once per simulation slice however many players see it, into packet
buffers it reuses from one interval to the next. Parcel state holds no heap objects, so the
per-step read, merge and split paths do not feed the garbage collector. Merging,
dissipation and the global cap remain the hard bounds and should not be removed without a replacement.
Minimum framerate matters as much as average cost, so periodic work is staggered rather than
batched: each 100 ms step is worked over five 20 ms slices of parcels, block caches expire one
hashed slice per step and one cache per slice, and the merge pass takes a fifth of the nearby pairs per step. A slice is
chosen past the slow-work slice so a step's dissipation and spread do not all land on one slice.

One server dispatcher owns physics, emitter and replication cadence rather than leaving them to
independent engine timers, and gives every 20 ms slice a share of each instead of a burst of one on a
chosen phase: a slice's share of parcels moves, one cache ages, a fiftieth of the emitters tick and a
bounded batch of replication is selected, encoded and sent. Uniform slices beat separated phases here
because the peak frame is what hurts, and a phase that carried a whole job was that peak. Cache upkeep
passes are ordered so that each cache still ages ahead of the caches that read it, and the chunk map's
clear still opens the step. The client's own spawner and particle thread cannot share that timeline and
are spread locally. After a stall the dispatcher runs at most two 20 ms slices
per callback and drops debt beyond 0.5 s: physics keeps fixed steps, replication supersedes work still
pending, and cosmetic spawning visits a bounded number of replicas per tick instead of replaying a
backlog. These are work-count bounds, not time bounds, and the reduction in frame-time overlap has not
been measured; that is done in game.

On the client a shorter listener interval buys nothing, because the engine triggers game tick listeners
once per rendered frame and runs every listener already past its interval: at 60 fps a 10 ms listener
and a 2 ms one both fire once per ~16.7 ms frame. Spreading client work therefore means fewer items per
callback, or one pass per frame — not a finer cadence. Revision decode and spawn-cycle preparation are
the costly main-thread passes and are both driven by the replication interval, so they are made
mutually exclusive per frame, with contention alternating so that neither starves when a decode outlasts
a cycle. Particle simulation stays on its own thread, where it does not compete for the frame at all.

Replication sends full state every 200 ms, so its bandwidth is records per player times players.
Deltas were removed because a moving plume changes every interval and they saved nothing in that
worst case. The bound on bandwidth is `MaxBandwidthMegabitsPerSecond`, turned into records per interval
and shared max-min fairly using each player's interest count from the previous interval, so the cap
lags demand by 200 ms and a newly joined player counts as unbounded demand until measured. Because the
cap is counted in records, a smaller record admits more parcels at the same bandwidth rather than
lowering it: the record is quantized for that reason. Position is absolute fixed point, not relative
to a per-packet origin, so one encoding still serves every player; temperature travels instead of
energy so the client never divides a quantized energy by a quantized amount. Spreading players across 20 ms slices,
and each player's own selection, encoding and sending across several of them, flattens the server's
per-tick cost without reducing its total; with one player only the second of those spreads it.

Rendering is the client's problem and is deliberately decoupled, so particle count can be tuned
without touching the simulation.

### 3.4 Sides

**Status:** reference

Simulation is server-side. The client receives full-state parcel revisions and draws particles from a
visual replica store; it does not receive smoke parcels. The server and client poll their own config
files once per second. Valid server edits take effect at runtime; smoke distance travels with parcel
replication even when parcels have not changed, and enabled changes travel on the same channel. The sphere
render range follows that distance. The server also transmits ambient temperature, source and peak
heights, and semiporous state. The client uses those for
render culling, nearest-first queue admission, particle buoyancy, growth and ember suppression. Smoke
release frequency and square particle appearance remain client-owned preferences.

The authoritative parcel store exists only for a server session. Neither saves nor chunk lifecycle
events write or restore smoke; shutdown does not clear parcels explicitly. The process releases its
memory, and active emitters create new parcels when the server starts again. A parcel is removed on
the first physics step it spends in an unloaded chunk, whether its chunk unloaded or it drifted out of
the loaded world.

### 3.5 What is tested, and what cannot be

**Status:** implemented

`RealSmoke.Tests/` exists and runs as part of the build. It covers the logic that survives outside a
running world: packed parcel operations, spatial queries and deferred maintenance, per-step environment
caching, replication revisions, packet assembly, the per-player cap and interval slicing, interest,
allocation gates, gas-side selection, vented-fuel
arithmetic, particle descriptions and the decorative wisps' mesh, placement and instance layout.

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

- `RealSmoke/src/Server/Simulation/` — authoritative parcels, physics and collision.
- `RealSmoke/src/Server/Emission/` — smoke production, venting, pumps and per-block configuration.
- `RealSmoke/src/Server/Api/` — what other mods call to read smoke.
- `RealSmoke/src/Client/Particles/` — smoke rendering and stock ember particles.
- `RealSmoke/src/Client/VanillaSuppression/` — Harmony patches for vanilla client particles.
- `RealSmoke/src/Client/Config/` — the one client-owned preference and its loader.
- `RealSmoke/src/Shared/` — mixed-side or common types, replication and mirrored server config.
- `RealSmoke/src/ModSystem.cs` — mixed-side registration and lifecycle entry point.
- `RealSmoke/assets/realsmoke/patches/` — every point at which this mod touches a vanilla block.
- `RealSmoke.Tests/` — the tests, one file per area of behavior.
- `CakeBuild/` — the build.

The rule for a new file: place it under the side that owns its behavior, or under `Shared/` when
both sides use it. Group related files by domain within that side. The layout reflects ownership,
not C# namespaces; existing type names remain stable across the move.

## 5. Roadmap

**Status:** reference

1. Spiraling sphere particles (2.10), starting with the motion spike.
2. A second gas, which is what would finally test whether the abstractions in 3.2 hold.
3. Continued tuning of particle appearance, which is where most of the recent released changes
   have gone.
4. A sheet-shaped smoke particle for smoke spread very thin — at low density, in strong wind, or
   after seeping through thatch and other semiporous blocks. It takes the same
   `SmokeParcelAppearance` the spheres do and sizes it by area instead.
5. Distance and pool-headroom level of detail for the sphere count. Because count sets grain
   rather than density, far plumes can be drawn with a few larger particles at the same density.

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
