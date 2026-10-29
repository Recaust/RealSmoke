using System;
using RealSmoke.Smoke.Simulation;
using RealSmoke.Smoke;

namespace RealSmoke;

public struct SmokeParcelAppearance
{
    public float Amount;
    public float Temperature;
    public float Buoyancy;
    public float PersistentMatter;
    public float SteamMatter;
    public float SteamEvaporationSeconds;
    public float TarShare;
}

public struct SphereParticlePlan
{
    public int Count;
    public float DriftSpread;
    public float SpawnSiteSpacing;
    public float StartRadius;
    public float PersistentDepth;
    public float SteamDepth;
    public float GrowthRate;
    public float LifeLength;
    public float SteamEvaporationSeconds;
    public float Buoyancy;
    public float VelocityX;
    public float VelocityY;
    public float VelocityZ;
    public float TarShare;
    public byte ContentLayer;
}

public static class SphereSmokeParticles
{
    public const int MaximumSpheresPerTick = 24;
    public const float MaximumSpeed = 0.9f;
    public const float InitialSpawnElapsed = 0.75f;
    public const float MaximumParticleSeconds = 8f;
    public const byte SootChannel = 75;
    public const byte TarRed = 162;
    public const byte TarGreen = 164;
    public const byte TarBlue = 180;
    public const byte SteamChannel = 215;
    public const float SourceLossFadeOutSeconds = 1.75f;
    public const float SourceLossFadeOutVarianceSeconds = 0.5f;
    public const float MinimumContentTint = 0.6f;
    public const float MaximumContentTint = 1.33f;

    private const float SpawnIntervalSeconds = 0.8f;
    private const float BaseDriftSpread = 0.3f;
    private const float DriftSpreadPerAmount = 0.006f;
    private const float RollReferenceTilt = 0.5f;
    private const float RollMultiplier = 0.5f;
    private const float RollMultiplierVariance = 0.1f;
    private const float Bounciness = 0.25f;
    private const float RadiusVarianceShare = 0.25f;
    private const float LifeVarianceShare = 0.25f;

    private const float SteamVisibleBelow = 200f;
    private const float SteamFullyCondensedAt = 60f;
    private const float TarExtinctionShare = 0.6f;

    private const float SteamEvaporationSeconds = 2.5f;
    private const float EvaporationNeutralTemperature = 10f;
    private const float EvaporationDoublingDegrees = 20f;
    private const float OutdoorEvaporationShare = 0.7f;
    private const float ShortestEvaporationSeconds = 0.1f;

    private const float ParcelRadiusPerCubeRootAmount = 0.1f;
    // Particles are placed across one and a half site spacings either side, so a full parcel reaches 0.6 blocks.
    private const float SpawnSiteSpacingPerParcelRadius = 1f;
    private const float ParticlesPerAmount = 0.1f;
    private const float PlumeWideningPerBlock = 0.6f;
    private const float MassExtinction = 0.105f;
    private const float FaintestParticleDepth = 0.3f;
    private const float ParcelRadiiPerBlockRisen = 0.65f;
    private const float StillAirParcelRadiiPerSecond = 0.25f;
    private const float IndoorGrowthShare = 0.7f;
    private const float SemiporousBuoyancyShare = 0.1f;

    private const float InvisibleDepth = 0.02f;
    private const float ShortestParticleSeconds = 4f;
    private const int LifeSearchSteps = 12;

    private const float IndoorDriftCap = 0.4f;
    private const float OutdoorDriftCap = 0.9f;
    private const float FullRiseSmokeTemperature = 300f;
    private const float BuoyancyAccelerationScale = 1f / 2200f;

    public static bool ShouldSpawn(ref float elapsed, float deltaTime, float thickness = 1f)
    {
        if (!float.IsFinite(deltaTime) || deltaTime <= 0
            || !float.IsFinite(thickness) || thickness <= 0) return false;
        float spawnInterval = SpawnIntervalFor(thickness);
        double accumulatedElapsed = (double)elapsed + deltaTime;
        if (accumulatedElapsed < spawnInterval)
        {
            elapsed = (float)accumulatedElapsed;
            return false;
        }

        // Carrying more than one interval would turn a long absence into a burst.
        elapsed = (float)Math.Min(accumulatedElapsed - spawnInterval, spawnInterval);
        return true;
    }

    public static float SpawnIntervalFor(float thickness) => SpawnIntervalSeconds / thickness;

