using System;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeMotionTest
{
    private const float Tolerance = 0.0001f;
    private const float DeltaTime = 0.1f;
    private const double CenterdRandom = 0.5;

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
    public void Wind_is_added_after_buoyancy_and_drag_to_the_parcel_velocity()
    {
        (double x, _, double z) = ApplyForces(
            amount: 10, temperature: 0, environmentTemperature: 0, windX: 2, windZ: -4, velocity: (0, 0, 0));

        Assert.Equal(0.1, x, Tolerance);
        Assert.Equal(-0.2, z, Tolerance);
    }

    [Fact]
    public void Wind_is_added_to_whatever_velocity_collision_correction_left()
    {
        double velocityX = -0.25;
        double velocityZ = 0;

        SmokeMotion.ApplyWind(DeltaTime, 2, -4, ref velocityX, ref velocityZ);

        Assert.Equal(-0.15, velocityX, Tolerance);
        Assert.Equal(-0.2, velocityZ, Tolerance);
    }

    [Fact]
    public void Invalid_wind_does_not_change_a_finite_velocity()
    {
        double velocityX = 1;
        double velocityZ = 3;

        SmokeMotion.ApplyWind(float.NaN, double.NaN, double.PositiveInfinity, ref velocityX, ref velocityZ);
        Assert.Equal(1, velocityX, Tolerance);
        Assert.Equal(3, velocityZ, Tolerance);

        SmokeMotion.ApplyWind(DeltaTime, double.NaN, double.PositiveInfinity, ref velocityX, ref velocityZ);
        Assert.Equal(1, velocityX, Tolerance);
        Assert.Equal(3, velocityZ, Tolerance);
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

    private static (double X, double Y, double Z) ApplyForces(float amount, float temperature,
        float environmentTemperature, double windX, double windZ, (double X, double Y, double Z) velocity)
    {
        (double x, double y, double z) = velocity;
        SmokeMotion.ApplyNonWindForces(
            DeltaTime, environmentTemperature, amount, SmokeThermodynamics.Energy(temperature, amount),
            CenterdRandom, CenterdRandom, CenterdRandom, ref x, ref y, ref z);
        SmokeMotion.ApplyWind(DeltaTime, windX, windZ, ref x, ref z);
        return (x, y, z);
    }
}
