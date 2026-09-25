using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokeEnvironmentSample
{
    internal const int WindExposureDistance = 10;
    private const int OutsideDistance = 2;

    public static readonly SmokeEnvironmentSample Unloaded = new SmokeEnvironmentSample(float.NaN, 0, 0, false, 0, false);

    public SmokeEnvironmentSample(float temperature, double windSpeedX, double windSpeedZ, bool isOutside,
        int rainfallDistance = 0, bool isInLoadedChunk = true)
    {
        HasTemperature = float.IsFinite(temperature);
        Temperature = HasTemperature ? temperature : 0;
        WindSpeedX = double.IsFinite(windSpeedX) ? windSpeedX : 0;
        WindSpeedZ = double.IsFinite(windSpeedZ) ? windSpeedZ : 0;
        IsOutside = isOutside;
        RainfallDistance = rainfallDistance;
        IsInLoadedChunk = isInLoadedChunk;
    }

    public bool HasTemperature { get; }
    public bool IsInLoadedChunk { get; }
    public float Temperature { get; }
    public double WindSpeedX { get; }
    public double WindSpeedZ { get; }
    public bool IsOutside { get; }
    public int RainfallDistance { get; }

    public static SmokeEnvironmentSample FromWorldReadings(
        float climateTemperature,
        int distanceToRainfall,
        int dissipationRainfallDistance,
        double windSpeedX,
        double windSpeedZ)
    {
        bool canReceiveWind = distanceToRainfall < WindExposureDistance;
        return new SmokeEnvironmentSample(
            climateTemperature,
            canReceiveWind ? windSpeedX : 0,
            canReceiveWind ? windSpeedZ : 0,
            distanceToRainfall < OutsideDistance,
            dissipationRainfallDistance);
    }
}

public sealed class EnvironmentSampler
{
    private const int RainfallSearchHorizontalDistance = 6;
    private const int RainfallSearchVerticalDistance = 1;
    private const int DissipationRainfallSearchHorizontalDistance = 2;
    private const int DissipationRainfallSearchVerticalDistance = 1;

    private readonly IBlockAccessor blockAccessor;
    private readonly BlockPos blockPositionScratch = new BlockPos(0);
    private readonly BlockPos rainfallProbeScratch = new BlockPos(0);
    private readonly Vec3d windProbeScratch = new Vec3d();
    private readonly RainfallSearch rainfallSearch;
    private readonly SmokeEnvironmentCache cache;
    private readonly SmokeWindCache windCache;

    public EnvironmentSampler(IBlockAccessor blockAccessor)
    {
        this.blockAccessor = blockAccessor ?? throw new ArgumentNullException(nameof(blockAccessor));
        cache = new SmokeEnvironmentCache(SampleBlock);
        rainfallSearch = new RainfallSearch(IsPassableForRainfall, blockAccessor.GetRainMapHeightAt);
        windCache = new SmokeWindCache(SampleWind);
    }

    public int CacheHits => cache.Hits;
    public int CacheMisses => cache.Misses;

    public void BeginStep(float deltaTime)
    {
        cache.BeginStep();
        windCache.Advance(deltaTime);
    }

    public SmokeEnvironmentSample Sample(double x, double y, double z)
    {
        return cache.Sample(x, y, z);
    }

    private SmokeEnvironmentSample SampleBlock(int x, int y, int z)
    {
        BlockPos blockPosition = blockPositionScratch.Set(x, y, z);
        if (blockAccessor.GetChunkAtBlockPos(blockPosition) == null) return SmokeEnvironmentSample.Unloaded;

        ClimateCondition climate = blockAccessor.GetClimateAt(blockPosition);
        float temperature = climate == null ? float.NaN : climate.Temperature;
        int distanceToRainfall = rainfallSearch.DistanceToRainfall(
            x, y, z,
            RainfallSearchHorizontalDistance,
            RainfallSearchVerticalDistance);
        int dissipationRainfallDistance = rainfallSearch.DistanceToRainfall(
            x, y, z,
            DissipationRainfallSearchHorizontalDistance,
            DissipationRainfallSearchVerticalDistance);
        (double windX, double windZ) = distanceToRainfall < SmokeEnvironmentSample.WindExposureDistance
            ? windCache.Sample(x, y, z)
            : (0, 0);

        return SmokeEnvironmentSample.FromWorldReadings(temperature, distanceToRainfall, dissipationRainfallDistance, windX, windZ);
    }

