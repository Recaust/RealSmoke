using System;
using System.Collections.Generic;
using System.Linq;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class EmitterTickScheduleTest
{
    private const float SliceSeconds = 0.1f;
    private const int UnevenTickCount = 25;

    [Fact]
    public void Every_tick_runs_exactly_once_per_cycle()
    {
        EmitterTickSchedule schedule = new EmitterTickSchedule();
        int[] runCounts = new int[UnevenTickCount];
        for (int tickIndex = 0; tickIndex < runCounts.Length; tickIndex++)
        {
            int capturedIndex = tickIndex;
            schedule.Add(_ => runCounts[capturedIndex]++);
        }

        for (int slice = 0; slice < EmitterTickSchedule.SliceCount; slice++) schedule.Advance(SliceSeconds);

        Assert.All(runCounts, runCount => Assert.Equal(1, runCount));
    }

    [Fact]
    public void Ticks_are_spread_evenly_across_slices()
    {
        EmitterTickSchedule schedule = new EmitterTickSchedule();
        int runsThisSlice = 0;
        AddDistinctTicks(schedule, UnevenTickCount, () => runsThisSlice++);

        List<int> runsPerSlice = new List<int>();
        for (int slice = 0; slice < EmitterTickSchedule.SliceCount; slice++)
        {
            runsThisSlice = 0;
            schedule.Advance(SliceSeconds);
            runsPerSlice.Add(runsThisSlice);
        }

        Assert.True(runsPerSlice.Max() - runsPerSlice.Min() <= 1);
    }

    [Fact]
    public void A_tick_receives_the_time_since_its_slice_last_ran()
    {
        EmitterTickSchedule schedule = new EmitterTickSchedule();
        List<float> elapsedTimes = new List<float>();
        schedule.Add(elapsedTimes.Add);

        for (int slice = 0; slice < EmitterTickSchedule.SliceCount * 3; slice++) schedule.Advance(SliceSeconds);

        Assert.Equal(3, elapsedTimes.Count);
        Assert.All(elapsedTimes.Skip(1),
            elapsed => Assert.Equal(SliceSeconds * EmitterTickSchedule.SliceCount, elapsed, 3));
    }

    [Fact]
    public void A_tick_removed_while_its_slice_runs_does_not_disturb_the_others()
    {
        EmitterTickSchedule schedule = new EmitterTickSchedule();
        int survivorRuns = 0;
        int removedRuns = 0;
        Action<float> removed = null;
        removed = _ =>
        {
            removedRuns++;
            schedule.Remove(removed);
        };
        AddDistinctTicks(schedule, EmitterTickSchedule.SliceCount, () => survivorRuns++);
        schedule.Add(removed);
        AddDistinctTicks(schedule, 1, () => survivorRuns++);

        for (int slice = 0; slice < EmitterTickSchedule.SliceCount * 2; slice++) schedule.Advance(SliceSeconds);

        Assert.Equal(1, removedRuns);
        Assert.Equal((EmitterTickSchedule.SliceCount + 1) * 2, survivorRuns);
    }

    [Fact]
    public void Removing_a_tick_that_was_never_added_is_harmless()
    {
        EmitterTickSchedule schedule = new EmitterTickSchedule();

        schedule.Remove(_ => { });
        schedule.Advance(SliceSeconds);
    }

    [Fact]
    public void A_warmed_slice_allocates_nothing()
    {
        EmitterTickSchedule schedule = new EmitterTickSchedule();
        int runCount = 0;
        AddDistinctTicks(schedule, UnevenTickCount, () => runCount++);
        for (int slice = 0; slice < EmitterTickSchedule.SliceCount; slice++) schedule.Advance(SliceSeconds);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int slice = 0; slice < EmitterTickSchedule.SliceCount; slice++) schedule.Advance(SliceSeconds);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    private static void AddDistinctTicks(EmitterTickSchedule schedule, int tickCount, Action onRun)
    {
        for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
        {
            object distinctTarget = new object();
            schedule.Add(_ =>
            {
                GC.KeepAlive(distinctTarget);
                onRun();
            });
        }
    }

    [Fact]
    public void An_emitter_still_ticks_once_a_second_at_the_finer_slice()
    {
        EmitterTickSchedule schedule = new EmitterTickSchedule();
        int runCount = 0;
        float lastElapsedSeconds = 0;
        schedule.Add(elapsed =>
        {
            runCount++;
            lastElapsedSeconds = elapsed;
        });

        const int MeasuredSeconds = 3;
        float sliceSeconds = EmitterTickSchedule.SliceMilliseconds / 1000f;
        int slicesPerSecond = (int)(1f / sliceSeconds);
        for (int slice = 0; slice < slicesPerSecond * MeasuredSeconds; slice++) schedule.Advance(sliceSeconds);

        Assert.Equal(MeasuredSeconds, runCount);
        Assert.Equal(1f, lastElapsedSeconds, 3);
    }
}
