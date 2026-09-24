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
  initializes smoke helpers, and applies the Harmony patches. `Start` registers the entity behavior
  `entityasphyxiate` and the block entity behaviors
  `BlockEntityBehaviorRealSmokeEmitter` and `BlockEntityBehaviorRealGasPump`.
- **Admin commands** — also `RealSmoke/src/ModSystem.cs`, registered in `StartServerSide`:
  `/realsmoke disable`, `enable`, `clear`/`despawn` for authoritative parcels, the independent
  `/realsmoke debug [radius]` parcel overlay, and bounded `/realsmoke perf` captures.

  It does *not* use the engine's collision tester: `RealSmoke/src/Gas/CollisionDetection.cs`
  supplies `RSCollisionTester`, a fork that additionally understands the `porous` and
  `semiporous` block tags, so smoke can seep through a grating or a fence.
- **Which blocks are porous** — the tags are applied to vanilla blocks by
  `RealSmoke/assets/realsmoke/patches/tag-porous.json`, not declared in C#.
  `GasUtils.IsAdjacentSidePorous` in `RealSmoke/src/Gas/GasUtils.cs` answers the per-face question.
- **Centralized-simulation storage foundation** — `RealSmoke/src/Gas/Smoke/Simulation/SmokeParcelStore.cs`
  owns packed parcel state behind generation-checked handles. Position, velocity and previous
  position are stored as primitive `double` component arrays rather than `Vec3d[]`, because
  `Vec3d` is a reference type and an array of it stores pointers into scattered heap objects; the
  store exposes dense-index component accessors (`GetPosition`, `SetPosition`, `GetVelocity`,
  `SetVelocity`, `GetPreviousPosition`, `SetPreviousPosition`, `TryGetPosition`) for a per-step hot
  path to read and write without constructing a `Vec3d`, alongside the existing `TryGet`/`TrySet`
  boundary that still deals in `SmokeParcelState`. `SmokeParcelCommandBuffer.cs` queues create and
  remove requests during a step and applies them once a dense-index sweep is finished, since
  creating or removing mid-sweep would corrupt the packed array the sweep is walking; the parcel
  authority drains it after each simulation sweep. `RealSmoke/src/Gas/Smoke/Simulation/SmokeSpatialIndex.cs` rebuilds one-block
  occupied buckets for radius queries and each-nearby-pair-once enumeration, choosing coordinate
  probes or occupied-bucket traversal by the smaller bound and reporting probes/candidates/results;
  `RealSmoke.Tests/SmokeSpatialIndexTest.cs` covers large sparse queries and exact filtering.
  `RealSmoke/src/Gas/Smoke/Simulation/FixedStepAccumulator.cs`
  supplies the capped fixed-step schedule. `RealSmoke/src/AssemblyInfo.cs` grants `RealSmoke.Tests`
  access to these `internal` dense-index accessors via `InternalsVisibleTo`; they remain internal
  because other mods are meant to consume smoke through the controller API, not raw store slots.
  `RealSmoke.Tests/SmokeParcelCommandBufferTest.cs` covers the command buffer.
- **Parcel authority boundary** — `RealSmoke/src/Gas/Smoke/Simulation/SmokeParcelAuthority.cs` owns the
  packed store, transactional commands and handle index as the always-active authority. Its
  `Advance(SmokeParcelSimulator, float)` overload drives every live parcel through the
  store's dense-index primitive accessors directly, with no `SmokeParcelState` constructed per parcel
  per step; the separate `Advance(Func<SmokeParcelState, SmokeParcelState>)` overload remains as a
  generic, independently testable seam rather than the production hot path, since `SmokeParcelSimulator`
  requires a running world and cannot itself be driven from a test. It exposes range-query handles
  rather than entities, supports transactional merge/repel/transfer/remove commands, projects only
  authoritative parcels, clears a range with one index rebuild, and tracks one slow-step of parcel
  interaction for dissipation retention. `RealSmoke.Tests/SmokeParcelAuthorityTest.cs` covers creation,
  range clearing and disabled tick policy.
