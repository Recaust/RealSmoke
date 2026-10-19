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
    public void Can_merge_accepts_a_parcel_settled_exactly_as_long_as_spreading_waits()
    {
        SmokeParcelState state = CreateMergeCandidate(
            amount: 20, timeSinceSpread: SmokeParcelSpread.SettleSeconds, isOutside: false);

        Assert.True(SmokeParcelInteraction.CanMerge(state, maximumMergeAmount: 32));
    }

    [Fact]
    public void Can_merge_rejects_a_parcel_that_is_outside()
    {
        SmokeParcelState state = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: true);

        Assert.False(SmokeParcelInteraction.CanMerge(state, maximumMergeAmount: 32));
    }

    [Fact]
    public void Can_merge_rejects_a_parcel_in_a_semiporous_block_so_spreading_there_is_not_undone()
    {
        SmokeParcelState state = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false) with
        {
            IsSemiporous = true
        };

        Assert.False(SmokeParcelInteraction.CanMerge(state, maximumMergeAmount: 32));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Merge_selection_respects_obstruction(bool obstructed, bool expected)
    {
        SmokeParcelState first = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false);
        SmokeParcelState second = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false);

        Assert.Equal(expected, SmokeParcelInteraction.ShouldMerge(first, second, 64, (a, b) => obstructed, NeverTrapped));
    }

    [Theory]
    [InlineData(40, 5, false)]
    [InlineData(20, 1, false)]
    [InlineData(20, 5, true)]
    public void Obstruction_is_walked_only_for_a_pair_that_could_otherwise_merge(float amount, float timeSinceSpread,
        bool expectedWalk)
    {
        SmokeParcelState first = CreateMergeCandidate(amount, timeSinceSpread, isOutside: false);
        SmokeParcelState second = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false);
        bool wasWalked = false;

        SmokeParcelInteraction.ShouldMerge(first, second, 64, (a, b) => wasWalked = true, NeverTrapped);

        Assert.Equal(expectedWalk, wasWalked);
    }

    [Theory]
    [InlineData(40, 20, true)]
    [InlineData(63, 1, true)]
    [InlineData(40, 30, false)]
    public void Trapped_parcels_merge_up_to_the_largest_parcel(float firstAmount, float secondAmount, bool expected)
    {
        SmokeParcelState first = CreateMergeCandidate(firstAmount, timeSinceSpread: 5, isOutside: false);
        SmokeParcelState second = CreateMergeCandidate(secondAmount, timeSinceSpread: 5, isOutside: false);

        Assert.Equal(expected, SmokeParcelInteraction.ShouldMerge(first, second, 64, NeverObstructed, AlwaysTrapped));
    }

    [Fact]
    public void Parcels_that_are_not_both_trapped_keep_the_half_size_limit()
    {
        SmokeParcelState large = CreateMergeCandidate(amount: 40, timeSinceSpread: 5, isOutside: false);
        SmokeParcelState small = CreateMergeCandidate(amount: 20, timeSinceSpread: 5, isOutside: false);

        Assert.False(SmokeParcelInteraction.ShouldMerge(large, small, 64, NeverObstructed, state => state.Amount > 30));
    }

    [Fact]
    public void A_trapped_pair_still_respects_obstruction_and_recent_spreading()
    {
        SmokeParcelState large = CreateMergeCandidate(amount: 40, timeSinceSpread: 5, isOutside: false);
        SmokeParcelState justSpread = CreateMergeCandidate(amount: 20, timeSinceSpread: 1, isOutside: false);

        Assert.False(SmokeParcelInteraction.ShouldMerge(large, justSpread, 64, NeverObstructed, AlwaysTrapped));
        Assert.False(SmokeParcelInteraction.ShouldMerge(large, large with { Amount = 20 }, 64, (a, b) => true,
            AlwaysTrapped));
    }

    [Theory]
    [InlineData(20, 20, false)]
    [InlineData(40, 30, false)]
    [InlineData(40, 20, true)]
    public void Whether_parcels_are_trapped_is_asked_only_when_it_decides_the_merge(float firstAmount,
        float secondAmount, bool expectedQuestion)
    {
        SmokeParcelState first = CreateMergeCandidate(firstAmount, timeSinceSpread: 5, isOutside: false);
        SmokeParcelState second = CreateMergeCandidate(secondAmount, timeSinceSpread: 5, isOutside: false);
        bool wasAsked = false;

        SmokeParcelInteraction.ShouldMerge(first, second, 64, NeverObstructed, state => wasAsked = true);

        Assert.Equal(expectedQuestion, wasAsked);
    }

    [Theory]
    [InlineData(1, SmokeEscapeSearch.NoFlow, false, true)]
    [InlineData(-1, SmokeEscapeSearch.NoFlow, false, true)]
    [InlineData(1, 2, false, false)]
    [InlineData(0, SmokeEscapeSearch.NoFlow, false, false)]
    [InlineData(1, 2, true, true)]
    [InlineData(0, SmokeEscapeSearch.NoFlow, true, true)]
    public void Smoke_is_trapped_with_no_way_out_or_once_it_has_stopped_moving(int buoyancySign, int flowFace,
        bool isStagnant, bool expected)
    {
        Assert.Equal(expected, SmokeParcelInteraction.IsTrapped(buoyancySign, flowFace, isStagnant));
    }

    private static bool NeverObstructed(SmokeParcelState first, SmokeParcelState second) => false;

    private static bool NeverTrapped(SmokeParcelState state) => false;

    private static bool AlwaysTrapped(SmokeParcelState state) => true;

    private static SmokeParcelState CreateMergeCandidate(float amount, float timeSinceSpread, bool isOutside)
    {
        return new SmokeParcelState(
            new FastVec3d(), new FastVec3d(), new FastVec3d(), amount, 4500, 0, 0, 0, 0, 0, 0, isOutside, false,
            environmentTemperature: 0, hasCollided: false, timeSinceDissipation: 0, timeSinceSpread: timeSinceSpread);
    }
}
