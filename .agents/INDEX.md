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

- **Everything the game is told about this mod** — `RealSmoke/src/ModSystem.cs`, which only
  registers and wires; each side's work lives in its own class. `StartPre` loads the config,
  publishes `RealSmokeEnabled` into world config (through `ConfigManager.PublishEnabled`) so JSON
  patches can branch on it, and applies the Harmony patches. `Start` registers the entity behavior
  `entityasphyxiate` and the block entity behaviors
  `BlockEntityBehaviorRealSmokeEmitter` and `BlockEntityBehaviorRealGasPump`. `StartServerSide`
  creates the controller and replication service and drives the emitter tick schedule; `StartClientSide` creates
  the particle spawner and debug renderer.
- **Admin commands** — also `RealSmoke/src/ModSystem.cs`, registered in `StartServerSide`:
  `/realsmoke disable` (removes all smoke and pauses emission), `enable`, `despawn` for every
  parcel in the world, `count` for the alive parcels on the server and the caller's client
  (the client answers through a `SmokeParcelCountReport` packet), and the independent
  `/realsmoke debug [radius]` parcel overlay, whose handler delegates to `SmokeParcelReplicationService`.
- **Player particle-shape command** — also `RealSmoke/src/ModSystem.cs`, registered in `StartClientSide`:
  the client-only `.realsmoke square` and `.realsmoke round` set `SquareSmokeParticles` through
  `ClientConfigManager.SetSquareSmokeParticles`, which saves the client config file so the file poll keeps the choice.

- **Parcel movement through blocks** — parcels are relocated between block cells, stopped by
  closed faces and by collision boxes alike. `RealSmoke/src/Server/Simulation/SmokeFlowField.cs` reads each cell once and again
  only when the engine reports it changed: a face is sealed where the engine would stop a liquid (`GetLiquidBarrierHeightOnSide`, so
  doors and slabs behave as they do for water; chiseled faces are instead sealed only when their
  voxels fill them, by `SmokeCell.OfVoxels` in `SmokeCellFaces.cs`, which also splits them into the
  separate open spaces of `SmokeVoxelRegions.cs`), a block whose gas pump can pump is
  marked with the faces leading to its intake (`BlockEntityBehaviorRealGasPump.PumpIntakeFaces`), so the
  escape search counts reaching the intake as a way out, the `porous`/`semiporous` tags
  open every face, and multiblock parts are judged by their control block. `SmokeBlockFields.cs`
  turns those readings into one cached `SmokeBlockField` record per block, so a parcel's step is
  one lookup: the open-face mask, the voxel boxes within the clearance (a neighbor's moved into the
  block's own coordinates), the flow per buoyancy sign from `SmokeEscapeSearch.cs` (a bounded
  breadth-first search for the way up, or down for cold smoke, that never moves against buoyancy,
  treats each voxel region as its own cell, and returns a face plus a direction aimed along its
  path; a divided block keeps one flow per region), and lazily built
  `SmokePassageColumns.cs` tables of which voxel columns lead cleanly out through a face and where
  a parcel in a blocked one should detour. `SmokeDisplacement.cs` moves a parcel by its velocity
  through open faces only, stopping short of any collision box in its way, stops buoyant travel under a closed face at the parcel's resting depth in the ceiling layer
  (`SmokeCeilingLayer.cs`: deeper as smoke pools, hotter smoke nearer the surface; tested in
  `RealSmoke.Tests/SmokeCeilingLayerTest.cs`) and turns only the travel that stops along the flow direction (only the share
  the `SmokeDisplacement.BuoyancyToFlowConversion` constant sets; the rest stays buoyant, and under
  an open dead end the share is added sideways without slowing the rise),
  detours it sideways out from under a lip while holding its travel out through the flow face,
  holds it a clearance off closed faces and voxel boxes (by position rather than momentum), combines
  overlapping vertical clearance and layer settling without doubling their movement, pushes
  the point out of partial-block collision boxes so the client's spawn-room test still holds
  (ejecting it into an accepting neighbor cell when it is buried in chiseled voxels or inside a
  cell sealed on every face), and rewrites velocity to the travel that happened; merge obstruction
  uses the same face walk. `SmokeCellFaces.cs` holds the two-sided face gate. The chisel grid's
  resolution, shared with the client's wisps and spawn openings, is `RealSmoke/src/Shared/BlockVoxels.cs`. Change reports come
  from `ChunkDirty`, `ChunkColumnUnloaded` and `Harmony_ServerWorldMap.cs` (a postfix on
  `MarkBlockEntityDirty`, for doors and chiseling). `SmokeCellCache.cs` applies them on the step,
  ignoring a block entity whose cell reads the same and re-reading the cells a door or gate spans
  around one that changed, and `SmokeBlockChanges.cs` remembers them for
  one lifetime so records within flow-search reach are re-checked, rebuilt only if their cells
  differ. Cells, records and changes share one visit interval of three seconds, set in
  `SmokeFlowField.cs`; the record cache takes it from the changes so the two cannot drift apart.
  `BlockSliceCache.cs` visits one slice per step, asking its owner about every value it keeps and
  evicting values unread for five seconds, from slice lists holding pooled entries;
  `SmokePassageColumns.cs` shares one set of columns between blocks that rasterize alike, and
  `SmokeVoxelRegions.cs` divides each engine box array once; `ResampledBlockCache` in `EnvironmentSampler.cs` builds on it
  to resample every lifetime (`RealSmoke.Tests/ResampledBlockCacheTest.cs`). A flow search memoizes the cells it reads (`SearchWindowCells` in
  `SmokeBlockFields.cs`), since it asks after each cell once per face it tries.
  Cell, multiblock control and rainfall reads go through `SmokeChunkReads.cs`: each chunk is
  unpacked through the engine's per-chunk lock once per step (`Unpack_ReadOnly`), then read directly
  through `Data.GetBlockId` using the requested layer. This avoids another chunk lookup and the
  `MaybeBlocks` air sentinel, whose fluid read can throw even after preparation. The lock-free
  accessor only locates chunks and resolves block IDs. `RealSmoke.Tests/ChunkPreparationTest.cs`
  covers once-per-step preparation, sentinel-backed chunks, block addressing and allocation-free reads.
  `RealSmoke.Tests/BlockSliceCacheTest.cs`, `RealSmoke.Tests/SmokeCellCacheTest.cs`,
  `RealSmoke.Tests/SmokeBlockChangesTest.cs`, `RealSmoke.Tests/SmokeBlockFieldsTest.cs`,
  `RealSmoke.Tests/SmokePassageColumnsTest.cs`, `RealSmoke.Tests/SmokeEscapeSearchTest.cs`,
  `RealSmoke.Tests/SmokeVoxelRegionsTest.cs`, `RealSmoke.Tests/GasPumpOutputSelectionTest.cs`,
  `RealSmoke.Tests/SmokeDisplacementTest.cs` and `RealSmoke.Tests/SmokeCellFacesTest.cs` cover the
  pure parts, including that a step within one block makes one record lookup and allocates
  nothing; `SmokeFlowField` itself is engine-bound and verified in game.
- **Which blocks are porous** — the tags are applied to vanilla blocks by
  `RealSmoke/assets/realsmoke/patches/tag-porous.json`, not declared in C#.
  `GasUtils.IsAdjacentSidePorous` in `RealSmoke/src/Shared/GasUtils.cs` answers the per-face question.
- **Vanilla blocks given solid faces** — `RealSmoke/assets/realsmoke/patches/solid-sides.json`
  makes the clay oven's bottom face solid, so smoke cannot leak through its floor.
