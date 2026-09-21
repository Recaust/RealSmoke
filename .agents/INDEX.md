# RealSmoke — feature index

Fast lookup: feature → implementation. This file answers *where a feature lives*, and only that.
Three questions, three places to ask them:

| Question | Where it is answered |
| --- | --- |
| Where is a given name defined, and who calls it? | `.agents/tools/symbols.py` |
| Where is the authentication system implemented? | this file |
| Why does it work this way? | [PLAN.md](PLAN.md), the code, the tests |

An entry is a pointer, not documentation: the core file, the integration points a reader would
not guess, and the exception that would otherwise be got wrong — the entry that says a module
delegates its real work elsewhere, or that a named feature has no module of its own at all.
Detail that becomes redundant the moment the file is open belongs in PLAN.md or in the code. An
index long enough to need searching has stopped being an index.

Keep it current as features are added, moved, or re-scoped (see AGENTS.md).

`.agents/tools/index_check.py` runs as part of the test suite and fails when an entry names a
path that no longer exists, when an entry names code that exists nowhere in the tree, or when a
source file is named neither here nor in `.agents/index_baseline.txt`.

**Only real files go in backticks.** That is what lets the checker tell a path from prose. When
an entry needs to say that some module does *not* exist, write the name as plain prose instead:
"there is no notifications module; the queue writes directly". The same applies to a name a
future feature will carry — until the code exists, it is prose, or an entry in
a NAMES_WITHOUT_CODE entry in `.agents/tools/project_conventions.py`.

---

## Mod entry point and registration

- **Everything the game is told about this mod** — `RealSmoke/src/ModSystem.cs`. `StartPre` loads
  the config, publishes `RealSmokeEnabled` into world config so JSON patches can branch on it,
  resets `SmokeUtils` counters, and applies the Harmony patches. `Start` registers the four names
  the assets refer to by string: the entity class `EntitySmoke`, the entity behaviors
  `entitygasphysics` and `entityasphyxiate`, and the block entity behaviors
  `BlockEntityBehaviorRealSmokeEmitter` and `BlockEntityBehaviorRealGasPump`.
- The exception worth knowing: those five strings are the seam between C# and JSON. A rename on
  the C# side that is not matched in `RealSmoke/assets/realsmoke/patches/` or
  `RealSmoke/assets/realsmoke/entities/gas/smoke.json` fails silently at world load, not at build.
- **Admin commands** — also `RealSmoke/src/ModSystem.cs`, registered in `StartServerSide`:
  `/realsmoke disable`, `enable`, `despawn` (entities, via `ClearSmoke`) and `clear` (blocks from
  version 0.6.5 and earlier, via `Legacy_ClearSmokeInArea`). The two removal commands are not
  interchangeable; `clear` exists only for worlds that predate the entity rewrite.

## Gas simulation core

- **The gas entity itself** — `RealSmoke/src/Gas/EntityGasBase.cs`. The thermodynamic substrate
  every gas shares: amount, pressure, temperature, buoyancy, diffusion, and transfer between two
  gas entities. It also defines the hooks a concrete gas answers for itself — `Ignite`,
  `Explosive`, `Corrosion`, `Asphyxiating`, `OnEntityTouch`, `OnBlockTouch`.
- **The one concrete gas** — `RealSmoke/src/Gas/Smoke/EntitySmoke.cs`. Smoke is currently the only
  subclass, so `EntityGasBase` is a generalization on paper rather than one proven by a second
  implementation; the split is nonetheless where temperature and pressure behavior lives versus
  where smoke-specific merging, spreading and dissipation live. `OnGameTick` is the simulation.
- **Movement and collision** — `RealSmoke/src/Gas/EntityBehaviorGasPhysics.cs` drives buoyancy,
  drag, wind and random walk each physics tick, and contains the anti-trapping logic
  (`PostCollisionMove`, `PreventTrapping`) that keeps a gas entity from wedging inside geometry.
  It does *not* use the engine's collision tester: `RealSmoke/src/Gas/CollisionDetection.cs`
  supplies `RSCollisionTester`, a fork that additionally understands the `porous` and
  `semiporous` block tags, so smoke can seep through a grating or a fence.
- **Which blocks are porous** — the tags are applied to vanilla blocks by
  `RealSmoke/assets/realsmoke/patches/tag-porous.json`, not declared in C#.
  `GasUtils.IsAdjacentSidePorous` in `RealSmoke/src/Gas/GasUtils.cs` answers the per-face question.
