using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeDisplacementTest
{
    private const float DeltaTime = 0.1f;
    private const double Tolerance = 1e-6;
    private const int Rising = 1;
    private const int WireStepsPerBlock = 256;
    private const int NoFlow = SmokeEscapeSearch.NoFlow;
    private const int SettlingSteps = 30;
    private const double SettledWithin = 0.01;
    private const int ShaftHeight = 20;
    private const int StepsIntoTheCrack = 10;
    private const double Clearance = SmokeDisplacement.SurfaceClearance;
    private const float Voxel = 1f / BlockVoxels.PerBlock;
    private const int StepsToPassALintel = 40;
    private const double BuoyantLiftPerStep = 0.1;
    private const double LayerRestingDepth = 0.4;
    private const double FullConversion = 1;
    private const double SteeringConversion = 0.16;

    private static readonly Cuboidf[] FullBlock = { new Cuboidf(0, 0, 0, 1, 1, 1) };
    private static readonly Cuboidf[] BottomSlab = { new Cuboidf(0, 0, 0, 1, 0.5f, 1) };
    private static readonly Cuboidf[] SplitFullBlock =
    {
        new Cuboidf(0, 0, 0, 1, 0.5f, 1),
        new Cuboidf(0, 0.5f, 0, 1, 1, 1)
    };
    private static readonly Cuboidf[] HollowShell =
    {
        new Cuboidf(0, 0, 0, 1, 0.25f, 1),
        new Cuboidf(0, 0.75f, 0, 1, 1, 1),
        new Cuboidf(0, 0.25f, 0, 0.25f, 0.75f, 1),
        new Cuboidf(0.75f, 0.25f, 0, 1, 0.75f, 1),
        new Cuboidf(0.25f, 0.25f, 0, 0.75f, 0.75f, 0.25f),
        new Cuboidf(0.25f, 0.25f, 0.75f, 0.75f, 0.75f, 1)
    };
    private static readonly Cuboidf[] EastVoxelWall = { new Cuboidf(0.75f, 0, 0, 1, 1, 1) };
    private static readonly Cuboidf[] OverhangOneVoxelUp = { new Cuboidf(0, Voxel, 0, 1, 4 * Voxel, 1) };
    private static readonly Cuboidf[] OneVoxelSlot =
    {
        new Cuboidf(0, 0, 0, 7 * Voxel, 1, 1),
        new Cuboidf(8 * Voxel, 0, 0, 1, 1, 1)
    };
    private static readonly Cuboidf[] OneVoxelCrack =
    {
        new Cuboidf(0, 0, 0, 1, 8 * Voxel, 1),
        new Cuboidf(0, 9 * Voxel, 0, 1, 1, 1)
    };
    private static readonly Cuboidf[] TouchingHalves =
    {
        new Cuboidf(0, 0, 0, 0.5f, 1, 1),
        new Cuboidf(0.5f, 0, 0, 1, 1, 1)
    };
    private static readonly Cuboidf[] WestLipAtItsBase = { new Cuboidf(0, 0, 0, 0.5f, 4 * Voxel, 1) };
    private static readonly Cuboidf[] WestAndNorthLipsAtTheirBase =
    {
        new Cuboidf(0, 0, 0, 0.5f, 4 * Voxel, 1),
        new Cuboidf(0, 0, 0, 1, 4 * Voxel, 0.5f)
    };
    private static readonly Cuboidf[] LintelAtItsTop = { new Cuboidf(0, 12 * Voxel, 0, 1, 1, 1) };
    private static readonly Cuboidf[] WestWallWithAHole =
    {
        new Cuboidf(0, 0, 0, 4 * Voxel, 6 * Voxel, 1),
        new Cuboidf(0, 10 * Voxel, 0, 4 * Voxel, 1, 1),
        new Cuboidf(0, 6 * Voxel, 0, 4 * Voxel, 10 * Voxel, 6 * Voxel),
        new Cuboidf(0, 6 * Voxel, 10 * Voxel, 4 * Voxel, 10 * Voxel, 1)
    };
    private static readonly Cuboidf[] FloorWithAHole =
    {
        new Cuboidf(0, 0, 0, 6 * Voxel, 4 * Voxel, 1),
        new Cuboidf(10 * Voxel, 0, 0, 1, 4 * Voxel, 1),
        new Cuboidf(6 * Voxel, 0, 0, 10 * Voxel, 4 * Voxel, 6 * Voxel),
        new Cuboidf(6 * Voxel, 0, 10 * Voxel, 10 * Voxel, 4 * Voxel, 1)
    };
    private static readonly Cuboidf[] Stair =
    {
        new Cuboidf(0, 0, 0, 1, 0.5f, 1),
        new Cuboidf(0, 0.5f, 0.5f, 1, 1, 1)
    };

    private static readonly Cuboidf[] MidVoxelWall = { new Cuboidf(7 * Voxel, 0, 0, 9 * Voxel, 1, 1) };
    private static readonly Cuboidf[] MidVoxelWallInTwoHalves =
    {
        new Cuboidf(7 * Voxel, 0, 0, 9 * Voxel, 0.5f, 1),
        new Cuboidf(7 * Voxel, 0.5f, 0, 9 * Voxel, 1, 1)
    };
    private static readonly Cuboidf[] ChimneyPot = { new Cuboidf(0.25f, 0, Voxel, 0.75f, 0.5f, 15 * Voxel) };
    private static readonly Cuboidf[] DoorClosedToTheSouth = { new Cuboidf(0, 0, 14 * Voxel, 1, 1, 1) };

    private sealed class FakeWorld
    {
        private const int SearchReach = 4;
        private const int SearchClimbGoal = 3;

        private readonly Dictionary<(int X, int Y, int Z), SmokeCell> cells = new Dictionary<(int X, int Y, int Z), SmokeCell>();
        private SmokeBlockFields fields;

        public int FieldLookups { get; private set; }

        public FakeWorld Solid(int x, int y, int z) => Chiseled(x, y, z, FullBlock);

        public FakeWorld Chiseled(int x, int y, int z, Cuboidf[] voxelBoxes) =>
            Set(x, y, z, new SmokeCell(SmokeCellFaces.AllFaces, voxelBoxes, false));

        public FakeWorld Partial(int x, int y, int z, Cuboidf[] boxes) => Set(x, y, z, new SmokeCell(0, boxes, false));

        public FakeWorld Chimney(int x, int y, int z) => Set(x, y, z,
            new SmokeCell(SmokeCellFaces.SealedBit(BlockFacing.indexDOWN), ChimneyPot, false,
                pumpIntakeFaces: SmokeCellFaces.FaceBit(BlockFacing.indexDOWN)));

        public FakeWorld Door(int x, int y, int z) => Set(x, y, z,
            new SmokeCell(SmokeCellFaces.SealedBit(BlockFacing.indexSOUTH), DoorClosedToTheSouth, false));

        public SmokeBlockField FieldAt(int x, int y, int z)
        {
            FieldLookups++;
            fields ??= new SmokeBlockFields(CellAt, new SmokeBlockChanges(), SearchReach, SearchClimbGoal);
            return fields.FieldAt(x, y, z);
        }

        public SmokeParcelState Advance(SmokeParcelState state, int flowFace = NoFlow, int buoyancySign = Rising,
            float deltaTime = DeltaTime, double restingDepth = Clearance, double flowConversion = FullConversion)
        {
            return Advance(state, SmokeFlow.AlongFace(flowFace), buoyancySign, deltaTime, restingDepth, flowConversion);
        }

        public SmokeParcelState Advance(SmokeParcelState state, SmokeFlow flow, int buoyancySign = Rising,
            float deltaTime = DeltaTime, double restingDepth = Clearance, double flowConversion = FullConversion)
        {
            (int X, int Y, int Z) start = Cell(state);
            return SingleParcelStore.Run(state, (store, denseIndex) =>
                SmokeDisplacement.Advance(store, denseIndex, deltaTime, buoyancySign, flow,
                    FieldAt(start.X, start.Y, start.Z), FieldAt, restingDepth, flowConversion));
        }

        public bool IsEscaping(SmokeParcelState state, int flowFace)
        {
            (int X, int Y, int Z) start = Cell(state);
            bool isEscaping = false;
            SingleParcelStore.Run(state, (store, denseIndex) =>
                isEscaping = SmokeDisplacement.Advance(store, denseIndex, DeltaTime, Rising,
                    SmokeFlow.AlongFace(flowFace), FieldAt(start.X, start.Y, start.Z), FieldAt, Clearance, FullConversion));
            return isEscaping;
        }

        private FakeWorld Set(int x, int y, int z, SmokeCell cell)
        {
            cells[(x, y, z)] = cell;
            fields = null;
            return this;
        }

        private SmokeCell CellAt(int x, int y, int z) => cells.TryGetValue((x, y, z), out SmokeCell cell) ? cell : default;
    }

    [Fact]
    public void Open_air_travel_is_velocity_times_the_step_and_keeps_the_velocity()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (1, 2, -3)), BlockFacing.indexUP);

        AssertPosition((0.6, 0.7, 0.2), moved);
        AssertVelocity((1, 2, -3), moved);
        Assert.False(moved.HasCollided);
    }

    [Fact]
    public void A_closed_face_stops_the_parcel_short_of_the_wall_and_the_velocity_reports_the_real_travel()
    {
        SmokeParcelState moved = new FakeWorld().Solid(1, 0, 0).Advance(Parcel((0.8, 0.5, 0.5), (5, 0, 0)));

        Assert.Equal(1 - SmokeDisplacement.WallMargin, moved.Position.X, Tolerance);
        Assert.Equal((moved.Position.X - 0.8) / DeltaTime, moved.Velocity.X, Tolerance);
        Assert.True(moved.HasCollided);
    }

    [Fact]
    public void A_parcel_blocked_on_one_axis_still_slides_along_the_others()
    {
        SmokeParcelState moved = new FakeWorld().Solid(1, 0, 0).Advance(Parcel((0.8, 0.5, 0.5), (5, 0, 2)));

        Assert.Equal(0.7, moved.Position.Z, Tolerance);
        Assert.True(moved.Position.X < 1);
    }

    [Fact]
    public void A_diagonal_gap_between_two_touching_blocks_cannot_be_squeezed_through()
    {
        SmokeParcelState moved = new FakeWorld().Solid(1, 0, 0).Solid(0, 0, 1)
            .Advance(Parcel((0.95, 0.5, 0.95), (3, 0, 3)));

        Assert.Equal((0, 0, 0), Cell(moved));
    }

    [Fact]
    public void A_fast_parcel_stops_at_the_first_closed_face_in_its_path()
    {
        SmokeParcelState moved = new FakeWorld().Solid(4, 0, 0).Advance(Parcel((0.5, 0.5, 0.5), (1e12, 0, 0)));

        Assert.Equal((3, 0, 0), Cell(moved));
    }

    [Fact]
    public void A_fast_parcel_stops_short_of_a_voxel_wall_inside_its_own_cell()
    {
        SmokeParcelState moved = new FakeWorld().Partial(0, 0, 0, MidVoxelWall).Advance(Parcel((0.2, 0.5, 0.5), (5, 0, 0)));

        Assert.True(moved.Position.X < 7 * Voxel, $"passed into or through the wall at {moved.Position}");
        Assert.True(moved.HasCollided);
    }

    [Theory]
    [InlineData(0.5, 10)]
    [InlineData(1.5, -10)]
    public void A_box_flush_with_the_face_of_the_next_cell_stops_the_parcel_a_margin_short_in_its_own(double x,
        double velocityX)
    {
        Cuboidf[] wholeCellBox = { new Cuboidf(0, 0, 0, 1, 1, 1) };
        int boxCellX = velocityX > 0 ? 1 : 0;
        SmokeParcelState moved = new FakeWorld().Partial(boxCellX, 0, 0, wholeCellBox)
            .Advance(Parcel((x, 0.5, 0.5), (velocityX, 0, 0)));

        Assert.Equal(1 - Math.Sign(velocityX) * SmokeDisplacement.WallMargin, moved.Position.X, Tolerance);
    }

    [Fact]
    public void A_parcel_on_the_seam_between_two_voxel_boxes_of_a_wall_cannot_slip_along_it()
    {
        SmokeParcelState moved = new FakeWorld().Partial(0, 0, 0, MidVoxelWallInTwoHalves)
            .Advance(Parcel((0.2, 0.5, 0.5), (5, 0, 0)));

        Assert.True(moved.Position.X < 7 * Voxel, $"slipped along the seam to {moved.Position}");
    }

    [Theory]
    [InlineData(0.1, 0.5)]
    [InlineData(0.5, 0.5)]
    [InlineData(0.9, 0.1)]
    public void Smoke_flowed_up_into_a_chimney_floor_waits_under_it_to_be_pumped(double x, double z)
    {
        FakeWorld world = new FakeWorld().Chimney(0, 1, 0);
        SmokeParcelState state = Parcel((x, 0.5, z), (0, 0.5, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(WithBuoyancy(state), BlockFacing.indexUP);

        Assert.Equal((0, 0, 0), Cell(state));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.97)]
    public void A_parcel_pushed_at_a_closed_door_stays_on_its_side_of_it(double height)
    {
        FakeWorld world = new FakeWorld().Door(0, 0, 0).Door(0, 1, 0);
        SmokeParcelState state = Parcel((0.5, height, 0.7), (0, 0, 3));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state);

        Assert.Equal((0, 0, 0), Cell(state));
        AssertOutsideBoxes(state, DoorClosedToTheSouth, (0, 0, 0));
    }

    [Fact]
    public void Blocked_buoyant_travel_is_turned_toward_the_flow_with_its_length_kept()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(
            Parcel((0.5, 1 - Clearance, 0.5), (0, 2, 0)), BlockFacing.indexEAST);

        AssertPosition((0.7, 1 - Clearance, 0.5), moved);
        AssertVelocity((2, 0, 0), moved);
    }

    [Fact]
    public void Smoke_under_a_ceiling_keeps_rising_until_it_nears_it()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(Parcel((0.5, 0.5, 0.5), (0, 2, 0)),
            BlockFacing.indexEAST);

        AssertPosition((0.5, 0.7, 0.5), moved);
    }

    [Fact]
    public void Only_buoyant_travel_past_the_ceiling_clearance_follows_the_flow()
    {
        double startY = 1 - Clearance - 0.05;
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(Parcel((0.5, startY, 0.5), (0, 2, 0)),
            BlockFacing.indexEAST);

        AssertPosition((0.65, 1 - Clearance, 0.5), moved);
    }

    [Fact]
    public void A_rising_flow_leans_smoke_toward_its_path_without_slowing_the_rise()
    {
        float diagonal = (float)Math.Sqrt(0.5);
        SmokeFlow upAndEast = new SmokeFlow(BlockFacing.indexUP, diagonal, diagonal, 0);

        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (0, 2, 0)), upAndEast);

        Assert.Equal(0.7, moved.Position.Y, Tolerance);
        Assert.InRange(moved.Position.X - 0.5, Tolerance, 0.2 * diagonal - Tolerance);
        Assert.Equal(0.5, moved.Position.Z, Tolerance);
    }

    [Fact]
    public void Smoke_below_a_dead_end_recess_follows_the_flow_without_losing_its_rise()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (0, 2, 0)), BlockFacing.indexEAST);

        AssertPosition((0.7, 0.7, 0.5), moved);
    }

    [Fact]
    public void Smoke_below_a_dead_end_recess_carries_its_full_rising_speed_into_the_next_step()
    {
        FakeWorld world = new FakeWorld();
        SmokeParcelState start = Parcel((0.5, 0.5, 0.5), (0, 2, 0));

        double freeRise = world.Advance(start).Velocity.Y;
        double steeredRise = world.Advance(start, BlockFacing.indexEAST,
            flowConversion: SteeringConversion).Velocity.Y;

        Assert.Equal(freeRise, steeredRise, Tolerance);
    }

    [Fact]
    public void Sinking_travel_is_turned_by_the_same_rule()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, -1, 0).Advance(Parcel((0.5, Clearance, 0.5), (0, -2, 0)),
            BlockFacing.indexNORTH, buoyancySign: -1);

        AssertPosition((0.5, Clearance, 0.3), moved);
    }

    [Fact]
    public void Sinking_smoke_over_a_floor_keeps_sinking_until_it_nears_it()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, -1, 0).Advance(Parcel((0.5, 0.5, 0.5), (0, -2, 0)),
            BlockFacing.indexNORTH, buoyancySign: -1);

        AssertPosition((0.5, 0.3, 0.5), moved);
    }

    [Fact]
    public void Smoke_in_a_deep_layer_stops_rising_at_its_resting_depth_below_a_sealed_ceiling()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(Parcel((0.5, 0.5, 0.5), (0, 2, 0)),
            restingDepth: LayerRestingDepth);

        AssertPosition((0.5, 1 - LayerRestingDepth, 0.5), moved);
    }

    [Fact]
    public void Smoke_in_a_deep_layer_turns_along_the_flow_at_its_resting_depth()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(
            Parcel((0.5, 1 - LayerRestingDepth, 0.5), (0, 2, 0)), BlockFacing.indexEAST, restingDepth: LayerRestingDepth);

        AssertPosition((0.7, 1 - LayerRestingDepth, 0.5), moved);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Buoyant_settling_does_not_double_surface_clearance(int buoyancySign)
    {
        FakeWorld world = new FakeWorld().Solid(0, buoyancySign, 0);
        double height = buoyancySign > 0 ? 1 - Clearance / 2 : Clearance / 2;
        SmokeParcelState state = Parcel((0.5, height, 0.5), (0, 0, 0));
        SmokeParcelState clearanceOnly = world.Advance(state, buoyancySign: 0);
        SmokeParcelState settled = world.Advance(state, buoyancySign: buoyancySign);

        Assert.Equal(clearanceOnly.Position.Y, settled.Position.Y, 6);
        Assert.Equal(0, settled.Velocity.Y);
    }

    [Fact]
    public void Deep_layer_settling_does_not_overshoot_when_surface_clearance_also_applies()
    {
        SmokeParcelState state = Parcel((0.5, 1 - Clearance / 2, 0.5), (0, 0, 0));
        SmokeParcelState settled = new FakeWorld().Solid(0, 1, 0).Advance(state,
            deltaTime: 1, restingDepth: LayerRestingDepth);

        AssertPosition((0.5, 1 - LayerRestingDepth, 0.5), settled);
    }

    [Fact]
    public void Smoke_above_its_resting_depth_settles_back_down_to_it()
    {
        FakeWorld world = new FakeWorld().Solid(0, 1, 0);
        SmokeParcelState state = Parcel((0.5, 1 - Clearance, 0.5), (0, 0, 0));
        for (int step = 0; step < SettlingSteps; step++)
        {
            state = world.Advance(WithBuoyancy(state), restingDepth: LayerRestingDepth);
        }

        AssertSettledAt(1 - LayerRestingDepth, state.Position.Y);
    }

    [Fact]
    public void Sinking_smoke_in_a_deep_layer_stops_at_its_resting_height_over_a_floor()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, -1, 0).Advance(Parcel((0.5, 0.5, 0.5), (0, -2, 0)),
            buoyancySign: -1, restingDepth: LayerRestingDepth);

        AssertPosition((0.5, LayerRestingDepth, 0.5), moved);
    }

    [Fact]
    public void A_layer_deeper_than_the_room_under_a_voxel_ceiling_never_pushes_smoke_out_of_its_cell()
    {
        FakeWorld world = new FakeWorld().Chiseled(0, 1, 0, FullBlock).Partial(0, 0, 0, LintelAtItsTop)
            .Solid(0, -1, 0);
        SmokeParcelState state = Parcel((0.5, 0.5, 0.5), (0, 0, 0));
        for (int step = 0; step < SettlingSteps; step++)
        {
            state = world.Advance(WithBuoyancy(state), restingDepth: 1 - Clearance);
        }

        Assert.Equal((0, 0, 0), Cell(state));
    }

    [Fact]
    public void Without_conversion_smoke_under_a_sealed_ceiling_pools_instead_of_following_the_flow()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(
            Parcel((0.5, 1 - Clearance, 0.5), (0, 2, 0)), BlockFacing.indexEAST, flowConversion: 0);

        AssertPosition((0.5, 1 - Clearance, 0.5), moved);
    }

    [Fact]
    public void Without_conversion_smoke_rises_into_a_dead_end_recess_instead_of_turning()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (0, 2, 0)), BlockFacing.indexEAST,
            flowConversion: 0);

        AssertPosition((0.5, 0.7, 0.5), moved);
    }

    [Fact]
    public void Partial_conversion_below_a_dead_end_recess_both_rises_and_follows_the_flow()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (0, 2, 0)), BlockFacing.indexEAST,
            flowConversion: 0.5);

        Assert.InRange(moved.Position.X, 0.5 + Tolerance, 0.7 - Tolerance);
        Assert.Equal(0.7, moved.Position.Y, Tolerance);
    }

    [Fact]
    public void Lower_conversion_carries_smoke_less_far_along_the_flow()
    {
        FakeWorld world = new FakeWorld().Solid(0, 1, 0);
        SmokeParcelState start = Parcel((0.5, 1 - Clearance, 0.5), (0, 2, 0));

        double weakTravel = world.Advance(start, BlockFacing.indexEAST, flowConversion: 0.3).Position.X - 0.5;
        double strongTravel = world.Advance(start, BlockFacing.indexEAST, flowConversion: 0.8).Position.X - 0.5;

        Assert.InRange(weakTravel, Tolerance, strongTravel - Tolerance);
    }

    [Fact]
    public void Without_conversion_a_rising_flow_does_not_lean_smoke()
    {
        float diagonal = (float)Math.Sqrt(0.5);
        SmokeFlow upAndEast = new SmokeFlow(BlockFacing.indexUP, diagonal, diagonal, 0);

        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (0, 2, 0)), upAndEast,
            flowConversion: 0);

        AssertPosition((0.5, 0.7, 0.5), moved);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1.0)]
    [InlineData(2.0)]
    [InlineData(double.PositiveInfinity)]
    public void An_out_of_range_conversion_keeps_smoke_between_no_turning_and_full_turning(double flowConversion)
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(
            Parcel((0.5, 1 - Clearance, 0.5), (0, 2, 0)), BlockFacing.indexEAST, flowConversion: flowConversion);

        Assert.InRange(moved.Position.X, 0.5 - Tolerance, 0.7 + Tolerance);
        Assert.Equal(1 - Clearance, moved.Position.Y, Tolerance);
        Assert.Equal(0.5, moved.Position.Z, Tolerance);
    }

    [Fact]
    public void Travel_against_buoyancy_is_never_redirected()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (0, -2, 0)), BlockFacing.indexEAST);

        AssertPosition((0.5, 0.3, 0.5), moved);
    }

    [Fact]
    public void Without_a_flow_a_parcel_under_a_ceiling_pools_instead_of_moving_sideways()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 1, 0).Advance(Parcel((0.5, 0.95, 0.5), (0, 2, 0)));

        Assert.InRange(moved.Position.Y, 0.5, 1);
        Assert.Equal(0.5, moved.Position.X, Tolerance);
        Assert.Equal(0.5, moved.Position.Z, Tolerance);
    }

    [Fact]
    public void A_position_held_off_a_wall_stays_in_its_cell_after_wire_quantization()
    {
        SmokeParcelState moved = new FakeWorld().Solid(1, 0, 0).Solid(-1, 0, 0)
            .Advance(Parcel((0.8, 0.5, 0.5), (5, 0, 0)));
        SmokeParcelState movedBack = new FakeWorld().Solid(1, 0, 0).Solid(-1, 0, 0)
            .Advance(Parcel((0.2, 0.5, 0.5), (-5, 0, 0)));

        Assert.Equal(0, Math.Floor(Math.Round(moved.Position.X * WireStepsPerBlock) / WireStepsPerBlock));
        Assert.Equal(0, Math.Floor(Math.Round(movedBack.Position.X * WireStepsPerBlock) / WireStepsPerBlock));
    }

    [Fact]
    public void A_parcel_drifting_into_a_bottom_slab_never_ends_inside_it()
    {
        SmokeParcelState moved = new FakeWorld().Partial(1, 0, 0, BottomSlab)
            .Advance(Parcel((0.95, 0.4, 0.5), (1, 0, 0)));

        AssertOutsideBoxes(moved, BottomSlab, (1, 0, 0));
    }

    [Fact]
    public void A_parcel_is_pushed_out_through_an_open_side_rather_than_into_a_wall()
    {
        SmokeParcelState moved = new FakeWorld().Partial(0, 0, 0, BottomSlab).Solid(-1, 0, 0)
            .Advance(Parcel((0.05, 0.3, 0.5), (0, 0, 0)));

        Assert.Equal((0, 0, 0), Cell(moved));
        AssertOutsideBoxes(moved, BottomSlab, (0, 0, 0));
    }

    [Fact]
    public void A_parcel_inside_a_stair_ends_outside_every_part_of_it()
    {
        SmokeParcelState moved = new FakeWorld().Partial(0, 0, 0, Stair).Advance(Parcel((0.5, 0.6, 0.7), (0, 0, 0)));

        AssertOutsideBoxes(moved, Stair, (0, 0, 0));
    }

    [Fact]
    public void A_parcel_sealed_inside_a_solid_block_is_pushed_out_of_it()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, 0, 0).Advance(Parcel((0.5, 0.9, 0.5), (0, 0, 0)));

        Assert.NotEqual((0, 0, 0), Cell(moved));
    }

    [Fact]
    public void A_parcel_buried_in_chiseled_voxels_with_no_free_exit_is_ejected_from_the_block()
    {
        SmokeParcelState moved = new FakeWorld().Chiseled(0, 0, 0, SplitFullBlock)
            .Advance(Parcel((0.5, 0.4, 0.5), (0, 0, 0)));

        Assert.NotEqual((0, 0, 0), Cell(moved));
    }

    [Fact]
    public void A_parcel_in_a_hollow_inside_a_sealed_chiseled_block_is_ejected_from_it()
    {
        SmokeParcelState moved = new FakeWorld().Chiseled(0, 0, 0, HollowShell)
            .Advance(Parcel((0.5, 0.5, 0.5), (0, 0, 0)));

        Assert.NotEqual((0, 0, 0), Cell(moved));
    }

    [Fact]
    public void An_ejected_parcel_lands_in_the_neighbor_that_accepts_it()
    {
        SmokeParcelState moved = new FakeWorld().Chiseled(0, 0, 0, SplitFullBlock)
            .Solid(1, 0, 0).Solid(-1, 0, 0).Solid(0, 1, 0).Solid(0, -1, 0).Solid(0, 0, -1)
            .Advance(Parcel((0.5, 0.4, 0.5), (0, 0, 0)));

        Assert.Equal((0, 0, 1), Cell(moved));
    }

    [Fact]
    public void An_ejected_parcel_stays_ejected_on_the_following_steps()
    {
        FakeWorld world = new FakeWorld().Chiseled(0, 0, 0, SplitFullBlock);
        SmokeParcelState state = Parcel((0.5, 0.4, 0.5), (0, 0, 0));
        for (int step = 0; step < 5; step++) state = world.Advance(state);

        Assert.NotEqual((0, 0, 0), Cell(state));
    }

    [Fact]
    public void A_parcel_entombed_in_solid_on_every_side_stays_finite_where_it_is()
    {
        SmokeParcelState moved = new FakeWorld().Chiseled(0, 0, 0, SplitFullBlock)
            .Solid(1, 0, 0).Solid(-1, 0, 0).Solid(0, 1, 0).Solid(0, -1, 0).Solid(0, 0, 1).Solid(0, 0, -1)
            .Advance(Parcel((0.5, 0.4, 0.5), (0, 0, 0)));

        Assert.Equal((0, 0, 0), Cell(moved));
        Assert.True(double.IsFinite(moved.Position.X) && double.IsFinite(moved.Position.Y) && double.IsFinite(moved.Position.Z));
    }

    [Fact]
    public void A_parcel_rising_up_a_shaft_comes_off_the_wall_to_the_clearance_and_no_further()
    {
        FakeWorld world = Shaft();
        SmokeParcelState state = Parcel((0.95, 0.5, 0.05), (0, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexUP);

        AssertSettledAt(1 - Clearance, state.Position.X);
        AssertSettledAt(Clearance, state.Position.Z);
    }

    [Fact]
    public void A_parcel_already_clear_of_the_walls_is_not_pulled_to_the_cell_center()
    {
        FakeWorld world = Shaft();
        SmokeParcelState state = Parcel((0.7, 0.5, 0.3), (0, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexUP);

        Assert.Equal(0.7, state.Position.X, Tolerance);
        Assert.Equal(0.3, state.Position.Z, Tolerance);
    }

    [Fact]
    public void Sideways_momentum_into_a_shaft_does_not_pin_the_parcel_to_its_far_wall()
    {
        FakeWorld world = Shaft();
        SmokeParcelState state = Parcel((0.5, 0.5, 0.5), (5, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexUP);

        Assert.InRange(state.Position.X, 0.5, 1 - Clearance + SettledWithin);
    }

    [Fact]
    public void Travel_along_the_flow_is_never_pulled_back_to_the_cell_center()
    {
        SmokeParcelState moved = Shaft().Advance(Parcel((0.5, 0.8, 0.5), (0, 1, 0)), BlockFacing.indexUP);

        Assert.Equal(0.9, moved.Position.Y, Tolerance);
    }

    [Fact]
    public void Smoke_running_under_a_ceiling_travels_a_clearance_below_it()
    {
        FakeWorld world = new FakeWorld();
        for (int x = -2; x <= 8; x++) world.Solid(x, 1, 0);
        SmokeParcelState state = Parcel((0.1, 0.99, 0.5), (0, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexEAST);

        Assert.True(state.Position.X > 1);
        AssertSettledAt(1 - Clearance, state.Position.Y);
    }

    [Fact]
    public void Smoke_under_a_chiseled_overhang_keeps_its_clearance_from_the_voxels_not_the_cell_face()
    {
        FakeWorld world = new FakeWorld();
        for (int x = -2; x <= 8; x++) world.Partial(x, 1, 0, OverhangOneVoxelUp);
        SmokeParcelState state = Parcel((0.1, 0.99, 0.5), (0, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexEAST);

        Assert.True(state.Position.X > 1);
        AssertSettledAt(1 + Voxel - Clearance, state.Position.Y);
    }

    [Fact]
    public void A_voxel_wall_inside_the_parcels_own_cell_holds_it_off()
    {
        FakeWorld world = new FakeWorld().Partial(0, 0, 0, EastVoxelWall);
        SmokeParcelState state = Parcel((0.7, 0.5, 0.5), (0, 0, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state);

        AssertSettledAt(0.75 - Clearance, state.Position.X);
    }

    [Fact]
    public void Smoke_rises_through_a_slot_narrower_than_the_clearance_along_its_middle()
    {
        FakeWorld world = new FakeWorld();
        for (int y = 0; y <= ShaftHeight; y++) world.Partial(0, y, 0, OneVoxelSlot);
        SmokeParcelState state = Parcel((7.9 * Voxel, 0.1, 0.5), (0, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexUP);

        Assert.True(state.Position.Y > 1);
        AssertSettledAt(7.5 * Voxel, state.Position.X);
    }

    [Fact]
    public void Smoke_drifting_sideways_enters_a_one_voxel_crack_in_a_wall()
    {
        FakeWorld world = new FakeWorld().Partial(1, 0, 0, OneVoxelCrack).Partial(2, 0, 0, OneVoxelCrack);
        SmokeParcelState state = Parcel((0.5, 8.5 * Voxel, 0.5), (1, 0, 0));
        for (int step = 0; step < StepsIntoTheCrack; step++) state = world.Advance(state);

        Assert.True(state.Position.X > 1.2);
        AssertOutsideBoxes(state, OneVoxelCrack, (1, 0, 0));
    }

    [Fact]
    public void Travel_away_from_a_surface_is_kept_and_the_push_off_it_is_not_momentum()
    {
        SmokeParcelState moved = new FakeWorld().Solid(0, -1, 0).Advance(Parcel((0.5, 0.05, 0.5), (0, 1, 0)));

        Assert.True(moved.Position.Y > 0.15);
        Assert.Equal(1, moved.Velocity.Y, Tolerance);
    }

    [Fact]
    public void A_parcel_on_the_seam_between_two_touching_voxel_boxes_stays_finite()
    {
        SmokeParcelState moved = new FakeWorld().Partial(0, 0, 0, TouchingHalves)
            .Advance(Parcel((0.5, 0.5, 0.5), (1, 0, 0)));

        Assert.True(double.IsFinite(moved.Position.X) && double.IsFinite(moved.Velocity.X));
    }

    [Fact]
    public void An_off_center_parcel_in_open_air_is_not_snapped_to_the_block_grid()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.9, 0.5, 0.1), (0, 1, 0)), BlockFacing.indexUP);

        Assert.Equal(0.9, moved.Position.X, Tolerance);
        Assert.Equal(0.1, moved.Position.Z, Tolerance);
    }

    [Fact]
    public void A_zero_step_changes_neither_position_nor_velocity()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (1, 1, 1)), deltaTime: 0);

        AssertPosition((0.5, 0.5, 0.5), moved);
        AssertVelocity((1, 1, 1), moved);
    }

    [Fact]
    public void A_non_finite_velocity_leaves_the_parcel_in_place_with_a_finite_velocity()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (double.NaN, double.PositiveInfinity, 0)));

        AssertPosition((0.5, 0.5, 0.5), moved);
        Assert.True(double.IsFinite(moved.Velocity.X) && double.IsFinite(moved.Velocity.Y) && double.IsFinite(moved.Velocity.Z));
    }

    [Fact]
    public void The_previous_position_records_where_the_step_started()
    {
        SmokeParcelState moved = new FakeWorld().Advance(Parcel((0.5, 0.5, 0.5), (1, 0, 0)));

        Assert.Equal(0.5, moved.PreviousPosition.X, Tolerance);
    }

    [Fact]
    public void Parcels_on_either_side_of_a_wall_are_obstructed_from_each_other()
    {
        FakeWorld world = new FakeWorld().Solid(1, 0, 0);

        Assert.True(SmokeDisplacement.IsTravelBlocked(0.8, 0.5, 0.5, 1.4, 0, 0, world.FieldAt));
        Assert.False(SmokeDisplacement.IsTravelBlocked(0.8, 0.5, 0.5, 0, 0, 0.9, world.FieldAt));
    }

    [Fact]
    public void Parcels_either_side_of_a_voxel_wall_inside_one_cell_are_obstructed_from_each_other()
    {
        FakeWorld world = new FakeWorld().Partial(0, 0, 0, MidVoxelWall);

        Assert.True(SmokeDisplacement.IsTravelBlocked(0.2, 0.5, 0.5, 0.6, 0, 0, world.FieldAt));
        Assert.True(SmokeDisplacement.IsTravelBlocked(0.8, 0.5, 0.5, -0.6, 0, 0, world.FieldAt));
    }

    [Fact]
    public void Parcels_in_the_same_cell_are_never_obstructed()
    {
        FakeWorld world = new FakeWorld().Solid(0, 0, 0);

        Assert.False(SmokeDisplacement.IsTravelBlocked(0.2, 0.5, 0.5, 0.5, 0, 0, world.FieldAt));
    }

    [Fact]
    public void Smoke_turned_along_a_ceiling_toward_its_way_out_is_escaping()
    {
        Assert.True(new FakeWorld().Solid(0, 1, 0).IsEscaping(Parcel((0.5, 1 - Clearance, 0.5), (0, 2, 0)),
            BlockFacing.indexEAST));
    }

    [Fact]
    public void Smoke_crossing_its_block_to_get_around_a_lip_is_escaping()
    {
        FakeWorld world = Shaft().Partial(0, 1, 0, WestLipAtItsBase);

        Assert.True(world.IsEscaping(Parcel((0.25, 1 - Clearance, 0.5), (0, 1, 0)), BlockFacing.indexUP));
    }

    [Fact]
    public void Smoke_rising_freely_or_with_nowhere_to_go_is_not_escaping()
    {
        Assert.False(new FakeWorld().IsEscaping(Parcel((0.5, 0.5, 0.5), (0, 2, 0)), BlockFacing.indexUP));
        Assert.False(new FakeWorld().Solid(0, 1, 0).IsEscaping(Parcel((0.5, 1 - Clearance, 0.5), (0, 2, 0)), NoFlow));
    }

    [Fact]
    public void Smoke_rising_into_a_lip_goes_around_it_rather_than_catching_under_it()
    {
        FakeWorld world = Shaft().Partial(0, 1, 0, WestLipAtItsBase);
        SmokeParcelState state = Parcel((0.25, 0.5, 0.5), (0, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexUP);

        Assert.True(state.Position.Y > 1 + 4 * Voxel, $"caught at {state.Position}");
    }

    [Fact]
    public void Smoke_rising_into_a_corner_under_two_lips_goes_out_of_the_corner()
    {
        FakeWorld world = Shaft().Partial(0, 1, 0, WestAndNorthLipsAtTheirBase);
        SmokeParcelState state = Parcel((0.25, 0.5, 0.25), (0, 1, 0));
        for (int step = 0; step < SettlingSteps; step++) state = world.Advance(state, BlockFacing.indexUP);

        Assert.True(state.Position.Y > 1 + 4 * Voxel, $"caught at {state.Position}");
    }

    [Fact]
    public void Smoke_flowing_along_a_ceiling_ducks_under_a_lintel()
    {
        FakeWorld world = new FakeWorld().Partial(1, 0, 0, LintelAtItsTop);
        for (int x = -2; x <= 0; x++) world.Solid(x, 1, 0);
        SmokeParcelState state = Parcel((0.5, 0.95, 0.5), (0, 1, 0));
        for (int step = 0; step < StepsToPassALintel; step++) state = world.Advance(state, BlockFacing.indexEAST);

        Assert.True(state.Position.X > 2, $"caught at {state.Position}");
    }

    [Theory]
    [InlineData(0.5, 0.5, 0.5)]
    [InlineData(0.5, 0.2, 0.8)]
    [InlineData(0.9, 0.5, 0.5)]
    [InlineData(0.9, 0.3, 0.7)]
    public void Smoke_flowing_toward_a_hole_in_a_wall_passes_through_it(double x, double y, double z)
    {
        FakeWorld world = new FakeWorld().Partial(1, 0, 0, WestWallWithAHole);
        SmokeParcelState state = Parcel((x, y, z), (1, 0, 0));
        for (int step = 0; step < StepsToPassALintel; step++) state = world.Advance(state, BlockFacing.indexEAST);

        Assert.True(state.Position.X > 2, $"caught at {state.Position}");
    }

    [Theory]
    [InlineData(0.5, 0.5, 0.5)]
    [InlineData(0.2, 0.5, 0.8)]
    [InlineData(0.9, 0.5, 0.1)]
    [InlineData(0.45, 0.9, 0.55)]
    public void Smoke_rising_under_a_ceiling_with_a_hole_rises_through_it(double x, double y, double z)
    {
        FakeWorld world = new FakeWorld().Partial(0, 1, 0, FloorWithAHole);
        SmokeParcelState state = Parcel((x, y, z), (0, 0.5, 0));
        for (int step = 0; step < StepsToPassALintel; step++)
        {
            state = world.Advance(WithBuoyancy(state), BlockFacing.indexUP);
        }

        Assert.True(state.Position.Y > 2, $"caught at {state.Position}");
    }

    [Fact]
    public void A_step_inside_one_block_reads_no_block_record_beyond_the_one_it_starts_in()
    {
        FakeWorld clearing = new FakeWorld().Partial(0, 0, 0, EastVoxelWall).Solid(0, 1, 0).Solid(-1, 0, 0);
        FakeWorld detouring = Shaft().Partial(0, 1, 0, WestLipAtItsBase);

        Assert.Equal(1, LookupsOfAWarmedStep(clearing, Parcel((0.3, 0.5, 0.5), (0.5, 0.5, 0.5)), BlockFacing.indexUP));
        Assert.Equal(1, LookupsOfAWarmedStep(detouring, Parcel((0.25, 0.5, 0.5), (0, 0.5, 0)), BlockFacing.indexUP));
    }

    [Fact]
    public void A_warmed_step_allocates_nothing()
    {
        FakeWorld flowingOut = new FakeWorld().Solid(0, 1, 0).Partial(1, 0, 0, BottomSlab);
        FakeWorld detouring = Shaft().Partial(0, 1, 0, WestLipAtItsBase);

        Assert.Equal(0, AllocationOfAWarmedStep(flowingOut, Parcel((0.5, 0.5, 0.5), (1, 2, 0)), BlockFacing.indexEAST));
        Assert.Equal(0, AllocationOfAWarmedStep(detouring, Parcel((0.25, 0.5, 0.5), (0, 1, 0)), BlockFacing.indexUP));
    }

    private static int LookupsOfAWarmedStep(FakeWorld world, SmokeParcelState parcel, int flowFace)
    {
        world.Advance(parcel, flowFace);
        int lookupsBefore = world.FieldLookups;
        world.Advance(parcel, flowFace);
        return world.FieldLookups - lookupsBefore;
    }

    private static long AllocationOfAWarmedStep(FakeWorld world, SmokeParcelState parcel, int flowFace)
    {
        Func<int, int, int, SmokeBlockField> fieldAt = world.FieldAt;
        SmokeFlow flow = SmokeFlow.AlongFace(flowFace);
        (int X, int Y, int Z) start = Cell(parcel);
        SmokeParcelStore warmingStore = new SmokeParcelStore(1);
        warmingStore.TryCreate(parcel, out _);
        SmokeDisplacement.Advance(warmingStore, 0, DeltaTime, Rising, flow, fieldAt(start.X, start.Y, start.Z), fieldAt);
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(parcel, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        SmokeDisplacement.Advance(store, 0, DeltaTime, Rising, flow, fieldAt(start.X, start.Y, start.Z), fieldAt);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static FakeWorld Shaft()
    {
        FakeWorld world = new FakeWorld();
        for (int y = -ShaftHeight; y <= ShaftHeight; y++)
        {
            world.Solid(1, y, 0).Solid(-1, y, 0).Solid(0, y, 1).Solid(0, y, -1);
        }

        return world;
    }

    private static SmokeParcelState WithBuoyancy(SmokeParcelState state) => state with
    {
        Velocity = new FastVec3d(state.Velocity.X, state.Velocity.Y + BuoyantLiftPerStep, state.Velocity.Z)
    };

    private static SmokeParcelState Parcel((double X, double Y, double Z) position, (double X, double Y, double Z) velocity)
    {
        return new SmokeParcelState(
            new FastVec3d(position.X, position.Y, position.Z),
            new FastVec3d(velocity.X, velocity.Y, velocity.Z),
            new FastVec3d(position.X, position.Y, position.Z),
            10, 3000, 0, 0, 0, 0, 0, 0, false, false);
    }

    private static (int X, int Y, int Z) Cell(SmokeParcelState state) =>
        ((int)Math.Floor(state.Position.X), (int)Math.Floor(state.Position.Y), (int)Math.Floor(state.Position.Z));

    private static void AssertSettledAt(double expected, double actual) =>
        Assert.InRange(actual, expected - SettledWithin, expected + SettledWithin);

    private static void AssertPosition((double X, double Y, double Z) expected, SmokeParcelState state)
    {
        Assert.Equal(expected.X, state.Position.X, Tolerance);
        Assert.Equal(expected.Y, state.Position.Y, Tolerance);
        Assert.Equal(expected.Z, state.Position.Z, Tolerance);
    }

    private static void AssertVelocity((double X, double Y, double Z) expected, SmokeParcelState state)
    {
        Assert.Equal(expected.X, state.Velocity.X, Tolerance);
        Assert.Equal(expected.Y, state.Velocity.Y, Tolerance);
        Assert.Equal(expected.Z, state.Velocity.Z, Tolerance);
    }

    private static void AssertOutsideBoxes(SmokeParcelState state, Cuboidf[] boxes, (int X, int Y, int Z) cell)
    {
        foreach (Cuboidf box in boxes)
        {
            double x = state.Position.X - cell.X;
            double y = state.Position.Y - cell.Y;
            double z = state.Position.Z - cell.Z;
            bool inside = x > box.X1 && x < box.X2 && y > box.Y1 && y < box.Y2 && z > box.Z1 && z < box.Z2;
            Assert.False(inside, $"position {state.Position} is inside {box}");
        }
    }
}