- **Versioned parcel persistence foundation** — `RealSmoke/src/Gas/Smoke/Simulation/SmokeParcelPersistence.cs`
  defines the fixed binary chunk DTO: unsigned schema version, record count, and primitive parcel fields,
  including environment, collision and simulation-timer state. It also partitions parcel states by their
  deterministic floor-to-chunk owner, including negative coordinates, and tracks each live handle's
  owner so creates, removals and chunk crossings dirty the affected chunk data.
  It validates payload size and count before reading, preserves live state on malformed or unsupported
  input, and deliberately refuses unknown schema versions. `SmokeController` flushes dirty DTOs to
  chunk mod data on world save and chunk-column unload, removes stale data when a chunk empties, and
  restores a loaded chunk only when it has no live authoritative parcels. Event ordering and legacy-save
  migration remain in-game validation work.
- **Parcel client replication** — `RealSmoke/src/Gas/Smoke/Simulation/SmokeParcelReplication.cs`
  defines the protobuf batch, parcel records, snapshot request and client-only replica store. It also
  defines the independent debug batch/state covered by `RealSmoke.Tests/SmokeParcelDebugStateTest.cs`. Batches
  are revisioned and may arrive in multiple parts; a client applies a revision only after all its parts
  arrive, rejects a delta whose base revision does not match, and asks the server for a replacement
  snapshot. `ModSystem.cs` registers the reliable `realsmokeparcels` channel, sends nearby
  parcel-state batches at the 200 ms cadence, and renders their composition through the existing sphere
  particle system. Server sessions retain allocation-free primitive source state and emit only changed
  records plus interest entry/exit; the effective interest distance is transmitted for matching client
  culling. The unused always-complete interpolation layer is removed. `RealSmoke.Tests/SmokeParcelReplicationTest.cs`
  covers multipart application, revision-gap recovery, deltas, hysteresis, nearest-first selection and
  warmed unchanged allocation. `RealSmoke/src/Gas/Smoke/Particles/SmokeParcelDebugRenderer.cs`
  draws authoritative extent crosses and velocity lines independently of normal smoke particles.
