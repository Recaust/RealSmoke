using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeParcelDissipationTest
{
    [Fact]
    public void Decide_deactivates_a_parcel_below_the_minimum_amount()
    {
        SmokeParcelDissipationDecision decision = SmokeParcelDissipation.Decide(
            amount: 2,
            velocityX: 0,
            velocityY: 0,
            velocityZ: 0,
            timeSinceDissipation: 1,
            smokeCount: 0,
            maximumSmokeCount: 100,
            rainfallDistance: 0,
            hasRecentInteraction: false,
            isSettling: false,
            dissipationRate: 1,
            nextRandom: () => 1);

        Assert.True(decision.ShouldDeactivate);
        Assert.Equal(0, decision.AmountToRemove);
    }

    [Fact]
    public void Decide_removes_more_smoke_when_population_exceeds_the_configured_limit()
    {
        SmokeParcelDissipationDecision decision = SmokeParcelDissipation.Decide(
            amount: 10,
            velocityX: 1,
            velocityY: 0,
            velocityZ: 0,
            timeSinceDissipation: 1,
            smokeCount: 200,
            maximumSmokeCount: 100,
            rainfallDistance: 0,
            hasRecentInteraction: false,
            isSettling: false,
            dissipationRate: 1,
            nextRandom: () => 1);

        Assert.False(decision.ShouldDeactivate);
        Assert.True(decision.AmountToRemove > 1);
        Assert.True(decision.ResetDissipationTimer);
    }

    [Fact]
    public void Non_finite_velocity_is_treated_as_still_air_rather_than_poisoning_the_decision()
    {
        SmokeParcelDissipationDecision decision = SmokeParcelDissipation.Decide(
            10, double.NaN, double.PositiveInfinity, 0, 100, 0, 100, 0, false, false, 1, () => 1);

        Assert.False(decision.ShouldDeactivate);
        Assert.Equal(0, decision.AmountToRemove);
    }

    [Fact]
    public void Settling_smoke_at_rest_still_dissipates_where_free_smoke_at_rest_lingers()
    {
        SmokeParcelDissipationDecision settling = SmokeParcelDissipation.Decide(
            10, 0, 0, 0, 100, 0, 100, 0, false, true, 1, () => 1);
        SmokeParcelDissipationDecision free = SmokeParcelDissipation.Decide(
            10, 0, 0, 0, 100, 0, 100, 0, false, false, 1, () => 1);

        Assert.True(settling.AmountToRemove > 0);
        Assert.Equal(0, free.AmountToRemove);
    }

    [Fact]
    public void The_component_overload_allocates_no_garbage()
    {
        System.Func<double> nextRandom = () => 1;
        SmokeParcelDissipation.Decide(10, 1, 0, 0, 1, 200, 100, 0, false, false, 1, nextRandom);

        long allocatedBefore = System.GC.GetAllocatedBytesForCurrentThread();
        SmokeParcelDissipation.Decide(10, 1, 0, 0, 1, 200, 100, 0, false, false, 1, nextRandom);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }
}
