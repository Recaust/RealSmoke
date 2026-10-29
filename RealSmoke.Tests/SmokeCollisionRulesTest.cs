using System;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeCollisionRulesTest
{
    private const double Tolerance = 0.0001;

    [Fact]
    public void Semiporous_occupancy_clamps_velocity_on_each_axis()
    {
        double x = 2;
        double y = -2;
        double z = -3;

        SmokeCollisionRules.ClampSemiporousVelocity(ref x, ref y, ref z);

        Assert.Equal(0.2, x, Tolerance);
        Assert.Equal(-0.03, y, Tolerance);
        Assert.Equal(-0.2, z, Tolerance);
    }

    [Fact]
    public void Non_finite_collision_velocity_is_normalized()
    {
        double x = double.NaN;
        double y = double.PositiveInfinity;
        double z = 0;

        SmokeCollisionRules.ClampSemiporousVelocity(ref x, ref y, ref z);

        Assert.True(double.IsFinite(x));
        Assert.True(double.IsFinite(y));
        Assert.True(double.IsFinite(z));
    }

    [Fact]
    public void The_component_overloads_allocate_no_garbage()
    {
        double x = 2;
        double y = -2;
        double z = -3;
        SmokeCollisionRules.ClampSemiporousVelocity(ref x, ref y, ref z);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        SmokeCollisionRules.ClampSemiporousVelocity(ref x, ref y, ref z);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }
}