    public static float MeanLifeLength(float plannedLife)
    {
        float meanVarianceShare = LifeVarianceShare / 2f;
        float mean = float.IsFinite(plannedLife) ? plannedLife * (1f - meanVarianceShare) : MaximumParticleSeconds;
        return Math.Clamp(mean, ShortestParticleSeconds, MaximumParticleSeconds);
    }

    public static bool ShouldSpawnEmbers(bool isSemiporous) => !isSemiporous;

    public static SphereParticlePlan PlanSpheres(in SmokeParcelReplica replica)
    {
        SmokeParcelAppearance appearance = Appear(replica);
        float buoyancy = replica.IsSemiporous ? appearance.Buoyancy * SemiporousBuoyancyShare : appearance.Buoyancy;
        Velocity(replica.VelocityX, replica.VelocityY, replica.VelocityZ, buoyancy, replica.EnvironmentTemperature,
            replica.IsOutside, 0f,
            out float velocityX, out float velocityY, out float velocityZ);
        float confinement = replica.IsOutside ? 1f : IndoorGrowthShare;

        float parcelRadius = ParcelRadius(appearance.Amount);
        float startRadius = StartRadius(parcelRadius,
            replica.SourceBlockHeight, replica.HighestBlockHeightReached, confinement);
        int count = SphereCountFor(appearance, startRadius);
        float persistentDepth = DepthPerSphere(appearance.PersistentMatter, count, startRadius);
        float steamDepth = DepthPerSphere(appearance.SteamMatter, count, startRadius);
        float growthRate = GrowthRateFor(parcelRadius, velocityY, replica.IsOutside);
        growthRate = GrowthForMinimumLife(persistentDepth, steamDepth, startRadius, growthRate,
            appearance.SteamEvaporationSeconds);

        return new SphereParticlePlan
        {
            Count = count,
            DriftSpread = BaseDriftSpread + DriftSpreadPerAmount * appearance.Amount,
            SpawnSiteSpacing = Math.Max(parcelRadius * SpawnSiteSpacingPerParcelRadius,
                (float)SphereSpawnSites.MinimumSiteSpacing),
            StartRadius = startRadius,
            PersistentDepth = persistentDepth,
            SteamDepth = steamDepth,
            GrowthRate = growthRate,
            LifeLength = LifeFromVisibility(persistentDepth, steamDepth, startRadius, growthRate,
                appearance.SteamEvaporationSeconds),
            SteamEvaporationSeconds = appearance.SteamEvaporationSeconds,
            Buoyancy = BuoyancyAcceleration(buoyancy),
            VelocityX = velocityX,
            VelocityY = velocityY,
            VelocityZ = velocityZ,
            TarShare = appearance.TarShare,
            ContentLayer = (byte)DominantNoiseLayer(
                appearance.PersistentMatter * (1f - appearance.TarShare),
                appearance.PersistentMatter * appearance.TarShare,
                appearance.SteamMatter)
        };
    }

    public static SmokeNoiseLayer DominantNoiseLayer(float sootMatter, float tarMatter, float steamMatter)
    {
        float soot = SphereParticleMotion.NonNegativeFinite(sootMatter);
        float tar = SphereParticleMotion.NonNegativeFinite(tarMatter);
        float steam = SphereParticleMotion.NonNegativeFinite(steamMatter);

        if (steam > soot && steam > tar) return SmokeNoiseLayer.Steam;
        if (tar > soot) return SmokeNoiseLayer.Tar;
        return SmokeNoiseLayer.Soot;
    }

    // A parcel's volume grows with its amount, so its radius grows with the cube root.
    public static float ParcelRadius(float amount) =>
        ParcelRadiusPerCubeRootAmount * MathF.Cbrt(SphereParticleMotion.NonNegativeFinite(amount));

    public static float GrowthRateFor(float parcelRadius, float velocityY, bool outside)
    {
        float usableVelocity = float.IsFinite(velocityY) ? velocityY : 0f;
        float confinement = outside ? 1f : IndoorGrowthShare;
        float parcelRadiiPerSecond = (StillAirParcelRadiiPerSecond
                                      + ParcelRadiiPerBlockRisen * Math.Abs(usableVelocity)) * confinement;
        return Math.Min(parcelRadiiPerSecond * SphereParticleMotion.NonNegativeFinite(parcelRadius), float.MaxValue);
    }