- **Vanilla particle collision boxes corrected** — `RealSmoke/assets/realsmoke/patches/particle-collision-boxes.json`
  gives the brick chimney cap particle boxes matching its model (base slab and two pots), since smoke
  particles spawn around, and are removed inside, particle collision boxes.
- **Centralized-simulation storage foundation** — `RealSmoke/src/Server/Simulation/SmokeParcelStore.cs`
  owns packed parcel state behind generation-checked handles. Position, velocity and previous
  position are stored as primitive `double` component arrays rather than `Vec3d[]`, because
  `Vec3d` is a reference type and an array of it stores pointers into scattered heap objects; the
  store exposes dense-index component accessors (`GetPosition`, `SetPosition`, `GetVelocity`,
  `SetVelocity`, `SetPreviousPosition`, `TryGetPosition`) for a per-step hot
  path to read and write without copying a whole state, alongside the `TryGet`/`TrySet`
  boundary that deals in `SmokeParcelState`. That state carries its vectors as `FastVec3d` structs,
  so reading, merging, splitting or relocating a parcel allocates nothing (`RealSmoke.Tests/SmokeParcelStoreBoundaryTest.cs`
  proves a read-merge-write round trip costs zero bytes). `SmokeParcelCommandBuffer.cs` queues create and
  remove requests during a step and applies them once a dense-index sweep is finished, since
  creating or removing mid-sweep would corrupt the packed array the sweep is walking; the parcel
  authority drains it after each simulation sweep. `RealSmoke/src/Server/Simulation/SmokeSpatialIndex.cs` rebuilds one-block
  occupied buckets for region queries and each-nearby-pair-once enumeration, choosing coordinate
  probes or occupied-bucket traversal by the smaller bound and reporting probes/candidates/results.
  Parcels created since the last rebuild go into a second index of their own
  (`SmokeParcelAuthority.createdSinceRebuild`), so a query never walks every new parcel; only
  relocated ones are still checked one by one. `RealSmoke.Tests/SmokeSpatialIndexTest.cs` covers
  large sparse queries and exact filtering, and `RealSmoke.Tests/SmokeParcelAuthorityTest.cs` covers
  queries between rebuilds. A query takes a region from `RealSmoke/src/Server/Simulation/SmokeQueryRegion.cs`
  (a cylinder, or an axis-aligned box) as a generic struct parameter, so neither shape allocates or
  dispatches through the interface.
  `RealSmoke/src/Server/Simulation/FixedStepAccumulator.cs`
  supplies the capped fixed-step schedule. `RealSmoke/src/AssemblyInfo.cs` grants `RealSmoke.Tests`
  access to these `internal` dense-index accessors via `InternalsVisibleTo`; they remain internal
  because other mods are meant to consume smoke through the controller API, not raw store slots.
  `RealSmoke.Tests/SmokeParcelCommandBufferTest.cs` covers the command buffer.
- **Parcel authority boundary** — `RealSmoke/src/Server/Simulation/SmokeParcelAuthority.cs` owns the
  packed store, transactional commands and handle index as the always-active authority. Its
  `Advance` drives every live parcel through the store's dense-index primitive accessors directly,
  with no `SmokeParcelState` constructed per parcel per step; it needs a running world through
  `SmokeParcelSimulator`, so it is exercised in game while each stage it calls is tested alone. It
  exposes range-query handles rather than entities, copies a range's handles paired with their states
  or replication sources (`CopyStatesInRange`, `CopyReplicationSourcesInRange`), supports
  transactional split/relocate/transfer commands, clears a range or the whole store with one index
  rebuild, and runs the merge pass a fifth at a time, taking at each physics step the nearby pairs
  whose bucket is due (`SmokeSpatialIndex.ForEachNearbyPairDueAt`, tested in
  `RealSmoke.Tests/SmokeSpatialIndexTest.cs`), remembering which parcels were in a pair during the
  last slow interval for dissipation retention and spread suppression. `RealSmoke.Tests/SmokeParcelAuthorityTest.cs`
  covers creation, range copies, and range and full clearing.
- **Parcel client replication** — `RealSmoke/src/Shared/SmokeParcelReplication.cs`
  defines the protobuf batch, `SmokeParcelRecordCodec` and the client-only replica store. Records are
  fixed-layout little-endian bytes carried in the batch's single `PackedRecords` bytes field, so neither
  side builds an object per record: the client decodes straight into `SmokeParcelReplica` structs.
  Fields are quantized (1/256-block fixed-point position, half floats, byte content shares) and
  saturate rather than wrap; `RealSmoke.Tests/SmokeParcelWireTest.cs` bounds each field's error.
  Tests build and read packed records through `RealSmoke.Tests/PackedRecords.cs`. It also defines the
  independent debug batch/state covered by `RealSmoke.Tests/SmokeParcelDebugStateTest.cs`. Replication
  is full state: every revision carries every parcel in the player's interest, so there are no deltas,
  removal records, base revisions or snapshot requests. A revision may arrive in multiple parts; the
  client clears and rebuilds its store only when every part has arrived, lets a newer revision discard
  an incomplete older one, collects a newer revision while a complete one is still being decoded and,
  once the newer one is complete, commits as much of the older as was decoded (the nearest parcels,
  since revisions are sent nearest first) so a slow client keeps up instead of starving, and drops malformed or stale parts without asking for anything back.
  Server-side pieces live under `RealSmoke/src/Server/Replication/`:
  `SmokeParcelServerSession.cs` numbers revisions, keeps interest-exit hysteresis and skips idle
  players; `SmokeParcelBandwidthBudget.cs` turns `MaxBandwidthMegabitsPerSecond` into one per-player parcel cap each
  interval, split max-min fairly over each player's last interest count; `SmokeParcelNearestSelector.cs`
  orders every revision nearest first and applies that cap;
  `SmokeParcelPacketWriter.cs` keeps each slot's last encoded record, encodes it again only once the parcel's
  state differs, so every player served before the parcel next moves shares one encoding, and assembles
  each player's packets from those cached bytes, a whole number of records per byte budget, for the engine's pre-serialized
  `SendPacket` overload. It writes the header fields itself rather than through protobuf-net and reuses each part's
  buffer while its length is unchanged, which is safe because the engine serializes a custom packet before
  `SendPacket` returns. `ModSystem.cs` registers the reliable `realsmokeparcels` channel;
  `RealSmoke/src/Server/Replication/SmokeParcelReplicationService.cs` spreads players across each
  200 ms interval in 20 ms slices with `IntervalRoundRobin` from
  `RealSmoke/src/Shared/IntervalSlicing.cs`, which the client's particle slicing also uses, and sends
  the `/realsmoke debug` markers. On the client, `RealSmoke/src/Client/Particles/SmokeParcelParticleSpawner.cs`
  applies received revisions and generates spheres and stock embers per visible parcel at the
  0.8-second visual cadence; the effective interest distance is transmitted for matching client culling. `RealSmoke.Tests/SmokeParcelReplicationTest.cs`
  covers sessions, the store's multipart and malformed-part handling (including a record buffer that
  is not a whole number of records), allocation-free decoding, hysteresis and nearest-first client
  selection; `RealSmoke.Tests/SmokeParcelPacketWriterTest.cs` covers wire compatibility of assembled packets,
  encode reuse, part budgets and that a revision of unchanged size allocates nothing; `RealSmoke.Tests/SmokeParcelNearestSelectorTest.cs` covers the order and the cap and `RealSmoke.Tests/SmokeParcelBandwidthBudgetTest.cs` how bandwidth becomes it;
  `RealSmoke.Tests/IntervalSlicingTest.cs` covers the interval scheduler.
  `RealSmoke/src/Client/Particles/SmokeParcelDebugRenderer.cs`
  draws authoritative extent crosses and velocity lines independently of normal smoke particles.
