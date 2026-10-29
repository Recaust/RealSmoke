using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelDissipationTest
{
    private const int UnderSky = 0;
    private const int Sheltered = RainfallSearch.NotFoundDistance;
    private const float ShortTimer = 0.2f;

    private static SmokeParcelDissipationDecision Decide(
        float timeSinceDissipation, int rainfallDistance, float amount = 10, int smokeCount = 0)
    {
        return SmokeParcelDissipation.Decide(amount, timeSinceDissipation, smokeCount, maximumSmokeCount: 100,
            rainfallDistance, hasRecentInteraction: false, dissipationRate: 1, nextRandom: () => 1);
    }

    [Fact]
    public void Decide_deactivates_a_parcel_below_the_minimum_amount()
    {
        SmokeParcelDissipationDecision decision = Decide(1, UnderSky, amount: 2);

        Assert.True(decision.ShouldDeactivate);
        Assert.Equal(0, decision.AmountToRemove);
    }

    [Fact]
    public void Decide_removes_more_smoke_when_population_exceeds_the_configured_limit()
    {
        SmokeParcelDissipationDecision decision = Decide(1, Sheltered, smokeCount: 200);

        Assert.False(decision.ShouldDeactivate);
        Assert.True(decision.AmountToRemove > 1);
        Assert.True(decision.ResetDissipationTimer);
    }

    [Fact]
    public void Sheltered_smoke_dissipates_once_its_timer_has_run()
    {
        SmokeParcelDissipationDecision decision = Decide(100, Sheltered);

        Assert.True(decision.AmountToRemove > 0);
        Assert.True(decision.ResetDissipationTimer);
    }

    [Fact]
    public void Smoke_under_open_sky_dissipates_sooner_than_sheltered_smoke()
    {
        Assert.Equal(0, Decide(ShortTimer, Sheltered).AmountToRemove);
        Assert.True(Decide(ShortTimer, UnderSky).AmountToRemove > 0);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-1f)]
    public void An_invalid_dissipation_rate_retains_the_parcel(float dissipationRate)
    {
        SmokeParcelDissipationDecision decision = SmokeParcelDissipation.Decide(
            10, 100, 0, 100, UnderSky, false, dissipationRate, () => 1);

        Assert.Equal(0, decision.AmountToRemove);
    }

    [Fact]
    public void The_component_overload_allocates_no_garbage()
    {
        Decide(1, UnderSky, smokeCount: 200);

        long allocatedBefore = System.GC.GetAllocatedBytesForCurrentThread();
        Decide(1, UnderSky, smokeCount: 200);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }
}
