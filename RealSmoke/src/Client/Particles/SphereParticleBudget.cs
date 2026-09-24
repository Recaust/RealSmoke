using System;

namespace RealSmoke;

public static class SphereParticleBudget
{
    public const string ParticleLevelSetting = "particleLevel";
    public const int FullParticleLevel = 100;
    public const int DefaultMaximumPoolSize = 10000;

    public static int PoolSizeFor(int particleLevelPercent, int maximumPoolSize)
    {
        if (maximumPoolSize <= 0) return 0;

        int clampedPercent = Math.Clamp(particleLevelPercent, 0, FullParticleLevel);
        return (int)((long)maximumPoolSize * clampedPercent / FullParticleLevel);
    }
}