- **Parcel thermodynamics and limits** — `RealSmoke/src/Shared/SmokeThermodynamics.cs` converts
  between a parcel's energy and its temperature and derives buoyancy; the server simulation and the
  client particles both use it, so the two sides cannot disagree about how hot smoke is
  (`RealSmoke.Tests/SmokeThermodynamicsTest.cs`). `RealSmoke/src/Shared/SmokeParcelLimits.cs` holds the
  most smoke one parcel can carry and the volume per amount shared by the ceiling layer and particles.
- **Parcel simulation operations** — `RealSmoke/src/Server/Simulation/SmokeMotion.cs` applies
  engine-independent buoyancy, random motion, and drag measured against the wind-moved air to a parcel velocity.
  It also applies the density push from neighboring cells' smoke, read from `SmokeSpatialIndex.AmountInCell`,
  which replaced pairwise repulsion; a closed side face pushes back with the parcel's own cell's smoke,
  so smoke is not driven into walls and corners, and a closed ceiling or floor with the smoke beyond one
  block of ceiling layer, so a full layer spills into the next cell. Parcels with no way out (buoyant with
  no flow, judged in `SmokeParcelSimulator.HasNoWayOut`) are settling: damped toward rest so they wait
  for an exit. Dissipation never depends on speed: every parcel clears at a base rate, raised under open sky
  (rain reaching its block) (`SmokeParcelDissipation.Decide`). Its force methods, `SmokeCollisionRules.cs`'s semiporous clamp,
  and `GasUtils.ApplyDrag` in `RealSmoke/src/Shared/GasUtils.cs` take primitive `double` components and
  allocate no `Vec3d`. `SmokeParcelStep.cs`, `SmokeParcelLifecycle.cs` and
  `SmokeParcelOperations.cs`'s `ApplyEnvironmentalHeatOrCold`/`LoseCarbon` take a `SmokeParcelStore`
  and dense index and mutate the store in place; there is deliberately no `SmokeParcelState` variant.
  Tests drive them through a one-parcel store (`RealSmoke.Tests/SingleParcelStore.cs`), and an
  allocation test proves a full `Prepare`/`Complete` sweep across every live parcel costs zero bytes
  regardless of parcel count. `SmokeDisplacement.Advance` and
  `EnvironmentSampler.cs`'s `Sample` take a store and dense index (or raw position components) rather than a
  `SmokeParcelState`, write their result back in place, and reuse a scratch `Vec3d`/`BlockPos` field
  across calls rather than constructing one per parcel per step. Environment samples are cached by
  block for one second, expiring one hash slice of blocks per step so resampling is spread evenly. Temperature and wind change only with weather and season,
  so they have caches of their own that resample every three seconds. Wind is read only for a
  block exposed to it, and weakens linearly with each block between the smoke and open sky.
  A parcel pinned (within a quarter block for a second, `SmokeParcelStagnation.IsPinned`) while
  `SmokeDisplacement.Advance` reports it escaping — turned sideways along its flow, or detouring to
  a clear column — is taken out of the wind for three seconds by
  `RealSmoke/src/Server/Simulation/SmokeWindShelter.cs`; splits inherit it and merges keep the longer
  remainder (`RealSmoke.Tests/SmokeWindShelterTest.cs`). The pin is three 16-bit fixed-point
  coordinates and two byte counters, eight bytes a parcel, in `SmokeParcelStore.UpdateAnchor`. Both are read once per 16×16 column and 2-block height band (`ClimateSampleGrid`,
  `RealSmoke.Tests/ClimateSampleGridTest.cs`): each wind reading takes a weather lock other threads
  contend for, and each temperature reading allocates a `ClimateCondition` plus the engine's climate
  event delegate list, which was the simulation's largest source of garbage. Rainfall distance comes from
  `RainfallSearch.cs`, an allocation-free port of the engine's `GetDistanceToRainFall` that keeps its
  quirks and takes passability and rain height as delegates (`RealSmoke.Tests/RainfallSearchTest.cs`). Both adapters are engine-bound and so are
  validated in game rather than by a test, per the testing boundary in AGENTS.md.
  `SmokeParcelOperations.cs` also provides capacity-bounded, energy-conserving, composition-aware
  transfer, merge and split, plus `TryReduceAmount`, a pure proportional-energy reduction used by the
  dissipation and spread steps below. Together these support controller emitter, vent, pump and
  interaction commands. `SmokeParcelCommands.cs` makes merge, split and transfer
  transactional store mutations.
  `SmokeParcelInteraction.cs` decides merges, letting trapped parcels (no flow, or stagnant per
  `SmokeParcelStagnation.cs`, whose anchor `SmokeParcelStore.UpdateAnchor` keeps; judged by
  `SmokeParcelSimulator.IsTrapped`) merge up to the largest parcel, while `SmokeParcelDissipation.cs`
  turns world/random observations into a dissipation decision. `SmokeParcelSpread.cs` owns spread
  eligibility and split amounts; both take primitive components, for the same allocation-free reason as
  the motion and collision primitives above. `SmokeParcelStep.cs`'s `ApplyDissipation` and `ApplySpread` apply those
  decisions to a store dense index: `ApplyDissipation` reduces amount and energy or queues a removal
  through `SmokeParcelCommandBuffer.cs`, and `ApplySpread` reduces the source in place and queues the
  split parcel's creation through it, so neither runs a structural store change mid-sweep.
  `ApplySpread` keeps splitting while its roll passes, sends each new parcel off in a random horizontal direction, and
  splits nothing for a parcel that interacted in the latest pass, holding its spread timer at settled
  rather than restarting it, since merging waits on the same timer. Both are
  tested and engine-independent, and `ApplyDissipation` returns whether it queued a removal so a
  caller can skip spreading a parcel that is going away this step. `RemoveIfUnloaded` queues removal of
  a parcel whose sample reports an unloaded chunk, so smoke unloads with its chunk.
  `SmokeParcelSimulator.cs`'s `Advance` calls dissipation and spread after `Complete` only when
  `SmokeSlowWorkSchedule.cs` says the parcel's slot is due: each parcel takes those random rolls once
  per 500 ms slow interval, with parcels staggered across its five physics steps by slot
  (`RealSmoke.Tests/SmokeSlowWorkScheduleTest.cs`); block-owned work is staggered by block hash. Live and maximum smoke counts come from `store.Count` and
  `RealSmokeConfig.Instance.MaxSmokeParcels`, the dissipation rate from
  `RealSmokeConfig.Instance.DissipationRate`, and rainfall distance from a second, narrower
  `RainfallSearch` query in `EnvironmentSampler.cs` (radius 2/1, distinct from
  the radius 6/1 query the same sample uses for `IsOutside`/wind, matching the two different radii the
  legacy entity used for each check) now exposed as `SmokeEnvironmentSample.RainfallDistance`. A
  missing climate reading is reported as `HasTemperature == false`, and the parcel keeps its previous
  environment temperature rather than taking 0 °C.
  `SmokeParcelAuthority.cs`'s `Advance` owns the
  `SmokeParcelCommandBuffer` for the sweep and drains it once every dense index has been advanced, so a
  removal from `ApplyDissipation` or a creation from `ApplySpread` never mutates the store mid-sweep.
  `SmokeParcelStep.cs` owns the testable force/lifecycle ordering, while `SmokeParcelSimulator.cs`
  supplies its engine environment, flow field and randomness, and runs the movement between them. `RealSmoke.Tests/SmokeMotionTest.cs`,
  `RealSmoke.Tests/SmokeEnvironmentSampleTest.cs`, `RealSmoke.Tests/SmokeCollisionRulesTest.cs`, and
  `RealSmoke.Tests/SmokeParcelOperationsTest.cs`, `RealSmoke.Tests/SmokeParcelCommandsTest.cs`,
  `RealSmoke.Tests/SmokeParcelLifecycleTest.cs`, `RealSmoke.Tests/SmokeParcelInteractionTest.cs` and
  `RealSmoke.Tests/SmokeParcelDissipationTest.cs`, `RealSmoke.Tests/SmokeParcelStepTest.cs`, and
  `RealSmoke.Tests/SmokeParcelSpreadTest.cs` and `RealSmoke.Tests/SmokeParcelAuthorityTest.cs` cover
  the pure rules, including ordering, merge conservation, capacity eviction, transactional store mutations
  and invalid input normalization.
