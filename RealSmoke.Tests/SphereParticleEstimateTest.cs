using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SphereParticleEstimateTest
{
    private const float CycleSeconds = 0.2f;
    private const float SlowSpawnRate = 1f;
    private const float FastSpawnRate = 1000f;
    private const float HotSmokeTemperature = 600f;

    [Fact]
    public void Doubling_the_spawn_rate_doubles_the_unlimited_batch_rate()
    {
        float single = SphereParticleEstimate.UnlimitedBatchesPerSecond(SlowSpawnRate);
        float doubled = SphereParticleEstimate.UnlimitedBatchesPerSecond(SlowSpawnRate * 2);

        Assert.True(single > 0);
        Assert.Equal(single * 2, doubled, 4);
    }

    [Fact]
    public void A_parcel_visited_once_per_cycle_never_spawns_more_than_one_batch_per_cycle()
    {
        float limited = SphereParticleEstimate.LimitedBatchesPerSecond(FastSpawnRate, CycleSeconds);

        Assert.True(SphereParticleEstimate.UnlimitedBatchesPerSecond(FastSpawnRate) > limited);
        Assert.Equal(1f / CycleSeconds, limited, 4);
    }

    [Fact]
    public void A_spawn_interval_longer_than_the_cycle_is_not_limited_by_it()
    {
        float limited = SphereParticleEstimate.LimitedBatchesPerSecond(SlowSpawnRate, CycleSeconds);

        Assert.Equal(SphereParticleEstimate.UnlimitedBatchesPerSecond(SlowSpawnRate), limited, 4);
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
        float unlimited = SphereParticleEstimate.UnlimitedBatchesPerSecond(spawnRate);
        float limited = SphereParticleEstimate.LimitedBatchesPerSecond(spawnRate, cycleSeconds);

        Assert.True(float.IsFinite(unlimited) && unlimited >= 0);
        Assert.True(float.IsFinite(limited) && limited >= 0);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-5f)]
    [InlineData(0f)]
    [InlineData(1e30f)]
    public void Mean_life_stays_within_a_particles_possible_lifespan(float plannedLife)
    {
        float mean = SphereSmokeParticles.MeanLifeLength(plannedLife);

        Assert.True(float.IsFinite(mean) && mean > 0 && mean <= SphereSmokeParticles.MaximumParticleSeconds);
    }

    [Fact]
    public void Each_parcel_adds_its_particles_to_the_estimate()
    {
        SphereParticlePlan plan = SphereSmokeParticles.PlanSpheres(DenseReplica());
        SphereParticleEstimate estimate = new SphereParticleEstimate(SlowSpawnRate, CycleSeconds);

        estimate.Add(plan);
        double single = estimate.LimitedAlive;
        estimate.Add(plan);

        Assert.True(single > 0);
        Assert.Equal(2 * single, estimate.LimitedAlive, 6);
    }

    private static SmokeParcelReplica DenseReplica() => new SmokeParcelReplica(
        0, 0, 0, 0, 0, 0, SmokeParcelLimits.MaximumAmount,
        SmokeThermodynamics.Energy(HotSmokeTemperature, SmokeParcelLimits.MaximumAmount), 1f, 0, 0, isOutside: true);
}