- **Population control** — `RealSmoke/src/Gas/GasEntityPool.cs` recycles despawned gas entities
  rather than allocating new ones, and `GasUtils.NearbyGasExceeds` is the chunk-walking density
  query that callers use before adding more gas. Both matter because entity count, not
  arithmetic, is what costs frames here.

## Smoke production

- **Emitters** — `RealSmoke/src/Gas/Smoke/BlockEntityBehaviorRealSmokeEmitter.cs` is attached to
  vanilla blocks by `RealSmoke/assets/realsmoke/patches/realsmokeemitter.json`, which is also
  where each block's smoke rate, carbon and moisture content, and venting rules are set. The
  behavior decides how much smoke a lit block owes per tick, then finds somewhere to put it.
- **Where smoke comes out** — `RealSmoke/src/Gas/Smoke/SmokeUtils.cs` holds the venting search
  (`TryVentSmoke`, `TryMultiVentSmoke`, `ChimneyOutputPosition`) and the global entity budget
  `MAX_SMOKE`, together with the pool-aware spawn helper `GetSmokeEntity`. The emitter's chimney
  search caches its answer and rechecks on an interval, so a chimney built after the fire is lit
  is picked up late rather than never.
- **Moving smoke through a chimney** — `RealSmoke/src/Gas/BlockEntityBehaviorRealGasPump.cs`,
  attached by `RealSmoke/assets/realsmoke/patches/realgaspump.json` to chimney courses and stick
  layers. A pump is a block that takes gas from one side and pushes it out another; a chimney is
  a stack of them rather than a single modelled flue.
- **Suppressing vanilla smoke** — three separate mechanisms, all of which have to agree.
  `RealSmoke/assets/realsmoke/patches/remove-smokeparticles.json` deletes the particle
  declarations from the firepit, charcoal pit and chimney course;
  `RealSmoke/assets/realsmoke/patches/remove-blockbehaviorchimney.json` removes vanilla's own
  chimney behavior; and where the particles are emitted from compiled code rather than JSON, the
  Harmony transpilers `RealSmoke/src/Gas/Smoke/Harmony_BlockEntityBeeHiveKiln.cs` and
  `RealSmoke/src/Gas/Smoke/Harmony_BlockEntityStoneCoffin.cs` branch around the emitting IL. Both
  transpilers match on an opcode sequence, so they are the first thing to check after a game
  update.

## Rendering

- **The plume** — the sphere particle system, which is what a player actually sees. Smoke is
  invisible as an entity (`renderer: "Dummy"` in
  `RealSmoke/assets/realsmoke/entities/gas/smoke.json`); `EntitySmoke.SpawnSmokeParticles` asks
  the system for spheres each particle tick.
  `RealSmoke/src/Gas/Smoke/Particles/SphereParticleSystem.cs` is the client-only ModSystem and OIT-stage
  renderer, owning the simulation thread, the ring of update buffers, the free list and the live
  cap. `RealSmoke/src/Gas/Smoke/Particles/SphereParticle.cs` is one particle and, in `UpdateBuffers`, the
  per-instance memory layout the shaders read. `RealSmoke/src/Gas/Smoke/Particles/SphereParticleMesh.cs`
  builds the icosphere each puff is drawn from, and the instance buffers, `RealSmoke/src/Gas/Smoke/Particles/SphereParticleBudget.cs` turns
  the client's `particleLevel` setting into a pool size, and
  `RealSmoke/src/Gas/Smoke/Particles/SphereParticleMotion.cs` holds the age, size, opacity and spin
  arithmetic, plus the per-particle noise seed the fragment shader indexes its noise field with.
  `RealSmoke/src/Gas/Smoke/Particles/SphereParticleDepth.cs` reads the near and far planes back out of the
  projection matrix, because the engine's own copies are out of reach of a mod and the shader's
  soft-particle fade is wrong without them.
  `RealSmoke/src/Gas/Smoke/Particles/SphereParticleImmersion.cs` rations the fog a puff draws when
  the camera is inside it. That fog is a full screen of shading per puff, and a plume puts the
  camera inside a dozen at once, so the frame lets only the nearest few draw and raises their
  extinction to carry the rest; the shader applies the cutoff it is handed in
  `immersionWithinBudget`, and puffs past it are clipped away rather than discarded per fragment.
  `RealSmoke/src/Gas/Smoke/Particles/SphereParticleOcclusion.cs` decides where a puff is cut off by
  terrain. A puff's collision proxy stands in for its centre alone, because `Cuboidd`'s push-out
  does nothing for a box already overlapping a block and a proxy sized from the growing radius drove
  puffs into that state against any wall, after which they passed through the world freely. The puff
  is therefore free to overlap terrain, and its volume is cut against the solid cells around it in
  the fragment shader instead: a world-space test, because the depth buffer can only hide the part
  of a puff behind a wall, never the part emerging from the far side. This file holds the bit
  assignment for the 6 face and 12 edge neighbours, which `SphereParticle.SlowTick` fills whenever a
  puff crosses into a new block and `particlessphere.fsh` mirrors in `occlusionBitFor`. The two
  copies are a C#-to-asset seam the compiler does not check. `SlowTick` also retires a puff whose
  centre is inside a block, which is the only way one that started there can ever stop.