- **Parcel emission arithmetic** — `RealSmoke/src/Server/Emission/SmokeEmissionPlan.cs` calculates
  nearest-parcel transfer, created parcel sizes and unaccepted back-pressure without a world, and blocks
  any vent, single or multi, with more than `CrowdedVentAmount` of smoke summed over every parcel around it;
  `RealSmoke.Tests/SmokeEmissionPlanTest.cs` covers transfer caps, blocking, splitting, capacity and sub-minimum remainder.
- **Centralized parcel scheduler** — `RealSmoke/src/Server/Simulation/SmokeController.cs` owns one server
  tick listener, advances the parcel store at 100 ms fixed steps, runs obstruction-aware interactions,
  and serves gameplay queries. Each step is worked over five 20 ms slices, a fifth of the parcels per
  slice (`SmokeStepSlices` in `SmokeSlowWorkSchedule.cs`, tested in
  `RealSmoke.Tests/SmokeSlowWorkScheduleTest.cs`), with cache expiry, the merge share and the index
  rebuild on separate slices, so no server frame carries the whole step. Parcels are session-only: shutdown does not save or clear them, and
  startup does not restore them. Disabling RealSmoke stops simulation and removes every parcel.
  Created and relocated handles overlay the last index for immediate query visibility; the next fixed
  step performs the single spatial-index maintenance pass.
- **Server job dispatcher** — `RealSmoke/src/Server/Simulation/SmokeServerSchedule.cs` is the one 20 ms
  server tick listener's body: it accumulates elapsed time (finite and positive only), runs at most two
  physics slices per callback, and caps and drops accumulated debt past 0.5 s so a hitch is not replayed
  as a burst. Every slice carries a share of emission and replication rather than a burst on one phase,
  each handed the slice's own elapsed time so their cadences are unchanged. `LastCatchUpSlices` and
  `LastDroppedSeconds` expose what the latest callback caught up on and gave up on.
  `RealSmoke.Tests/SmokeServerScheduleTest.cs` covers the spread, elapsed-time accounting, stalls,
  invalid input and catch-up reporting. Cache upkeep is one pass per slice:
  `SmokeCacheUpkeepSlices.SliceOfPass` (`SmokeSlowWorkSchedule.cs`,
  `RealSmoke.Tests/SmokeCacheUpkeepSlicesTest.cs`) assigns the passes that `SmokeFlowField` and
  `EnvironmentSampler` declare through `AddUpkeepPasses`, in an order that ages each cache ahead of the
  caches reading it, and `SmokeParcelSimulator.BeginSlice` runs the slice's share. Block caches also take
  distinct `SmokeCachePhases`
  offsets so one block is not revisited in every cache on the same step, and `SphereParticleSlowSchedule`
  (`SphereParticle.cs`, `RealSmoke.Tests/SphereParticleSlowScheduleTest.cs`) assigns each particle's slow
  check by spawn ordinal. The client spawner bounds visits per tick with
  `IntervalSlicing.BoundedDueCount`.
- **Client frame passes** — `SmokeParcelSpawnerSchedule` in
  `RealSmoke/src/Client/Particles/SmokeParcelParticleSpawner.cs` picks one of `SmokeParcelSpawnerPass`
  per client tick, because a tick listener runs once per rendered frame however short its registered
  interval, and decoding an incoming revision and preparing a spawn cycle are both driven by the 200 ms
  replication interval and would otherwise land together. Contention goes to whichever pass did not run
  last frame, so neither starves when a frame rate is low enough for a decode to outlast a cycle;
  `RealSmoke.Tests/SmokeParcelSpawnerScheduleTest.cs` covers the choice and that neither starves.
  A revision committed while a cycle is being prepared ends the gathering with the nearest parcels
  gathered so far rather than restarting it, which never finished while revisions came faster.

## Smoke production

- **Emitters** — `RealSmoke/src/Server/Emission/BlockEntityBehaviorRealSmokeEmitter.cs` is attached to
  vanilla blocks by `RealSmoke/assets/realsmoke/patches/realsmokeemitter.json`, which is also
  where each block's smoke rate, carbon and moisture content, and venting rules are set. The
  behavior decides how much smoke a lit block owes per tick, then finds somewhere to put it.
  Smoke vented upward starts above whatever is solid in the block beneath its target, measured by
  `SmokeUtils.SolidTop` (selection boxes stand in when a block has no collision box), or above a
  patch's `emitFrom` point when the model reaches past its boxes, as on torches, torch holders and the
  boiler. `ventAboveCover` makes a buried charcoal pit vent above its soil. The emit point is resolved per
  block variant by `SmokeEmitterJsonConfig.EmitFromFor` in `RealSmoke/src/Server/Emission/SmokeConfigTranslator.cs`,
  using the wildcard match and facing rotation in `RealSmoke/src/Shared/BlockVariantPoints.cs`, which the
  wisps share. `RealSmoke.Tests/SmokeEmitterVentPointTest.cs` covers the resolution and placement.
- **When emitters and pumps tick** — `RealSmoke/src/Server/Emission/EmitterTickSchedule.cs`, owned by
  `ModSystem`, replaces per-block tick listeners: every emitter and pump registers with it and it runs
  one of fifty balanced slices every 20 ms physics slice, keeping each emitter's own tick a second
  apart while spreading the emitters over the whole step, so an area's emitters activating together
  never land on one server frame. Per-block listeners cannot guarantee that because the engine re-phases each
  listener to the frame it fired on. An emitter runs whenever its chunk is fully loaded, whether
  or not a player is near, so the simulation never depends on who is watching. Vent geometry (`SmokeUtils.VentPosition`, `VentVelocity`) are pure and allocation-free
  (`RealSmoke.Tests/EmitterTickScheduleTest.cs`, `RealSmoke.Tests/SmokeEmitterRulesTest.cs`).
- **How much smoke, and when** — the emitter's arithmetic lives in
  `RealSmoke/src/Server/Emission/SmokeUtils.cs` rather than in the engine-bound behavior: production
  after the smoke multiplier, the small-emitter catch-up, when stored smoke is released or held back,
  when a backed-up fire is extinguished, and the smoke content a fire temperature produces
  (`RealSmoke.Tests/SmokeEmitterRulesTest.cs`).
