using System;
using RealSmoke.Smoke.Simulation;
using RealSmoke.Smoke;

namespace RealSmoke;

// What a parcel's smoke looks like before any shape is chosen for it, so a particle of another shape
// can take the same matter and color and only size itself differently.
public struct SmokeParcelAppearance
{
    public float Temperature;
    public float Buoyancy;
    public float Volume;
    public float PersistentMatter;
    public float SteamMatter;
    public float SteamEvaporationSeconds;
    public float TarShare;
}

public struct SpherePuffPlan
{
    public int Count;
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
}

public static class SphereSmokeParticles
{
    public const int MaximumSpheresPerTick = 24;
    public const float MaximumSpeed = 0.9f;
    public const float InitialSpawnElapsed = 0.75f;
    public const float MaximumPuffSeconds = 8f;
    public const byte SootChannel = 75;
    public const byte TarRed = 162;
    public const byte TarGreen = 164;
    public const byte TarBlue = 170;
    public const byte SteamChannel = 215;

    private const float SpawnIntervalSeconds = 0.8f;
    private const float DriftSpread = 0.12f;
    private const float RollReferenceTilt = 0.5f;
    private const float MinimumRollMultiplier = 0.5f;
    private const float RollMultiplier = 1f;
    private const float Bounciness = 0.25f;
    private const float RadiusVarianceShare = 0.25f;
    // Only ever shortens a life, because the planned one is already when the puff turns invisible.
    private const float LifeVarianceShare = 0.25f;

    private const float SteamVisibleBelow = 100f;
    private const float SteamFullyCondensedAt = 60f;
    private const float SmallestAbsoluteTemperature = 1f;
    private const float TarExtinctionShare = 0.6f;

    private const float SteamEvaporationSeconds = 2.5f;
    private const float EvaporationNeutralTemperature = 10f;
    private const float EvaporationDoublingDegrees = 20f;
    private const float OutdoorEvaporationShare = 0.7f;
    private const float ShortestEvaporationSeconds = 0.1f;

    // Morton, Taylor and Turner's buoyant plume widens by about 0.12 of its height.
    private const float PlumeSpreadPerBlock = 0.12f;
    private const float SourceRadius = 0.4f;
    private const float PuffFillShare = 1f;
    private const float MassExtinction = 0.14f;
    private const float FaintestPuffDepth = 0.3f;
    private const float EntrainmentPerBlockRisen = 0.3f;
    private const float StillAirGrowth = 0.04f;
    private const float IndoorGrowthShare = 0.7f;
    private const float SemiporousBuoyancyShare = 0.1f;

    private const float InvisibleDepth = 0.02f;
    private const float ShortestPuffSeconds = 1f;
    private const int LifeSearchSteps = 12;

    private const float IndoorDriftCap = 0.4f;
    private const float OutdoorDriftCap = 0.9f;
    private const float FullRiseSmokeTemperature = 300f;
    private const float BuoyancyAccelerationScale = 1f / 2200f;

    public static bool ShouldSpawn(ref float elapsed, float deltaTime)
    {
        if (!float.IsFinite(deltaTime) || deltaTime <= 0) return false;
        elapsed = Math.Min(elapsed + deltaTime, SpawnIntervalSeconds);
        if (elapsed < SpawnIntervalSeconds) return false;
        elapsed -= SpawnIntervalSeconds;
        return true;
    }

    public static bool ShouldSpawnEmbers(bool isSemiporous) => !isSemiporous;

    public static SpherePuffPlan PlanSpheres(in SmokeParcelReplica replica, float thickness)
    {
        SmokeParcelAppearance appearance = Appear(replica, thickness);
        float buoyancy = replica.IsSemiporous ? appearance.Buoyancy * SemiporousBuoyancyShare : appearance.Buoyancy;
        Velocity(replica.VelocityX, replica.VelocityY, replica.VelocityZ, buoyancy, replica.EnvironmentTemperature,
            replica.IsOutside, 0f,
            out float velocityX, out float velocityY, out float velocityZ);
        float confinement = replica.IsOutside ? 1f : IndoorGrowthShare;

        float plumeRadius = PlumeRadius(replica.SourceBlockHeight, replica.HighestBlockHeightReached, confinement);
        float startRadius = WispRadius(appearance, plumeRadius);
        int count = SphereCountFor(appearance, plumeRadius, startRadius);
        float persistentDepth = DepthPerSphere(appearance.PersistentMatter, count, startRadius);
        float steamDepth = DepthPerSphere(appearance.SteamMatter, count, startRadius);
        float growthRate = (StillAirGrowth + EntrainmentPerBlockRisen * Math.Abs(velocityY)) * confinement;

        return new SpherePuffPlan
        {
            Count = count,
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
            TarShare = appearance.TarShare
        };
    }

