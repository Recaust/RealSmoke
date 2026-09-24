using System;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;
using RealSmoke.Smoke;

namespace RealSmoke;

public enum SphereSmokeFlavour
{
    Steam,
    Carbon,
    Unburnt
}

public struct SmokeSphereAppearance
{
    public float Hue;
    public float Saturation;
    public float Brightness;
    public float PeakOpacity;
    public float Radius;
    public float RadiusVariance;
    public float GrowthRate;
    public float LifeLength;
    public float LifeVariance;
    public float RollMultiplier;
    public float Bounciness;

    public void ToRgb(out byte red, out byte green, out byte blue)
    {
        int packed = ColorUtil.HsvToRgb(ByteChannel(Hue), ByteChannel(Saturation), ByteChannel(Brightness));

        red = (byte)(packed & 0xFF);
        green = (byte)(packed >> 8 & 0xFF);
        blue = (byte)(packed >> 16 & 0xFF);
    }

    private static int ByteChannel(float channel)
    {
        return float.IsFinite(channel) ? (int)Math.Clamp(channel, 0f, 255f) : 0;
    }
}

public static class SphereSmokeParticles
{
    public const int MaximumSpheresPerTick = 24;
    public const float MaximumSpeed = 0.7f;
    public const float InitialSpawnElapsed = 0.75f;

    private const float SpawnIntervalSeconds = 0.8f;
    private const float SpawnSpread = 0.4f;
    private const int SpawnPositionAttempts = 8;
    private const float DriftSpread = 0.12f;
    private const float RollReferenceTilt = 0.5f;
    private const float MinimumRollMultiplier = 0.5f;
    private const float OpacityVarianceDivisor = 6f;
    private const float SizeTemperatureOffset = 300f;
    private const float SizeNumerator = 5000f;
    private const float MinimumSizeModifier = 0.25f;
    private const float MaximumSizeModifier = 0.5f;
    private const float HeightGrowthScale = 16f;
    private const float MaximumHeightGrowth = 1.75f;
    private const float IndoorGrowthShare = 0.7f;
    private const float SemiporousBuoyancyShare = 0.1f;
    private const float SemiporousGrowthAddition = 0.45f;
    private const float MaximumSemiporousGrowth = 0.8f;

    private const float SteamBrightness = 215f;
    private const float SteamCondensingTemperature = 250f;
    private const float SteamOpacityFloor = 125f;
    private const float SteamOpacityCeiling = 200f;
    private const float SteamOpacityBase = 165f;
    private const float SteamCondensationRate = 3f;

    private const float CarbonBrightnessCeiling = 175f;
    private const float CarbonContentDarkeningSpan = 3f;
    private const float CarbonOpacityFloor = 165f;
    private const float CarbonOpacityPerContent = 90f;

    private const float UnburntBrightness = 170f;
    private const float UnburntOpacity = 225f;

    private const float SteamLifeSeconds = 6.6f;
    private const float CarbonLifeSeconds = 4.8f;
    private const float UnburntLifeSeconds = 6f;

    private const float SteamGrowth = 2.5f;
    private const float CarbonGrowth = 0.6f;
    private const float UnburntGrowth = 2f;

    private const float SteamStartRadius = 0.1f;
    private const float CarbonStartRadius = 0.25f;
    private const float UnburntStartRadius = 0.01f;

    private const float UnburntHue = 158f;
    private const float UnburntSaturation = 12f;

    private const float RadiusVarianceShare = 0.25f;
    private const float LifeVarianceShare = 0.25f;

    private const float SteamBounciness = 0.2f;
    private const float CarbonBounciness = 0.3f;

    private const float RollPerFlavourScale = 1.4f;
    private const float IndoorDriftCap = 0.2f;
    private const float OutdoorDriftCap = 0.6f;
    private const float BuoyancyToRise = 1f / 100f;
    private const float BuoyancyAccelerationScale = 1f / 2200f;
    private const float SpheresPerUnitOfSmoke = 0.18f;
    private const float ThicknessScale = 0.25f;

    public static bool ShouldSpawn(ref float elapsed, float deltaTime)
    {
        if (!float.IsFinite(deltaTime) || deltaTime <= 0) return false;
        elapsed = Math.Min(elapsed + deltaTime, SpawnIntervalSeconds);
        if (elapsed < SpawnIntervalSeconds) return false;
        elapsed -= SpawnIntervalSeconds;
        return true;
    }

    public static bool ShouldSpawnEmbers(bool isSemiporous) => !isSemiporous;