- **How a parcel of smoke becomes spheres** — `RealSmoke/src/Gas/Smoke/Particles/SphereSmokeParticles.cs`. It is
  the whole appearance layer: how many puffs a parcel is worth, which of steam, soot or unburnt
  fuel each one is, and the colour, opacity, size, growth, lifespan and spin that follow. It is
  pure arithmetic with no engine dependency, which is the point — it is where the plume is tuned
  and the only part of the rendering path that can be tested.
- **Embers only** — `RealSmoke/src/Gas/Smoke/Particles/EmberParticles.cs`, reduced to `Create`.
  Embers are still stock glowing cube particles, because the sphere system draws alpha-blended
  puffs and an ember is neither. The quad plume that used to live here, and the
  CustomEvolvingNatFloat reflection helper that gave it a sinusoidal opacity curve, are both gone;
  they were deleted when the spheres replaced them, so neither name exists in the tree any more.
- The shaders are assets, not code: `RealSmoke/assets/realsmoke/shaders/particlessphere.vsh`
  scales the sphere uniformly, tumbles the noise field with the particle's spin and hands the
  fragment stage the view ray in the puff's own frame, and
  `RealSmoke/assets/realsmoke/shaders/particlessphere.fsh` does the OIT write, the soft-particle
  depth fade, and the short march through 3D noise along the sphere's own chord that gives each
  puff its volume, its ragged silhouette and its churning interior. The vertex stage also decides,
  once per instance, whether the camera is outside the puff or inside it, because none of that
  shading describes a puff the camera is inside: outside, it fades the whole puff out as the
  camera closes in; inside, it flattens the puff's vertices onto the near plane to cover the
  screen and the fragment stage draws immersion fog instead, opacity coming from the length of
  the view ray that lies inside the puff's sphere and in front of the depth buffer. Both depend on uniforms the engine sets for its own shaders but not for a mod's —
  `zNear`, `zFar`, `liquidDepth`, `cameraUnderwater` and `waterMurkColor` — which
  `SphereParticleSystem.BindSceneDepth` uploads by hand. They are registered by name from `SphereParticleSystem.LoadShader`, which is another
  C#-to-asset seam the compiler does not check — and, since the deletion above, the mod's most
  fragile engine coupling after the Harmony transpilers. A shader that fails to compile means no
  smoke at all.
- `/realsmokespheres` is a client command registered by the system itself, spawning a ring of puffs
  for inspecting orientation, spin, blending and the depth fade.

## Asphyxiation

- **Players choking in smoke** — `RealSmoke/src/Gas/EntityBehaviorAsphyxiate.cs`, attached to the
  vanilla player entity by `RealSmoke/assets/realsmoke/patches/asphyxiation.json`. Tracks breath
  held, coughing and damage. The behavior is added unconditionally; whether it does anything is
  gated at runtime by `RealSmokeConfig.Instance.Asphyxiation`.

## Configuration

Two unrelated things are both called configuration here, and confusing them is the easy mistake.

- **Mod-wide settings, from a config file on disk** — four files under `RealSmoke/src/Config/`.
  `RealSmoke/src/Config/RealSmokeConfig.cs` and
  `RealSmoke/src/Config/RealSmokeClientConfig.cs` are the shapes — the knobs a player edits;
  `RealSmoke/src/Config/ConfigManager.cs` and `RealSmoke/src/Config/ClientConfigManager.cs` load
  them from disk, mirror them into world config so the client learns the server's values, and
  save them back. The server config is authoritative for everything except
  `ClientSmokeThickness`, which is the one setting a player may set for themselves.