    public static SmokeParcelAppearance Appear(in SmokeParcelReplica replica)
    {
        float environment = float.IsFinite(replica.EnvironmentTemperature)
            ? replica.EnvironmentTemperature
            : EvaporationNeutralTemperature;
        float amount = Math.Min(SphereParticleMotion.NonNegativeFinite(replica.Amount), SmokeParcelLimits.MaximumAmount);
        float temperature = SmokeThermodynamics.Temperature(amount, replica.Energy, environment);
        if (!float.IsFinite(temperature)) temperature = environment;

        float soot = SphereParticleMotion.UnitShare(replica.CarbonContent);
        float tar = SphereParticleMotion.UnitShare(replica.UnburntContent) * TarExtinctionShare;
        float moisture = SphereParticleMotion.UnitShare(replica.MoistureContent);
        float condensed = CondensedShare(temperature);
        float steam = moisture * condensed;
        float visibleMatter = amount * (1f - moisture * (1f - condensed));
        float contentWeight = soot + tar + steam;
        float steamShare = contentWeight > 0f ? steam / contentWeight : 0f;
        float persistentShare = contentWeight > 0f ? 1f - steamShare : 0f;

        return new SmokeParcelAppearance
        {
            Amount = amount,
            Temperature = temperature,
            Buoyancy = FiniteOrZero(SmokeThermodynamics.Buoyancy(amount, replica.Energy, environment)),
            PersistentMatter = visibleMatter * persistentShare,
            SteamMatter = visibleMatter * steamShare,
            SteamEvaporationSeconds = EvaporationSeconds(environment, replica.IsOutside),
            TarShare = soot + tar > 0f ? tar / (soot + tar) : 0f
        };
    }

    public static SphereParticleSpawn CreateSpawn(in SphereParticlePlan plan, Random random)
    {
        float driftSpread = float.IsFinite(plan.DriftSpread) && plan.DriftSpread >= 0 ? plan.DriftSpread : BaseDriftSpread;
        float radius = Math.Clamp(Vary(plan.StartRadius, plan.StartRadius * RadiusVarianceShare, random.NextDouble()),
            SphereParticleMotion.SmallestVisibleRadius, SphereParticleMotion.MaximumRadius);
        float lifeLength = Math.Clamp(plan.LifeLength * (1f - LifeVarianceShare * (float)random.NextDouble()),
            ShortestParticleSeconds, MaximumParticleSeconds);
        float persistentDepth = SphereParticleMotion.ConservedDepth(
            plan.PersistentDepth, plan.StartRadius, radius);
        float steamDepth = SphereParticleMotion.ConservedDepth(plan.SteamDepth, plan.StartRadius, radius);
        float steamShareOfPale = SphereParticleMotion.SteamShareOfPale(
            persistentDepth, plan.TarShare, steamDepth);
        float paleShare = SphereParticleMotion.PaleShare(persistentDepth, plan.TarShare, steamDepth);
        byte soot = TintedChannel(SootChannel, ContentTint(random.NextDouble()));
        float tarTint = ContentTint(random.NextDouble());
        byte tarRed = TintedChannel(TarRed, tarTint);
        byte tarGreen = TintedChannel(TarGreen, tarTint);
        byte tarBlue = TintedChannel(TarBlue, tarTint);
        byte steam = TintedChannel(SteamChannel, ContentTint(random.NextDouble()));

        return new SphereParticleSpawn
        {
            VelocityX = plan.VelocityX + (float)(random.NextDouble() - 0.5) * driftSpread,
            VelocityY = plan.VelocityY + (float)(random.NextDouble() - 0.5) * driftSpread,
            VelocityZ = plan.VelocityZ + (float)(random.NextDouble() - 0.5) * driftSpread,
            RollAxisX = (float)(random.NextDouble() - 0.5) * RollReferenceTilt,
            RollAxisY = 1f,
            RollAxisZ = (float)(random.NextDouble() - 0.5) * RollReferenceTilt,
            RollMultiplier = Vary(RollMultiplier, RollMultiplierVariance, random.NextDouble()),
            Radius = radius,
            GrowthRate = plan.GrowthRate,
            PersistentDepth = persistentDepth,
            SteamDepth = steamDepth,
            SteamEvaporationSeconds = plan.SteamEvaporationSeconds,
            Buoyancy = plan.Buoyancy,
            Bounciness = Bounciness,
            LifeLength = lifeLength,
            SourceLossFadeOutSeconds = Vary(SourceLossFadeOutSeconds, SourceLossFadeOutVarianceSeconds, random.NextDouble()),
            ContentLayer = plan.ContentLayer,
            ColorRed = soot,
            ColorGreen = soot,
            ColorBlue = soot,
            HighlightRed = SphereParticleMotion.MixChannel(tarRed, steam, steamShareOfPale),
            HighlightGreen = SphereParticleMotion.MixChannel(tarGreen, steam, steamShareOfPale),
            HighlightBlue = SphereParticleMotion.MixChannel(tarBlue, steam, steamShareOfPale),
            HighlightShare = (byte)(paleShare * SphereParticleMotion.FullByte
                + SphereParticleMotion.RoundingOffset)
        };
    }