- **Where smoke comes out** — also `RealSmoke/src/Server/Emission/SmokeUtils.cs`, which holds the
  venting search (`TryVentSmoke`, `TryMultiVentSmoke`, `ChimneyOutputPosition`). A block-to-block vent
  checks and refills only parcels in `EmitterSideHalf`, the half of the target block next to the emitter
  (`RealSmoke.Tests/SmokeVentRegionTest.cs`); a point vent still checks `NearbyParcelRange` around its point. The emitter's chimney
  search caches its answer and rechecks on an interval, so a chimney built after the fire is lit
  is picked up late rather than never. Existing parcels are refilled through the controller before
  `SmokeEmissionPlan` creates any remainder.
- **Moving smoke through a chimney** — `RealSmoke/src/Server/Emission/BlockEntityBehaviorRealGasPump.cs`,
  attached by `RealSmoke/assets/realsmoke/patches/realgaspump.json` to chimney courses and stick
  layers. A pump queries the controller index, moves only the configured amount (splitting a smoke
  entity when necessary), and a chimney is a stack of them rather than a single modeled flue.
  `RealSmoke.Tests/GasPumpOutputSelectionTest.cs` covers allocation-free direct outlet selection and
  which faces lead to an intake (`IntakeFaces`); flow toward an intake is in `RealSmoke.Tests/SmokeBlockFieldsTest.cs`.
- **Smoke from carried items** — `RealSmoke/src/Server/Emission/EntityBehaviorRealSmokeCarried.cs`
  (`realsmokecarried`) makes an entity emit for every held, worn or landed stack whose collectible has
  a `realSmokeCarried` attribute, parsed and validated once per code by
  `RealSmoke/src/Server/Emission/CarriedSmokeConfig.cs` (`RealSmoke.Tests/CarriedSmokeConfigTest.cs`).
  Where on the carrier the smoke starts is `RealSmoke/src/Server/Emission/CarriedSmokePlacement.cs`,
  which reproduces the client's held, worn and ground item matrices relative to the entity
  along with the player's reported body yaw and the release velocity (half the carrier's plus a vent's
  upward kick)
  (`RealSmoke.Tests/CarriedSmokePlacementTest.cs`); smoke leaves through `SmokeUtils.TryVentAtPoint`.
  `RealSmoke/assets/realsmoke/patches/carried.json` gives players the behavior and lit torches the
  attribute; `ModSystem` attaches it to dropped items and projectiles whose stack carries smoke as they
  spawn or load. The `DisableEquippedEmitters` server setting silences held and worn stacks while
  landed ones keep smoking. The JSON contract for other mods is `api_definitions.md`.
- **Smoke from a moving entity** — `RealSmoke/src/Server/Emission/EntityBehaviorRealSmokeEmitter.cs`
  (`realsmokeemitter`) makes an entity itself emit, for vehicles and machines that are entities rather
  than blocks. Its behavior properties are parsed once per entity code by
  `RealSmoke/src/Server/Emission/EntitySmokeEmitterConfig.cs` (`RealSmoke.Tests/EntitySmokeEmitterConfigTest.cs`).
  `smokeProductionFunction`, `temperatureFunction` and `isSmoking` are bound in `AfterInitialized`
  to the first of the entity and its behaviors that has the member (`ReflectionHelper.FirstGetter`).
  `emitFrom` goes through `CarriedSmokePlacement.LoadEntityModelMatrix`, the client's entity model
  matrix with yaw, pitch and roll (`RealSmoke.Tests/CarriedSmokePlacementTest.cs`). Accumulation and
  release are shared with carried smoke through `SmokeUtils.AccumulateCappedAtOneParcel` and
  `SmokeUtils.TryVentFromMovingSource` (`RealSmoke.Tests/SmokeEmitterRulesTest.cs`). The JSON contract is
  `api_definitions.md`.
- **Other mods reading smoke** — `RealSmoke/src/Server/Api/SmokeQueryApi.cs` publishes
  `realsmoke:smokeAmountNear` and `realsmoke:isSmokeNear` into `ICoreAPI.ObjectCache` as plain `Func`
  delegates from `ModSystem.StartServerSide` and withdraws them on dispose. Queries use the sphere
  region `SmokeQuerySphere` in `RealSmoke/src/Server/Simulation/SmokeQueryRegion.cs`, are clamped to
  `SmokeQueryApi.MaximumRadius`, and refuse any thread but the one they were published on.
  `RealSmoke.Tests/SmokeQueryApiTest.cs` covers the sphere, input checks, the thread guard and the
  published delegate types. The contract for other mods is `api_definitions.md`.
- **Smoke composition** — `RealSmoke/src/Shared/SmokeContent.cs` is the renderer-safe carbon,
  moisture, and unburnt-content value type and performs amount-weighted mixing.
- **Suppressing vanilla smoke** — three separate mechanisms, all of which have to agree.
  `RealSmoke/assets/realsmoke/patches/remove-smokeparticles.json` deletes the particle
  declarations from the firepit, charcoal pit and chimney course;
  `RealSmoke/assets/realsmoke/patches/remove-blockbehaviorchimney.json` removes vanilla's own
  chimney behavior; and where the particles are emitted from compiled code rather than JSON, the
  Harmony transpilers `RealSmoke/src/Client/VanillaSuppression/Harmony_BlockEntityBeeHiveKiln.cs` and
  `RealSmoke/src/Client/VanillaSuppression/Harmony_BlockEntityStoneCoffin.cs` branch around the emitting IL. Both
  transpilers match on an opcode sequence, so they are the first thing to check after a game
  update.

## Rendering

