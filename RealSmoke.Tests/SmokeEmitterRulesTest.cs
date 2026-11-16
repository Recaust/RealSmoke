using System;
using RealSmoke.Smoke;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeEmitterRulesTest
{
    private const int TorchProduction = 1;
    private const int FirepitProduction = 8;
    private const double NoSolid = 0;
    private const double LowBlock = 0.25;
    private const double FullBlock = 1;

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
    public void Smoldering_smoke_is_mostly_water_and_carries_little_soot()
    {
        SmokeContent smoldering = SmokeUtils.ContentAtTemperature(150);

        Assert.True(smoldering.Moisture > smoldering.Carbon);
        Assert.True(smoldering.Moisture > smoldering.Unburnt);
    }

    [Fact]
    public void A_flaming_fire_is_sootier_than_either_a_smoldering_or_a_fierce_one()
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
    public void Smoke_vented_upward_rises_from_the_middle_of_the_opening()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.UpCopy();

        SmokeUtils.VentPosition(source, target, NoSolid, null, out double x, out double y, out double z);
        SmokeUtils.VentVelocity(source, target, out double velocityX, out double velocityY, out double velocityZ);

        Assert.Equal(target.X + 0.5, x);
        Assert.Equal(target.Z + 0.5, z);
        Assert.InRange(y, source.Y, target.Y);
        Assert.Equal(0, velocityX);
        Assert.Equal(0, velocityZ);
        Assert.True(velocityY > 0);
    }

    [Fact]
    public void Smoke_vented_upward_from_a_full_block_starts_above_its_top_face()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.UpCopy();

        SmokeUtils.VentPosition(source, target, FullBlock, null, out _, out double y, out _);

        Assert.True(y > target.Y, $"vented at {y}, inside the block below {target.Y}");
    }

    [Fact]
    public void Smoke_vented_upward_from_a_low_block_starts_no_higher_than_from_an_empty_one()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.UpCopy();

        SmokeUtils.VentPosition(source, target, NoSolid, null, out _, out double fromEmpty, out _);
        SmokeUtils.VentPosition(source, target, LowBlock, null, out _, out double fromLow, out _);

        Assert.Equal(fromEmpty, fromLow);
    }

    [Fact]
    public void Smoke_vented_sideways_from_a_full_block_still_leaves_at_its_side()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.EastCopy();

        SmokeUtils.VentPosition(source, target, FullBlock, null, out _, out double y, out _);

        Assert.InRange(y, source.Y, source.Y + 1);
    }

    [Fact]
    public void The_top_of_a_source_is_its_highest_collision_box_within_its_own_block()
    {
        Assert.Equal(NoSolid, SmokeUtils.SolidTop(null));
        Assert.Equal(NoSolid, SmokeUtils.SolidTop(Array.Empty<Cuboidf>()));
        Assert.Equal(0.75, SmokeUtils.SolidTop(new[] { new Cuboidf(0, 0, 0, 1, 0.25f, 1), new Cuboidf(0, 0, 0, 1, 0.75f, 1), null }), 5);
        Assert.Equal(FullBlock, SmokeUtils.SolidTop(new[] { new Cuboidf(0, 0, 0, 1, 1.5f, 1) }));
    }

    [Fact]
    public void A_block_without_collision_boxes_takes_its_top_from_its_selection_boxes()
    {
        Cuboidf[] torchSelection = { new Cuboidf(0.375f, 0, 0.375f, 0.625f, 0.8875f, 0.625f) };

        Assert.Equal(0.8875, SmokeUtils.SolidTop(null, torchSelection, null), 5);
        Assert.Equal(0.8875, SmokeUtils.SolidTop(Array.Empty<Cuboidf>(), torchSelection, Array.Empty<Cuboidf>()), 5);
    }

    [Fact]
    public void A_block_with_flat_collision_boxes_ignores_its_selection_boxes()
    {
        Cuboidf[] flat = { new Cuboidf(0, 0, 0, 1, 0, 1) };
        Cuboidf[] tall = { new Cuboidf(0, 0, 0, 1, 0.75f, 1) };

        Assert.Equal(NoSolid, SmokeUtils.SolidTop(flat, tall, flat));
    }

    [Fact]
    public void Smoke_vented_two_blocks_up_starts_above_a_full_block_beneath_the_target()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.UpCopy(2);

        SmokeUtils.VentPosition(source, target, FullBlock, null, out _, out double y, out _);

        Assert.True(y > target.Y, $"vented at {y}, inside the block below {target.Y}");
    }

    [Fact]
    public void A_nonsense_source_top_still_vents_at_a_finite_height()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        foreach (double top in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -5 })
        {
            SmokeUtils.VentPosition(source, source.UpCopy(), top, null, out _, out double y, out _);
            Assert.True(double.IsFinite(y), $"vented at {y} from a top of {top}");
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    public void Smoke_vented_sideways_starts_just_past_the_shared_face_and_moves_away(int stepX, int stepZ)
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.AddCopy(stepX, 0, stepZ);

        SmokeUtils.VentPosition(source, target, NoSolid, null, out double x, out double y, out double z);
        SmokeUtils.VentVelocity(source, target, out double velocityX, out double velocityY, out double velocityZ);

        double sharedFaceX = stepX == 0 ? source.X + 0.5 : Math.Max(source.X, target.X);
        double sharedFaceZ = stepZ == 0 ? source.Z + 0.5 : Math.Max(source.Z, target.Z);
        Assert.Equal(Math.Sign(stepX), Math.Sign(x - sharedFaceX));
        Assert.Equal(Math.Sign(stepZ), Math.Sign(z - sharedFaceZ));
        Assert.InRange(Math.Abs(x - sharedFaceX) + Math.Abs(z - sharedFaceZ), 0, BlockVoxels.BlockCenter);
        Assert.InRange(y, source.Y, source.Y + 1);
        Assert.Equal(Math.Sign(stepX), Math.Sign(velocityX));
        Assert.Equal(Math.Sign(stepZ), Math.Sign(velocityZ));
        Assert.Equal(0, velocityY);
    }

    [Fact]
    public void Smoke_vented_sideways_is_no_faster_than_smoke_vented_upward()
    {
        BlockPos source = new BlockPos(10, 64, -20);

        SmokeUtils.VentVelocity(source, source.EastCopy(), out double sidewaysX, out _, out _);
        SmokeUtils.VentVelocity(source, source.UpCopy(), out _, out double upwardY, out _);

        Assert.InRange(Math.Abs(sidewaysX), 0, upwardY);
    }

    [Fact]
    public void Vent_geometry_allocates_nothing()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.EastCopy();
        SmokeUtils.VentPosition(source, target, NoSolid, null, out _, out _, out _);
        SmokeUtils.VentVelocity(source, target, out _, out _, out _);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        SmokeUtils.VentPosition(source, target, NoSolid, null, out _, out _, out _);
        SmokeUtils.VentVelocity(source, target, out _, out _, out _);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    [Theory]
    [InlineData(float.NaN, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    [InlineData(-3f, 0)]
    [InlineData(0.4f, 0)]
    [InlineData(2.6f, 3)]
    [InlineData(1e12f, SmokeParcelLimits.MaximumAmount)]
    public void A_variable_production_rounds_to_whole_smoke_no_more_than_one_parcel(float production, int expected)
    {
        Assert.Equal(expected, SmokeUtils.WholeSmokeProduction(production));
    }

    [Fact]
    public void A_source_producing_nothing_stores_nothing_even_though_it_counts_as_small()
    {
        int storedSmoke = 0;

        Assert.False(SmokeUtils.AccumulateCappedAtOneParcel(ref storedSmoke, 0, 1, () => 0));
        Assert.Equal(0, storedSmoke);
    }

    [Fact]
    public void A_source_that_never_goes_out_stores_at_most_one_parcel()
    {
        int storedSmoke = SmokeParcelLimits.MaximumAmount - 1;

        Assert.True(SmokeUtils.AccumulateCappedAtOneParcel(ref storedSmoke, 1000, 1, () => 0));
        Assert.Equal(SmokeParcelLimits.MaximumAmount, storedSmoke);
    }

    [Fact]
    public void A_small_source_is_ready_to_release_once_it_holds_a_vent_of_smoke()
    {
        int storedSmoke = 0;
        for (int tick = 1; tick < SmokeUtils.MinimumVentAmount; tick++)
        {
            Assert.False(SmokeUtils.AccumulateCappedAtOneParcel(ref storedSmoke, TorchProduction, 1, () => 0.99f));
        }

        Assert.True(SmokeUtils.AccumulateCappedAtOneParcel(ref storedSmoke, TorchProduction, 1, () => 0.99f));
    }
}
