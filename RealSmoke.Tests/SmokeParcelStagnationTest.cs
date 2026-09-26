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
