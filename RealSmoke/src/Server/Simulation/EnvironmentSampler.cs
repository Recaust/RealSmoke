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
        double windExposure = WindExposure(distanceToRainfall);
        return new SmokeEnvironmentSample(
            climateTemperature,
            windSpeedX * windExposure,
            windSpeedZ * windExposure,
            distanceToRainfall < OutsideDistance,
            dissipationRainfallDistance);
    }

    private static double WindExposure(int distanceToRainfall) =>
        1 - Math.Clamp(distanceToRainfall, 0, WindExposureDistance) / (double)WindExposureDistance;
}

public sealed class EnvironmentSampler
{
    private const int RainfallSearchHorizontalDistance = 6;
    private const int RainfallSearchVerticalDistance = 1;
    private const int DissipationRainfallSearchHorizontalDistance = 2;
    private const int DissipationRainfallSearchVerticalDistance = 1;
    private const int ClimateLifetimeMilliseconds = 3000;
    private const int ClimateLifetimeSteps = ClimateLifetimeMilliseconds / SmokeController.PhysicsStepMilliseconds;

    private readonly IBlockAccessor blockAccessor;
    private readonly SmokeChunkReads chunkReads;
    private readonly BlockPos blockPositionScratch = new BlockPos(0);
    private readonly BlockPos rainfallProbeScratch = new BlockPos(0);
    private readonly Vec3d windProbeScratch = new Vec3d();
    private readonly RainfallSearch rainfallSearch;
    private readonly SmokeEnvironmentCache cache;
    private readonly ResampledBlockCache<float> temperatures;
    private readonly ResampledBlockCache<(double X, double Z)> windSpeeds;

    public EnvironmentSampler(IBlockAccessor blockAccessor, SmokeChunkReads chunkReads)
    {
        this.blockAccessor = blockAccessor ?? throw new ArgumentNullException(nameof(blockAccessor));
        this.chunkReads = chunkReads ?? throw new ArgumentNullException(nameof(chunkReads));
        cache = new SmokeEnvironmentCache(SampleBlock, phaseOffset: SmokeCachePhases.Environment);
        temperatures = new ResampledBlockCache<float>(SampleTemperatureCell, ClimateLifetimeSteps,
            phaseOffset: SmokeCachePhases.Temperature);
        windSpeeds = new ResampledBlockCache<(double X, double Z)>(SampleWindCell, ClimateLifetimeSteps,
            phaseOffset: SmokeCachePhases.Wind);
        rainfallSearch = new RainfallSearch(IsPassableForRainfall, blockAccessor.GetRainMapHeightAt);
    }


    public void AddUpkeepPasses(List<Action> passes)
    {
        passes.Add(temperatures.BeginStep);
        passes.Add(windSpeeds.BeginStep);
        passes.Add(cache.BeginStep);
    }

    public SmokeEnvironmentSample Sample(double x, double y, double z)
    {
        return cache.Sample(x, y, z);
    }

    private SmokeEnvironmentSample SampleBlock(int x, int y, int z)
    {
        if (chunkReads.PrepareChunkAt(x, y, z) == null) return SmokeEnvironmentSample.Unloaded;

        (int X, int Y, int Z) climateCell = ClimateSampleGrid.CellOf(x, y, z);
        float temperature = temperatures.Sample(climateCell.X, climateCell.Y, climateCell.Z);
        int distanceToRainfall = rainfallSearch.DistanceToRainfall(
            x, y, z,
            RainfallSearchHorizontalDistance,
            RainfallSearchVerticalDistance);
        int dissipationRainfallDistance = rainfallSearch.DistanceToRainfall(
            x, y, z,
            DissipationRainfallSearchHorizontalDistance,
            DissipationRainfallSearchVerticalDistance);
        (double windX, double windZ) = distanceToRainfall < SmokeEnvironmentSample.WindExposureDistance
            ? windSpeeds.Sample(climateCell.X, climateCell.Y, climateCell.Z)
            : (0, 0);

        return SmokeEnvironmentSample.FromWorldReadings(temperature, distanceToRainfall, dissipationRainfallDistance, windX, windZ);
    }