    public static SmokeParcelAppearance Appear(in SmokeParcelReplica replica, float thickness)
    {
        float environment = float.IsFinite(replica.EnvironmentTemperature)
            ? replica.EnvironmentTemperature
            : EvaporationNeutralTemperature;
        float amount = Math.Min(SphereParticleMotion.NonNegativeFinite(replica.Amount), SmokeParcelLimits.MaximumAmount);
        float temperature = SmokeThermodynamics.Temperature(amount, replica.Energy, environment);
        if (!float.IsFinite(temperature)) temperature = environment;

        float soot = SphereParticleMotion.UnitShare(replica.CarbonContent);
        float tar = SphereParticleMotion.UnitShare(replica.UnburntContent) * TarExtinctionShare;
        float steam = SphereParticleMotion.UnitShare(replica.MoistureContent) * CondensedShare(temperature);
        float matterScale = SphereParticleMotion.NonNegativeFinite(thickness) * amount;

        return new SmokeParcelAppearance
        {
            Temperature = temperature,
            Buoyancy = FiniteOrZero(SmokeThermodynamics.Buoyancy(amount, replica.Energy, environment)),
            Volume = amount * SmokeParcelLimits.VolumePerAmount * AbsoluteTemperature(temperature) / AbsoluteTemperature(environment),
            PersistentMatter = Math.Min(matterScale * (soot + tar), float.MaxValue),
            SteamMatter = Math.Min(matterScale * steam, float.MaxValue),
            SteamEvaporationSeconds = EvaporationSeconds(environment, replica.IsOutside),
            TarShare = soot + tar > 0f ? tar / (soot + tar) : 0f
        };
    }

    public static SphereParticleSpawn CreateSpawn(in SpherePuffPlan plan, Random random)
    {
        float radius = Math.Clamp(Vary(plan.StartRadius, plan.StartRadius * RadiusVarianceShare, random.NextDouble()),
            SphereParticleMotion.SmallestVisibleRadius, SphereParticleMotion.MaximumRadius);
        float lifeLength = Math.Clamp(plan.LifeLength * (1f - LifeVarianceShare * (float)random.NextDouble()),
            ShortestPuffSeconds, MaximumPuffSeconds);
        float spread = (float)(random.NextDouble() - 0.5) * DriftSpread;

        return new SphereParticleSpawn
        {
            VelocityX = plan.VelocityX + spread,
            VelocityY = plan.VelocityY,
            VelocityZ = plan.VelocityZ + spread,
            RollAxisX = (float)(random.NextDouble() - 0.5) * RollReferenceTilt,
            RollAxisY = 1f,
            RollAxisZ = (float)(random.NextDouble() - 0.5) * RollReferenceTilt,
            RollMultiplier = RollMultiplier * (MinimumRollMultiplier + (float)random.NextDouble()),
            Radius = radius,
            GrowthRate = plan.GrowthRate,
            PersistentDepth = SphereParticleMotion.ConservedDepth(plan.PersistentDepth, plan.StartRadius, radius),
            SteamDepth = SphereParticleMotion.ConservedDepth(plan.SteamDepth, plan.StartRadius, radius),
            SteamEvaporationSeconds = plan.SteamEvaporationSeconds,
            Buoyancy = plan.Buoyancy,
            Bounciness = Bounciness,
            LifeLength = lifeLength,
            TarShare = plan.TarShare,
            ColorRed = SootChannel,
            ColorGreen = SootChannel,
            ColorBlue = SootChannel
        };
    }

    // Dividing the matter by count times cross-section is what keeps the depth along a line of sight
    // independent of how many puffs share it out.
    public static float DepthPerSphere(float matter, int count, float radius)
    {
        if (count <= 0 || !(radius > 0f) || !float.IsFinite(radius)) return 0f;
        return MassExtinction * SphereParticleMotion.NonNegativeFinite(matter) / (count * radius * radius);
    }

