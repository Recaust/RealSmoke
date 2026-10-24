using System;

namespace RealSmoke;

/// <summary>
/// A steady-state estimate of how many particles the visible parcels keep alive: each parcel holds
/// particles per batch × batches per second × mean particle life. Particles that die early with their parcel
/// are not modeled.
/// </summary>
public sealed class SphereParticleEstimate
{
    private readonly float limitedBatchesPerSecond;

    public double LimitedAlive { get; private set; }

    public SphereParticleEstimate(float spawnRate, float cycleSeconds)
    {
        limitedBatchesPerSecond = LimitedBatchesPerSecond(spawnRate, cycleSeconds);
    }

    public static float UnlimitedBatchesPerSecond(float spawnRate)
    {
        if (!float.IsFinite(spawnRate) || spawnRate <= 0) return 0f;
        return 1f / SphereSmokeParticles.SpawnIntervalFor(spawnRate);
    }

    // The spawner visits each parcel once per cycle and ShouldSpawn fires at most once per visit,
    // so a spawn interval shorter than the cycle is rounded up to the cycle.
    public static float LimitedBatchesPerSecond(float spawnRate, float cycleSeconds)
    {
        float unlimited = UnlimitedBatchesPerSecond(spawnRate);
        if (!float.IsFinite(cycleSeconds) || cycleSeconds <= 0) return unlimited;
        return Math.Min(unlimited, 1f / cycleSeconds);
    }

    public void Add(in SphereParticlePlan plan)
    {
        LimitedAlive += plan.Count * limitedBatchesPerSecond * SphereSmokeParticles.MeanLifeLength(plan.LifeLength);
    }
}
