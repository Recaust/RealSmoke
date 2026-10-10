using System;
using System.Collections.Generic;
using System.Linq;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeServerScheduleTest
{
    [Fact]
    public void Every_slice_carries_a_share_of_replication_and_emission_rather_than_a_burst()
    {
        SmokeServerSchedule schedule = new SmokeServerSchedule();
        List<int> physics = new List<int>();
        List<int> replication = new List<int>();
        List<int> emission = new List<int>();
        int slice = 0;
        for (int tick = 0; tick < 10; tick++)
        {
            schedule.Advance(0.02f,
                () => physics.Add(slice++),
                _ => replication.Add(slice - 1),
                _ => emission.Add(slice - 1));
        }

        Assert.Equal(Enumerable.Range(0, 10), physics);
        Assert.Equal(physics, replication);
        Assert.Equal(physics, emission);
    }

    [Fact]
    public void A_steps_worth_of_slices_hands_out_exactly_one_step_of_elapsed_time()
    {
        SmokeServerSchedule schedule = new SmokeServerSchedule();
        float replicationSeconds = 0;
        float emissionSeconds = 0;
        for (int slice = 0; slice < SmokeStepSlices.SliceCount; slice++)
        {
            schedule.Advance(0.02f, () => { },
                elapsed => replicationSeconds += elapsed,
                elapsed => emissionSeconds += elapsed);
        }

        Assert.Equal(SmokeController.StepSeconds, replicationSeconds, 5);
        Assert.Equal(SmokeController.StepSeconds, emissionSeconds, 5);
    }

    [Fact]
    public void Hitch_debt_is_bounded_and_drained_over_callbacks()
    {
        SmokeServerSchedule schedule = new SmokeServerSchedule();
        int physics = 0;
        int replication = 0;
        int emission = 0;
        schedule.Advance(5f, () => physics++, _ => replication++, _ => emission++);
        Assert.InRange(physics, 1, 2);
        Assert.True(schedule.DroppedSeconds > 0);

        for (int tick = 0; tick < 30; tick++)
            schedule.Advance(0.02f, () => physics++, _ => replication++, _ => emission++);

        Assert.True(physics > 2);
        Assert.True(replication > 0);
        Assert.True(emission > 0);
        Assert.InRange(schedule.PendingSeconds, 0, 0.5);
    }

    [Fact]
    public void Catch_up_slices_beyond_one_per_callback_are_reported_with_dropped_debt()
    {
        SmokeServerSchedule schedule = new SmokeServerSchedule();
        schedule.Advance(5f, () => { }, _ => { }, _ => { });

        Assert.Equal(1, schedule.LastCatchUpSlices);
        Assert.Equal(schedule.DroppedSeconds, schedule.LastDroppedSeconds);
        schedule.Advance(0.02f, () => { }, _ => { }, _ => { });
        Assert.Equal(1, schedule.LastCatchUpSlices);
        Assert.Equal(0, schedule.LastDroppedSeconds);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-1f)]
    [InlineData(0f)]
    public void Invalid_elapsed_time_neither_advances_nor_reports(float elapsed)
    {
        SmokeServerSchedule schedule = new SmokeServerSchedule();
        int physics = 0;
        schedule.Advance(elapsed, () => physics++, _ => { }, _ => { });

        Assert.Equal(0, physics);
        Assert.Equal(0, schedule.LastCatchUpSlices);
    }
}