- **Parcel simulation operations** — `RealSmoke/src/Gas/Smoke/Simulation/SmokeMotion.cs` applies
  engine-independent buoyancy, random motion, drag, and independently orderable wind to a parcel velocity.
  Its force and wind methods, `SmokeCollisionRules.cs`'s semiporous-clamp and vertical-momentum methods,
  and `GasUtils.ApplyDrag` in `RealSmoke/src/Gas/GasUtils.cs` each have a primitive `double`-component
  overload that allocates no `Vec3d`; the existing `Vec3d`/`SmokeParcelState` overloads are thin wrappers
  over these for boundary and test use. `SmokeParcelStep.cs`, `SmokeParcelLifecycle.cs` and
  `SmokeParcelOperations.cs`'s `ApplyEnvironmentalHeatOrCold`/`LoseCarbon` each have a matching
  `SmokeParcelStore`-and-dense-index overload that mutates the store in place instead of constructing a
  `SmokeParcelState`; a parity test proves each store overload produces the same result as its
  `SmokeParcelState` counterpart, and an allocation test proves a full `Prepare`/`Complete` sweep across
  every live parcel costs zero bytes regardless of parcel count. `SmokeCollisionResolver.Resolve` and
  `EnvironmentSampler.cs`'s `Sample` take a store and dense index (or raw position components) rather than a
  `SmokeParcelState`, write their result back in place, and reuse a scratch `Vec3d`/`BlockPos` field
  across calls rather than constructing one per parcel per step. Environment samples are cached by
  block for each fixed step, with wind cached on its one-second cadence; cache hits, misses and engine
  samples reach performance captures. Both adapters are engine-bound and so are
  validated in game rather than by a test, per the testing boundary in AGENTS.md.
  `SmokeParcelOperations.cs` also provides capacity-bounded, energy-conserving, composition-aware
  transfer, merge and split, plus `TryReduceAmount`, a pure proportional-energy reduction shared by
  `SmokeParcelCommands.cs`'s `TryRemoveAmount` and the dissipation step below. Together these support
  controller emitter, vent, pump and interaction commands. `SmokeParcelCommands.cs` makes merge, split
  and transfer transactional store mutations, including repulsion and proportional removal.
  `SmokeParcelInteraction.cs` applies the parcel-only repulsion impulse, while `SmokeParcelDissipation.cs`
  turns world/random observations into a dissipation decision. `SmokeParcelSpread.cs` owns spread
  eligibility and split amounts; both have a primitive-component `Decide`/`TryGetSplitAmount` overload
  alongside their `Vec3d`/`SmokeParcelState` one, for the same allocation-free reason as the motion and
  collision primitives above. `SmokeParcelStep.cs`'s `ApplyDissipation` and `ApplySpread` apply those
  decisions to a store dense index: `ApplyDissipation` reduces amount and energy or queues a removal
  through `SmokeParcelCommandBuffer.cs`, and `ApplySpread` reduces the source in place and queues the
  split parcel's creation through it, so neither runs a structural store change mid-sweep. Both are
  tested and engine-independent, and `ApplyDissipation` returns whether it queued a removal so a
  caller can skip spreading a parcel that is going away this step.
  `SmokeParcelSimulator.cs`'s `Advance(SmokeParcelStore, int, float, SmokeParcelCommandBuffer)` now
  calls both after `Complete`: live and maximum smoke counts come from `store.Count` and
  `RealSmokeConfig.Instance.MaxSmokeEntities`, the dissipation rate from
  `RealSmokeConfig.Instance.DissipationRate`, and rainfall distance from a second, narrower
  `IBlockAccessor.GetDistanceToRainFall` query in `EnvironmentSampler.cs` (radius 2/1, distinct from
  the radius 6/1 query the same sample uses for `IsOutside`/wind, matching the two different radii the
  legacy entity used for each check) now exposed as `SmokeEnvironmentSample.RainfallDistance`.
  `hasRecentInteraction` is always passed as `false`, because smoke-to-smoke interaction tracking does
  not exist yet (phase 5 step 3); that step should replace the hardcoded `false` once it exists.
  `SmokeParcelAuthority.cs`'s `Advance(SmokeParcelSimulator, float)` overload owns the
  `SmokeParcelCommandBuffer` for the sweep and drains it once every dense index has been advanced, so a
  removal from `ApplyDissipation` or a creation from `ApplySpread` never mutates the store mid-sweep.
  The controller maps every command-buffer-created parcel to a newly spawned passive shell before
  projection, and removes/despawns a shell whose parcel dissipated. `EnableParcelAuthority` is a
  default-off conversion-branch switch that activates this path on the next server tick; its engine
  behavior still requires in-game validation.
  `SmokeCollisionRules.cs` owns the parcel-safe semiporous and vertical-momentum decisions used by the
  legacy behavior and `SmokeCollisionResolver.cs`, whose block-geometry adapter advances parcel position
  without entity physics and requires in-game verification. `SmokeParcelStep.cs` owns the testable
  force/collision/lifecycle ordering, while `SmokeParcelSimulator.cs` supplies its engine environment,
  geometry and randomness. `RealSmoke.Tests/SmokeMotionTest.cs`,
  `RealSmoke.Tests/SmokeEnvironmentSampleTest.cs`, `RealSmoke.Tests/SmokeCollisionRulesTest.cs`, and
  `RealSmoke.Tests/SmokeParcelOperationsTest.cs`, `RealSmoke.Tests/SmokeParcelCommandsTest.cs`,
  `RealSmoke.Tests/SmokeParcelLifecycleTest.cs`, `RealSmoke.Tests/SmokeParcelInteractionTest.cs` and
  `RealSmoke.Tests/SmokeParcelDissipationTest.cs`, `RealSmoke.Tests/SmokeParcelStepTest.cs`, and
  `RealSmoke.Tests/SmokeParcelSpreadTest.cs` and `RealSmoke.Tests/SmokeParcelAuthorityTest.cs` cover
  the pure rules, including ordering, merge conservation, capacity rejection, transactional store mutations
  and invalid input normalization.
