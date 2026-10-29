using System;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeMotionTest
{
    private const float Tolerance = 0.0001f;
    private const float DeltaTime = 0.1f;
    private const double CenterdRandom = 0.5;
    private const int AllFacesOpen = (1 << 6) - 1;
    private const float OverfullCellAmount = 20 * SmokeParcelLimits.MaximumAmount;

    [Fact]
    public void Warmer_smoke_gains_upward_velocity_without_world_access()
    {
        (double x, double y, double z) = ApplyForces(
            amount: 10, temperature: 100, environmentTemperature: 0, windX: 0, windZ: 0, velocity: (0, 0, 0));

        Assert.True(y > 0);
        Assert.Equal(0, x, Tolerance);
        Assert.Equal(0, z, Tolerance);
    }

    [Fact]
    public void Still_smoke_in_wind_is_carried_downwind()
    {
        (double x, _, double z) = ApplyForces(
            amount: 10, temperature: 0, environmentTemperature: 0, windX: 2, windZ: -4, velocity: (0, 0, 0));

        Assert.True(x > 0);
        Assert.True(z < 0);
    }

    [Fact]
    public void Smoke_riding_the_wind_rises_as_fast_as_smoke_in_still_air()
    {
        double airSpeedX = 2 * SmokeMotion.AirSpeedPerWindStrength;
        double airSpeedZ = -4 * SmokeMotion.AirSpeedPerWindStrength;

        (_, double stillAirY, _) = ApplyForces(
            amount: 10, temperature: 100, environmentTemperature: 0, windX: 0, windZ: 0, velocity: (0, 0.5, 0));
        (_, double ridingY, _) = ApplyForces(
            amount: 10, temperature: 100, environmentTemperature: 0, windX: 2, windZ: -4,
            velocity: (airSpeedX, 0.5, airSpeedZ));

        Assert.Equal(stillAirY, ridingY, Tolerance);
    }

    [Fact]
    public void Wind_never_carries_smoke_past_the_air_speed_however_long_the_step()
    {
        double x = 0, y = 0, z = 0;

        SmokeMotion.ApplyForces(100, 0, 10, SmokeThermodynamics.Energy(0, 10), windX: 2, windZ: 0,
            CenterdRandom, CenterdRandom, CenterdRandom, isSettling: false, ref x, ref y, ref z);

        Assert.InRange(x, 0, 2 * SmokeMotion.AirSpeedPerWindStrength + Tolerance);
    }

    [Fact]
    public void Invalid_wind_counts_as_still_air()
    {
        (double stillX, double stillY, double stillZ) = ApplyForces(
            amount: 10, temperature: 50, environmentTemperature: 0, windX: 0, windZ: 0, velocity: (1, 0, 3));
        (double x, double y, double z) = ApplyForces(
            amount: 10, temperature: 50, environmentTemperature: 0, windX: double.NaN,
            windZ: double.PositiveInfinity, velocity: (1, 0, 3));

        Assert.Equal(stillX, x, Tolerance);
        Assert.Equal(stillY, y, Tolerance);
        Assert.Equal(stillZ, z, Tolerance);
    }

    [Fact]
    public void Invalid_energy_or_an_empty_parcel_never_produces_non_finite_motion()
    {
        (double x, double y, double z) = ApplyForces(
            amount: 0, temperature: 0, environmentTemperature: float.NaN, windX: double.NaN, windZ: 0,
            velocity: (double.NaN, 0, 0));

        Assert.True(double.IsFinite(x));
        Assert.True(double.IsFinite(y));
        Assert.True(double.IsFinite(z));
    }

    [Fact]
    public void The_component_overloads_allocate_no_garbage()
    {
        ApplyForces(10, 100, 5, 2, -4, (0, 0, 0));

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        ApplyForces(10, 100, 5, 2, -4, (0, 0, 0));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Buoyancy_sign_follows_warm_and_cold_smoke()
    {
        Assert.Equal(1, SmokeMotion.BuoyancySign(50));
        Assert.Equal(-1, SmokeMotion.BuoyancySign(-50));
    }

    [Fact]
    public void Smoke_at_ambient_temperature_has_no_buoyancy_sign_to_flicker_between()
    {
        Assert.Equal(0, SmokeMotion.BuoyancySign(0.001f));
        Assert.Equal(0, SmokeMotion.BuoyancySign(-0.001f));
        Assert.Equal(0, SmokeMotion.BuoyancySign(float.NaN));
    }

    [Fact]
    public void A_parcel_with_no_smoke_around_it_is_not_pushed()
    {
        (double x, double y, double z) = ApplyDensityPush(new float[6], AllFacesOpen);

        Assert.Equal((0, 0, 0), (x, y, z));
    }

    [Fact]
    public void Equal_smoke_on_opposite_sides_cancels()
    {
        float[] neighborAmounts = new float[6];
        neighborAmounts[BlockFacing.indexEAST] = 40;
        neighborAmounts[BlockFacing.indexWEST] = 40;

        (double x, _, _) = ApplyDensityPush(neighborAmounts, AllFacesOpen);

        Assert.Equal(0, x, Tolerance);
    }

    [Fact]
    public void Denser_smoke_to_one_side_pushes_the_parcel_away_from_it()
    {
        float[] neighborAmounts = new float[6];
        neighborAmounts[BlockFacing.indexEAST] = 40;
        neighborAmounts[BlockFacing.indexUP] = 40;

        (double x, double y, _) = ApplyDensityPush(neighborAmounts, AllFacesOpen);

        Assert.True(x < 0);
        Assert.True(y < 0);
    }

    [Fact]
    public void Smoke_behind_a_closed_face_does_not_push()
    {
        float[] neighborAmounts = new float[6];
        neighborAmounts[BlockFacing.indexEAST] = 40;
        int eastClosed = AllFacesOpen & ~(1 << BlockFacing.indexEAST);

        (double x, _, _) = ApplyDensityPush(neighborAmounts, eastClosed);

        Assert.Equal(0, x, Tolerance);
    }

    [Fact]
    public void A_wall_pushes_smoke_away_from_it()
    {
        int eastClosed = AllFacesOpen & ~(1 << BlockFacing.indexEAST);

        (double x, _, _) = ApplyDensityPush(new float[6], eastClosed, ownCellAmount: 40);

        Assert.True(x < 0);
    }

    [Fact]
    public void Smoke_in_a_corner_is_pushed_out_of_it()
    {
        int northEastClosed = AllFacesOpen & ~(1 << BlockFacing.indexEAST) & ~(1 << BlockFacing.indexNORTH);

        (double x, _, double z) = ApplyDensityPush(new float[6], northEastClosed, ownCellAmount: 40);

        Assert.True(x < 0);
        Assert.True(z > 0);
    }

    [Fact]
    public void A_wall_pushes_back_as_hard_as_equal_smoke_across_from_it_so_the_two_cancel()
    {
        float[] neighborAmounts = new float[6];
        neighborAmounts[BlockFacing.indexWEST] = 40;
        int eastClosed = AllFacesOpen & ~(1 << BlockFacing.indexEAST);

        (double x, _, _) = ApplyDensityPush(neighborAmounts, eastClosed, ownCellAmount: 40);

        Assert.Equal(0, x, Tolerance);
    }

    [Fact]
    public void A_ceiling_does_not_push_down_smoke_its_cell_has_room_for()
    {
        int ceilingClosed = AllFacesOpen & ~(1 << BlockFacing.indexUP);
        float[] neighborAmounts = new float[6];
        neighborAmounts[BlockFacing.indexUP] = 40;

        (_, double y, _) = ApplyDensityPush(neighborAmounts, ceilingClosed, ownCellAmount: 40);

        Assert.Equal(0, y, Tolerance);
    }

    [Fact]
    public void A_cell_too_full_for_its_ceiling_layer_spills_smoke_downward()
    {
        int ceilingClosed = AllFacesOpen & ~(1 << BlockFacing.indexUP);

        (_, double y, _) = ApplyDensityPush(new float[6], ceilingClosed, ownCellAmount: OverfullCellAmount);

        Assert.True(y < 0);
    }

    [Fact]
    public void An_overfull_cell_between_ceiling_and_floor_is_not_pushed_vertically()
    {
        int ceilingAndFloorClosed = AllFacesOpen & ~(1 << BlockFacing.indexUP) & ~(1 << BlockFacing.indexDOWN);

        (_, double y, _) = ApplyDensityPush(new float[6], ceilingAndFloorClosed, ownCellAmount: OverfullCellAmount);

        Assert.Equal(0, y, Tolerance);
    }

    [Fact]
    public void An_infinite_own_cell_amount_under_a_ceiling_never_produces_non_finite_motion()
    {
        int ceilingClosed = AllFacesOpen & ~(1 << BlockFacing.indexUP);

        (double x, double y, double z) = ApplyDensityPush(new float[6], ceilingClosed,
            ownCellAmount: float.PositiveInfinity);

        Assert.True(double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z));
    }

    [Fact]
    public void A_settling_parcel_slows_down_faster_than_a_free_one()
    {
        (double freeX, _, _) = ApplyForces(10, 0, 0, 0, 0, (1, 0, 0));
        (double settlingX, _, _) = ApplyForces(10, 0, 0, 0, 0, (1, 0, 0), isSettling: true);

        Assert.True(settlingX < freeX);
    }

    [Fact]
    public void A_settling_parcel_shares_the_random_walk_and_is_damped()
    {
        (double freeX, _, _) = ApplyForces(10, 0, 0, 0, 0, (0, 0, 0), random: 1);
        (double settlingX, _, _) = ApplyForces(10, 0, 0, 0, 0, (0, 0, 0), random: 1, isSettling: true);

        Assert.True(settlingX > 0.5 * freeX);
        Assert.True(settlingX < freeX);
    }

    [Fact]
    public void Settling_never_reverses_a_parcels_motion_over_a_long_step()
    {
        double x = 1, y = 0, z = 0;

        SmokeMotion.ApplyForces(100, 0, 10, SmokeThermodynamics.Energy(0, 10), windX: 0, windZ: 0,
            CenterdRandom, CenterdRandom, CenterdRandom, isSettling: true, ref x, ref y, ref z);

        Assert.True(x >= 0);
    }

    [Fact]
    public void A_non_finite_own_cell_amount_never_produces_non_finite_motion()
    {
        (double x, double y, double z) = ApplyDensityPush(new float[6], 0, ownCellAmount: float.NaN);

        Assert.True(double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z));
    }

    [Fact]
    public void A_non_finite_neighbor_amount_never_produces_non_finite_motion()
    {
        float[] neighborAmounts = { float.NaN, float.PositiveInfinity, 0, 0, float.NegativeInfinity, 0 };

        (double x, double y, double z) = ApplyDensityPush(neighborAmounts, AllFacesOpen);

        Assert.True(double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z));
    }

    private static (double X, double Y, double Z) ApplyDensityPush(float[] neighborAmounts, int openFaces,
        float ownCellAmount = 0)
    {
        double x = 0, y = 0, z = 0;
        SmokeMotion.ApplyDensityPush(DeltaTime, neighborAmounts, openFaces, ownCellAmount, ref x, ref y, ref z);
        return (x, y, z);
    }

    private static (double X, double Y, double Z) ApplyForces(float amount, float temperature,
        float environmentTemperature, double windX, double windZ, (double X, double Y, double Z) velocity,
        double random = CenterdRandom, bool isSettling = false)
    {
        (double x, double y, double z) = velocity;
        SmokeMotion.ApplyForces(
            DeltaTime, environmentTemperature, amount, SmokeThermodynamics.Energy(temperature, amount), windX, windZ,
            random, CenterdRandom, CenterdRandom, isSettling, ref x, ref y, ref z);
        return (x, y, z);
    }
}
