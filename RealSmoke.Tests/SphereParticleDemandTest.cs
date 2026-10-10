using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SphereParticleDemandTest
{
    private const float CycleSeconds = 0.2f;
    private const float SlowSpawnRate = 1f;
    private const float FastSpawnRate = 1000f;
    private const float HotSmokeTemperature = 600f;

    [Fact]
    public void Doubling_the_spawn_rate_doubles_the_unlimited_batch_rate()
    {
        float single = SphereParticleDemand.UnlimitedBatchesPerSecond(SlowSpawnRate);
        float doubled = SphereParticleDemand.UnlimitedBatchesPerSecond(SlowSpawnRate * 2);

        Assert.True(single > 0);
        Assert.Equal(single * 2, doubled, 4);
    }

    [Fact]
    public void A_parcel_visited_once_per_cycle_never_spawns_more_than_one_batch_per_cycle()
    {
        float limited = SphereParticleDemand.LimitedBatchesPerSecond(FastSpawnRate, CycleSeconds);

        Assert.True(SphereParticleDemand.UnlimitedBatchesPerSecond(FastSpawnRate) > limited);
        Assert.Equal(1f / CycleSeconds, limited, 4);
    }

    [Fact]
    public void A_spawn_interval_longer_than_the_cycle_is_not_limited_by_it()
    {
        float limited = SphereParticleDemand.LimitedBatchesPerSecond(SlowSpawnRate, CycleSeconds);

        Assert.Equal(SphereParticleDemand.UnlimitedBatchesPerSecond(SlowSpawnRate), limited, 4);
    }

    [Theory]
    [InlineData(0f, CycleSeconds)]
    [InlineData(-1f, CycleSeconds)]
    [InlineData(float.NaN, CycleSeconds)]
    [InlineData(float.PositiveInfinity, CycleSeconds)]
    [InlineData(SlowSpawnRate, 0f)]
    [InlineData(SlowSpawnRate, float.NaN)]
    public void Unusable_rates_and_cycles_yield_finite_non_negative_batch_rates(float spawnRate, float cycleSeconds)
    {
        float unlimited = SphereParticleDemand.UnlimitedBatchesPerSecond(spawnRate);
        float limited = SphereParticleDemand.LimitedBatchesPerSecond(spawnRate, cycleSeconds);

        Assert.True(float.IsFinite(unlimited) && unlimited >= 0);
        Assert.True(float.IsFinite(limited) && limited >= 0);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-5f)]
    [InlineData(0f)]
    [InlineData(1e30f)]
    public void Mean_life_stays_within_a_puffs_possible_lifespan(float plannedLife)
    {
        float mean = SphereSmokeParticles.MeanLifeLength(plannedLife);

        Assert.True(float.IsFinite(mean) && mean > 0 && mean <= SphereSmokeParticles.MaximumPuffSeconds);
    }

    [Fact]
    public void Each_parcel_adds_its_puffs_to_the_demand()
    {
        SpherePuffPlan plan = SphereSmokeParticles.PlanSpheres(DenseReplica());
        SphereParticleDemand demand = new SphereParticleDemand(SlowSpawnRate, CycleSeconds);

        demand.Add(plan);
        double single = demand.LimitedAlive;
        demand.Add(plan);

        Assert.True(single > 0);
        Assert.Equal(2 * single, demand.LimitedAlive, 6);
    }

    private static SmokeParcelReplica DenseReplica() => new SmokeParcelReplica(
        0, 0, 0, 0, 0, 0, SmokeParcelLimits.MaximumAmount,
        SmokeThermodynamics.Energy(HotSmokeTemperature, SmokeParcelLimits.MaximumAmount), 1f, 0, 0, isOutside: true);
}
