using System;
using System.Collections.Generic;
using RealSmoke;

namespace RealSmoke.Tests;

public class IntervalSlicingTest
{
    private const float IntervalSeconds = 0.2f;
    private static readonly float[] IrregularTickSeconds = { 0.017f, 0.023f, 0.02f, 0.031f, 0.009f, 0.02f, 0.044f };

    [Fact]
    public void Target_follows_elapsed_time_and_reaches_every_item_once()
    {
        foreach (int itemCount in new[] { 0, 1, 7, 3000 })
        {
            int completed = 0;
            foreach (float elapsed in new[] { 0.02f, 0.05f, 0.11f, 0.2f, 0.24f })
            {
                int target = IntervalSlicing.TargetCompleted(itemCount, elapsed, IntervalSeconds);
                Assert.InRange(target, completed, itemCount);
                completed = target;
            }

            Assert.Equal(itemCount, completed);
        }
    }

    [Theory]
    [InlineData(float.NaN, 0.2f)]
    [InlineData(float.PositiveInfinity, 0.2f)]
    [InlineData(0.1f, 0f)]
    [InlineData(0.1f, float.NaN)]
    public void Target_is_zero_for_unusable_time(float elapsed, float interval)
    {
        Assert.Equal(0, IntervalSlicing.TargetCompleted(10, elapsed, interval));
    }

    [Fact]
    public void Every_player_is_served_exactly_once_per_interval_under_irregular_ticks()
    {
        foreach (int playerCount in new[] { 1, 3, 10, 100 })
        {
            IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
            List<int[]> servesPerInterval = new List<int[]>();
            int[] serves = null;
            for (int tick = 0; tick < 400; tick++)
            {
                if (schedule.IsIntervalDue)
                {
                    schedule.BeginInterval(playerCount);
                    serves = new int[playerCount];
                    servesPerInterval.Add(serves);
                }

                int firstDue = schedule.ServedCount;
                int dueCount = schedule.Advance(IrregularTickSeconds[tick % IrregularTickSeconds.Length]);
                for (int player = firstDue; player < firstDue + dueCount; player++) serves[player]++;
            }

            for (int interval = 0; interval < servesPerInterval.Count - 1; interval++)
            {
                Assert.All(servesPerInterval[interval], serveCount => Assert.Equal(1, serveCount));
            }

            Assert.All(servesPerInterval[^1], serveCount => Assert.InRange(serveCount, 0, 1));
        }
    }

    [Fact]
    public void No_tick_serves_more_than_its_share_plus_the_overshoot_it_carries()
    {
        const int playerCount = 100;
        IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
        float previousTickSeconds = 0;
        for (int tick = 0; tick < 400; tick++)
        {
            if (schedule.IsIntervalDue) schedule.BeginInterval(playerCount);
            float tickSeconds = IrregularTickSeconds[tick % IrregularTickSeconds.Length];

            int dueCount = schedule.Advance(tickSeconds);

            float longestCoveredSeconds = tickSeconds + previousTickSeconds;
            int fairShare = (int)Math.Ceiling(playerCount * longestCoveredSeconds / IntervalSeconds) + 1;
            Assert.InRange(dueCount, 0, fairShare);
            Assert.InRange(dueCount, 0, playerCount / 2);
            previousTickSeconds = tickSeconds;
        }
    }

    [Fact]
    public void Long_tick_after_a_hitch_serves_the_remainder_and_no_more()
    {
        IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
        schedule.BeginInterval(10);
        int servedBeforeHitch = schedule.Advance(0.05f);

        int servedByHitch = schedule.Advance(5f);

        Assert.Equal(10, servedBeforeHitch + servedByHitch);
        Assert.Equal(0, schedule.Advance(5f));
        Assert.True(schedule.IsIntervalDue);
        schedule.BeginInterval(10);
        Assert.InRange(schedule.Advance(0.02f), 0, 2);
    }

    [Fact]
    public void Interval_does_not_drift_when_ticks_overshoot_the_interval()
    {
        IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
        const float tickSeconds = 0.03f;
        const int tickCount = 1000;
        int intervalsBegun = 0;
        for (int tick = 0; tick < tickCount; tick++)
        {
            if (schedule.IsIntervalDue)
            {
                schedule.BeginInterval(4);
                intervalsBegun++;
            }

            schedule.Advance(tickSeconds);
        }

        int expectedIntervals = (int)(tickCount * tickSeconds / IntervalSeconds);
        Assert.InRange(intervalsBegun, expectedIntervals, expectedIntervals + 1);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-1f)]
    [InlineData(0f)]
    [InlineData(float.PositiveInfinity)]
    public void Unusable_tick_length_serves_nobody_and_does_not_stall_the_schedule(float tickSeconds)
    {
        IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
        schedule.BeginInterval(5);

        Assert.Equal(0, schedule.Advance(tickSeconds));
        Assert.Equal(5, schedule.Advance(IntervalSeconds));
    }

    [Fact]
    public void Empty_interval_serves_nobody()
    {
        IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
        schedule.BeginInterval(0);

        Assert.Equal(0, schedule.Advance(IntervalSeconds));
        Assert.True(schedule.IsIntervalDue);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-0.2f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Unusable_interval_is_rejected(float intervalSeconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new IntervalRoundRobin(intervalSeconds));
    }

    [Theory]
    [InlineData(10, 4, 3, 3)]
    [InlineData(10, 4, 100, 6)]
    [InlineData(4, 4, 3, 0)]
    [InlineData(4, 9, 3, 0)]
    [InlineData(10, 0, 0, 0)]
    public void Due_visits_are_bounded_per_callback_and_never_negative(int target, int visited, int maximum, int expected)
    {
        Assert.Equal(expected, IntervalSlicing.BoundedDueCount(target, visited, maximum));
    }
}
