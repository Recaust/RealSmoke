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
  toward a smaller number of larger parcels over time rather than growing without bound.
- Dissipation. Every parcel loses substance on a timer and is removed below a threshold, which
  guarantees termination even if nothing else applies.

A query through the smoke spatial index is what emitters use to decide whether the area already has
enough smoke. Emitters also skip work
entirely when no player is nearby: smoke nobody can see is smoke nobody needs simulated.

### 2.3 Movement, collision and porosity

**Status:** implemented

Gas moves under buoyancy, drag, wind and a random walk, with buoyancy derived from its own
temperature against the ambient. Smoke crowding into a cell next to denser smoke is pushed away
from it: each parcel feels the amount of smoke in the six neighboring cells, read from the
spatial index, rather than repelling every nearby parcel pairwise. A closed side face pushes back
as if it held as much smoke as the parcel's own cell; pushed only by open neighbors, smoke was
driven into walls and gathered in corners, which no gas does. Ceilings and floors do not push:
how far smoke sits from them is the ceiling layer's job.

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
A parcel is trapped when its cell has no flow out, or when it is stagnant: it has stayed within a
block of an anchor point for a few seconds, which catches smoke backed up in a room whose exit is
too slow for it. A pair of trapped parcels may merge up to the largest parcel rather than half of
it: fine parcels exist to spread, and trapped smoke has nowhere to spread to. The anchor is a point
rather than a block so smoke jittering across a block boundary does not reset it, and its time is
the physics step it was set at, compared against the step counter, so no per-parcel timer ticks.
Requiring a climb of several cells, rather than one open cell overhead, keeps smoke from settling
into a shallow recess beside the real exit.

A cell is not always one space. A voxel wall through the middle of a chiseled block seals none of
its faces, so whole-cell flow aimed smoke straight through it. Each chiseled block's empty voxels
are therefore split into regions no path of empty voxels joins, each known by the faces it
reaches; the search treats each region as a cell of its own, and a parcel takes the flow of the
region it is in. Only spaces reaching a face count, and past eight regions the rest are merged,
which can only let smoke through, never wall it in. A pump drawing from below (a chimney course)
counts as open above the cell it draws from, even though its floor is sealed: the flow leads smoke
under it, where it waits against that floor to be pumped.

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
the steps by cohort; one whose seven cells read the same (the engine hands back the same box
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
fire backs up. The chimney search is expensive, so it is cached and rechecked on an interval;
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
what a chimney *is*. The flow search knows only that a block's pump draws from below (read from
the block type, since the block entity may not exist yet when smoke first reads the block), and
routes smoke into the cell it draws from. It also means a pump can be pointed sideways or used for something other
than a chimney later without new machinery.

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
ember is a bright speck rather than an alpha-blended puff and the engine already draws that well.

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
to validate. A puff today rises under buoyancy, drifts with the parcel's motion, grows, fades and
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

**Puff appearance.** A flat disc reads as flat however it is shaded: orbit the camera and a
world-oriented disc sweeps through edge-on, where it has no area at all. The particle is a
sphere instead, and the fragment shader treats that sphere as a volume rather than a surface.

**Square particle preference (implemented).** `SquareSmokeParticles` in
`RealSmokeClient.json` selects flat, screen-aligned square puffs and reloads through the existing
client config poll. This second client preference changes only rendering, so clients may choose
different styles without disagreeing about authoritative smoke or asphyxiation. The vertex shader
passes view-space surface positions, center and radius; the fragment shader projects onto the
camera-facing plane through the center and clips to the tunable `SquareHalfWidthInRadii`.
The carrier still tumbles, but the mask does not. Its coarse silhouette may clip square corners
at some angles; the half-width is a shader constant for manual tuning. Square mode mixes soot and
pale colors uniformly, using their existing crease shading factors to darken the flat tint,
and skips noise, grazing fades and terrain soft fading. Reconstructed plane
positions drive neighbor-block clipping, fragment depth testing and OIT depth weights instead
of the curved carrier surface. Proximity fades and fog remain. Writing fragment depth may cost
early depth rejection on GPUs; sphere mode explicitly retains its original fragment depth.
Wisps and immersion retain their existing look.
Config reload behavior is unit tested; actual shader rendering requires in-game verification.