- **Parcel emission arithmetic** — `RealSmoke/src/Gas/Smoke/Simulation/SmokeEmissionPlan.cs` calculates
  nearest-parcel transfer, created parcel sizes and unaccepted back-pressure without a world;
  `RealSmoke.Tests/SmokeEmissionPlanTest.cs` covers transfer caps, splitting, capacity and sub-minimum remainder.
- **Centralized parcel scheduler** — `RealSmoke/src/Gas/Smoke/Simulation/SmokeController.cs` owns one server
  tick listener, advances the parcel store at 100 ms fixed steps, runs obstruction-aware interactions,
  persistence and gameplay queries, and gates simulation/persistence when RealSmoke is disabled.
  Created and relocated handles overlay the last index for immediate query visibility; the next fixed
  step performs the single spatial-index/chunk-owner maintenance pass.
- **Performance-capture foundation** — `RealSmoke/src/Gas/Smoke/Simulation/SmokePerformanceRecorder.cs`
  owns the bounded, allocation-free hot-path sample/marker buffers and produces capture snapshots plus
  post-capture timing summaries. `RealSmoke/src/Gas/Smoke/Simulation/SmokePerformanceCaptureWriter.cs`
  writes those snapshots as complete-or-incomplete CSV/JSON result sets via a staging directory and an
  atomic directory move. `RealSmoke/src/Gas/Smoke/Simulation/SmokePerformanceBaselineAccumulator.cs`
  aggregates simulation, interaction, replication, spatial-query, environment-cache and maintenance
  readings into 500 ms samples.
  `ModSystem` owns the privileged `/realsmoke perf start`, `mark` and `stop` commands; the
  recorder/writer remain independent of Vintage Story, so their capacity and percentile behavior can be
  tested without a world.

## Smoke production

- **Emitters** — `RealSmoke/src/Gas/Smoke/BlockEntityBehaviorRealSmokeEmitter.cs` is attached to
  vanilla blocks by `RealSmoke/assets/realsmoke/patches/realsmokeemitter.json`, which is also
  where each block's smoke rate, carbon and moisture content, and venting rules are set. The
  behavior decides how much smoke a lit block owes per tick, then finds somewhere to put it.
- **Where smoke comes out** — `RealSmoke/src/Gas/Smoke/SmokeUtils.cs` holds the venting search
  (`TryVentSmoke`, `TryMultiVentSmoke`, `ChimneyOutputPosition`) and the parcel amount limit
  `MAX_SMOKE`. The emitter's chimney
  search caches its answer and rechecks on an interval, so a chimney built after the fire is lit
  is picked up late rather than never. Existing parcels are refilled through the controller before
  `SmokeEmissionPlan` creates any remainder.
- **Moving smoke through a chimney** — `RealSmoke/src/Gas/BlockEntityBehaviorRealGasPump.cs`,
  attached by `RealSmoke/assets/realsmoke/patches/realgaspump.json` to chimney courses and stick
  layers. A pump queries the controller index, moves only the configured amount (splitting a smoke
  entity when necessary), and a chimney is a stack of them rather than a single modelled flue.
  `RealSmoke.Tests/GasPumpOutputSelectionTest.cs` covers allocation-free direct outlet selection.