    public static float ContentTint(double roll)
    {
        double share = double.IsNaN(roll) ? 0.5 : Math.Clamp(roll, 0.0, 1.0);
        return MinimumContentTint + (MaximumContentTint - MinimumContentTint) * (float)share;
    }

    public static byte TintedChannel(byte channel, float tint)
    {
        float usableTint = float.IsFinite(tint) ? Math.Max(tint, 0f) : 1f;
        return (byte)Math.Clamp(channel * usableTint + SphereParticleMotion.RoundingOffset,
            0f, SphereParticleMotion.FullByte);
    }

    // Dividing the matter by count times cross-section is what keeps the depth along a line of sight
    // independent of how many particles share it out.
    public static float DepthPerSphere(float matter, int count, float radius)
    {
        if (count <= 0 || !(radius > 0f) || !float.IsFinite(radius)) return 0f;
        return MassExtinction * SphereParticleMotion.NonNegativeFinite(matter) / (count * radius * radius);
    }

    // The depth only ever falls, as the particle spreads and its steam evaporates, so the moment it passes
    // out of sight can be bisected once per parcel instead of checked on every tick of every particle.
    public static float LifeFromVisibility(float persistentDepth, float steamDepth, float startRadius,
        float growthRate, float steamEvaporationSeconds)
    {
        if (DepthAfter(MaximumParticleSeconds, persistentDepth, steamDepth, startRadius, growthRate,
                steamEvaporationSeconds) >= InvisibleDepth) return MaximumParticleSeconds;

        float visibleUntil = 0f;
        float invisibleFrom = MaximumParticleSeconds;
        for (int step = 0; step < LifeSearchSteps; step++)
        {
            float middle = (visibleUntil + invisibleFrom) / 2f;
            if (DepthAfter(middle, persistentDepth, steamDepth, startRadius, growthRate, steamEvaporationSeconds)
                >= InvisibleDepth) visibleUntil = middle;
            else invisibleFrom = middle;
        }

        return Math.Max(invisibleFrom, ShortestParticleSeconds);
    }

    public static float GrowthForMinimumLife(float persistentDepth, float steamDepth, float startRadius,
        float growthRate, float steamEvaporationSeconds)
    {
        if (!(growthRate > 0f) || !float.IsFinite(growthRate)) return 0f;
        if (!(startRadius > 0f) || !float.IsFinite(startRadius)) return 0f;
        if (!float.IsFinite(persistentDepth) || !float.IsFinite(steamDepth)
            || !float.IsFinite(steamEvaporationSeconds)) return 0f;

        if (DepthAfter(ShortestParticleSeconds, persistentDepth, steamDepth, startRadius, growthRate,
                steamEvaporationSeconds) >= InvisibleDepth) return growthRate;

        if (DepthAfter(ShortestParticleSeconds, persistentDepth, steamDepth, startRadius, 0f,
                steamEvaporationSeconds) < InvisibleDepth) return 0f;

        float visibleGrowth = 0f;
        float invisibleGrowth = growthRate;
        for (int step = 0; step < LifeSearchSteps; step++)
        {
            float middle = (visibleGrowth + invisibleGrowth) / 2f;
            if (DepthAfter(ShortestParticleSeconds, persistentDepth, steamDepth, startRadius, middle,
                    steamEvaporationSeconds) >= InvisibleDepth)
                visibleGrowth = middle;
            else
                invisibleGrowth = middle;
        }

        return visibleGrowth;
    }

    private static float DepthAfter(float seconds, float persistentDepth, float steamDepth, float startRadius,
        float growthRate, float steamEvaporationSeconds)
    {
        float radius = SphereParticleMotion.RadiusAt(startRadius, growthRate, seconds);
        float remainingSteam = SphereParticleMotion.NonNegativeFinite(steamDepth)
                               * SphereParticleMotion.SteamRemaining(seconds, steamEvaporationSeconds);
        return SphereParticleMotion.OpticalDepth(persistentDepth, remainingSteam, startRadius, radius);
    }

