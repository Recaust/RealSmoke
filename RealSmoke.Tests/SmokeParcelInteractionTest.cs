using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeParcelInteractionTest
{
    [Fact]
    public void Can_merge_accepts_a_settled_parcel_under_the_merge_amount()
    {
        SmokeParcelState state = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false);

        Assert.True(SmokeParcelInteraction.CanMerge(state, maximumMergeAmount: 32));
    }

    [Fact]
    public void Can_merge_rejects_a_parcel_at_or_above_the_merge_amount()
    {
        SmokeParcelState state = CreateMergeCandidate(amount: 32, timeSinceSpread: 5, isOutside: false);

        Assert.False(SmokeParcelInteraction.CanMerge(state, maximumMergeAmount: 32));
    }

    [Fact]
    public void Can_merge_rejects_a_parcel_that_spread_too_recently()
    {
        SmokeParcelState state = CreateMergeCandidate(amount: 20, timeSinceSpread: 1, isOutside: false);

        Assert.False(SmokeParcelInteraction.CanMerge(state, maximumMergeAmount: 32));
    }

    [Fact]
    public void Can_merge_rejects_a_parcel_that_is_outside()
    {
        SmokeParcelState state = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: true);

        Assert.False(SmokeParcelInteraction.CanMerge(state, maximumMergeAmount: 32));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Merge_selection_respects_obstruction(bool obstructed, bool expected)
    {
        SmokeParcelState first = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false);
        SmokeParcelState second = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false);

        Assert.Equal(expected, SmokeParcelInteraction.ShouldMerge(first, second, 64, obstructed));
    }

    private static SmokeParcelState CreateMergeCandidate(float amount, float timeSinceSpread, bool isOutside)
    {
        return new SmokeParcelState(
            new Vec3d(), new Vec3d(), new Vec3d(), amount, 4500, 0, 0, 0, 0, 0, 0, isOutside, false,
            environmentTemperature: 0, hasCollided: false, timeSinceDissipation: 0, timeSinceSpread: timeSinceSpread);
    }
}