    public static bool TryFindSpawnPosition(Vec3d parcelPosition, Vec3d proposedPosition, Random random,
        Func<Vec3d, bool> isClear, out Vec3d spawnPosition)
    {
        if (isClear(proposedPosition))
        {
            spawnPosition = proposedPosition;
            return true;
        }

        if (isClear(parcelPosition))
        {
            spawnPosition = parcelPosition;
            return true;
        }

        for (int attempt = 0; attempt < SpawnPositionAttempts; attempt++)
        {
            Vec3d candidate = new Vec3d(
                parcelPosition.X + (random.NextDouble() - 0.5) * SpawnSpread,
                parcelPosition.Y + (random.NextDouble() - 0.5) * SpawnSpread,
                parcelPosition.Z + (random.NextDouble() - 0.5) * SpawnSpread);
            if (!isClear(candidate)) continue;
            spawnPosition = candidate;
            return true;
        }

        spawnPosition = null;
        return false;
    }

    public static SphereParticleSpawn CreateSpawn(SmokeParcelReplica replica, Random random)
    {
        float temperature = SmokeThermodynamics.Temperature(replica.Amount, replica.Energy, replica.EnvironmentTemperature);
        float buoyancy = SmokeThermodynamics.Buoyancy(replica.Amount, replica.Energy, replica.EnvironmentTemperature);
        float sizeModifier = Math.Clamp(
            SizeNumerator / Math.Max(SizeTemperatureOffset + temperature, 1f)
            * MathF.Sqrt(Math.Max(replica.Amount, 0f)) / SmokeParcelLimits.MaximumAmount,
            MinimumSizeModifier, MaximumSizeModifier);
        float growthModifier = 0.5f + Math.Clamp(
            (replica.HighestBlockHeightReached - 1 - replica.SourceBlockHeight) / HeightGrowthScale,
            0f, MaximumHeightGrowth);
        if (!replica.IsOutside) growthModifier *= IndoorGrowthShare;
        if (replica.IsSemiporous)
        {
            buoyancy *= SemiporousBuoyancyShare;
            growthModifier = Math.Min(growthModifier + SemiporousGrowthAddition, MaximumSemiporousGrowth);
        }

        SphereSmokeFlavour flavour = PickFlavour(
            replica.MoistureContent, replica.CarbonContent, replica.UnburntContent, random.NextDouble());
        SmokeSphereAppearance appearance = Describe(
            flavour, replica.CarbonContent, temperature, sizeModifier, growthModifier);
        appearance.ToRgb(out byte red, out byte green, out byte blue);
        float spread = (float)(random.NextDouble() - 0.5) * DriftSpread;

        return new SphereParticleSpawn
        {
            Position = new Vec3d(
                replica.PositionX + (random.NextDouble() - 0.5) * SpawnSpread,
                replica.PositionY + (random.NextDouble() - 0.5) * SpawnSpread,
                replica.PositionZ + (random.NextDouble() - 0.5) * SpawnSpread),
            Velocity = Velocity(replica.VelocityX, replica.VelocityY, replica.VelocityZ,
                buoyancy, replica.IsOutside, spread),
            RollReferenceAxis = new Vec3f(
                (float)(random.NextDouble() - 0.5) * RollReferenceTilt,
                1f,
                (float)(random.NextDouble() - 0.5) * RollReferenceTilt),
            RollMultiplier = appearance.RollMultiplier * (MinimumRollMultiplier + (float)random.NextDouble()),
            Radius = Vary(appearance.Radius, appearance.RadiusVariance, random.NextDouble()),
            GrowthRate = appearance.GrowthRate,
            PeakOpacity = Vary(appearance.PeakOpacity,
                appearance.PeakOpacity / OpacityVarianceDivisor, random.NextDouble()),
            Buoyancy = BuoyancyAcceleration(buoyancy),
            Bounciness = appearance.Bounciness,
            LifeLength = Vary(appearance.LifeLength, appearance.LifeVariance, random.NextDouble()),
            ColorRed = red,
            ColorGreen = green,
            ColorBlue = blue
        };
    }

    public static SphereSmokeFlavour PickFlavour(float moisture, float carbon, float unburnt, double roll)
    {
        float steamShare = Math.Max(moisture, 0f);
        float carbonShare = Math.Max(carbon, 0f);
        float unburntShare = Math.Max(unburnt, 0f);
        float total = steamShare + carbonShare + unburntShare;

        if (total <= 0 || !float.IsFinite(total)) return SphereSmokeFlavour.Carbon;

        double clampedRoll = double.IsNaN(roll) ? 0 : Math.Clamp(roll, 0, 1);
        double picked = clampedRoll * total;

        if (picked < steamShare) return SphereSmokeFlavour.Steam;
        if (picked < steamShare + carbonShare) return SphereSmokeFlavour.Carbon;
        return SphereSmokeFlavour.Unburnt;
    }