    private (double X, double Z) SampleWind(int x, int y, int z)
    {
        Vec3d windSpeed = blockAccessor.GetWindSpeedAt(windProbeScratch.Set(x, y, z));
        return windSpeed == null ? (0, 0) : (windSpeed.X, windSpeed.Z);
    }

    private bool IsPassableForRainfall(int x, int y, int z, int enteredFaceIndex)
    {
        BlockPos probe = rainfallProbeScratch.Set(x, y, z);
        Block block = blockAccessor.GetBlock(probe);
        BlockFacing entered = BlockFacing.ALLFACES[enteredFaceIndex];
        BlockFacing opposite = entered.Opposite;
        return !block.SideSolid[entered.Index]
            && !block.SideSolid[opposite.Index]
            && block.GetRetention(probe, entered, EnumRetentionType.Sound) == 0
            && block.GetRetention(probe, opposite, EnumRetentionType.Sound) == 0;
    }

}

public sealed class SmokeWindCache
{
    private const float SampleCadenceSeconds = 1;
    private readonly System.Func<int, int, int, (double X, double Z)> sampleBlock;
    private readonly Dictionary<(int X, int Y, int Z), (double X, double Z)> samples =
        new Dictionary<(int X, int Y, int Z), (double X, double Z)>();
    private float elapsed;

    public SmokeWindCache(System.Func<int, int, int, (double X, double Z)> sampleBlock)
    {
        this.sampleBlock = sampleBlock ?? throw new ArgumentNullException(nameof(sampleBlock));
    }

    public void Advance(float deltaTime)
    {
        elapsed += Math.Max(0, deltaTime);
        if (elapsed < SampleCadenceSeconds) return;
        elapsed %= SampleCadenceSeconds;
        samples.Clear();
    }

    public (double X, double Z) Sample(int x, int y, int z)
    {
        (int X, int Y, int Z) block = (x, y, z);
        if (samples.TryGetValue(block, out (double X, double Z) wind)) return wind;
        wind = sampleBlock(x, y, z);
        samples.Add(block, wind);
        return wind;
    }
}

/// <summary>
/// Rainfall distance and temperature change with blocks and weather, not with the physics step, so
/// a sample is kept for one <see cref="BlockCohortCache{T}"/> lifetime.
/// </summary>
public sealed class SmokeEnvironmentCache
{
    internal const int LifetimeSteps = BlockCohortCache<SmokeEnvironmentSample>.LifetimeSteps;

    private readonly System.Func<int, int, int, SmokeEnvironmentSample> sampleBlock;
    private readonly BlockCohortCache<SmokeEnvironmentSample> samples = new BlockCohortCache<SmokeEnvironmentSample>();

    public SmokeEnvironmentCache(System.Func<int, int, int, SmokeEnvironmentSample> sampleBlock)
    {
        this.sampleBlock = sampleBlock ?? throw new ArgumentNullException(nameof(sampleBlock));
    }

    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public int CachedBlockCount => samples.Count;

    public void BeginStep()
    {
        samples.BeginStep();
        Hits = 0;
        Misses = 0;
    }

    public SmokeEnvironmentSample Sample(double x, double y, double z)
    {
        (int X, int Y, int Z) block = double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z)
            ? ((int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(z))
            : (0, 0, 0);
        if (samples.TryGet(block.X, block.Y, block.Z, out SmokeEnvironmentSample sample))
        {
            Hits++;
            return sample;
        }

        Misses++;
        sample = sampleBlock(block.X, block.Y, block.Z);
        samples.Add(block.X, block.Y, block.Z, sample);
        return sample;
    }
}
