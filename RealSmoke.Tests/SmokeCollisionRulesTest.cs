using System;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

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
    public void Collision_keeps_bounded_prior_vertical_momentum_when_resolution_reduces_it()
    {
        Assert.Equal(1, SmokeCollisionRules.PreserveVerticalMomentum(0.1, 2), Tolerance);
    }

    [Fact]
    public void Stronger_resolved_vertical_momentum_is_not_overwritten()
    {
        Assert.Equal(-0.6, SmokeCollisionRules.PreserveVerticalMomentum(-0.6, -0.2), Tolerance);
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
        Assert.True(double.IsFinite(SmokeCollisionRules.PreserveVerticalMomentum(double.NaN, double.NegativeInfinity)));
    }

    [Fact]
    public void The_component_overloads_allocate_no_garbage()
    {
        double x = 2;
        double y = -2;
        double z = -3;
        SmokeCollisionRules.ClampSemiporousVelocity(ref x, ref y, ref z);
        SmokeCollisionRules.PreserveVerticalMomentum(0.1, 2);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        SmokeCollisionRules.ClampSemiporousVelocity(ref x, ref y, ref z);
        SmokeCollisionRules.PreserveVerticalMomentum(0.1, 2);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }
}
