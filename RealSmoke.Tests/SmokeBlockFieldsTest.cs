using System.Collections.Generic;
using System.Linq;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeBlockFieldsTest
{
    private const int HorizontalReach = 4;
    private const int ClimbGoal = 3;
    private const float Tolerance = 1e-6f;
    private const float Voxel = 1f / 16;
    private const double Clearance = SmokeDisplacement.SurfaceClearance;

    private static readonly Cuboidf[] FullBlock = { new Cuboidf(0, 0, 0, 1, 1, 1) };

    private sealed class FakeWorld
    {
        private readonly Dictionary<(int X, int Y, int Z), SmokeCell> cells = new Dictionary<(int X, int Y, int Z), SmokeCell>();

        public int CellReads { get; private set; }

        public FakeWorld Set(int x, int y, int z, int sealedFaces, params Cuboidf[] boxes)
        {
            cells[(x, y, z)] = new SmokeCell(sealedFaces, boxes.Length > 0 ? boxes : null, false);
            return this;
        }

        public SmokeBlockFields CreateFields() => new SmokeBlockFields(CellAt, HorizontalReach, ClimbGoal);

        private SmokeCell CellAt(int x, int y, int z)
        {
            CellReads++;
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
    public void A_record_is_reused_through_its_lifetime_and_rebuilt_after_it()
    {
        FakeWorld world = new FakeWorld();
        SmokeBlockFields fields = world.CreateFields();
        SmokeBlockField first = fields.FieldAt(0, 0, 0);
        int readsToBuild = world.CellReads;

        Assert.Same(first, fields.FieldAt(0, 0, 0));
        Assert.Equal(readsToBuild, world.CellReads);

        for (int step = 0; step <= BlockCohortCache<SmokeBlockField>.LifetimeSteps; step++) fields.BeginStep();

        Assert.NotSame(first, fields.FieldAt(0, 0, 0));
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
}
