using System;
using RealSmoke.Smoke;
using Vintagestory.API.MathTools;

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
    public void Smouldering_smoke_is_mostly_water_and_carries_little_soot()
    {
        SmokeContent smouldering = SmokeUtils.ContentAtTemperature(150);

        Assert.True(smouldering.Moisture > smouldering.Carbon);
        Assert.True(smouldering.Moisture > smouldering.Unburnt);
    }

    [Fact]
    public void A_flaming_fire_is_sootier_than_either_a_smouldering_or_a_fierce_one()
    {
        float flaming = SmokeUtils.ContentAtTemperature(800).Carbon;

        Assert.True(flaming > SmokeUtils.ContentAtTemperature(200).Carbon);
        Assert.True(flaming > SmokeUtils.ContentAtTemperature(1400).Carbon);
    }

    [Fact]
    public void A_hotter_fire_never_makes_wetter_smoke()
    {
        float previous = SmokeUtils.ContentAtTemperature(0).Moisture;
        for (int temperature = 50; temperature <= 1500; temperature += 50)
        {
            float now = SmokeUtils.ContentAtTemperature(temperature).Moisture;
            Assert.True(now <= previous, $"wetter at {temperature}");
            previous = now;
        }
    }

    [Fact]
    public void A_fierce_fire_burns_cleaner_leaving_more_clear_gas_than_a_flaming_one()
    {
        Assert.True(Visible(SmokeUtils.ContentAtTemperature(1400)) < Visible(SmokeUtils.ContentAtTemperature(800)));
    }

    [Fact]
    public void The_fires_the_mod_configures_span_pale_to_sooty_smoke()
    {
        SmokeContent oven = SmokeUtils.ContentAtTemperature(300);
        SmokeContent campfire = SmokeUtils.ContentAtTemperature(1000);

        Assert.True(oven.Moisture > campfire.Moisture);
        Assert.True(campfire.Carbon > oven.Carbon);
    }

    private static float Visible(SmokeContent content) => content.Carbon + content.Moisture + content.Unburnt;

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

    [Fact]
    public void An_emitter_runs_only_while_a_player_is_well_inside_the_smoke_range()
    {
        const int maxSmokeDistance = 500;

        Assert.True(SmokeUtils.IsPlayerInEmissionRange(300, 100, -200, maxSmokeDistance));
        Assert.False(SmokeUtils.IsPlayerInEmissionRange(maxSmokeDistance, 0, 0, maxSmokeDistance));
        Assert.False(SmokeUtils.IsPlayerInEmissionRange(0, 0, -maxSmokeDistance, maxSmokeDistance));
    }

    [Fact]
    public void A_tiny_configured_smoke_range_still_covers_a_player_beside_the_emitter()
    {
        Assert.True(SmokeUtils.IsPlayerInEmissionRange(1, 0, 1, maxSmokeDistanceToPlayer: 0));
        Assert.True(SmokeUtils.IsPlayerInEmissionRange(1, 0, 1, maxSmokeDistanceToPlayer: int.MinValue));
    }

    [Theory]
    [InlineData(double.NaN, 0, 0)]
    [InlineData(0, double.PositiveInfinity, 0)]
    [InlineData(0, 0, double.NegativeInfinity)]
    public void A_player_with_a_broken_position_is_never_in_range(double offsetX, double offsetY, double offsetZ)
    {
        Assert.False(SmokeUtils.IsPlayerInEmissionRange(offsetX, offsetY, offsetZ, int.MaxValue));
    }

    [Fact]
    public void Smoke_vented_upward_rises_from_the_middle_of_the_opening()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.UpCopy();

        SmokeUtils.VentPosition(source, target, out double x, out double y, out double z);
        SmokeUtils.VentVelocity(source, target, out double velocityX, out double velocityY, out double velocityZ);

        Assert.Equal(target.X + 0.5, x);
        Assert.Equal(target.Z + 0.5, z);
        Assert.InRange(y, source.Y, target.Y);
        Assert.Equal(0, velocityX);
        Assert.Equal(0, velocityZ);
        Assert.True(velocityY > 0);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    public void Smoke_vented_sideways_leaves_through_the_shared_face_and_moves_away(int stepX, int stepZ)
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.AddCopy(stepX, 0, stepZ);

        SmokeUtils.VentPosition(source, target, out double x, out double y, out double z);
        SmokeUtils.VentVelocity(source, target, out double velocityX, out double velocityY, out double velocityZ);

        double sharedFaceX = stepX == 0 ? source.X + 0.5 : Math.Max(source.X, target.X);
        double sharedFaceZ = stepZ == 0 ? source.Z + 0.5 : Math.Max(source.Z, target.Z);
        Assert.Equal(sharedFaceX, x);
        Assert.Equal(sharedFaceZ, z);
        Assert.InRange(y, source.Y, source.Y + 1);
        Assert.Equal(Math.Sign(stepX), Math.Sign(velocityX));
        Assert.Equal(Math.Sign(stepZ), Math.Sign(velocityZ));
        Assert.Equal(0, velocityY);
    }

    [Fact]
    public void Vent_geometry_allocates_nothing()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.EastCopy();
        SmokeUtils.VentPosition(source, target, out _, out _, out _);
        SmokeUtils.VentVelocity(source, target, out _, out _, out _);
        SmokeUtils.IsPlayerInEmissionRange(1, 2, 3, 500);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        SmokeUtils.VentPosition(source, target, out _, out _, out _);
        SmokeUtils.VentVelocity(source, target, out _, out _, out _);
        SmokeUtils.IsPlayerInEmissionRange(1, 2, 3, 500);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }
}