    // The depth only ever falls, as the puff spreads and its steam evaporates, so the moment it passes
    // out of sight can be bisected once per parcel instead of checked on every tick of every puff.
    public static float LifeFromVisibility(float persistentDepth, float steamDepth, float startRadius,
        float growthRate, float steamEvaporationSeconds)
    {
        if (DepthAfter(MaximumPuffSeconds, persistentDepth, steamDepth, startRadius, growthRate,
                steamEvaporationSeconds) >= InvisibleDepth) return MaximumPuffSeconds;

        float visibleUntil = 0f;
        float invisibleFrom = MaximumPuffSeconds;
        for (int step = 0; step < LifeSearchSteps; step++)
        {
            float middle = (visibleUntil + invisibleFrom) / 2f;
            if (DepthAfter(middle, persistentDepth, steamDepth, startRadius, growthRate, steamEvaporationSeconds)
                >= InvisibleDepth) visibleUntil = middle;
            else invisibleFrom = middle;
        }

        return Math.Max(invisibleFrom, ShortestPuffSeconds);
    }

    private static float DepthAfter(float seconds, float persistentDepth, float steamDepth, float startRadius,
        float growthRate, float steamEvaporationSeconds)
    {
        float radius = SphereParticleMotion.RadiusAt(startRadius, growthRate, seconds);
        float remainingSteam = SphereParticleMotion.NonNegativeFinite(steamDepth)
                               * SphereParticleMotion.SteamRemaining(seconds, steamEvaporationSeconds);
        return SphereParticleMotion.OpticalDepth(persistentDepth, remainingSteam, startRadius, radius);
    }

    private static float PlumeRadius(float sourceHeight, int highestHeight, float confinement)
    {
        float climb = float.IsFinite(sourceHeight) ? Math.Max(highestHeight - sourceHeight, 0f) : 0f;
        return Math.Clamp(SourceRadius + PlumeSpreadPerBlock * climb * confinement,
            SphereParticleMotion.SmallestVisibleRadius, SphereParticleMotion.MaximumRadius);
    }

    // Smoke too thin to fill a plume-wide puff visibly is drawn as one smaller wisp carrying the
    // same matter, which is how a thin plume looks, rather than as nothing.
    private static float WispRadius(in SmokeParcelAppearance appearance, float plumeRadius)
    {
        float plumeDepth = DepthPerSphere(appearance.PersistentMatter + appearance.SteamMatter, 1, plumeRadius);
        if (!(plumeDepth < FaintestPuffDepth)) return plumeRadius;

        return Math.Clamp(plumeRadius * MathF.Sqrt(plumeDepth / FaintestPuffDepth),
            SphereParticleMotion.SmallestVisibleRadius, plumeRadius);
    }

    // Count follows from volume and size, then drops wherever that would share the matter out so
    // thinly that each puff is too faint to earn its place in the pool.
    private static int SphereCountFor(in SmokeParcelAppearance appearance, float plumeRadius, float startRadius)
    {
        float matter = appearance.PersistentMatter + appearance.SteamMatter;
        if (!(DepthPerSphere(matter, 1, plumeRadius) >= InvisibleDepth)) return 0;

        float sphereVolume = 4f / 3f * MathF.PI * startRadius * startRadius * startRadius;
        float byVolume = MathF.Round(PuffFillShare * appearance.Volume / sphereVolume);
        float byVisibility = MathF.Floor(DepthPerSphere(matter, 1, startRadius) / FaintestPuffDepth);
        float wanted = Math.Min(byVolume, byVisibility);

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

    private static float AbsoluteTemperature(float celsius)
    {
        float absolute = celsius + SmokeThermodynamics.KelvinOffset;
        return float.IsFinite(absolute) ? Math.Max(absolute, SmallestAbsoluteTemperature) : SmallestAbsoluteTemperature;
    }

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
    // twice and pin every vent to the cap; the puff takes whichever is further along the rise.
    private static float StrongerAlongBuoyancy(float drift, float rise)
    {
        if (rise == 0f) return drift;
        return rise > 0f ? Math.Max(drift, rise) : Math.Min(drift, rise);
    }
}