- **Per-block settings, from the JSON that attaches a behavior** —
  `RealSmoke/src/Gas/Smoke/SmokeConfigTranslator.cs`. It compiles the `properties` block of a
  patch into a reusable configurator, caching by config key so a thousand firepits share one
  compiled config. `ReflectionHelper` in the same file is how a string like `"IsBurning"` or
  `"CoolNow"` in JSON becomes a call against the vanilla block entity — which is why those
  strings break on a game update with no compile error.
- Despite the filename, `SmokeConfigTranslator.cs` also holds the gas pump's configuration types;
  it is the whole per-block config layer, not a smoke-only one.

## Handbook and localization

- `RealSmoke/assets/realsmoke/config/handbook/realsmokeguide.json` declares the in-game handbook
  page; its title and body are language keys, resolved from the lang files. The lang directory is
  deliberately outside the indexed set (see `.agents/tools/project_conventions.py`): adding a
  translation should not fail this check, while adding a patch should.

## Tests

- **What the mod's own tests cover** — `RealSmoke.Tests/`, one file per area. They exercise only
  what runs without a world: `RealSmoke.Tests/GasThermodynamicsTest.cs` covers transfer, heat and
  buoyancy on `EntityGasBase`; `RealSmoke.Tests/SmokeContentTest.cs` covers how carbon, moisture
  and unburnt content mix when smoke joins smoke; `RealSmoke.Tests/GasEntityPoolTest.cs` covers
  the reuse pool; `RealSmoke.Tests/GasUtilsTest.cs` covers which side of a block gas enters
  through and the drag curve; `RealSmoke.Tests/UnburntContentTest.cs` covers the vented-fuel
  formula; `RealSmoke.Tests/SphereParticlesTest.cs` covers the puff mesh being a closed, outward-facing sphere, the per-instance buffer
  layout, the pool sizing and the spin arithmetic; `RealSmoke.Tests/SphereParticleOcclusionTest.cs`
  covers the neighbour-cell bit assignment being a bijection, the mask surviving the float it is
  carried to the shader in, and partial blocks such as slabs and fences never clipping;
  `RealSmoke.Tests/SphereParticleDepthTest.cs`
  covers reading the depth planes out of a projection matrix, including the corrupt and infinite
  cases; `RealSmoke.Tests/SphereParticleSeedTest.cs` covers the per-particle noise seed staying in
  range and spreading across the field; `RealSmoke.Tests/SphereParticleImmersionTest.cs` covers
  reading the eye back out of a view matrix and rationing the full-screen fog layers, including the
  zero-radius and NaN cases that would otherwise reach the shader as a cutoff; and `RealSmoke.Tests/SphereSmokeParticlesTest.cs`
  covers the appearance layer — flavour mixing, colour, the size and opacity curves, and the
  per-puff variance; and `RealSmoke.Tests/ShaderSourceTest.cs` holds the shader assets to ASCII,
  because the engine measures a shader's length in characters while sending it as UTF-8, so one
  accented letter or em-dash in a comment silently truncates the end of the file and the whole
  program fails to compile against a line that is perfectly correct. Between them that is everything of the rendering path that runs without a GL
  context, which is deliberately everything except the renderer and the simulation thread.
- The exception that matters: **most of the mod is not covered and cannot be.** Anything reached
  through `OnGameTick`, block accessors, chunk lookup, GL state or the Harmony patches needs a
  running world. There is no longer any test that fails on a game update rather than on a code
  change; the one that did asserted against the engine particle internals the deleted
  CustomEvolvingNatFloat helper reached into, and it went when that helper did.
- Tests compile against the game assemblies like the mod does, so `VINTAGE_STORY` must be set or
  `RealSmoke.Tests/RealSmoke.Tests.csproj` fails the build with that as its message. See
  PLAN.md's testing section for what is deliberately left untested.

## Build

- **The build** — `CakeBuild/Program.cs`, invoked by `build.sh` or `build.ps1`. Validates every
  JSON asset, builds the mod, runs the tests, and packages it into `Releases/`. The JSON
  validation task is the reason a malformed patch fails at build rather than at world load;
  `SkipJsonValidation` turns it off, `SkipTests` turns off the test run and `SkipAgentChecks` the
  documentation checks.
- Mod metadata — version, dependencies, the supported game version — lives in
  `RealSmoke/modinfo.json`, which the packaging step reads.
