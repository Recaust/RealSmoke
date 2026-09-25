using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeParcelBandwidthBudgetTest
{
    private const int Uncapped = 0;
    private const float IntervalSeconds = 0.2f;
    private const int RecordLength = 40;

    [Fact]
    public void Players_in_light_smoke_get_everything_and_the_remainder_goes_to_heavy_smoke()
    {
        int cap = SmokeParcelBandwidthBudget.FairShareCap(new List<int> { 1000, 10, 1000 }, recordBudget: 510);

        Assert.Equal(250, cap);
    }

    [Fact]
    public void A_budget_that_covers_every_demand_is_uncapped()
    {
        int cap = SmokeParcelBandwidthBudget.FairShareCap(new List<int> { 5, 20, 100 }, recordBudget: 125);

        Assert.Equal(Uncapped, cap);
    }

    [Fact]
    public void A_budget_smaller_than_the_player_count_still_caps_at_one_rather_than_uncapping()
    {
        int cap = SmokeParcelBandwidthBudget.FairShareCap(new List<int> { 50, 50, 50 }, recordBudget: 2);

        Assert.Equal(1, cap);
    }

    [Fact]
    public void Unknown_demands_do_not_overflow_the_share()
    {
        int cap = SmokeParcelBandwidthBudget.FairShareCap(
            new List<int> { int.MaxValue, int.MaxValue, 100 }, recordBudget: 1100);

        Assert.Equal(500, cap);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void No_budget_is_uncapped(int recordBudget)
    {
        Assert.Equal(Uncapped, SmokeParcelBandwidthBudget.FairShareCap(new List<int> { 10, 20 }, recordBudget));
    }

    [Fact]
    public void No_players_is_uncapped()
    {
        Assert.Equal(Uncapped, SmokeParcelBandwidthBudget.FairShareCap(new List<int>(), recordBudget: 100));
    }

    [Fact]
    public void Doubling_the_bandwidth_doubles_the_records_per_interval()
    {
        int single = SmokeParcelBandwidthBudget.RecordsPerInterval(10f, IntervalSeconds, RecordLength);
        int doubled = SmokeParcelBandwidthBudget.RecordsPerInterval(20f, IntervalSeconds, RecordLength);

        Assert.True(single > 0);
        Assert.InRange(doubled, 2 * single, 2 * single + 1);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    [InlineData(float.NaN)]
    public void No_bandwidth_is_uncapped(float megabitsPerSecond)
    {
        Assert.Equal(Uncapped, SmokeParcelBandwidthBudget.RecordsPerInterval(megabitsPerSecond, IntervalSeconds, RecordLength));
    }

    [Fact]
    public void A_bandwidth_too_small_for_one_record_still_allows_one()
    {
        Assert.Equal(1, SmokeParcelBandwidthBudget.RecordsPerInterval(0.00001f, IntervalSeconds, RecordLength));
    }
}