**Puff visibility and thickness (implemented).** The particle's base alpha already accounts for
matter, dilution, evaporation and age. Applying another extinction calculation in the shader
made some visible square particles nearly invisible as puffs. Internal procedural structure now
varies alpha around that base with named multipliers from 0.5 to 1.5, clamped at output; pale
matter is no longer given a separate opacity reduction. Procedural outlines, grazing fades,
terrain fades and camera fades remain. Each particle indexes its own slice of the noise field,
which drifts with time and tumbles with the particle's spin. The seed rides in a spare scale
channel rather than widening the vertex layout.
`ClientSmokeThickness` scales release frequency around the default setting of 5, rather than
scaling parcel matter. Individual puff opacity, size and lifetime therefore stay independent of
that preference. Invalid release rates and time steps leave the spawn clock unchanged. Spawn
arithmetic is unit tested; shader appearance still requires in-game checks for soot, steam and
mixed smoke, including switching styles and checking wispy edges.

Lighting the sphere evenly would give back the ball it is. The shader darkens the underside
against the top, which is the cue the eye reads as a shape with a near side and a far side.

Back faces are culled, so each puff contributes one shaded layer rather than two. None of this
describes the puff once the camera is inside it: the front and back surfaces swap, the near plane
slices triangles, and the exterior shading no longer describes the view. The
fragment shader fades a puff out over a span measured in its own radii as the camera approaches,
so it is gone before it can be entered.

A puff near the eye draws nothing; one full-screen pass stands in for all of them. Measured in
game, the frame rate in a plume was bound by fill rate: with the fragment shader reduced to a flat
color it was as slow as ever, a lower render resolution recovered it, and clipping every puff in
the vertex stage removed the cost entirely. Each puff within about 1.6 radii of the eye covers the
whole screen with six blended OIT writes, and a plume stacks dozens. The proximity fade therefore
starts at 3 radii, where a puff covers about a tenth of the screen, and ends at 2. The client
gathers up to 32 of the puffs the fade has removed most of, and after the transparent pass has
merged, one full-screen pass draws them where they are: each pixel sums its view ray's chord
through every gathered sphere, cut short by the eye and by the depth buffer's first solid surface,
weighted by how much of that puff's silhouette the fade removed and by world-anchored rising noise,
and blends smoke lit as the engine lights the puffs. A first version turned the faded puffs into a
uniform fog around the eye instead; since the fade reaches three radii, that fogged the whole view
while the eye was still well outside any puff. Puffs do not write depth, so a puff seen through
the immersion pass is dimmed as if it stood at the terrain behind it.

Once the eye is inside puffs, the smoke around it hides most puffs further off, so the client
remembers how deep the eye sits, thickening over a quarter second and thinning over a second after
it leaves so puffs drifting across the eye do not flash it. From that it works out the distance at
which smoke of typical density lets through under 5% of the light, and the vertex stage clips every
puff whose nearest surface lies beyond it, thinning them over the last 30% so none pops. Smoke too
thin to hide anything within ten blocks culls nothing.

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

What it does not do is spiral. `SphereParticle.TickNow` ages the puff, grows it, fades it, rolls it
along its actual displacement and integrates buoyancy and velocity — but its path is a drifting rise, not a
helix. That is deliberate, and the verification order below says why.

