using RealSmoke;

namespace RealSmoke.Tests;

public class UnburntContentTest
{
    private const float Tolerance = 0.001f;

    [Fact]
    public void Fuel_that_is_neither_sooty_nor_wet_leaves_the_most_unburnt_material()
    {
        float pristine = SmokeUtils.CalculateUnburntContent(0, 0);

        Assert.True(pristine > SmokeUtils.CalculateUnburntContent(0.3f, 0.3f),
            "clean dry fuel should leave more unburnt material than sooty wet fuel");
        Assert.InRange(pristine, 0f, 1f);
    }

    [Fact]
    public void Sootier_fuel_leaves_less_unburnt_material()
    {
        float clean = SmokeUtils.CalculateUnburntContent(0.1f, 0);
        float sooty = SmokeUtils.CalculateUnburntContent(0.8f, 0);

        Assert.True(sooty < clean, "carbon that burned away cannot also be unburnt");
    }

    [Fact]
    public void Wetter_fuel_leaves_less_unburnt_material()
    {
        float dry = SmokeUtils.CalculateUnburntContent(0, 0.1f);
        float wet = SmokeUtils.CalculateUnburntContent(0, 0.8f);

        Assert.True(wet < dry, "moisture displaces unburnt material");
    }

    [Fact]
    public void Fuel_entirely_accounted_for_leaves_nothing_unburnt()
    {
        Assert.Equal(0f, SmokeUtils.CalculateUnburntContent(0.6f, 0.4f), Tolerance);
    }

    [Fact]
    public void Fuel_described_as_more_than_whole_never_reports_a_negative_amount()
    {
        Assert.Equal(0f, SmokeUtils.CalculateUnburntContent(0.9f, 0.9f), Tolerance);
    }

    [Fact]
    public void The_result_is_always_a_content_fraction_the_smoke_can_carry()
    {
        for (float carbon = 0; carbon <= 1f; carbon += 0.1f)
        {
            for (float moisture = 0; moisture <= 1f; moisture += 0.1f)
            {
                Assert.InRange(SmokeUtils.CalculateUnburntContent(carbon, moisture), 0f, 1f);
            }
        }
    }
}
