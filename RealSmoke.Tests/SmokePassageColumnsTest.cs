using System;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokePassageColumnsTest
{
    private const float Voxel = 1f / 16;
    private const double Clearance = SmokeDisplacement.SurfaceClearance;
    private const int AllFacesOpen = SmokeCellFaces.AllFaces;
    private const int Up = BlockFacing.indexUP;
    private const double Tolerance = 1e-9;

    private static readonly Cuboidf WestLipOverhead = new Cuboidf(0, 12 * Voxel, 0, 4 * Voxel, 1, 1);
    private static readonly Cuboidf NorthLipOverhead = new Cuboidf(0, 12 * Voxel, 0, 1, 1, 4 * Voxel);

    [Fact]
    public void Blocks_with_the_same_geometry_share_one_set_of_columns()
    {
        SmokePassageColumns first = SmokePassageColumns.Build(Up, new[] { WestLipOverhead }, AllFacesOpen);
        SmokePassageColumns second = SmokePassageColumns.Build(Up, new[] { new Cuboidf(0, 12 * Voxel, 0, 4 * Voxel, 1, 1) },
            AllFacesOpen);

        Assert.Same(first, second);
    }

    [Fact]
    public void The_same_boxes_seen_through_another_face_or_with_another_side_closed_are_not_shared()
    {
        const int westClosed = AllFacesOpen & ~(1 << BlockFacing.indexWEST);
        SmokePassageColumns throughUp = SmokePassageColumns.Build(Up, new[] { WestLipOverhead }, AllFacesOpen);

        Assert.NotSame(throughUp, SmokePassageColumns.Build(BlockFacing.indexDOWN, new[] { WestLipOverhead }, AllFacesOpen));
        Assert.NotSame(throughUp, SmokePassageColumns.Build(Up, new[] { WestLipOverhead }, westClosed));
    }

    [Fact]
    public void Building_columns_for_geometry_seen_before_allocates_nothing()
    {
        Cuboidf[] boxes = { NorthLipOverhead };
        SmokePassageColumns.Build(Up, boxes, AllFacesOpen);

        long before = GC.GetAllocatedBytesForCurrentThread();
        SmokePassageColumns.Build(Up, boxes, AllFacesOpen);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void A_parcel_under_a_lip_is_sent_a_clearance_past_the_lips_edge_without_changing_its_depth()
    {
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, new[] { WestLipOverhead }, AllFacesOpen);

        Assert.True(columns.TryFindDetour(2 * Voxel, 0.5, 0.5, out double x, out double y, out double z));
        Assert.InRange(x, 4 * Voxel + Clearance, 0.5);
        Assert.Equal(0.5, y, Tolerance);
        Assert.InRange(z, 0.5 - Voxel, 0.5 + Voxel);
    }

    [Fact]
    public void A_parcel_beside_a_lip_or_above_a_low_one_needs_no_detour()
    {
        Cuboidf lowLip = new Cuboidf(0, 4 * Voxel, 0, 4 * Voxel, 8 * Voxel, 1);

        Assert.False(SmokePassageColumns.Build(Up, new[] { WestLipOverhead }, AllFacesOpen)
            .TryFindDetour(5 * Voxel, 0.5, 0.5, out _, out _, out _));
        Assert.False(SmokePassageColumns.Build(Up, new[] { lowLip }, AllFacesOpen)
            .TryFindDetour(2 * Voxel, 0.75, 0.5, out _, out _, out _));
    }

    [Fact]
    public void A_lip_just_beyond_the_face_blocks_the_columns_beneath_it()
    {
        Cuboidf lipInTheBlockAbove = new Cuboidf(0, 1, 0, 4 * Voxel, 1 + 4 * Voxel, 1);
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, new[] { lipInTheBlockAbove }, AllFacesOpen);

        Assert.True(columns.TryFindDetour(2 * Voxel, 0.1, 0.5, out double x, out _, out _));
        Assert.True(x >= 4 * Voxel + Clearance);
    }

    [Fact]
    public void A_parcel_in_a_corner_under_two_lips_is_sent_out_diagonally()
    {
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, new[] { WestLipOverhead, NorthLipOverhead },
            AllFacesOpen);

        Assert.True(columns.TryFindDetour(Voxel, 0.5, Voxel, out double x, out _, out double z));
        Assert.True(x >= 4 * Voxel + Clearance);
        Assert.True(z >= 4 * Voxel + Clearance);
    }

    [Fact]
    public void Sinking_smoke_is_detoured_around_a_lip_below_it()
    {
        Cuboidf westLipUnderfoot = new Cuboidf(0, 0, 0, 4 * Voxel, 4 * Voxel, 1);
        SmokePassageColumns columns = SmokePassageColumns.Build(BlockFacing.indexDOWN, new[] { westLipUnderfoot },
            AllFacesOpen);

        Assert.True(columns.TryFindDetour(2 * Voxel, 0.5, 0.5, out double x, out _, out _));
        Assert.True(x >= 4 * Voxel + Clearance);
    }

    [Fact]
    public void Smoke_flowing_out_under_a_lintel_is_sent_down_below_it()
    {
        Cuboidf lintelInTheNextBlock = new Cuboidf(1, 12 * Voxel, 0, 2, 1, 1);
        SmokePassageColumns columns = SmokePassageColumns.Build(BlockFacing.indexEAST, new[] { lintelInTheNextBlock },
            AllFacesOpen);

        Assert.True(columns.TryFindDetour(0.5, 14 * Voxel, 0.5, out double x, out double y, out _));
        Assert.Equal(0.5, x, Tolerance);
        Assert.True(y <= 12 * Voxel - Clearance);
    }

    [Fact]
    public void A_detour_keeps_a_clearance_off_a_closed_side_of_the_block()
    {
        Cuboidf eastHalfOverhead = new Cuboidf(0.5f, 12 * Voxel, 0, 1, 1, 1);
        int westClosed = AllFacesOpen & ~(1 << BlockFacing.indexWEST);
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, new[] { eastHalfOverhead }, westClosed);

        Assert.True(columns.TryFindDetour(12 * Voxel, 0.5, 0.5, out double x, out _, out _));
        Assert.InRange(x, Clearance, 0.5 - Clearance);
    }

    [Fact]
    public void A_slot_narrower_than_the_clearance_is_still_found_and_entered_along_its_middle()
    {
        Cuboidf[] slotOverhead =
        {
            new Cuboidf(0, 12 * Voxel, 0, 7 * Voxel, 1, 1),
            new Cuboidf(8 * Voxel, 12 * Voxel, 0, 1, 1, 1)
        };
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, slotOverhead, AllFacesOpen);

        Assert.True(columns.TryFindDetour(3 * Voxel, 0.5, 0.5, out double x, out _, out _));
        Assert.Equal(7.5 * Voxel, x, Tolerance);
    }

    [Fact]
    public void A_fully_covered_block_offers_no_detour()
    {
        Cuboidf ceiling = new Cuboidf(0, 12 * Voxel, 0, 1, 1, 1);

        Assert.False(SmokePassageColumns.Build(Up, new[] { ceiling }, AllFacesOpen)
            .TryFindDetour(0.5, 0.5, 0.5, out _, out _, out _));
    }

    [Fact]
    public void Nothing_to_detour_around_shares_one_empty_table()
    {
        Cuboidf besideTheBlock = new Cuboidf(1, 0, 0, 1 + Voxel, 1, 1);
        Cuboidf behindTheParcel = new Cuboidf(0, -0.5f, 0, 1, 0, 1);

        Assert.Same(SmokePassageColumns.AllClear,
            SmokePassageColumns.Build(Up, new[] { besideTheBlock, behindTheParcel }, AllFacesOpen));
        Assert.False(SmokePassageColumns.AllClear.TryFindDetour(0.5, 0.5, 0.5, out _, out _, out _));
    }

    [Fact]
    public void Positions_at_the_edges_and_boxes_off_the_voxel_grid_stay_in_range()
    {
        Cuboidf[] awkward =
        {
            new Cuboidf(-0.3f, 0.33f, 0.1f, 0.27f, 1.7f, 0.91f),
            new Cuboidf(float.NaN, 0.5f, 0, 0.5f, 1, 1),
            new Cuboidf(0, 0.9999f, 0, 1e-5f, 1, 1e-5f)
        };
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, awkward, AllFacesOpen);

        foreach (double local in new[] { 0, 0.9999999, double.NaN, -3, 4 })
        {
            if (columns.TryFindDetour(local, local, local, out double x, out double y, out double z))
            {
                Assert.InRange(x, 0, 1);
                Assert.InRange(z, 0, 1);
                Assert.False(double.IsInfinity(y));
            }
        }
    }

    [Fact]
    public void Depths_with_the_same_blocked_columns_share_one_detour_table()
    {
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, new[] { WestLipOverhead }, AllFacesOpen);
        columns.TryFindDetour(2 * Voxel, 1.5 * Voxel, 0.5, out _, out _, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.True(columns.TryFindDetour(2 * Voxel, 10.5 * Voxel, 0.5, out _, out _, out _));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void A_depth_where_more_columns_are_blocked_gets_its_own_detours()
    {
        Cuboidf lowEastBlock = new Cuboidf(8 * Voxel, 0, 0, 1, 8 * Voxel, 1);
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, new[] { WestLipOverhead, lowEastBlock },
            AllFacesOpen);
        columns.TryFindDetour(2 * Voxel, 10.5 * Voxel, 0.5, out _, out _, out _);

        Assert.True(columns.TryFindDetour(12 * Voxel, 4.5 * Voxel, 0.5, out double x, out _, out _));
        Assert.InRange(x, 4 * Voxel, 8 * Voxel);
    }

    [Fact]
    public void A_warmed_detour_allocates_nothing()
    {
        SmokePassageColumns columns = SmokePassageColumns.Build(Up, new[] { WestLipOverhead }, AllFacesOpen);
        columns.TryFindDetour(2 * Voxel, 0.5, 0.5, out _, out _, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        columns.TryFindDetour(2 * Voxel, 0.5, 0.5, out _, out _, out _);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }
}
