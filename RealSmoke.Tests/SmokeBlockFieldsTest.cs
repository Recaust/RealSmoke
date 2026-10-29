using System;
using System.Collections.Generic;
using System.Linq;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeBlockFieldsTest
{
    private const int HorizontalReach = 4;
    private const int ClimbGoal = 3;
    private const float Tolerance = 1e-6f;
    private const float Voxel = 1f / BlockVoxels.PerBlock;
    private const double Clearance = SmokeDisplacement.SurfaceClearance;

    private static readonly Cuboidf[] FullBlock = { new Cuboidf(0, 0, 0, 1, 1, 1) };
    private static readonly Cuboidf[] MidWallAcrossX = { new Cuboidf(7 * Voxel, 0, 0, 9 * Voxel, 1, 1) };
    private static readonly Cuboidf[] MidWallWithAHole =
    {
        new Cuboidf(7 * Voxel, 0, 0, 9 * Voxel, 6 * Voxel, 1),
        new Cuboidf(7 * Voxel, 10 * Voxel, 0, 9 * Voxel, 1, 1),
        new Cuboidf(7 * Voxel, 6 * Voxel, 0, 9 * Voxel, 10 * Voxel, 6 * Voxel),
        new Cuboidf(7 * Voxel, 6 * Voxel, 10 * Voxel, 9 * Voxel, 10 * Voxel, 1)
    };
    private static readonly Cuboidf EastLip = new Cuboidf(0, 0, 0, Voxel, 0.5f, 1);

    private sealed class FakeWorld
    {
        private readonly Dictionary<(int X, int Y, int Z), SmokeCell> cells = new Dictionary<(int X, int Y, int Z), SmokeCell>();
        private readonly HashSet<(int X, int Y, int Z)> cellsRead = new HashSet<(int X, int Y, int Z)>();

        public int CellReads { get; private set; }
        public int DistinctCellsRead => cellsRead.Count;

        public void ForgetReads()
        {
            CellReads = 0;
            cellsRead.Clear();
        }
        public FakeWorld(int changeLifetimeSteps = BlockSliceCache<SmokeBlockField>.VisitIntervalSteps) =>
            Changes = new SmokeBlockChanges(changeLifetimeSteps);

        public SmokeBlockChanges Changes { get; }

        public FakeWorld Set(int x, int y, int z, int sealedFaces, params Cuboidf[] boxes)
        {
            cells[(x, y, z)] = new SmokeCell(sealedFaces, boxes.Length > 0 ? boxes : null, false);
            return this;
        }

        public FakeWorld Chimney(int x, int y, int z)
        {
            cells[(x, y, z)] = new SmokeCell(SmokeCellFaces.SealedBit(BlockFacing.indexDOWN), null, false,
                pumpIntakeFaces: SmokeCellFaces.FaceBit(BlockFacing.indexDOWN));
            return this;
        }

        public FakeWorld SolidPump(int x, int y, int z, int pumpIntakeFaces)
        {
            cells[(x, y, z)] = new SmokeCell(SmokeCellFaces.AllFaces, FullBlock, false, pumpIntakeFaces);
            return this;
        }

        public FakeWorld OpenPump(int x, int y, int z, int pumpIntakeFaces)
        {
            cells[(x, y, z)] = new SmokeCell(0, null, false, pumpIntakeFaces);
            return this;
        }

        public FakeWorld Ceiling(int y)
        {
            for (int x = -HorizontalReach; x <= HorizontalReach; x++)
            {
                for (int z = -HorizontalReach; z <= HorizontalReach; z++) Set(x, y, z, SmokeCellFaces.AllFaces, FullBlock);
            }

            return this;
        }

        public FakeWorld Chiseled(int x, int y, int z, Cuboidf[] voxelBoxes)
        {
            cells[(x, y, z)] = SmokeCell.OfVoxels(voxelBoxes, pumpIntakeFaces: 0);
            return this;
        }

        public FakeWorld Corridor(int z)
        {
            for (int x = -HorizontalReach; x <= HorizontalReach; x++)
            {
                Set(x, 0, z - 1, SmokeCellFaces.AllFaces, FullBlock);
                Set(x, 0, z + 1, SmokeCellFaces.AllFaces, FullBlock);
            }

            return this;
        }

        public FakeWorld Air(int x, int y, int z)
        {
            cells.Remove((x, y, z));
            return this;
        }

        public SmokeBlockFields CreateFields() => new SmokeBlockFields(CellAt, Changes, HorizontalReach, ClimbGoal);

        public void Change(int x, int y, int z, int sealedFaces, params Cuboidf[] boxes)
        {
            Set(x, y, z, sealedFaces, boxes);
            Changes.Add(BlockBox.OfBlock(x, y, z));
        }

        private SmokeCell CellAt(int x, int y, int z)
        {
            CellReads++;
            cellsRead.Add((x, y, z));
            return cells.TryGetValue((x, y, z), out SmokeCell cell) ? cell : default;
        }
    }

    [Fact]
    public void A_face_is_open_only_when_neither_side_of_it_is_sealed()
    {
        SmokeBlockField field = new FakeWorld()
            .Set(0, 0, 0, SmokeCellFaces.SealedBit(BlockFacing.indexEAST))
            .Set(-1, 0, 0, SmokeCellFaces.SealedBit(BlockFacing.indexEAST))
            .Set(0, 1, 0, SmokeCellFaces.AllFaces, FullBlock)
            .CreateFields().FieldAt(0, 0, 0);

        int expectedOpen = SmokeCellFaces.SealedBit(BlockFacing.indexNORTH) | SmokeCellFaces.SealedBit(BlockFacing.indexSOUTH)
            | SmokeCellFaces.SealedBit(BlockFacing.indexDOWN);
        Assert.Equal(expectedOpen, field.OpenFaces);
    }

    [Fact]
    public void A_neighbor_box_within_the_clearance_of_the_shared_face_is_held_in_the_blocks_own_coordinates()
    {
        Cuboidf lip = new Cuboidf(0, 0, 0, Voxel, 0.5f, 1);
        SmokeBlockField field = new FakeWorld().Set(1, 0, 0, 0, lip).CreateFields().FieldAt(0, 0, 0);

        Cuboidf held = Assert.Single(field.NearBoxes);
        Assert.Equal(1f, held.X1, Tolerance);
        Assert.Equal(1 + Voxel, held.X2, Tolerance);
        Assert.Equal(0.5f, held.Y2, Tolerance);
    }

    [Fact]
    public void A_neighbor_box_below_the_block_is_held_below_it()
    {
        Cuboidf slabTop = new Cuboidf(0, 0.5f, 0, 1, 1, 1);
        SmokeBlockField field = new FakeWorld().Set(0, -1, 0, 0, slabTop).CreateFields().FieldAt(0, 0, 0);

        Cuboidf held = Assert.Single(field.NearBoxes);
        Assert.Equal(-0.5f, held.Y1, Tolerance);
        Assert.Equal(0f, held.Y2, Tolerance);
    }

    [Fact]
    public void Neighbor_boxes_beyond_the_clearance_or_behind_a_closed_face_are_left_out()
    {
        Cuboidf farBox = new Cuboidf((float)(2 * Clearance), 0, 0, 1, 1, 1);
        SmokeBlockField field = new FakeWorld()
            .Set(1, 0, 0, 0, farBox)
            .Set(0, 1, 0, SmokeCellFaces.AllFaces, FullBlock)
            .CreateFields().FieldAt(0, 0, 0);

        Assert.Null(field.NearBoxes);
    }

    [Fact]
    public void The_blocks_own_boxes_are_among_its_near_boxes()
    {
        Cuboidf slab = new Cuboidf(0, 0, 0, 1, 0.5f, 1);
        SmokeBlockField field = new FakeWorld().Set(0, 0, 0, 0, slab).CreateFields().FieldAt(0, 0, 0);

        Assert.Contains(slab, field.NearBoxes);
        Assert.Equal(slab, field.Cell.CollisionBoxes.Single());
    }

    [Fact]
    public void Open_air_needs_no_clearance_but_a_closed_face_or_a_nearby_box_does()
    {
        FakeWorld world = new FakeWorld()
            .Set(5, 1, 0, SmokeCellFaces.AllFaces, FullBlock)
            .Set(10, 0, 0, 0, new Cuboidf(0, 0, 0, 1, 0.5f, 1));
        SmokeBlockFields fields = world.CreateFields();

        Assert.False(fields.FieldAt(0, 0, 0).NeedsClearance);
        Assert.True(fields.FieldAt(5, 0, 0).NeedsClearance);
        Assert.True(fields.FieldAt(10, 0, 0).NeedsClearance);
    }

    [Fact]
    public void A_record_is_reused_through_its_lifetime()
    {
        FakeWorld world = new FakeWorld();
        SmokeBlockFields fields = world.CreateFields();
        SmokeBlockField first = fields.FieldAt(0, 0, 0);
        int readsToBuild = world.CellReads;

        Assert.Same(first, fields.FieldAt(0, 0, 0));
        Assert.Equal(readsToBuild, world.CellReads);
    }

    [Fact]
    public void A_record_in_use_is_kept_past_its_lifetime_while_nothing_around_it_changes()
    {
        FakeWorld world = new FakeWorld().Set(1, 0, 0, 0, EastLip);
        SmokeBlockFields fields = world.CreateFields();
        SmokeBlockField first = fields.FieldAt(0, 0, 0);

        StepThroughLifetimesWhileUsing(world, fields, 2);

        Assert.Same(first, fields.FieldAt(0, 0, 0));
    }

    [Fact]
    public void A_record_in_use_reads_no_cells_while_nothing_around_it_changes()
    {
        FakeWorld world = new FakeWorld().Set(1, 0, 0, 0, EastLip);
        SmokeBlockFields fields = world.CreateFields();
        fields.FlowOf(fields.FieldAt(0, 0, 0), 1);
        int readsToBuild = world.CellReads;

        StepThroughLifetimesWhileUsing(world, fields, 3);
        fields.FlowOf(fields.FieldAt(0, 0, 0), 1);

        Assert.Equal(readsToBuild, world.CellReads);
    }

    [Fact]
    public void A_change_beyond_the_flow_search_leaves_a_record_and_its_flow_alone()
    {
        FakeWorld world = new FakeWorld();
        SmokeBlockFields fields = world.CreateFields();
        fields.FlowOf(fields.FieldAt(0, 0, 0), 1);
        int readsToBuild = world.CellReads;

        world.Change(HorizontalReach + 2, 0, 0, SmokeCellFaces.AllFaces, FullBlock);
        world.Change(0, ClimbGoal + 2, 0, SmokeCellFaces.AllFaces, FullBlock);
        StepThroughLifetimesWhileUsing(world, fields, 1);
        fields.FlowOf(fields.FieldAt(0, 0, 0), 1);

        Assert.Equal(readsToBuild, world.CellReads);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    public void A_record_is_rebuilt_once_its_block_or_a_neighbor_changes(int changedX, int changedY, int changedZ)
    {
        FakeWorld world = new FakeWorld().Set(1, 0, 0, 0, EastLip);
        SmokeBlockFields fields = world.CreateFields();
        SmokeBlockField first = fields.FieldAt(0, 0, 0);

        world.Change(changedX, changedY, changedZ, 0, new Cuboidf(0, 0, 0, 1, Voxel, 1));
        StepThroughLifetimesWhileUsing(world, fields, 1);

        Assert.NotSame(first, fields.FieldAt(0, 0, 0));
    }

    [Fact]
    public void A_record_no_longer_used_is_dropped()
    {
        SmokeBlockFields fields = new FakeWorld().CreateFields();
        SmokeBlockField first = fields.FieldAt(0, 0, 0);

        int evictionDeadlineSteps = BlockSliceCache<SmokeBlockField>.IdleStepsBeforeEviction
            + BlockSliceCache<SmokeBlockField>.VisitIntervalSteps;
        for (int step = 0; step < evictionDeadlineSteps; step++) fields.BeginStep();

        Assert.NotSame(first, fields.FieldAt(0, 0, 0));
    }

    [Fact]
    public void A_record_checked_against_long_remembered_changes_is_still_dropped_once_idle()
    {
        const int longChangeLifetimeSteps = 3 * BlockSliceCache<SmokeBlockField>.VisitIntervalSteps;
        const int evictionDeadlineSteps = BlockSliceCache<SmokeBlockField>.IdleStepsBeforeEviction + longChangeLifetimeSteps;
        SmokeBlockFields fields = new FakeWorld(longChangeLifetimeSteps).CreateFields();
        SmokeBlockField first = fields.FieldAt(0, 0, 0);

        for (int step = 0; step < evictionDeadlineSteps; step++) fields.BeginStep();

        Assert.NotSame(first, fields.FieldAt(0, 0, 0));
    }

    [Fact]
    public void A_kept_record_finds_its_flow_again()
    {
        FakeWorld world = new FakeWorld();
        SmokeBlockFields fields = world.CreateFields();
        SmokeBlockField field = fields.FieldAt(0, 0, 0);
        Assert.Equal(0f, fields.FlowOf(field, 1).X);

        world.Change(0, 1, 0, SmokeCellFaces.SealedBit(BlockFacing.indexUP));
        StepThroughLifetimesWhileUsing(world, fields, 1);

        Assert.Same(field, fields.FieldAt(0, 0, 0));
        SmokeFlow flow = fields.FlowOf(field, 1);
        Assert.NotEqual(0f, Math.Abs(flow.X) + Math.Abs(flow.Z));
    }

    [Fact]
    public void Keeping_an_unchanged_record_allocates_nothing()
    {
        FakeWorld world = new FakeWorld().Set(1, 0, 0, 0, EastLip);
        SmokeBlockFields fields = world.CreateFields();
        fields.FieldAt(0, 0, 0);
        StepThroughLifetimesWhileUsing(world, fields, 1);

        long before = GC.GetAllocatedBytesForCurrentThread();
        StepThroughLifetimesWhileUsing(world, fields, 1);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Open_air_flows_straight_along_buoyancy_and_a_neutral_parcel_does_not_flow()
    {
        SmokeBlockFields fields = new FakeWorld().CreateFields();
        SmokeBlockField field = fields.FieldAt(0, 0, 0);

        Assert.Equal(BlockFacing.indexUP, fields.FlowOf(field, 1).Face);
        Assert.Equal(BlockFacing.indexDOWN, fields.FlowOf(field, -1).Face);
        Assert.Equal(SmokeEscapeSearch.NoFlow, fields.FlowOf(field, 0).Face);
    }

    [Fact]
    public void Smoke_under_a_ceiling_flows_to_a_chimney_before_a_farther_opening()
    {
        SmokeBlockFields fields = new FakeWorld().Ceiling(1).Chimney(2, 1, 0).Air(-3, 1, 0).CreateFields();

        Assert.Equal(BlockFacing.indexEAST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
    }

    [Fact]
    public void Smoke_directly_under_a_chimney_flows_up_into_it()
    {
        SmokeBlockFields fields = new FakeWorld().Ceiling(1).Chimney(2, 1, 0).Air(-3, 1, 0).CreateFields();
        SmokeBlockField underChimney = fields.FieldAt(2, 0, 0);

        Assert.Equal(BlockFacing.indexUP, fields.FlowOf(underChimney, 1).Face);
        Assert.False(underChimney.IsOpen(BlockFacing.indexUP));
    }

    [Fact]
    public void A_chimney_over_a_cell_sealed_beneath_it_is_no_way_up()
    {
        SmokeBlockFields fields = new FakeWorld().Ceiling(1).Chimney(2, 1, 0).Air(-3, 1, 0)
            .Set(2, 0, 0, SmokeCellFaces.SealedBit(BlockFacing.indexUP)).CreateFields();

        Assert.Equal(BlockFacing.indexWEST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
    }

    [Fact]
    public void A_chimney_changes_nothing_for_sinking_smoke()
    {
        SmokeBlockFields fields = new FakeWorld().Chimney(0, 1, 0).CreateFields();

        Assert.Equal(BlockFacing.indexDOWN, fields.FlowOf(fields.FieldAt(0, 0, 0), -1).Face);
    }

    [Fact]
    public void Smoke_under_a_ceiling_flows_sideways_into_a_pump_drawing_from_the_side_facing_it()
    {
        SmokeBlockFields fields = new FakeWorld().Ceiling(1).Air(-3, 1, 0)
            .SolidPump(2, 0, 0, SmokeCellFaces.FaceBit(BlockFacing.indexWEST)).CreateFields();

        Assert.Equal(BlockFacing.indexEAST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
        Assert.Equal(BlockFacing.indexEAST, fields.FlowOf(fields.FieldAt(1, 0, 0), 1).Face);
    }

    [Fact]
    public void A_pump_drawing_from_a_side_smoke_cannot_reach_is_no_way_out()
    {
        SmokeBlockFields fields = new FakeWorld().Ceiling(1).Corridor(0).Air(-3, 1, 0)
            .SolidPump(2, 0, 0, SmokeCellFaces.FaceBit(BlockFacing.indexEAST)).CreateFields();

        Assert.Equal(BlockFacing.indexWEST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
    }

    [Fact]
    public void A_pump_that_cannot_pump_is_no_way_out()
    {
        SmokeBlockFields fields = new FakeWorld().Ceiling(1).Air(-3, 1, 0)
            .SolidPump(2, 0, 0, pumpIntakeFaces: 0).CreateFields();

        Assert.Equal(BlockFacing.indexWEST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
    }

    [Fact]
    public void Smoke_flows_into_a_pump_drawing_from_within_itself()
    {
        SmokeBlockFields fields = new FakeWorld().Ceiling(1).Corridor(0).Air(-3, 1, 0)
            .OpenPump(2, 0, 0, SmokeCellFaces.AllFaces).CreateFields();

        Assert.Equal(BlockFacing.indexEAST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
    }

    [Fact]
    public void Smoke_does_not_flow_through_a_voxel_wall_across_the_middle_of_a_block()
    {
        SmokeBlockFields fields = CorridorWithOpeningsAtEitherEnd().Chiseled(1, 0, 0, MidWallAcrossX).CreateFields();

        Assert.Equal(BlockFacing.indexWEST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
    }

    [Fact]
    public void Smoke_flows_through_a_hole_in_a_voxel_wall()
    {
        SmokeBlockFields fields = CorridorWithOpeningsAtEitherEnd().Chiseled(1, 0, 0, MidWallWithAHole).CreateFields();

        Assert.Equal(BlockFacing.indexEAST, fields.FlowOf(fields.FieldAt(0, 0, 0), 1).Face);
    }

    [Fact]
    public void A_flow_search_reads_each_cell_it_visits_only_once()
    {
        FakeWorld world = CorridorWithOpeningsAtEitherEnd();
        SmokeBlockFields fields = world.CreateFields();
        SmokeBlockField field = fields.FieldAt(0, 0, 0);
        world.ForgetReads();

        Assert.Equal(BlockFacing.indexEAST, fields.FlowOf(field, 1).Face);

        Assert.True(world.DistinctCellsRead > 0);
        Assert.Equal(world.DistinctCellsRead, world.CellReads);
    }

    [Fact]
    public void Each_side_of_a_voxel_wall_inside_a_block_has_its_own_flow()
    {
        SmokeBlockFields fields = CorridorWithOpeningsAtEitherEnd().Chiseled(1, 0, 0, MidWallAcrossX).CreateFields();
        SmokeBlockField divided = fields.FieldAt(1, 0, 0);

        Assert.Equal(BlockFacing.indexWEST, fields.FlowOf(divided, 1, divided.RegionAt(0.2, 0.5, 0.5)).Face);
        Assert.Equal(BlockFacing.indexEAST, fields.FlowOf(divided, 1, divided.RegionAt(0.8, 0.5, 0.5)).Face);
    }

    private static FakeWorld CorridorWithOpeningsAtEitherEnd() =>
        new FakeWorld().Ceiling(1).Corridor(0).Air(2, 1, 0).Air(-3, 1, 0);

    private static void StepThroughLifetimesWhileUsing(FakeWorld world, SmokeBlockFields fields, int lifetimes)
    {
        for (int step = 0; step < lifetimes * BlockSliceCache<SmokeBlockField>.VisitIntervalSteps; step++)
        {
            world.Changes.BeginStep();
            fields.BeginStep();
            fields.FieldAt(0, 0, 0);
        }
    }
}
