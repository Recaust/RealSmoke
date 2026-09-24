using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeParcelSpreadTest
{
    private const float MatureSpreadTime = 4;
    private const double CertainSpread = 1;

    [Fact]
    public void Spread_splits_mature_outside_smoke_and_larger_parcels_release_more()
    {
        const int smallAmount = 30;
        const int largeAmount = 60;

        bool smallSpreads = SmokeParcelSpread.TryGetSplitAmount(
            smallAmount, MatureSpreadTime, isSemiporous: false, isOutside: true, CertainSpread, out int smallSplit);
        bool largeSpreads = SmokeParcelSpread.TryGetSplitAmount(
            largeAmount, MatureSpreadTime, isSemiporous: false, isOutside: true, CertainSpread, out int largeSplit);

        Assert.True(smallSpreads);
        Assert.True(largeSpreads);
        Assert.InRange(smallSplit, 1, smallAmount - 1);
        Assert.InRange(largeSplit, 1, largeAmount - 1);
        Assert.True(largeSplit > smallSplit);
    }

    [Fact]
    public void Spread_requires_semiporosity_or_mature_outside_smoke()
    {
        Assert.False(SmokeParcelSpread.TryGetSplitAmount(
            30, MatureSpreadTime, isSemiporous: false, isOutside: false, CertainSpread, out _));
        Assert.False(SmokeParcelSpread.TryGetSplitAmount(
            30, timeSinceSpread: 2, isSemiporous: false, isOutside: true, CertainSpread, out _));
        Assert.True(SmokeParcelSpread.TryGetSplitAmount(
            30, timeSinceSpread: 2, isSemiporous: true, isOutside: false, CertainSpread, out _));
    }

    [Theory]
    [InlineData(float.NaN, 4f, 1.0)]
    [InlineData(30f, float.PositiveInfinity, 1.0)]
    [InlineData(30f, 4f, double.NaN)]
    public void Non_finite_inputs_never_spread(float amount, float timeSinceSpread, double randomValue)
    {
        Assert.False(SmokeParcelSpread.TryGetSplitAmount(
            amount, timeSinceSpread, isSemiporous: true, isOutside: true, randomValue, out int splitAmount));
        Assert.Equal(0, splitAmount);
    }
}
