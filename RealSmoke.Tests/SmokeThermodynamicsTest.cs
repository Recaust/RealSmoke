using RealSmoke.Smoke;

namespace RealSmoke.Tests;

public class SmokeThermodynamicsTest
{
    private const float Tolerance = 0.001f;

    [Theory]
    [InlineData(-20f, 1f)]
    [InlineData(100f, 10f)]
    [InlineData(600f, 64f)]
    public void Temperature_recovers_the_temperature_an_energy_was_made_from(float temperature, float amount)
    {
        float energy = SmokeThermodynamics.Energy(temperature, amount);

        Assert.Equal(temperature, SmokeThermodynamics.Temperature(amount, energy, fallback: -999), Tolerance);
    }

    [Theory]
    [InlineData(0f, 100f)]
    [InlineData(float.NaN, 100f)]
    [InlineData(10f, float.NaN)]
    [InlineData(10f, float.PositiveInfinity)]
    [InlineData(float.Epsilon, 100f)]
    public void Temperature_falls_back_rather_than_dividing_by_an_empty_or_invalid_parcel(float amount, float energy)
    {
        Assert.Equal(12f, SmokeThermodynamics.Temperature(amount, energy, fallback: 12f));
    }

    [Fact]
    public void Smoke_warmer_than_its_surroundings_is_buoyant_and_smoke_at_ambient_is_not()
    {
        float energy = SmokeThermodynamics.Energy(100, 10);

        Assert.True(SmokeThermodynamics.Buoyancy(10, energy, 20) > 0);
        Assert.True(SmokeThermodynamics.Buoyancy(10, energy, 180) < 0);
        Assert.Equal(0, SmokeThermodynamics.Buoyancy(10, energy, 100), Tolerance);
    }

    [Fact]
    public void An_invalid_ambient_temperature_never_yields_non_finite_buoyancy()
    {
        float energy = SmokeThermodynamics.Energy(100, 10);

        Assert.True(float.IsFinite(SmokeThermodynamics.Buoyancy(10, energy, float.NaN)));
        Assert.True(float.IsFinite(SmokeThermodynamics.Buoyancy(0, energy, float.PositiveInfinity)));
    }
}
