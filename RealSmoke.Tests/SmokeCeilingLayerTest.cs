using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeCeilingLayerTest
{
    private const float HotBuoyancy = 80;
    private const float CoolBuoyancy = 2;
    private const float PooledAmount = 60;
    private const float LargeAmount = 1000;

    [Fact]
    public void Hotter_smoke_rests_nearer_the_ceiling_than_cooler_smoke_in_the_same_layer()
    {
        Assert.True(SmokeCeilingLayer.RestingDepth(PooledAmount, HotBuoyancy)
            < SmokeCeilingLayer.RestingDepth(PooledAmount, CoolBuoyancy));
    }

    [Fact]
    public void The_layer_deepens_as_smoke_pools_in_it()
    {
        Assert.True(SmokeCeilingLayer.RestingDepth(PooledAmount / 4, CoolBuoyancy)
            < SmokeCeilingLayer.RestingDepth(PooledAmount, CoolBuoyancy));
    }

    [Fact]
    public void Sinking_smoke_settles_by_the_same_rule_as_rising_smoke()
    {
        Assert.Equal(SmokeCeilingLayer.RestingDepth(PooledAmount, CoolBuoyancy),
            SmokeCeilingLayer.RestingDepth(PooledAmount, -CoolBuoyancy));
    }

    [Theory]
    [InlineData(0f, HotBuoyancy)]
    [InlineData(LargeAmount, 0.4f)]
    [InlineData(-5f, CoolBuoyancy)]
    [InlineData(float.NaN, CoolBuoyancy)]
    [InlineData(PooledAmount, float.NaN)]
    [InlineData(float.PositiveInfinity, float.PositiveInfinity)]
    [InlineData(PooledAmount, 0f)]
    public void The_resting_depth_stays_between_the_surface_clearance_and_less_than_a_block(float amount,
        float buoyancy)
    {
        double depth = SmokeCeilingLayer.RestingDepth(amount, buoyancy);

        Assert.InRange(depth, SmokeDisplacement.SurfaceClearance, 1 - SmokeDisplacement.SurfaceClearance);
    }
}
