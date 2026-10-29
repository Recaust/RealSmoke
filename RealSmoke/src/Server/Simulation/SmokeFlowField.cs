using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// The engine side of cell movement: which faces of a block seal it against smoke, and which way
/// smoke should flow out of it. A face is sealed exactly where the engine would stop a liquid
/// (<c>Block.GetLiquidBarrierHeightOnSide</c>), so doors, trapdoors, chiseled blocks and slabs
/// behave for smoke as they do for water; the porous and semiporous tags open every face. Chiseled
/// blocks are the exception, judged from their voxels by <see cref="SmokeCell.OfVoxels"/>. A block
/// whose gas pump can pump is marked with the faces leading to its intake, so the flow can route
/// smoke there; that changes with the pump's state, which the reading lifetime picks up.
/// Readings are kept until the engine reports a change: <c>ChunkDirty</c> for blocks set and chunks
/// loaded, <c>ChunkColumnUnloaded</c>, and <see cref="Harmony_ServerWorldMap"/> for block entities.
/// </summary>
public sealed class SmokeFlowField : IDisposable
{
    private const int EscapeHorizontalReach = 8;
    private const int EscapeClimbGoal = 3;
    private const float SealingBarrierHeight = 1f;
    // Readings are corrected by change reports, so the lifetime only bounds memory and how long a
    // change the engine never reports can go unnoticed.
    private const int ReadingLifetimeMilliseconds = 3000;
    private const int ReadingLifetimeSteps = ReadingLifetimeMilliseconds / SmokeController.PhysicsStepMilliseconds;

    private readonly IBlockAccessor blockAccessor;
    private readonly SmokeChunkReads chunkReads;
    private readonly TagSet porousTags;
    private readonly TagSet semiporousTags;
    private readonly BlockPos probe = new BlockPos(0);
    private readonly BlockPos controlProbe = new BlockPos(0);
    private readonly IServerEventAPI serverEvents;
    private readonly SmokeCellCache cells;
    private readonly SmokeBlockFields fields;

    public SmokeFlowField(ICoreServerAPI serverApi, SmokeChunkReads chunkReads)
    {
        if (serverApi == null) throw new ArgumentNullException(nameof(serverApi));
        this.chunkReads = chunkReads ?? throw new ArgumentNullException(nameof(chunkReads));

        blockAccessor = serverApi.World.BlockAccessor;
        porousTags = serverApi.CollectibleTagRegistry.CreateTagSet("porous");
        semiporousTags = serverApi.CollectibleTagRegistry.CreateTagSet("semiporous");
        cells = new SmokeCellCache(ReadCell, ReadingLifetimeSteps, SmokeCachePhases.Cells);
        fields = new SmokeBlockFields(cells.CellAt, cells.Changes, EscapeHorizontalReach, EscapeClimbGoal,
            phaseOffset: SmokeCachePhases.Fields);
        FieldAtLookup = fields.FieldAt;

        serverEvents = serverApi.Event;
        serverEvents.ChunkDirty += OnChunkDirty;
        serverEvents.ChunkColumnUnloaded += OnChunkColumnUnloaded;
        Harmony_ServerWorldMap.BlockEntityMarkedDirty += OnBlockEntityMarkedDirty;
        if (!Harmony_ServerWorldMap.IsTargetPresent)
        {
            serverApi.Logger.Warning("[RealSmoke] ServerWorldMap.MarkBlockEntityDirty not found; smoke will not "
                + "notice doors or chiseling until the blocks leave its cache.");
        }
    }

    public System.Func<int, int, int, SmokeBlockField> FieldAtLookup { get; }

    public void AddUpkeepPasses(List<Action> passes)
    {
        passes.Add(cells.BeginStep);
        passes.Add(fields.BeginStep);
    }

    public SmokeBlockField FieldAt(int x, int y, int z) => fields.FieldAt(x, y, z);

    public SmokeFlow FlowOf(SmokeBlockField field, int buoyancySign, int region) =>
        fields.FlowOf(field, buoyancySign, region);

    public void Dispose()
    {
        serverEvents.ChunkDirty -= OnChunkDirty;
        serverEvents.ChunkColumnUnloaded -= OnChunkColumnUnloaded;
        Harmony_ServerWorldMap.BlockEntityMarkedDirty -= OnBlockEntityMarkedDirty;
    }

    private void OnChunkDirty(Vec3i chunkCoord, IWorldChunk chunk, EnumChunkDirtyReason reason)
    {
        cells.Report(BlockBox.OfChunk(chunkCoord.X, chunkCoord.Y, chunkCoord.Z));
    }

    private void OnChunkColumnUnloaded(Vec3i chunkCoord) =>
        cells.Report(BlockBox.OfChunkColumn(chunkCoord.X, chunkCoord.Z));

    private void OnBlockEntityMarkedDirty(int x, int y, int z) => cells.Report(BlockBox.OfBlock(x, y, z));

    private SmokeCell ReadCell(int x, int y, int z)
    {
        BlockPos position = probe.Set(x, y, z);
        IWorldChunk chunk = chunkReads.PrepareChunkAt(x, y, z);
        if (chunk == null) return SmokeCell.Unloaded;

        Block block = chunkReads.GetBlock(chunk, position, BlockLayersAccess.MostSolid);
        Block tagged = block is BlockMultiblock multiblock ? ControlBlockOf(multiblock, position) : block;
        bool isSemiporous = semiporousTags.Overlaps(tagged.Tags);
        if (isSemiporous || porousTags.Overlaps(tagged.Tags)) return new SmokeCell(0, null, isSemiporous);

        Cuboidf[] collisionBoxes = block.GetCollisionBoxes(blockAccessor, position);
        Cuboidf[] boxes = collisionBoxes is { Length: > 0 } ? collisionBoxes : null;
        int pumpIntakeFaces = PumpIntakeFaces(block, position);
        if (block is BlockMicroBlock) return SmokeCell.OfVoxels(boxes, pumpIntakeFaces);

        return new SmokeCell(SealedByLiquidBarrier(block, position), boxes, false, pumpIntakeFaces);
    }

    private int PumpIntakeFaces(Block block, BlockPos position)
    {
        if (!BlockEntityBehaviorRealGasPump.IsPumpBlock(block.BlockEntityBehaviors)) return 0;

        return blockAccessor.GetBlockEntity(position)?.GetBehavior<BlockEntityBehaviorRealGasPump>()?.PumpIntakeFaces ?? 0;
    }

    private static int SealedByLiquidBarrier(Block block, BlockPos position)
    {
        int sealedFaces = 0;
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            if (block.GetLiquidBarrierHeightOnSide(BlockFacing.ALLFACES[face], position) >= SealingBarrierHeight)
            {
                sealedFaces |= SmokeCellFaces.SealedBit(face);
            }
        }

        return sealedFaces;
    }

    private Block ControlBlockOf(BlockMultiblock multiblock, BlockPos partPosition)
    {
        controlProbe.Set(partPosition.X, partPosition.Y, partPosition.Z).Add(multiblock.OffsetInv);
        IWorldChunk chunk = chunkReads.PrepareChunkAt(controlProbe.X, controlProbe.Y, controlProbe.Z);
        return chunkReads.GetBlock(chunk, controlProbe);
    }
}