- **Smoke composition** — `RealSmoke/src/Gas/Smoke/SmokeContent.cs` is the renderer-safe carbon,
  moisture, and unburnt-content value type and performs amount-weighted mixing.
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
  fed by parcel replication rather than an engine entity.
  `RealSmoke/src/Gas/Smoke/Particles/SphereParticleSystem.cs` is the client-only ModSystem and OIT-stage
  renderer, owning the simulation thread, the ring of update buffers, the free list and the live
  cap; replicas outside the server-provided effective distance are culled, remaining replicas are
  admitted nearest first, and distance culls are counted separately from exhausted queue drops. Both are covered by
  `RealSmoke.Tests/SphereParticleQueueTest.cs`. `RealSmoke/src/Gas/Smoke/Particles/SphereParticle.cs` is one particle and, in `UpdateBuffers`, the
  per-instance memory layout the shaders read. `RealSmoke/src/Gas/Smoke/Particles/SphereParticleMesh.cs`
  builds the icosphere each puff is drawn from, and the instance buffers, `RealSmoke/src/Gas/Smoke/Particles/SphereParticleBudget.cs` turns
  a fixed share of the client's `maxAsyncQuadParticles` setting into a live pool size and updates it when that setting changes, and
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
  gated at runtime by `RealSmokeConfig.Instance.Asphyxiation`; its smoke total comes from the
  controller index.

## Configuration

Two unrelated things are both called configuration here, and confusing them is the easy mistake.

- **Mod-wide settings, from a config file on disk** — four files under `RealSmoke/src/Config/`.
  `RealSmoke/src/Config/RealSmokeConfig.cs` and
  `RealSmoke/src/Config/RealSmokeClientConfig.cs` are the shapes — the knobs a player edits;
  `RealSmoke/src/Config/ConfigManager.cs` and `RealSmoke/src/Config/ClientConfigManager.cs` load
  them from disk, mirror them into world config so the client learns the server's values, and
  save them back. The server config is authoritative for everything except
  `ClientSmokeThickness`, which is the one setting a player may set for themselves.
  `EnableParcelAuthority` is a default-off server-only conversion-branch switch for the first parcel
  authority in-game validation. While active, it rejects mutable-shell queries, projects state before
  the legacy entity save event, and uses entity despawn notifications rather than a reconciliation scan
  to remove mapped parcels.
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

## Benchmarks

- **Isolated dedicated-server fixture and launcher** — `bench/run-server.sh` copies
  `bench/fixture/` into a unique `/tmp` data path, rewrites the copied save location, starts
  `VintagestoryServer.dll` directly, starts the normal client environment connected to the matching
  loopback port, and archives logs plus RealSmoke capture output under `bench/results/`.
  `bench/fixture/README.md` describes the immutable RealSmokePerformance save, its configuration
  and the required build/run commands. The launcher never starts the shared `/var/vintagestory/data`
  server or opens its source save for writing. After the client startup delay it records a timed capture,
  stops the isolated server and signals only the process group it created for the benchmark client. It
  applies a 20-second warm-up, samples server CPU and resident memory from `/proc` during measurement,
  summarizes those samples, and enables MangoHud FPS logging when MangoHud is installed.

## Tests

-- **What the mod's own tests cover** — `RealSmoke.Tests/`, one file per area. They exercise only
  what runs without a world: `RealSmoke.Tests/SmokeContentValueTest.cs` covers
  the extracted content value type; parcel tests cover packed handles and authority, and spatial
  indexing; `RealSmoke.Tests/SmokeParcelPersistenceTest.cs` covers versioned binary parcel persistence
  and malformed-payload rejection; `RealSmoke.Tests/SmokeMotionTest.cs` and
  `RealSmoke.Tests/SmokeParcelOperationsTest.cs`, `RealSmoke.Tests/SmokeParcelCommandsTest.cs`,
  `RealSmoke.Tests/SmokeParcelLifecycleTest.cs`, `RealSmoke.Tests/SmokeParcelInteractionTest.cs` and
  `RealSmoke.Tests/SmokeParcelDissipationTest.cs` cover
  parcel-only force, transfer, merge and state mutation behavior;
  `RealSmoke.Tests/FixedStepAccumulatorTest.cs` covers fixed-step
  catch-up and dropped-time accounting; `RealSmoke.Tests/SmokePerformanceRecorderTest.cs` covers
  bounded capture, markers and post-capture percentile summaries;
  `RealSmoke.Tests/SmokePerformanceBaselineAccumulatorTest.cs` covers entity-tick timing aggregation,
  reset behavior, timestamp errors and saturation; `RealSmoke.Tests/GasUtilsTest.cs` covers which side of a block gas enters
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
