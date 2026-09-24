using RealSmoke.Smoke;

namespace RealSmoke.Tests;

public class SmokeEmitterRulesTest
{
    private const int TorchProduction = 1;
    private const int FirepitProduction = 8;

    [Fact]
    public void Small_emitters_ignore_the_smoke_multiplier_and_larger_ones_round_it_up()
    {
        Assert.True(SmokeUtils.IsSmallEmitter(TorchProduction));
        Assert.False(SmokeUtils.IsSmallEmitter(FirepitProduction));
        Assert.Equal(TorchProduction, SmokeUtils.SmokeProduction(TorchProduction, 4));
        Assert.Equal(FirepitProduction, SmokeUtils.SmokeProduction(FirepitProduction, 1));
        Assert.Equal(13, SmokeUtils.SmokeProduction(FirepitProduction, 1.51f));
        Assert.Equal(0, SmokeUtils.SmokeProduction(FirepitProduction, 0));
    }

    [Fact]
    public void A_small_emitter_sometimes_catches_up_only_while_it_holds_less_than_a_vent()
    {
        Assert.Equal(2, SmokeUtils.SmallEmitterProduction(storedSmoke: 0, () => 0));
        Assert.Equal(2, SmokeUtils.SmallEmitterProduction(storedSmoke: SmokeUtils.MinimumVentAmount - 2, () => 0));
        Assert.Equal(1, SmokeUtils.SmallEmitterProduction(storedSmoke: 0, () => 0.99f));
        Assert.Equal(1, SmokeUtils.SmallEmitterProduction(
            storedSmoke: SmokeUtils.MinimumVentAmount - 1, () => throw new System.InvalidOperationException()));
    }

    [Fact]
    public void Smoke_is_released_once_two_ticks_of_production_are_stored_within_vent_limits()
    {
        Assert.False(SmokeUtils.HasEnoughToRelease(storedSmoke: 15, smokeProduction: FirepitProduction));
        Assert.True(SmokeUtils.HasEnoughToRelease(storedSmoke: 16, smokeProduction: FirepitProduction));
        Assert.False(SmokeUtils.HasEnoughToRelease(storedSmoke: SmokeUtils.MinimumVentAmount - 1, smokeProduction: 0));
        Assert.True(SmokeUtils.HasEnoughToRelease(
            storedSmoke: SmokeParcelLimits.MaximumAmount / 2, smokeProduction: 1000));
    }

    [Fact]
    public void A_multi_vent_may_hold_back_only_until_six_ticks_of_production_are_stored()
    {
        Assert.True(SmokeUtils.MultiVentMayHoldBack(storedSmoke: 47, smokeProduction: FirepitProduction));
        Assert.False(SmokeUtils.MultiVentMayHoldBack(storedSmoke: 48, smokeProduction: FirepitProduction));
        Assert.False(SmokeUtils.MultiVentMayHoldBack(storedSmoke: SmokeParcelLimits.MaximumAmount, smokeProduction: 1000));
    }

    [Fact]
    public void A_multi_vent_tolerates_a_longer_backlog_than_a_single_vent_before_extinguishing()
    {
        int singleVentLimit = FirepitProduction * 6;
        int multiVentLimit = FirepitProduction * 24;

        Assert.False(SmokeUtils.ShouldExtinguish(singleVentLimit, FirepitProduction, isMultiVent: false));
        Assert.True(SmokeUtils.ShouldExtinguish(singleVentLimit + 1, FirepitProduction, isMultiVent: false));
        Assert.False(SmokeUtils.ShouldExtinguish(multiVentLimit, FirepitProduction, isMultiVent: true));
        Assert.True(SmokeUtils.ShouldExtinguish(multiVentLimit + 1, FirepitProduction, isMultiVent: true));
        Assert.False(SmokeUtils.ShouldExtinguish(SmokeUtils.MinimumVentAmount * 6, 0, isMultiVent: false));
    }

    [Fact]
    public void Hotter_fires_make_sootier_drier_smoke()
    {
        SmokeContent cool = SmokeUtils.ContentAtTemperature(150);
        SmokeContent hot = SmokeUtils.ContentAtTemperature(500);

        Assert.True(hot.Carbon > cool.Carbon);
        Assert.True(hot.Moisture < cool.Moisture);
        Assert.Equal(SmokeUtils.CalculateUnburntContent(hot.Carbon, hot.Moisture), hot.Unburnt);
    }

    [Theory]
    [InlineData(int.MinValue / 4)]
    [InlineData(-500)]
    [InlineData(0)]
    [InlineData(5000)]
    [InlineData(int.MaxValue / 4)]
    public void Content_stays_in_range_for_any_temperature(int temperature)
    {
        SmokeContent content = SmokeUtils.ContentAtTemperature(temperature);

        Assert.InRange(content.Carbon, 0f, 1f);
        Assert.InRange(content.Moisture, 0f, 1f);
        Assert.InRange(content.Unburnt, 0f, 1f);
    }
}
