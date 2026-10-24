using RealSmoke.Smoke;

namespace RealSmoke.Tests;

public class SmokeContentValueTest
{
    private const float Tolerance = 0.001f;

    [Fact]
    public void Arriving_content_is_weighted_by_the_amount_that_arrived()
    {
        SmokeContent current = new SmokeContent(1, 0, 0);

        SmokeContent mixed = current.Merge(new SmokeContent(0, 1, 1), arrivedAmount: 10, resultingAmount: 40);

        Assert.Equal(0.75f, mixed.Carbon, Tolerance);
        Assert.Equal(0.25f, mixed.Moisture, Tolerance);
        Assert.Equal(0.25f, mixed.Unburnt, Tolerance);
    }

    [Fact]
    public void A_zero_amount_or_invalid_content_cannot_create_not_a_number()
    {
        SmokeContent current = new SmokeContent(float.NaN, float.PositiveInfinity, -1);

        SmokeContent mixed = current.Merge(new SmokeContent(float.NaN, 2, -2), arrivedAmount: 0, resultingAmount: 0);

        Assert.Equal(0, mixed.Carbon);
        Assert.Equal(1, mixed.Moisture);
        Assert.Equal(0, mixed.Unburnt);
    }
}
