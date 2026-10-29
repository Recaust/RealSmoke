using System;
using System.Collections.Generic;
using System.Linq;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeEnvironmentSampleTest
{
    [Fact]
    public void Cache_reuses_a_block_within_one_step()
    {
        int engineSamples = 0;
        SmokeEnvironmentCache cache = new SmokeEnvironmentCache((x, y, z) =>
        {
            engineSamples++;
            return new SmokeEnvironmentSample(x + y + z, 0, 0, false);
        });

        cache.BeginStep();
        SmokeEnvironmentSample first = cache.Sample(1.1, 2.2, 3.3);
        SmokeEnvironmentSample reused = cache.Sample(1.9, 2.8, 3.7);
        SmokeEnvironmentSample otherBlock = cache.Sample(2, 2, 3);

        Assert.Equal(first.Temperature, reused.Temperature);
        Assert.NotEqual(first.Temperature, otherBlock.Temperature);
        Assert.Equal(1, cache.Hits);
        Assert.Equal(2, cache.Misses);
        Assert.Equal(2, engineSamples);
    }

    [Fact]
    public void A_block_is_resampled_exactly_once_per_lifetime()
    {
        int engineSamples = 0;
        SmokeEnvironmentCache cache = new SmokeEnvironmentCache((x, y, z) =>
        {
            engineSamples++;
            return new SmokeEnvironmentSample(0, 0, 0, false);
        });
        List<int> resampleSteps = new List<int>();

        for (int step = 0; step < 3 * SmokeEnvironmentCache.LifetimeSteps; step++)
        {
            int samplesBefore = engineSamples;
            cache.BeginStep();
            cache.Sample(7, 64, -3);
            if (engineSamples > samplesBefore) resampleSteps.Add(step);
        }

        Assert.Equal(0, resampleSteps[0]);
        Assert.InRange(resampleSteps[1], 1, SmokeEnvironmentCache.LifetimeSteps);
        for (int i = 2; i < resampleSteps.Count; i++)
        {
            Assert.Equal(SmokeEnvironmentCache.LifetimeSteps, resampleSteps[i] - resampleSteps[i - 1]);
        }
    }

    [Fact]
    public void Neighboring_blocks_expire_on_different_steps()
    {
        const int GridWidth = 10;
        SmokeEnvironmentCache cache = new SmokeEnvironmentCache((x, y, z) => new SmokeEnvironmentSample(0, 0, 0, false));
        int[] missesByStep = new int[SmokeEnvironmentCache.LifetimeSteps];

        for (int step = 0; step <= SmokeEnvironmentCache.LifetimeSteps; step++)
        {
            cache.BeginStep();
            SampleGrid(cache, GridWidth);
            if (step > 0) missesByStep[step - 1] = cache.Misses;
        }

        int blockCount = GridWidth * GridWidth * GridWidth;
        int evenShare = blockCount / SmokeEnvironmentCache.LifetimeSteps;
        Assert.Equal(blockCount, missesByStep.Sum());
        Assert.All(missesByStep, misses => Assert.InRange(misses, evenShare / 2, evenShare * 2));
    }

    [Fact]
    public void A_block_that_is_no_longer_read_is_evicted_within_one_lifetime()
    {
        SmokeEnvironmentCache cache = new SmokeEnvironmentCache((x, y, z) => new SmokeEnvironmentSample(0, 0, 0, false));
        cache.BeginStep();
        cache.Sample(1, 1, 1);
        cache.Sample(2, 2, 2);

        for (int step = 0; step < SmokeEnvironmentCache.LifetimeSteps; step++)
        {
            cache.BeginStep();
            cache.Sample(2, 2, 2);
        }

        Assert.Equal(1, cache.CachedBlockCount);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(12)]
    public void A_warmed_lifetime_of_steps_allocates_nothing(int gridWidth)
    {
        SmokeEnvironmentCache cache = new SmokeEnvironmentCache((x, y, z) => new SmokeEnvironmentSample(0, 0, 0, false));
        for (int step = 0; step < 2 * SmokeEnvironmentCache.LifetimeSteps; step++)
        {
            cache.BeginStep();
            SampleGrid(cache, gridWidth);
        }

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < SmokeEnvironmentCache.LifetimeSteps; step++)
        {
            cache.BeginStep();
            SampleGrid(cache, gridWidth);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    private static void SampleGrid(SmokeEnvironmentCache cache, int gridWidth)
    {
        for (int x = 0; x < gridWidth; x++)
        for (int y = 0; y < gridWidth; y++)
        for (int z = 0; z < gridWidth; z++)
        {
            cache.Sample(x + 0.5, y + 0.5, z + 0.5);
        }
    }

    [Fact]
    public void Rainfall_exposure_controls_outside_state_and_wind_collection()
    {
        SmokeEnvironmentSample exposed = SmokeEnvironmentSample.FromWorldReadings(
            climateTemperature: 12,
            distanceToRainfall: 0,
            dissipationRainfallDistance: 0,
            windSpeedX: 3,
            windSpeedZ: -4);
        SmokeEnvironmentSample sheltered = SmokeEnvironmentSample.FromWorldReadings(
            climateTemperature: 12,
            distanceToRainfall: 10,
            dissipationRainfallDistance: 3,
            windSpeedX: 3,
            windSpeedZ: -4);

        Assert.True(exposed.IsOutside);
        Assert.Equal(3, exposed.WindSpeedX);
        Assert.Equal(-4, exposed.WindSpeedZ);
        Assert.False(sheltered.IsOutside);
        Assert.Equal(0, sheltered.WindSpeedX);
        Assert.Equal(0, sheltered.WindSpeedZ);
    }

    [Fact]
    public void Wind_weakens_with_every_block_between_smoke_and_open_sky()
    {
        double previousWind = double.PositiveInfinity;
        for (int distance = 0; distance < SmokeEnvironmentSample.WindExposureDistance; distance++)
        {
            double wind = WindAtDistance(distance);
            Assert.True(wind > 0, $"no wind {distance} blocks from open sky");
            Assert.True(wind < previousWind, $"wind did not weaken at {distance} blocks");
            previousWind = wind;
        }

        Assert.Equal(0, WindAtDistance(SmokeEnvironmentSample.WindExposureDistance));
        Assert.Equal(0, WindAtDistance(RainfallSearch.NotFoundDistance));
    }

    [Fact]
    public void A_negative_rainfall_distance_never_strengthens_the_wind()
    {
        Assert.Equal(WindAtDistance(0), WindAtDistance(-5));
    }

    private static double WindAtDistance(int distanceToRainfall) =>
        SmokeEnvironmentSample.FromWorldReadings(12, distanceToRainfall, 0, 3, 0).WindSpeedX;

    [Fact]
    public void Invalid_world_readings_are_normalized_before_reaching_simulation()
    {
        SmokeEnvironmentSample sample = SmokeEnvironmentSample.FromWorldReadings(
            climateTemperature: float.NaN,
            distanceToRainfall: 1,
            dissipationRainfallDistance: 2,
            windSpeedX: double.NaN,
            windSpeedZ: double.PositiveInfinity);

        Assert.Equal(0, sample.Temperature);
        Assert.True(double.IsFinite(sample.WindSpeedX));
        Assert.True(double.IsFinite(sample.WindSpeedZ));
    }

    [Fact]
    public void Rainfall_distance_used_for_the_outside_check_is_kept_separate_from_the_dissipation_check()
    {
        SmokeEnvironmentSample sample = SmokeEnvironmentSample.FromWorldReadings(
            climateTemperature: 12,
            distanceToRainfall: 10,
            dissipationRainfallDistance: 1,
            windSpeedX: 0,
            windSpeedZ: 0);

        Assert.False(sample.IsOutside);
        Assert.Equal(1, sample.RainfallDistance);
    }

    [Fact]
    public void A_missing_climate_reading_is_reported_rather_than_replaced_with_zero()
    {
        SmokeEnvironmentSample missing = SmokeEnvironmentSample.FromWorldReadings(float.NaN, 20, 0, 0, 0);
        SmokeEnvironmentSample present = SmokeEnvironmentSample.FromWorldReadings(12, 20, 0, 0, 0);

        Assert.False(missing.HasTemperature);
        Assert.True(float.IsFinite(missing.Temperature));
        Assert.True(present.HasTemperature);
        Assert.True(present.IsInLoadedChunk);
        Assert.False(SmokeEnvironmentSample.Unloaded.IsInLoadedChunk);
    }
}