    private static float StartRadius(float parcelRadius, float sourceHeight, int highestHeight, float confinement)
    {
        float climb = float.IsFinite(sourceHeight) ? Math.Max(highestHeight - sourceHeight, 0f) : 0f;
        return SphereParticleMotion.ClampedRadius(parcelRadius * (1f + PlumeWideningPerBlock * climb * confinement));
    }

    // Count follows from the amount, then drops wherever that would share the matter out so thinly
    // that each particle is too faint to earn its place in the pool.
    private static int SphereCountFor(in SmokeParcelAppearance appearance, float startRadius)
    {
        float matter = appearance.PersistentMatter + appearance.SteamMatter;
        float byAmount = MathF.Round(appearance.Amount * ParticlesPerAmount);
        float byVisibility = MathF.Floor(DepthPerSphere(matter, 1, startRadius) / FaintestParticleDepth);
        float wanted = Math.Min(byAmount, byVisibility);

        return float.IsFinite(wanted) ? (int)Math.Clamp(wanted, 1f, MaximumSpheresPerTick) : 1;
    }

    private static float CondensedShare(float temperature)
    {
        float condensing = Math.Clamp(
            (SteamVisibleBelow - temperature) / (SteamVisibleBelow - SteamFullyCondensedAt), 0f, 1f);
        return condensing * condensing * (3f - 2f * condensing);
    }

    private static float EvaporationSeconds(float environment, bool outside)
    {
        float warmth = Math.Max(environment - EvaporationNeutralTemperature, 0f) / EvaporationDoublingDegrees;
        float seconds = SteamEvaporationSeconds / (1f + warmth) * (outside ? OutdoorEvaporationShare : 1f);
        return float.IsFinite(seconds) ? Math.Max(seconds, ShortestEvaporationSeconds) : ShortestEvaporationSeconds;
    }

    private static float FiniteOrZero(float value) => float.IsFinite(value) ? value : 0f;

    public static float Vary(float baseValue, float variance, double roll)
    {
        if (!float.IsFinite(baseValue)) return 0f;
        if (!float.IsFinite(variance) || double.IsNaN(roll)) return baseValue;

        float offset = variance * (float)(Math.Clamp(roll, 0, 1) * 2 - 1);
        return Math.Max(baseValue + offset, 0f);
    }

    public static void Velocity(double motionX, double motionY, double motionZ, float buoyancy,
        float environmentTemperature, bool outside, float spread,
        out float velocityX, out float velocityY, out float velocityZ)
    {
        float driftCap = outside ? OutdoorDriftCap : IndoorDriftCap;
        float clampedSpread = float.IsFinite(spread) ? spread : 0f;

        velocityX = Drift(motionX, driftCap) + clampedSpread;
        velocityY = StrongerAlongBuoyancy(Drift(motionY, MaximumSpeed), Rise(buoyancy, environmentTemperature));
        velocityZ = Drift(motionZ, driftCap) + clampedSpread;
    }

    public static float BuoyancyAcceleration(float buoyancy)
    {
        return float.IsFinite(buoyancy) ? buoyancy * BuoyancyAccelerationScale : 0;
    }

    private static float Drift(double component, float cap)
    {
        if (double.IsNaN(component)) return 0f;
        return (float)Math.Clamp(component, -cap, cap);
    }

    private static float Rise(float buoyancy, float environmentTemperature)
    {
        if (!float.IsFinite(buoyancy)) return 0f;

        float fullRiseBuoyancy = (FullRiseSmokeTemperature - environmentTemperature) / SmokeThermodynamics.Density;
        if (!(fullRiseBuoyancy > 0f)) return Math.Sign(buoyancy) * MaximumSpeed;
        return Math.Clamp(MaximumSpeed * buoyancy / fullRiseBuoyancy, -MaximumSpeed, MaximumSpeed);
    }

    // The parcel's own velocity already carries its buoyancy, so adding the rise on top would count it
    // twice and pin every vent to the cap; the particle takes whichever is further along the rise.
    private static float StrongerAlongBuoyancy(float drift, float rise)
    {
        if (rise == 0f) return drift;
        return rise > 0f ? Math.Max(drift, rise) : Math.Min(drift, rise);
    }
}
