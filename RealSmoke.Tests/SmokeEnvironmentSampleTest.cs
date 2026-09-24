using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeEnvironmentSampleTest
{
    [Fact]
    public void Cache_reuses_a_block_only_within_one_step()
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

        cache.BeginStep();
        cache.Sample(1.1, 2.2, 3.3);

        Assert.Equal(0, cache.Hits);
        Assert.Equal(1, cache.Misses);
        Assert.Equal(3, engineSamples);
    }

    [Fact]
    public void Wind_cache_expires_on_the_one_second_cadence()
    {
        int engineSamples = 0;
        SmokeWindCache cache = new SmokeWindCache((x, y, z) => (++engineSamples, -engineSamples));

        Assert.Equal((1d, -1d), cache.Sample(1, 2, 3));
        cache.Advance(0.9f);
        Assert.Equal((1d, -1d), cache.Sample(1, 2, 3));
        cache.Advance(0.1f);
        Assert.Equal((2d, -2d), cache.Sample(1, 2, 3));
    }

    [Fact]
    public void Rainfall_exposure_controls_outside_state_and_wind_collection()
    {
        SmokeEnvironmentSample exposed = SmokeEnvironmentSample.FromWorldReadings(
            climateTemperature: 12,
            distanceToRainfall: 1,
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
