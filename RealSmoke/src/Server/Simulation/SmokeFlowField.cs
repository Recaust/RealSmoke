using System;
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
/// blocks are the exception: the engine seals a chiseled face with up to an eighth of it open, so
/// theirs are judged from their voxels, sealed only when filled completely.
/// Engine-bound, so it has no unit test; the per-block records, search and movement it feeds are
/// tested alone.
/// </summary>
public sealed class SmokeFlowField
{
    private const int EscapeHorizontalReach = 8;
    private const int EscapeClimbGoal = 3;
    private const float SealingBarrierHeight = 1f;

    private readonly IBlockAccessor blockAccessor;
    private readonly TagSet porousTags;
    private readonly TagSet semiporousTags;
    private readonly BlockPos probe = new BlockPos(0);
    private readonly BlockPos controlProbe = new BlockPos(0);
    private readonly BlockCohortCache<SmokeCell> cells = new BlockCohortCache<SmokeCell>();
    private readonly SmokeBlockFields fields;

    public SmokeFlowField(ICoreServerAPI serverApi)
    {
        if (serverApi == null) throw new ArgumentNullException(nameof(serverApi));

        blockAccessor = serverApi.World.BlockAccessor;
        porousTags = serverApi.CollectibleTagRegistry.CreateTagSet("porous");
        semiporousTags = serverApi.CollectibleTagRegistry.CreateTagSet("semiporous");
        fields = new SmokeBlockFields(CellAt, EscapeHorizontalReach, EscapeClimbGoal);
        FieldAtLookup = fields.FieldAt;
    }

    public System.Func<int, int, int, SmokeBlockField> FieldAtLookup { get; }

    public void BeginStep()
    {
        cells.BeginStep();
        fields.BeginStep();
    }

    public SmokeBlockField FieldAt(int x, int y, int z) => fields.FieldAt(x, y, z);

    public SmokeFlow FlowOf(SmokeBlockField field, int buoyancySign) => fields.FlowOf(field, buoyancySign);

    private SmokeCell CellAt(int x, int y, int z)
    {
        if (cells.TryGet(x, y, z, out SmokeCell cell)) return cell;

        cell = ReadCell(x, y, z);
        cells.Add(x, y, z, cell);
        return cell;
    }

    private SmokeCell ReadCell(int x, int y, int z)
    {
        BlockPos position = probe.Set(x, y, z);
        if (blockAccessor.GetChunkAtBlockPos(position) == null) return SmokeCell.Unloaded;

        Block block = blockAccessor.GetMostSolidBlock(position);
        Block tagged = block is BlockMultiblock multiblock ? ControlBlockOf(multiblock, position) : block;
        bool isSemiporous = semiporousTags.Overlaps(tagged.Tags);
        if (isSemiporous || porousTags.Overlaps(tagged.Tags)) return new SmokeCell(0, null, isSemiporous);

        Cuboidf[] collisionBoxes = block.GetCollisionBoxes(blockAccessor, position);
        int sealedFaces = block is BlockMicroBlock
            ? SmokeCellFaces.SealedByVoxels(collisionBoxes)
            : SealedByLiquidBarrier(block, position);
        return new SmokeCell(sealedFaces, collisionBoxes is { Length: > 0 } ? collisionBoxes : null, false);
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
        return blockAccessor.GetBlock(controlProbe);
    }
}