    private float SampleTemperatureCell(int cellX, int cellY, int cellZ)
    {
        (double x, double y, double z) = ClimateSampleGrid.CenterOf(cellX, cellY, cellZ);
        BlockPos center = blockPositionScratch.Set((int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(z));
        ClimateCondition climate = blockAccessor.GetClimateAt(center);
        return climate == null ? float.NaN : climate.Temperature;
    }

    private (double X, double Z) SampleWindCell(int cellX, int cellY, int cellZ)
    {
        (double x, double y, double z) = ClimateSampleGrid.CenterOf(cellX, cellY, cellZ);
        Vec3d windSpeed = blockAccessor.GetWindSpeedAt(windProbeScratch.Set(x, y, z));
        return windSpeed == null ? (0, 0) : (windSpeed.X, windSpeed.Z);
    }

    private bool IsPassableForRainfall(int x, int y, int z, int enteredFaceIndex)
    {
        BlockPos probe = rainfallProbeScratch.Set(x, y, z);
        IWorldChunk chunk = chunkReads.PrepareChunkAt(x, y, z);
        Block block = chunkReads.GetBlock(chunk, probe);
        BlockFacing entered = BlockFacing.ALLFACES[enteredFaceIndex];
        BlockFacing opposite = entered.Opposite;
        return !block.SideSolid[entered.Index]
            && !block.SideSolid[opposite.Index]
            && block.GetRetention(probe, entered, EnumRetentionType.Sound) == 0
            && block.GetRetention(probe, opposite, EnumRetentionType.Sound) == 0;
    }

}

/// <summary>
/// The engine blends wind across 512-block weather regions and raises it about 1% per block above
/// sea level, and each reading takes a weather lock other threads contend for. Temperature is
/// blended across 512-block climate regions and adjusted only for altitude, and each reading
/// allocates a <see cref="ClimateCondition"/> and the climate event's delegate list. Both are read
/// once per column and height band rather than per block.
/// </summary>
public static class ClimateSampleGrid
{
    private const int ColumnWidthBits = 4;
    private const int BandHeightBits = 1;
    public const int ColumnWidth = 1 << ColumnWidthBits;
    public const int BandHeight = 1 << BandHeightBits;

    public static (int X, int Y, int Z) CellOf(int x, int y, int z) =>
        (x >> ColumnWidthBits, y >> BandHeightBits, z >> ColumnWidthBits);

    public static (double X, double Y, double Z) CenterOf(int cellX, int cellY, int cellZ) => (
        cellX * ColumnWidth + (ColumnWidth - 1) / 2.0,
        cellY * BandHeight + (BandHeight - 1) / 2.0,
        cellZ * ColumnWidth + (ColumnWidth - 1) / 2.0);
}

/// <summary>
/// Rainfall distance changes with blocks, which no report covers, so a block's sample is kept for
/// one <see cref="BlockCohortCache{T}"/> lifetime.
/// </summary>
public sealed class SmokeEnvironmentCache
{
    internal const int LifetimeSteps = BlockCohortCache<SmokeEnvironmentSample>.VisitIntervalSteps;

    private readonly ResampledBlockCache<SmokeEnvironmentSample> samples;

    public SmokeEnvironmentCache(System.Func<int, int, int, SmokeEnvironmentSample> sampleBlock, int phaseOffset = 0)
    {
        samples = new ResampledBlockCache<SmokeEnvironmentSample>(sampleBlock, LifetimeSteps, phaseOffset);
    }

    public int Hits => samples.Hits;
    public int Misses => samples.Misses;
    public int CachedBlockCount => samples.CachedBlockCount;

    public void BeginStep() => samples.BeginStep();

    public SmokeEnvironmentSample Sample(double x, double y, double z)
    {
        bool isFinite = double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z);
        return isFinite
            ? samples.Sample((int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(z))
            : samples.Sample(0, 0, 0);
    }
}

/// <summary>
/// A per-block reading taken again once per lifetime even while in use, with the renewals spread
/// across the lifetime's steps by the cohorts of <see cref="BlockCohortCache{T}"/>.
/// </summary>
public sealed class ResampledBlockCache<T>
{
    private readonly System.Func<int, int, int, T> sampleBlock;
    private readonly BlockCohortCache<T> samples;

    public ResampledBlockCache(System.Func<int, int, int, T> sampleBlock, int lifetimeSteps, int phaseOffset = 0)
    {
        this.sampleBlock = sampleBlock ?? throw new ArgumentNullException(nameof(sampleBlock));
        samples = new BlockCohortCache<T>(ResampledEveryLifetime, lifetimeSteps, phaseOffset: phaseOffset);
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

    public T Sample(int x, int y, int z)
    {
        if (samples.TryGet(x, y, z, out T sample))
        {
            Hits++;
            return sample;
        }

        Misses++;
        sample = sampleBlock(x, y, z);
        samples.Add(x, y, z, sample);
        return sample;
    }

    private static bool ResampledEveryLifetime(int x, int y, int z, T sample) => false;
}
