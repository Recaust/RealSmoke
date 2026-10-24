using System;

namespace RealSmoke;

public static class SphereParticleBudget
{
    public const string ParticleLevelSetting = "particleLevel";
    public const int FullParticleLevel = 100;
    public const int DefaultMaximumPoolSize = 60000;
    // Short of the whole pool, so a spike in demand does not fill it.
    public const double SharedPoolFraction = 0.9;

    public static float ShareOfDemand(int poolLimit, double demandedAlive)
    {
        if (double.IsNaN(demandedAlive) || demandedAlive <= 0) return 1f;
        if (poolLimit <= 0) return 0f;
        return (float)Math.Min(1.0, poolLimit * SharedPoolFraction / demandedAlive);
    }

    public static bool HasQueueRoomFor(int queuedCount, int particleCount, int queueLimit) =>
        (long)queuedCount + particleCount <= queueLimit;

    public static int PoolSizeFor(int particleLevelPercent, int maximumPoolSize)
    {
        if (maximumPoolSize <= 0) return 0;

        int clampedPercent = Math.Clamp(particleLevelPercent, 0, FullParticleLevel);
        return (int)((long)maximumPoolSize * clampedPercent / FullParticleLevel);
    }
}