- **The plume** — the sphere particle system, which is what a player actually sees. Smoke is
  fed by parcel replication rather than an engine entity.
  `RealSmoke/src/Client/Particles/SphereParticleSystem.cs` is the client-only ModSystem and OIT-stage
  renderer, owning the simulation thread, the ring of update buffers, the free list and the live
  cap; its render range follows the server's live `MaxSmokeDistanceToPlayer` value, and replicas
  outside that range are culled. A code toggle in
  `SmokeParcelParticleSpawner` enables nearest-first admission; the default preserves replica order and rotates the
  starting parcel after queue saturation. `RealSmoke.Tests/SmokeParcelReplicationTest.cs` covers selection;
  `RealSmoke.Tests/SphereParticleQueueTest.cs` covers queue admission and separate distance-cull counts.
  Admission also refuses a particle where the live particles around it already stand more than
  `SphereParticleCrowding.MaximumStackedLayers` deep, since past that a stack is opaque and each extra particle is only overdraw:
  `RealSmoke/src/Client/Particles/SphereParticleCrowding.cs` sums particle volume per block in a hashed grid
  rebuilt every simulation step, covered by `RealSmoke.Tests/SphereParticleCrowdingTest.cs`. A particle counts at
  one fixed size for its whole life, the radius of its mean volume over that life (`CountedRadius`), scaled down by its fade-out (`SphereParticleMotion.FadeOutRemaining`)
  and stranding fade; counted at its growing size, a sealed room admitted a new generation only as the
  last one died together, and the cloud blinked in and out.
  Each frame draws every fixed simulation step its time covers, so particles keep their speed and real
  lifespan below the tick rate; `RealSmoke.Tests/SphereParticleHandoffTest.cs` covers that hand-off.
  `RealSmoke/src/Client/Particles/SphereParticle.cs` is one particle and, in `UpdateBuffers`, the
  per-instance memory layout the shaders read. Its world reads run on the particle thread and can race
  the main thread's block entities, so a read that throws kills that particle rather than the client;
  `RealSmoke.Tests/SphereParticleWorldReadTest.cs` covers that. `RealSmoke/src/Client/Particles/SphereParticleMesh.cs`
  builds the icosphere each particle is drawn from, and the instance buffers, `RealSmoke/src/Client/Particles/SphereParticleBudget.cs` turns
  the client's `particleLevel` setting into a live pool size, updates it when that setting changes, and works out
  each parcel's share of its need when the visible parcels need more particles than the pool holds;
  `SmokeParcelParticleSpawner.cs` measures that need with `RealSmoke/src/Client/Particles/SphereParticleEstimate.cs`
  (covered by `RealSmoke.Tests/SphereParticleEstimateTest.cs`) over a rolling one-second pass and spawns every
  parcel at that share, so a full pool is divided evenly rather than won by whichever parcels come first, and
  `RealSmoke/src/Client/Particles/SphereParticleMotion.cs` holds the per-tick age, growth, dilution, steam
  evaporation, opacity, color mix and travel-speed-driven roll arithmetic around a fixed spawn axis with an angular-speed cap,
  plus the per-particle noise seed the fragment shader indexes its noise field with.
  `RealSmoke/src/Client/Particles/SphereParticleFollowing.cs` holds reusable parcel snapshot buffers,
  spawn-side unit horizontal roll axes (upright only for centered or invalid offsets), shared per-step smoothing and each particle's loose attachment: preserved spawn offsets, decaying
  local drift, radius-dependent slack and bounded correction. Following uses baked tuning constants;
  obsolete temporary `Following*` client settings are ignored. Three snapshot buffers exchange
  ownership under a short lock; copying and per-particle lookup happen outside it, with capacity reused. Attached particles clip movement without
  bounce and fade when stranded. Missing sources or stale data switch particles to extrapolating through their
  own remaining lifetimes and normal age fades. Source motion is validated once
  per snapshot; squared-distance slack/fade-out and collision-share checks avoid unnecessary square roots.
  Four spawn-ordinal groups stagger parcel target refreshes; cached targets retain per-tick velocity
  smoothing, drift decay, collision and fading. Source removal and position changes wait at most
  three additional ticks, while stale snapshot expiry is checked every tick.
  `RealSmoke.Tests/SphereParticleFollowingTest.cs` contains regression cases for spacing, smoothing,
  collision recovery, fading out, snapshot isolation, warmed allocation checks and invalid inputs; execution is left to the user.
  `RealSmoke/src/Client/Particles/SphereParticleDepth.cs` reads the near and far planes back out of the
  projection matrix, because the engine's own copies are out of reach of a mod and the shader's
  soft-particle fade is wrong without them.
  A particle near the eye fades out and draws nothing. `RealSmoke/src/Client/Particles/SphereParticleImmersion.cs`
  owns the fade radii, which it sends to the vertex stage as uniforms, gathers up to 32 of the particles
  the fade has removed most of, and measures how deep the eye sits inside particles.
  `RealSmoke/src/Client/Particles/SmokeImmersionRenderer.cs` draws the gathered particles after the
  transparent pass as one full-screen pass (`shaders/smokeimmersion.*sh`) that sums each view ray's
  chord through every one, cut short by the first solid surface.
  `RealSmoke/src/Client/Particles/SmokeImmersionFog.cs` remembers how deep the eye is, thickening
  over a quarter second and thinning over a second after the eye leaves; its
  `ParticlesHiddenBeyondBlocks` gives the distance past which that smoke hides a particle, and the particle
  vertex stage clips every particle beyond it. It also lights the pass as the engine lights the particles.
  The sphere, wisp and immersion renderers reuse uniform vectors; camera recovery and eye lighting
  accept reusable output vectors, with scalar lighting arithmetic avoiding temporary vectors.
  Their immersion tests include warmed allocation and stale-output checks.
  `RealSmoke/src/Client/Particles/SphereParticleOcclusion.cs` decides where a particle is cut off by
  terrain. A particle's collision proxy stands in for its center alone, because `Cuboidd`'s push-out
  does nothing for a box already overlapping a block and a proxy sized from the growing radius drove
  particles into that state against any wall, after which they passed through the world freely. The particle
  is therefore free to overlap terrain, and its volume is cut against the solid cells around it in
  the fragment shader instead: a world-space test, because the depth buffer can only hide the part
  of a particle behind a wall, never the part emerging from the far side. This file holds the bit
  assignment for the 6 face and 12 edge neighbors, which `SphereParticle.SlowTick` fills whenever a
  particle crosses into a new block and `particlessphere.fsh` mirrors in `occlusionBitFor`. The two
  copies are a C#-to-asset seam the compiler does not check. `SlowTick` also kills a particle whose
  center is inside a block, which is the only way one that started there can ever stop.
- **How a parcel of smoke becomes spheres** — `RealSmoke/src/Client/Particles/SphereSmokeParticles.cs`. It is
  the whole appearance layer. `Appear` turns a parcel into shape-agnostic `SmokeParcelAppearance`:
  its amount, the visible matter it carries (its whole amount less any uncondensed vapor), split
  into persistent soot and tar and evaporating condensed steam, and their colors. A particle takes
  those colors once, at spawn, scaling each content's channels by an independent random multiplier
  between `MinimumContentTint` and `MaximumContentTint`; later particles carry the parcel's changed composition.
  The plan also records which of soot, tar or steam dominates the parcel, so each particle samples that
  content's noise layer. `PlanSpheres` then sizes it as particles: `GrowthForMinimumLife` reduces the radial growth where it
  would end a particle before four seconds; the start radius and growth scale with `ParcelRadius`, the
  cube root of the amount, and the start radius also widens with height climbed; the count
  is a tenth of the amount and falls where particles would be too faint to earn a pool slot, with a minimum
  of one planned particle per parcel; each particle's
  optical depth is its share of the matter over its cross-section, so the count sets grain, not
  density. `ClientSmokeThickness` scales release frequency around its default of 5,
  without changing individual particle opacity, size or lifetime. `CreateSpawn` adds independent
  random velocity drift on X, Y and Z with one full spread range of
  `0.3 + 0.03 * planned particle count` (bounded by the batch limit). The life lasts until dilution and evaporation make a particle invisible. It is
  pure arithmetic with no engine dependency, which is the point — it is where the plume is tuned
  and its selection rules can be tested. Before queueing a particle,
  Each parcel's spawn batch shares one `RealSmoke/src/Client/Particles/SphereSpawnSites.cs`: `SphereParticleSystem.MeasureSpawnSites`
  reads the nearby particle collision boxes once, the sites measure the room at a 3x3x3 lattice of 4-voxel-spaced
  points around the parcel (`SphereParticleOcclusion.SpawnRoom`), and each particle takes a random site it fits whole,
  or the one with the most clearance shrunk to fit, offset within the spare room; a shrunk particle does not grow and carries its matter packed denser. A particle never starts overlapping a block, because
  the occlusion mask cannot hide an overlap with corner cells or thin walls, and nothing spawns where no site has
  room for `MinimumSpawnRadius`.
  `SphereParticleSpawn` contains no managed references (including its source handle and local drift), so describing,
  placing and queueing a particle allocates nothing; `SphereParticle.Reset` copies the components in.
  `RealSmoke.Tests/SphereSpawnPlacementTest.cs` covers site selection, shrinking to fit and thin-wall geometry;
  `RealSmoke.Tests/SphereSmokeParticlesTest.cs` holds a warmed describe-and-place batch to zero bytes.
