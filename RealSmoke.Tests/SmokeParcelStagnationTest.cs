using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeParcelStagnationTest
{
    private const float StepSeconds = 0.1f;
    private const long AnchoredAtStep = 100;

    [Fact]
    public void Drifting_within_a_block_of_the_anchor_does_not_leave_it()
    {
        Assert.False(SmokeParcelStagnation.HasLeftAnchor(0.6, -0.5, 0.3));
    }

    [Fact]
    public void Drifting_more_than_a_block_from_the_anchor_leaves_it()
    {
        Assert.True(SmokeParcelStagnation.HasLeftAnchor(0.8, 0, 0.8));
    }

    [Fact]
    public void A_non_finite_offset_leaves_the_anchor()
    {
        Assert.True(SmokeParcelStagnation.HasLeftAnchor(double.NaN, 0, 0));
        Assert.True(SmokeParcelStagnation.HasLeftAnchor(0, double.PositiveInfinity, 0));
    }

    [Fact]
    public void A_parcel_becomes_stagnant_only_after_staying_anchored_long_enough()
    {
        Assert.False(SmokeParcelStagnation.IsStagnant(AnchoredAtStep, AnchoredAtStep + 1, StepSeconds));
        Assert.True(SmokeParcelStagnation.IsStagnant(AnchoredAtStep, AnchoredAtStep + 1000, StepSeconds));
    }

    [Fact]
    public void An_unanchored_parcel_is_never_stagnant()
    {
        Assert.False(SmokeParcelStagnation.IsStagnant(SmokeParcelStagnation.Unanchored, long.MaxValue, StepSeconds));
    }

    [Fact]
    public void An_anchor_in_the_future_is_not_stagnant()
    {
        Assert.False(SmokeParcelStagnation.IsStagnant(AnchoredAtStep, AnchoredAtStep - 1000, StepSeconds));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-0.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_step_length_that_is_not_a_positive_number_is_never_stagnant(float stepSeconds)
    {
        Assert.False(SmokeParcelStagnation.IsStagnant(AnchoredAtStep, AnchoredAtStep + 1000, stepSeconds));
    }
}

public class SmokeParcelPinningTest
{
    private const float StepSeconds = 0.1f;
    private const byte JustPinned = 0;
    private const byte SecondOfSteps = 10;

    [Fact]
    public void A_parcel_counts_as_pinned_after_a_second_where_stagnation_takes_far_longer()
    {
        Assert.False(SmokeParcelStagnation.IsPinned(JustPinned, StepSeconds));
        Assert.True(SmokeParcelStagnation.IsPinned(SecondOfSteps, StepSeconds));
        Assert.False(SmokeParcelStagnation.IsStagnant(0, SecondOfSteps, StepSeconds));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(float.NaN)]
    public void A_step_length_that_is_not_a_positive_number_is_never_pinned(float stepSeconds)
    {
        Assert.False(SmokeParcelStagnation.IsPinned(byte.MaxValue, stepSeconds));
    }

    [Fact]
    public void Counting_steps_at_a_pin_stops_at_the_counters_limit_rather_than_wrapping_to_zero()
    {
        Assert.Equal(byte.MaxValue, SmokeParcelStagnation.CountPinnedStep(byte.MaxValue));
        Assert.Equal(SecondOfSteps, SmokeParcelStagnation.CountPinnedStep(SecondOfSteps - 1));
    }

    [Fact]
    public void Jittering_a_voxel_or_two_stays_at_the_pin()
    {
        PinAt(100.5, 64.5, -30.5, out short x, out short y, out short z);

        Assert.False(SmokeParcelStagnation.HasLeftPin(x, y, z, 100.6, 64.45, -30.55));
    }

    [Fact]
    public void Drifting_a_fraction_of_a_block_leaves_the_pin_but_not_the_stagnation_anchor()
    {
        PinAt(100.5, 64.5, -30.5, out short x, out short y, out short z);

        Assert.True(SmokeParcelStagnation.HasLeftPin(x, y, z, 101, 64.5, -30.5));
        Assert.False(SmokeParcelStagnation.HasLeftAnchor(0.5, 0, 0));
    }

    [Theory]
    [InlineData(255.9, 256.1)]
    [InlineData(-0.1, 0.1)]
    [InlineData(1_000_000.95, 1_000_001.05)]
    [InlineData(-1_000_000.95, -1_000_001.05)]
    public void Crossing_the_point_where_the_stored_coordinate_wraps_is_still_a_small_move(double from, double to)
    {
        PinAt(from, 0, 0, out short x, out short y, out short z);

        Assert.False(SmokeParcelStagnation.HasLeftPin(x, y, z, to, 0, 0));
    }

    [Fact]
    public void A_non_finite_position_leaves_the_pin()
    {
        PinAt(0, 0, 0, out short x, out short y, out short z);

        Assert.True(SmokeParcelStagnation.HasLeftPin(x, y, z, double.NaN, 0, 0));
        Assert.True(SmokeParcelStagnation.HasLeftPin(x, y, z, 0, double.PositiveInfinity, 0));
    }

    private static void PinAt(double x, double y, double z, out short pinX, out short pinY, out short pinZ)
    {
        pinX = SmokeParcelStagnation.PinCoordinate(x);
        pinY = SmokeParcelStagnation.PinCoordinate(y);
        pinZ = SmokeParcelStagnation.PinCoordinate(z);
    }
}
