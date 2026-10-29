using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeEscapeSearchTest
{
    private const int HorizontalReach = 6;
    private const int ClimbGoal = 3;
    private const int Rising = 1;
    private const int Sinking = -1;
    private const int WorldExtent = 12;
    private const double DirectionTolerance = 1e-6;

    private sealed class FakeWorld
    {
        private readonly HashSet<(int X, int Y, int Z)> solidCells = new HashSet<(int X, int Y, int Z)>();
        private readonly HashSet<(int X, int Y, int Z)> airCells = new HashSet<(int X, int Y, int Z)>();
        private readonly HashSet<(int X, int Y, int Z, int Face)> walls = new HashSet<(int X, int Y, int Z, int Face)>();
        private bool solidByDefault;

        public static FakeWorld OpenAir() => new FakeWorld();

        public static FakeWorld SolidExcept(params (int X, int Y, int Z)[] air)
        {
            FakeWorld world = new FakeWorld { solidByDefault = true };
            foreach ((int X, int Y, int Z) cell in air) world.airCells.Add(cell);
            return world;
        }

        public FakeWorld WithCeiling(int ceilingY, params (int X, int Z)[] holes)
        {
            for (int x = -WorldExtent; x <= WorldExtent; x++)
            {
                for (int z = -WorldExtent; z <= WorldExtent; z++) solidCells.Add((x, ceilingY, z));
            }

            foreach ((int X, int Z) hole in holes) solidCells.Remove((hole.X, ceilingY, hole.Z));
            return this;
        }

        public FakeWorld WithSolid(int x, int y, int z)
        {
            solidCells.Add((x, y, z));
            return this;
        }

        public FakeWorld WithWall(int x, int y, int z, int face)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            walls.Add((x, y, z, face));
            walls.Add((x + normal.X, y + normal.Y, z + normal.Z, SmokeCellFaces.Opposite(face)));
            return this;
        }

        public SmokeEscapeSearch CreateSearch() => new SmokeEscapeSearch(IsFaceOpen, EntersNoPump, UndividedRegionsOnFace,
            HorizontalReach, ClimbGoal);

        private static bool EntersNoPump(int x, int y, int z, int face) => false;

        private static int UndividedRegionsOnFace(int x, int y, int z, int face) => SmokeVoxelRegions.UndividedRegions;

        private bool IsSolid(int x, int y, int z) =>
            solidByDefault ? !airCells.Contains((x, y, z)) : solidCells.Contains((x, y, z));

        private bool IsFaceOpen(int x, int y, int z, int face)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            return !IsSolid(x, y, z) && !IsSolid(x + normal.X, y + normal.Y, z + normal.Z)
                && !walls.Contains((x, y, z, face));
        }
    }

    [Fact]
    public void Open_air_flows_straight_along_buoyancy()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().CreateSearch();

        Assert.Equal(BlockFacing.indexUP, search.FindFlow(0, 0, 0, Rising).Face);
        Assert.Equal(BlockFacing.indexDOWN, search.FindFlow(0, 0, 0, Sinking).Face);
    }

    [Fact]
    public void A_parcel_under_a_ceiling_flows_toward_the_nearest_opening()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().WithCeiling(1, (3, 0), (-5, 0)).CreateSearch();

        Assert.Equal(BlockFacing.indexEAST, search.FindFlow(0, 0, 0, Rising).Face);
    }

    [Fact]
    public void A_parcel_in_the_horizontal_run_of_an_L_shaped_flue_follows_it()
    {
        SmokeEscapeSearch search = FakeWorld.SolidExcept(
            (0, 0, 0), (0, 0, 1), (0, 0, 2), (0, 1, 2), (0, 2, 2), (0, 3, 2), (0, 4, 2)).CreateSearch();

        Assert.Equal(BlockFacing.indexSOUTH, search.FindFlow(0, 0, 0, Rising).Face);
        Assert.Equal(BlockFacing.indexSOUTH, search.FindFlow(0, 0, 1, Rising).Face);
        Assert.Equal(BlockFacing.indexUP, search.FindFlow(0, 0, 2, Rising).Face);
    }

    [Fact]
    public void A_shallow_recess_overhead_is_passed_over_for_the_real_exit()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir()
            .WithCeiling(1, (0, 0), (2, 0))
            .WithSolid(0, 2, 0)
            .CreateSearch();

        Assert.Equal(BlockFacing.indexEAST, search.FindFlow(0, 0, 0, Rising).Face);
    }

    [Fact]
    public void A_parcel_rises_to_the_ceiling_before_travelling_along_it()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().WithCeiling(2, (3, 0)).CreateSearch();

        Assert.Equal(BlockFacing.indexUP, search.FindFlow(0, 0, 0, Rising).Face);
    }

    [Fact]
    public void Smoke_never_descends_to_reach_an_exit()
    {
        SmokeEscapeSearch search = FakeWorld.SolidExcept(
            (0, 0, 0), (1, 0, 0), (1, -1, 0), (2, -1, 0), (3, -1, 0), (3, 0, 0), (3, 1, 0), (3, 2, 0), (3, 3, 0))
            .CreateSearch();

        Assert.Equal(SmokeEscapeSearch.NoFlow, search.FindFlow(0, 0, 0, Rising).Face);
    }

    [Fact]
    public void A_sealed_room_has_no_flow()
    {
        List<(int X, int Y, int Z)> room = new List<(int X, int Y, int Z)>();
        for (int x = 0; x < 4; x++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int z = 0; z < 4; z++) room.Add((x, y, z));
            }
        }

        SmokeEscapeSearch search = FakeWorld.SolidExcept(room.ToArray()).CreateSearch();

        Assert.Equal(SmokeEscapeSearch.NoFlow, search.FindFlow(1, 0, 1, Rising).Face);
    }

    [Fact]
    public void An_opening_beyond_the_search_reach_is_not_found()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().WithCeiling(1, (HorizontalReach + 1, 0)).CreateSearch();

        Assert.Equal(SmokeEscapeSearch.NoFlow, search.FindFlow(0, 0, 0, Rising).Face);
    }

    [Fact]
    public void Sinking_smoke_mirrors_the_search_below_a_floor()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().WithCeiling(-1, (-2, 0)).CreateSearch();

        Assert.Equal(BlockFacing.indexWEST, search.FindFlow(0, 0, 0, Sinking).Face);
    }

    [Fact]
    public void A_neutrally_buoyant_parcel_has_no_flow()
    {
        Assert.Equal(SmokeEscapeSearch.NoFlow, FakeWorld.OpenAir().CreateSearch().FindFlow(0, 0, 0, 0).Face);
    }

    [Fact]
    public void A_start_inside_a_solid_block_has_no_flow()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().WithSolid(0, 0, 0).CreateSearch();

        Assert.Equal(SmokeEscapeSearch.NoFlow, search.FindFlow(0, 0, 0, Rising).Face);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(SmokeVoxelRegions.MaximumRegions)]
    public void A_start_region_no_block_can_have_has_no_flow(int startRegion)
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().CreateSearch();

        Assert.Equal(SmokeEscapeSearch.NoFlow, search.FindFlow(0, 0, 0, Rising, startRegion).Face);
    }

    [Fact]
    public void A_straight_shaft_flows_straight_up()
    {
        SmokeFlow flow = FakeWorld.OpenAir().CreateSearch().FindFlow(0, 0, 0, Rising);

        AssertDirection((0, 1, 0), flow);
    }

    [Fact]
    public void A_way_out_that_steps_sideways_as_it_climbs_flows_diagonally_toward_it()
    {
        SmokeEscapeSearch search = FakeWorld.SolidExcept(
            (0, 0, 0), (1, 0, 0), (0, 1, 0), (1, 1, 0), (1, 2, 0), (1, 3, 0), (1, 4, 0)).CreateSearch();

        SmokeFlow flow = search.FindFlow(0, 0, 0, Rising);

        Assert.Equal(BlockFacing.indexUP, flow.Face);
        AssertDirection((1, 1, 0), flow);
    }

    [Fact]
    public void A_flow_never_points_into_a_closed_face_of_its_own_block()
    {
        SmokeEscapeSearch search = FakeWorld.SolidExcept(
            (0, 0, 0), (1, 0, 0), (1, 1, 0), (1, 2, 0), (1, 3, 0), (1, 4, 0)).CreateSearch();

        SmokeFlow flow = search.FindFlow(0, 0, 0, Rising);

        Assert.Equal(BlockFacing.indexEAST, flow.Face);
        AssertDirection((1, 0, 0), flow);
    }

    [Fact]
    public void A_flow_that_leaves_sideways_never_lifts_smoke_into_the_dead_end_overhead()
    {
        SmokeEscapeSearch search = FakeWorld.SolidExcept(
                (0, 0, 0), (1, 0, 0), (0, 1, 0), (1, 1, 0), (1, 2, 0), (1, 3, 0), (1, 4, 0))
            .WithWall(0, 1, 0, BlockFacing.indexEAST)
            .CreateSearch();

        SmokeFlow flow = search.FindFlow(0, 0, 0, Rising);

        Assert.Equal(BlockFacing.indexEAST, flow.Face);
        AssertDirection((1, 0, 0), flow);
    }

    [Fact]
    public void Sinking_smoke_flows_diagonally_downward_by_the_same_rule()
    {
        SmokeEscapeSearch search = FakeWorld.SolidExcept(
            (0, 0, 0), (1, 0, 0), (0, -1, 0), (1, -1, 0), (1, -2, 0), (1, -3, 0), (1, -4, 0)).CreateSearch();

        AssertDirection((1, -1, 0), search.FindFlow(0, 0, 0, Sinking));
    }

    [Fact]
    public void No_flow_has_no_direction()
    {
        SmokeFlow flow = FakeWorld.OpenAir().WithSolid(0, 0, 0).CreateSearch().FindFlow(0, 0, 0, Rising);

        Assert.Equal(0f, flow.X);
        Assert.Equal(0f, flow.Y);
        Assert.Equal(0f, flow.Z);
    }

    [Fact]
    public void A_warmed_search_allocates_nothing()
    {
        SmokeEscapeSearch search = FakeWorld.OpenAir().WithCeiling(1, (3, 0)).CreateSearch();
        search.FindFlow(0, 0, 0, Rising);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        search.FindFlow(0, 0, 0, Rising);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static void AssertDirection((double X, double Y, double Z) expected, SmokeFlow flow)
    {
        double length = System.Math.Sqrt(expected.X * expected.X + expected.Y * expected.Y + expected.Z * expected.Z);
        Assert.Equal(expected.X / length, flow.X, DirectionTolerance);
        Assert.Equal(expected.Y / length, flow.Y, DirectionTolerance);
        Assert.Equal(expected.Z / length, flow.Z, DirectionTolerance);
    }
}