**Particle drift variation (implemented).** Each spawn draws independent velocity offsets on
X, Y and Z around the parcel's planned motion. One full spread range is calculated as
`0.3 + 0.03 * ClientSmokeThickness`, using the raw 1–10 preference rather than its normalized
spawn-rate multiplier. `BaseDriftSpread` and `DriftSpreadPerThickness` tune that formula.
Each axis draws independently within plus or minus half that range. Separate draws remove the diagonal correlation and shared rise speed that
kept a batch moving together. Buoyancy acceleration remains unchanged. Spawn variation is
unit tested; visible separation and collision behavior still require in-game verification.

Replacing the stock quad plume meant rebuilding the appearance the engine used to supply, and
it is rebuilt as a model of how smoke actually looks rather than as a set of fade curves. Each puff
carries a fixed amount of visible matter: soot and unburnt tar, which persist, and condensed
steam, which evaporates. Water vapor hotter than it can condense carries none. A plume widens
with height, so a puff's start radius grows with how far its parcel has climbed, and the puff
keeps widening as it rises. Because its matter is fixed, the depth through it falls with its
cross-section, and a puff thins by spreading, not on a timer. A puff is not one color: its body
is the soot and its highlight the pale tar and steam, carried as a second per-instance color
with the pale share of the puff's depth. The fragment shader lays the pale color into the wispy,
low-density edges, where a plume mixes with the air, and lights it more strongly on top than the
soot. The soot core is a fixed size and the soot share sets only how dark it is, because a core
that shrank with the soot share left a small dark spot in a pale puff that read as an eye; as the steam evaporates the highlight shrinks and turns from white towards tar. Smoke too
thin to fill a plume-wide puff visibly is drawn as one smaller wisp with the same matter. A parcel's matter is shared out over its puffs by
count times cross-section, so the number of puffs sets only how fine-grained the smoke looks;
count follows from volume and drops wherever each puff would be too faint to be worth a pool slot,
and a puff lives until it would be invisible. The result is fewer particles for the same density,
which matters at the 60,000 live puffs a busy base reaches. The per-tick arithmetic uses rational
stand-ins for the exponentials, because it runs for every live puff 64 times a second. All of it
lives in `SphereSmokeParticles` and `SphereParticleMotion` as pure arithmetic, which is what lets
the plume be tuned and tested without a running game. The per-parcel appearance is kept separate
from the sphere sizing so that a sheet-shaped particle for widely spread smoke can take the same
matter later. Embers stayed on stock cube particles, since a bright speck is what the engine's
opaque cube pass is already good at.

**Verification order.** Motion first via the fallback spike; then static puffs to confirm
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
ticks, so those ticks sight the block and a block that stops being sighted is forgotten; breaking
it, or walking away, removes its wisps within a couple of seconds.

Which fires draw wisps is per-block JSON, like emission (2.9), and uses the same lit tests. That
test is a *name* resolved by reflection, so it carries the same risk: a renamed vanilla member
leaves a fire that never draws wisps. Where a wisp starts is authored for a north-facing block and
turned by the block's facing variant.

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
hashed cohort per step, and the merge pass takes a fifth of the nearby pairs per step. A slice is
chosen past the slow-work cohort so a step's dissipation and spread do not all land on one slice.

Replication sends full state every 200 ms, so its bandwidth is records per player times players.
Deltas were removed because a moving plume changes every interval and they saved nothing in that
worst case. The bound on bandwidth is `MaxBandwidthMegabitsPerSecond`, turned into records per interval
and shared max-min fairly using each player's interest count from the previous interval, so the cap
lags demand by 200 ms and a newly joined player counts as unbounded demand until measured. Because the
cap is counted in records, a smaller record admits more parcels at the same bandwidth rather than
lowering it: the record is quantized for that reason. Position is absolute fixed point, not relative
to a per-packet origin, so one encoding still serves every player; temperature travels instead of
energy so the client never divides a quantized energy by a quantized amount. Spreading players across 20 ms slices
flattens the server's per-tick cost without reducing its total.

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
- `RealSmoke/src/Server/Performance/` — performance recording and capture output.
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
   rather than density, far plumes can be drawn with a few larger puffs at the same density.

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
