using System;
using System.Collections.Generic;
using System.Threading;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeQueryApiTest
{
    private const double Tolerance = 1e-9;

    private sealed class RecordingSmoke
    {
        public int Amount;
        public int QueryCount;
        public SmokeQuerySphere LastSphere;

        public int AmountIn(SmokeQuerySphere sphere)
        {
            QueryCount++;
            LastSphere = sphere;
            return Amount;
        }
    }

    private static (SmokeQueryApi Api, RecordingSmoke Smoke) ApiWithSmoke(int amount)
    {
        RecordingSmoke smoke = new RecordingSmoke { Amount = amount };
        return (new SmokeQueryApi(smoke.AmountIn, Environment.CurrentManagedThreadId), smoke);
    }

    [Fact]
    public void A_sphere_holds_points_within_its_radius_in_every_direction_and_no_further()
    {
        SmokeQuerySphere sphere = new SmokeQuerySphere(10, 20, 30, 1.25);

        Assert.True(sphere.Contains(10, 21.25, 30));
        Assert.True(sphere.Contains(10.8, 20.8, 30.5));
        Assert.False(sphere.Contains(10.9, 20.9, 30));
        Assert.False(sphere.Contains(10, 18.7, 30));
        Assert.Equal(8.75, sphere.MinX, Tolerance);
        Assert.Equal(21.25, sphere.MaxY, Tolerance);
    }

    [Fact]
    public void A_sphere_with_a_negative_radius_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SmokeQuerySphere(0, 0, 0, -1));
    }

    [Fact]
    public void The_amount_near_a_point_is_the_smoke_in_a_sphere_of_that_radius_about_it()
    {
        (SmokeQueryApi api, RecordingSmoke smoke) = ApiWithSmoke(amount: 12);

        Assert.Equal(12, api.SmokeAmountNear(4.5, 70.5, -3.5, 1.25));
        Assert.True(smoke.LastSphere.Contains(4.5, 71.75, -3.5));
        Assert.False(smoke.LastSphere.Contains(4.5, 71.76, -3.5));
    }

    [Fact]
    public void A_huge_radius_is_clamped_rather_than_scanning_the_world()
    {
        (SmokeQueryApi api, RecordingSmoke smoke) = ApiWithSmoke(amount: 1);

        api.SmokeAmountNear(0, 0, 0, 1e9);

        Assert.Equal(SmokeQueryApi.MaximumRadius, smoke.LastSphere.MaxX, Tolerance);
    }

    [Theory]
    [InlineData(0, 0, 0, double.NaN)]
    [InlineData(0, 0, 0, double.PositiveInfinity)]
    [InlineData(0, 0, 0, -1)]
    [InlineData(double.NaN, 0, 0, 1)]
    [InlineData(0, double.NegativeInfinity, 0, 1)]
    public void A_non_finite_or_negative_input_reports_no_smoke_without_querying(double x, double y, double z, double radius)
    {
        (SmokeQueryApi api, RecordingSmoke smoke) = ApiWithSmoke(amount: 50);

        Assert.Equal(0, api.SmokeAmountNear(x, y, z, radius));
        Assert.False(api.IsSmokeNear(x, y, z, radius, 1));
        Assert.Equal(0, smoke.QueryCount);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(0, -5, false)]
    [InlineData(1, 0, true)]
    [InlineData(7, 8, false)]
    [InlineData(8, 8, true)]
    public void Smoke_is_near_when_there_is_some_and_at_least_the_minimum(int amount, int minimumAmount, bool expected)
    {
        (SmokeQueryApi api, _) = ApiWithSmoke(amount);

        Assert.Equal(expected, api.IsSmokeNear(0, 0, 0, 1, minimumAmount));
    }

    [Fact]
    public void A_query_from_another_thread_is_refused_rather_than_racing_the_simulation()
    {
        (SmokeQueryApi api, _) = ApiWithSmoke(amount: 1);
        Exception thrown = null;
        Thread worker = new Thread(() =>
        {
            try { api.SmokeAmountNear(0, 0, 0, 1); }
            catch (Exception exception) { thrown = exception; }
        });

        worker.Start();
        worker.Join();

        Assert.IsType<InvalidOperationException>(thrown);
    }

    [Fact]
    public void Published_queries_are_the_plain_delegate_types_the_documentation_tells_callers_to_cast_to()
    {
        (SmokeQueryApi api, _) = ApiWithSmoke(amount: 9);
        Dictionary<string, object> objectCache = new Dictionary<string, object>();

        api.Publish(objectCache);

        Func<double, double, double, double, int> smokeAmountNear =
            Assert.IsType<Func<double, double, double, double, int>>(objectCache["realsmoke:smokeAmountNear"]);
        Func<double, double, double, double, int, bool> isSmokeNear =
            Assert.IsType<Func<double, double, double, double, int, bool>>(objectCache["realsmoke:isSmokeNear"]);
        Assert.Equal(9, smokeAmountNear(0, 0, 0, 1));
        Assert.True(isSmokeNear(0, 0, 0, 1, 9));
    }

    [Fact]
    public void Withdrawn_queries_leave_no_stale_entry_behind()
    {
        (SmokeQueryApi api, _) = ApiWithSmoke(amount: 1);
        Dictionary<string, object> objectCache = new Dictionary<string, object> { ["othermod:thing"] = 1 };

        api.Publish(objectCache);
        SmokeQueryApi.Withdraw(objectCache);

        Assert.Equal(new[] { "othermod:thing" }, objectCache.Keys);
    }
}