    public static SmokeSphereAppearance Describe(
        SphereSmokeFlavour flavour,
        float carbonContent,
        float temperature,
        float sizeModifier,
        float sizeEvolveModifier)
    {
        float clampedCarbonContent = float.IsFinite(carbonContent) ? Math.Clamp(carbonContent, 0f, 1f) : 0f;
        float clampedTemperature = float.IsFinite(temperature) ? temperature : 0f;
        float size = float.IsFinite(sizeModifier) ? Math.Max(sizeModifier, 0f) : 0f;
        float evolve = float.IsFinite(sizeEvolveModifier) ? Math.Max(sizeEvolveModifier, 0f) : 0f;

        return flavour switch
        {
            SphereSmokeFlavour.Steam => new SmokeSphereAppearance
            {
                Brightness = SteamBrightness,
                PeakOpacity = Math.Clamp(
                    SteamOpacityBase + (SteamCondensingTemperature - clampedTemperature) / SteamCondensationRate,
                    SteamOpacityFloor, SteamOpacityCeiling),
                Radius = SteamStartRadius + size,
                RadiusVariance = (SteamStartRadius + size) * RadiusVarianceShare,
                GrowthRate = SteamGrowth * evolve,
                LifeLength = SteamLifeSeconds,
                LifeVariance = SteamLifeSeconds * LifeVarianceShare,
                RollMultiplier = RollPerFlavourScale,
                Bounciness = SteamBounciness
            },
            SphereSmokeFlavour.Carbon => new SmokeSphereAppearance
            {
                Brightness = CarbonBrightnessCeiling
                             / Math.Clamp(CarbonContentDarkeningSpan * clampedCarbonContent, 1f, CarbonContentDarkeningSpan),
                PeakOpacity = Math.Clamp(CarbonOpacityFloor + CarbonOpacityPerContent * clampedCarbonContent,
                    CarbonOpacityFloor, SphereParticleMotion.MaximumOpacity),
                Radius = CarbonStartRadius + size,
                RadiusVariance = (CarbonStartRadius + size) * RadiusVarianceShare,
                GrowthRate = CarbonGrowth * evolve,
                LifeLength = CarbonLifeSeconds,
                LifeVariance = CarbonLifeSeconds * LifeVarianceShare,
                RollMultiplier = RollPerFlavourScale * 0.5f,
                Bounciness = CarbonBounciness
            },
            _ => new SmokeSphereAppearance
            {
                Hue = UnburntHue,
                Saturation = UnburntSaturation,
                Brightness = UnburntBrightness,
                PeakOpacity = UnburntOpacity,
                Radius = UnburntStartRadius + size,
                RadiusVariance = (UnburntStartRadius + size) * RadiusVarianceShare,
                GrowthRate = UnburntGrowth * evolve,
                LifeLength = UnburntLifeSeconds,
                LifeVariance = UnburntLifeSeconds * LifeVarianceShare,
                RollMultiplier = RollPerFlavourScale * 0.75f,
                Bounciness = SteamBounciness
            }
        };
    }

    public static int SphereCount(float quantity, float thickness)
    {
        if (!float.IsFinite(quantity) || !float.IsFinite(thickness)) return 0;

        float wanted = Math.Max(quantity, 0f) * SpheresPerUnitOfSmoke
                       * Math.Max(thickness, 0f) * ThicknessScale;

        return (int)Math.Clamp(wanted, 0f, MaximumSpheresPerTick);
    }

    public static float Vary(float baseValue, float variance, double roll)
    {
        if (!float.IsFinite(baseValue)) return 0f;
        if (!float.IsFinite(variance) || double.IsNaN(roll)) return baseValue;

        float offset = variance * (float)(Math.Clamp(roll, 0, 1) * 2 - 1);
        return Math.Max(baseValue + offset, 0f);
    }

    public static Vec3f Velocity(Vec3d motion, float buoyancy, bool outside, float spread)
    {
        return Velocity(motion.X, motion.Y, motion.Z, buoyancy, outside, spread);
    }

    private static Vec3f Velocity(double motionX, double motionY, double motionZ, float buoyancy, bool outside, float spread)
    {
        float driftCap = outside ? OutdoorDriftCap : IndoorDriftCap;
        float clampedSpread = float.IsFinite(spread) ? spread : 0f;

        return new Vec3f(
            Drift(motionX, driftCap) + clampedSpread,
            Math.Clamp(Drift(motionY, MaximumSpeed) + Rise(buoyancy), -MaximumSpeed, MaximumSpeed),
            Drift(motionZ, driftCap) + clampedSpread);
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

    private static float Rise(float buoyancy)
    {
        if (!float.IsFinite(buoyancy)) return 0f;
        return Math.Clamp(buoyancy * BuoyancyToRise, -MaximumSpeed, MaximumSpeed);
    }
}
