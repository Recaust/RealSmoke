using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeParcelInteractionTest
{
    [Fact]
    public void Repulsion_separates_overlapping_parcels_without_exceeding_the_speed_limits()
    {
        SmokeParcelState lighter = CreateState(amount: 10, position: new Vec3d(), velocity: new Vec3d());
        SmokeParcelState heavier = CreateState(amount: 20, position: new Vec3d(), velocity: new Vec3d());

        bool repelled = SmokeParcelInteraction.TryRepelVelocities(lighter, heavier,
            out (double X, double Y, double Z) movedLighter, out (double X, double Y, double Z) movedHeavier);

        Assert.True(repelled);
        Assert.True(movedLighter.X < 0);
        Assert.True(movedHeavier.X > 0);
        Assert.InRange(movedLighter.X, -0.5, 0.5);
        Assert.InRange(movedHeavier.X, -0.5, 0.5);
    }

    [Fact]
    public void Repulsion_rejects_an_empty_parcel()
    {
        SmokeParcelState valid = CreateState(amount: 10, position: new Vec3d(), velocity: new Vec3d());
        SmokeParcelState empty = CreateState(amount: 0, position: new Vec3d(), velocity: new Vec3d());

        Assert.False(SmokeParcelInteraction.TryRepelVelocities(valid, empty, out _, out _));
    }

    [Fact]
    public void Repulsion_survives_a_non_finite_ambient_temperature()
    {
        SmokeParcelState first = CreateState(amount: 10, position: new Vec3d(), velocity: new Vec3d()) with
        {
            EnvironmentTemperature = float.NaN
        };
        SmokeParcelState second = CreateState(amount: 20, position: new Vec3d(0.4, 0, 0), velocity: new Vec3d());

        Assert.True(SmokeParcelInteraction.TryRepelVelocities(first, second,
            out (double X, double Y, double Z) firstVelocity, out (double X, double Y, double Z) secondVelocity));
        Assert.True(double.IsFinite(firstVelocity.Y));
        Assert.True(double.IsFinite(secondVelocity.Y));
    }

    [Fact]
    public void Repulsion_allocates_no_garbage()
    {
        SmokeParcelState first = CreateState(10, new Vec3d(), new Vec3d());
        SmokeParcelState second = CreateState(20, new Vec3d(0.4, 0, 0.4), new Vec3d());
        SmokeParcelInteraction.TryRepelVelocities(first, second, out _, out _);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        bool repelled = SmokeParcelInteraction.TryRepelVelocities(first, second, out _, out _);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(repelled);
        Assert.Equal(0, allocated);
    }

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

    private static SmokeParcelState CreateState(float amount, Vec3d position, Vec3d velocity)
    {
        return new SmokeParcelState(position, velocity, new Vec3d(), amount, 4500, 0, 0, 0, 0, 0, 0, false, false);
    }
}