- **Embers only** — `RealSmoke/src/Client/Particles/EmberParticles.cs`, reduced to `Create`.
  Embers are still stock glowing cube particles, because the sphere system draws alpha-blended
  particles and an ember is neither. The quad plume that used to live here, and the
  CustomEvolvingNatFloat reflection helper that gave it a sinusoidal opacity curve, are both gone;
  they were deleted when the spheres replaced them, so neither name exists in the tree any more.
- **Decorative wisps** — a few thin ribbons curling up off a lit firepit, charcoal pit, torch, torch
  holder, oven, candle, candle bunch or chandelier, independent of parcels and the server.
  `RealSmoke/assets/realsmoke/patches/smokewisps.json` attaches one of two behaviors. Blocks with a
  block entity get `RealSmoke/src/Client/Particles/BlockEntityBehaviorSmokeWisps.cs`, with an `isLit` member,
  an origin (optionally per variant, by wildcard, as the torch's wall and ground flames need) and a facing
  variant; it registers the fire with `RealSmoke/src/Client/Particles/SmokeWispRenderer.cs` for its lifetime.
  Candles and chandeliers have no block entity, so `RealSmoke/src/Client/Particles/BlockBehaviorSmokeWisps.cs`
  sights them from the engine's client particle ticks into `RealSmoke/src/Client/Particles/SmokeWispSourceTracker.cs`,
  which expires a block no longer reported. Candle bunches never pass that tick to their behaviors, so the
  Harmony postfix `RealSmoke/src/Client/Particles/Harmony_BlockBunchOCandles.cs` forwards it; the wick
  positions in the patch are vanilla's, from `BlockBunchOCandles` and the chandelier shapes.
  `SphereParticleSystem` owns the renderer so the two share the noise volume. It draws one instanced ribbon
  per wisp in the OIT stage and shortens each to stop under the first collision box above it
  (`RealSmoke/src/Client/Particles/SmokeWispClearance.cs`). Sway, billboarding and streaming breakup are in
  `RealSmoke/assets/realsmoke/shaders/smokewisps.vsh` and `smokewisps.fsh`; the sway parameters live in
  `RealSmoke/src/Client/Particles/SmokeWisps.cs` alongside the ribbon mesh, per-fire seeds
  and instance layout; origins are picked and turned by `RealSmoke/src/Shared/BlockVariantPoints.cs`. `RealSmoke.Tests/SmokeWispsTest.cs`, `RealSmoke.Tests/SmokeWispClearanceTest.cs` and
  `RealSmoke.Tests/SmokeWispSourceTrackerTest.cs` cover them, including that the ribbon never bends tighter than
  it is wide and that rotations match the engine's own.
- The shaders are assets, not code: `RealSmoke/assets/realsmoke/shaders/particlessphere.vsh`
  scales the sphere uniformly, tumbles the noise field with the particle's spin and hands the
  fragment stage the view ray and world-up direction in the particle's own frame, and
  `RealSmoke/assets/realsmoke/shaders/particlessphere.fsh` does the OIT write, the soft-particle
  depth fade, and procedural 3D noise that gives each particle its soft silhouette and churning
  interior. Five noise reads supply two static domain warps, broad and animated medium fields,
  and one world-up offset for billow lighting. The broad field shapes the feathered outline and
  contributes to lighting; the medium field alone drives internal density. Baked tuning uses
  shape frequency 2.2, unit warp amplitude and medium frequency 1.8, so a particle spans several
  noise cells rather than one broad gradient. Interior alpha varies
  between 0.354 and 1.207 times base alpha, with center protection fading across the whole radius.
  A particle is latched off below a two-percent alpha and stays drawn until it drops below one percent,
  with a two-percent floor in between (`SphereParticleMotion.ShouldDraw` and `DrawnAlpha`). The
  latch is per particle because a shader cannot remember whether it drew the previous frame.
  Material mixing uses the particle's pale share directly; disabled warp drift and density-based
  color separation are removed. Ripple lighting and the small nonzero world-up sample remain.
  Small particles use a quintic feather for fuller centers and lighter fringes,
  blending toward a cubic rim fade as they grow; grazing fades remain and terrain rejection precedes
  noise sampling. Optional square mode uses a
  camera-facing mask inside the same tumbling carrier, with a uniformly darkened soot/pale tint and no visible roll;
  reconstructed plane positions supply block clipping, fragment depth and OIT depth weights,
  and square mode skips terrain soft fading. Square edges copy the vanilla quad particle shader's
  feathered border and rounded corners via `vanillaQuadEdgeFade`.
  `SquareHalfWidthInRadii` in the fragment shader sets its size. That noise was the
  shader's dominant cost, so it is read from a tiling 3D texture instead of computed:
  `RealSmoke/src/Client/Particles/SmokeNoiseVolume.cs` bakes one gnoise gradient-noise field per
  smoke content into the texture's RGB channels, periodic in its lattice; each field is hashed
  with its own salt so the layers are unrelated while tiling together, and the shader samples them
  at baked per-content feature scales (0.2 soot, 0.5 tar, 0.75 steam) with their own contrast and
  medium-field speed constants.
  `RealSmoke/src/Client/Particles/SmokeNoiseTexture.cs` uploads and binds it through OpenGL
  directly, since the engine's API has no 3D textures and its sampler discovery does not recognize
  `sampler3D`; wisps and the immersion pass read the soot layer's red channel.
  `RealSmoke.Tests/SmokeNoiseVolumeTest.cs` covers the seamless wrap of every layer, smoothness,
  spread, texel layout and that the layers hold different fields. The vertex stage also decides,
  once per instance, whether the camera is outside the particle or inside it, because none of that
  shading describes a particle the camera is inside: it fades the whole particle out as the camera closes
  in, and clips away a particle the eye is inside. The silhouette depends on `zNear`, `zFar` and the scene's
  depth texture, whose projection planes `SphereParticleSystem.BindDepthPlanes` uploads by hand; the shadow maps,
  `liquidDepth` and the underwater uniforms are bound by the engine's own `Use()`, on units it
  numbers from the program's 2D samplers in declaration order.
  `RealSmoke/src/Client/Particles/SmokeShaderTextures.cs` shares texture binding across spheres,
  wisps and immersion: it caches active sampler locations (including arrays), reads their current
  units after engine and mod `Use()` hooks, and selects unused units for noise and scene depth.
  It restores previous texture and sampler-object bindings after drawing and skips an exhausted
  program with one warning. `RealSmoke.Tests/SmokeShaderTexturesTest.cs` covers selection,
  changed assignments and exhaustion; the OpenGL calls still need in-game verification.
  The shaders are registered by name from `SphereParticleSystem.LoadShader`, which is another
  C#-to-asset seam the compiler does not check — and, since the deletion above, the mod's most
  fragile engine coupling after the Harmony transpilers. A shader that fails to compile means no
  smoke at all.

## Asphyxiation

- **Players choking in smoke** — `RealSmoke/src/Shared/EntityBehaviorAsphyxiate.cs`, attached to the
  vanilla player entity by `RealSmoke/assets/realsmoke/patches/asphyxiation.json`. Tracks breath
  held, coughing and damage. The behavior is added unconditionally; whether it does anything is
  gated at runtime by `RealSmokeConfig.Instance.Asphyxiation`; its smoke total comes from the
  controller index.

## Pre-2.0 saves

- **Smoke entities left in old worlds** — `RealSmoke/src/Shared/EntitySmokeLegacy.cs`, registered under
  the old `EntitySmoke` class name with the stub type `RealSmoke/assets/realsmoke/entities/gas/smoke.json`.
  It loads each saved smoke entity, never saves it back, and despawns it on its first tick, so old
  chunks drain without the server logging a load error per entity.

## Configuration

Two unrelated things are both called configuration here, and confusing them is the easy mistake.

- **Mod-wide settings, from a config file on disk** — server settings under `RealSmoke/src/Shared/Config/`
  and the client preferences under `RealSmoke/src/Client/Config/`.
  `RealSmoke/src/Shared/Config/RealSmokeConfig.cs` and
  `RealSmoke/src/Client/Config/RealSmokeClientConfig.cs` are the shapes — the knobs a player edits;
  `RealSmoke/src/Shared/Config/ConfigManager.cs` and `RealSmoke/src/Client/Config/ClientConfigManager.cs` load
  them from disk, mirror the server's into world config so the client learns its values, and
  save them back. Server and client each poll their own config file once per second, validate edits,
  including the client-only `SquareSmokeParticles` toggle (off by default),
  and keep the last valid settings when a read fails. Distance changes travel through parcel replication,
  including when no parcels change; enabled changes use the same network channel. Temporary enable/disable
  commands persist until the file changes. In-game config editors such as AutoConfigLib
  mutate `RealSmokeConfig.Instance` in place, so the file poll may see no change; settings must be read
  from the live instance rather than applied only when the poll reports one. `SmokeController` applies
  `MaxSmokeParcels` every tick, and `ConfigManager.PublishIfChanged` mirrors the config to world config
  and clients whenever the in-memory instance differs from what was last published, for that reason. The parcel store grows
  when `MaxSmokeParcels` increases and immediately evicts its smallest parcels when the limit decreases. At the limit,
  creating a parcel evicts the smallest ones rather than refusing, so emitters are never backed up.
  `MaxBandwidthMegabitsPerSecond` bounds the upload all players' parcel records share; players in light
  smoke get all of theirs and the remainder goes to those in heavy smoke, nearest first; 0 means no cap.
  The server config is authoritative for everything except
  the client-owned `ClientSmokeThickness` spawn-frequency setting and the `SquareSmokeParticles`
  appearance toggle. Thickness defaults to 5. The per-layer noise contrast, scale and speed are
  baked shader constants. Removed temporary `Sphere*` keys are ignored. Keys a newer
  version has dropped are ignored when an older config file is read.
- **Per-block settings, from the JSON that attaches a behavior** —
  `RealSmoke/src/Server/Emission/SmokeConfigTranslator.cs`. It compiles the `properties` block of a
  patch into a reusable configurator, caching per compiled-config type by block code so a thousand
  firepits share one compiled config and one block can carry both an emitter and a pump. It also
  maps a block's temperature to its smoke temperature. `ReflectionHelper`, in
  `RealSmoke/src/Shared/BlockStatePredicate.cs` because the client's wisps use it too, is how a string like `"IsBurning"` or
  `"CoolNow"` in JSON becomes a call against the vanilla block entity — which is why those
  strings break on a game update with no compile error. Its getters compile once per block-entity type and
  member into a typed delegate, so reading a lit state or temperature every emitter tick neither boxes nor
  reflects. `BlockStatePredicate` in that file turns an
  `isSmoking` or `isLit` name into the lit test both sides share, including the torch holder's, which lives in its block variant.
- Despite the filename, `SmokeConfigTranslator.cs` also holds the gas pump's configuration types;
  it is the whole per-block config layer, not a smoke-only one.

## Handbook and localization

- `RealSmoke/assets/realsmoke/config/handbook/realsmokeguide.json` declares the in-game handbook
  page; its title and body are language keys, resolved from the lang files. The lang directory is
  deliberately outside the indexed set (see `.agents/tools/project_conventions.py`): adding a
  translation should not fail this check, while adding a patch should.

## Tests

-- **What the mod's own tests cover** — `RealSmoke.Tests/`, one file per area. They exercise only
  what runs without a world: `RealSmoke.Tests/SmokeContentValueTest.cs` covers
  the extracted content value type; parcel tests cover packed handles and authority, and spatial
  indexing; `RealSmoke.Tests/SmokeParcelStoreBoundaryTest.cs` covers capacity eviction, stale handles,
  swap-remove field preservation and stagnation anchors; `RealSmoke.Tests/SmokeParcelStagnationTest.cs` covers
  when a parcel leaves its anchor and when it counts as stagnant; `RealSmoke.Tests/ConfigPollingTest.cs` covers live config edits,
  invalid reads and publishing through the API; `RealSmoke.Tests/RunsAloneCollection.cs` keeps every
  test that replaces a global config instance or measures its thread's allocations out of parallel runs,
  and fails any that is not; `RealSmoke.Tests/SmokeParcelWireTest.cs` covers serialized
  revision round trips, every record field and flag, non-finite values, record size and float-velocity
  precision; `RealSmoke.Tests/SmokeConfigReflectionTest.cs` covers reflection lookups, lit predicates,
  compiled-config cache reuse and the block-to-smoke temperature mapping; `RealSmoke.Tests/SmokeMotionTest.cs` and
  `RealSmoke.Tests/SmokeParcelOperationsTest.cs`, `RealSmoke.Tests/SmokeParcelCommandsTest.cs`,
  `RealSmoke.Tests/SmokeParcelLifecycleTest.cs`, `RealSmoke.Tests/SmokeParcelInteractionTest.cs` and
  `RealSmoke.Tests/SmokeParcelDissipationTest.cs` cover
  parcel-only force, transfer, merge and state mutation behavior;
  `RealSmoke.Tests/FixedStepAccumulatorTest.cs` covers fixed-step
  catch-up and dropped-time accounting; `RealSmoke.Tests/GasUtilsTest.cs` covers which side of a block gas enters
  through and the drag curve; `RealSmoke.Tests/UnburntContentTest.cs` covers the vented-fuel
  formula; `RealSmoke.Tests/SphereParticlesTest.cs` covers the particle mesh being a closed, outward-facing sphere, the per-instance buffer
  layout including the content layer, the pool sizing and the spin arithmetic; `RealSmoke.Tests/SphereParticleOcclusionTest.cs`
  covers the neighbor-cell bit assignment being a bijection, the mask surviving the float it is
  carried to the shader in, and partial blocks such as slabs and fences never clipping;
  `RealSmoke.Tests/SphereParticleDepthTest.cs`
  covers reading the depth planes out of a projection matrix, including the corrupt and infinite
  cases; `RealSmoke.Tests/SphereParticleSeedTest.cs` covers the per-particle noise seed staying in
  range and spreading across the field; `RealSmoke.Tests/SphereParticleImmersionTest.cs` covers
  reading the eye back out of a view matrix, measuring the smoke at it and gathering faded particles,
  including the capacity, zero-radius, transparent and NaN cases; `RealSmoke.Tests/SmokeImmersionFogTest.cs` covers the
  fade in, the fade out, flicker, nonsensical frame times, lighting in darkness, the noise origin
  far from the world origin and the distance past which immersion hides particles; and `RealSmoke.Tests/SphereSmokeParticlesTest.cs`
  covers the appearance layer — condensation, color, matter conserved across count, size,
  dilution and evaporation, visibility-based life, the per-particle variance and dominant-content
  noise layer; and `RealSmoke.Tests/ShaderSourceTest.cs` holds the shader assets to ASCII
  and checks that each shader's locally declared uniforms are bound by its renderer,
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
