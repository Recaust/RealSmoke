using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeSlowWorkScheduleTest
{
    [Fact]
    public void Every_parcel_is_due_exactly_once_per_slow_interval()
    {
        SmokeParcelStore store = new SmokeParcelStore(12);
        List<SmokeParcelHandle> parcels = new List<SmokeParcelHandle>();
        for (int parcelIndex = 0; parcelIndex < 12; parcelIndex++)
        {
            store.TryCreate(new SmokeParcelState(new FastVec3d()), out SmokeParcelHandle parcel);
            parcels.Add(parcel);
        }

        foreach (long firstStep in new long[] { 0, 3, 1_000_001 })
        {
            foreach (SmokeParcelHandle parcel in parcels)
            {
                int dueCount = 0;
                for (long step = firstStep; step < firstStep + SmokeSlowWorkSchedule.CohortCount; step++)
                {
                    if (SmokeSlowWorkSchedule.IsDue(parcel, step)) dueCount++;
                }

                Assert.Equal(1, dueCount);
            }
        }
    }

    [Fact]
    public void Work_is_spread_across_steps_rather_than_bunched_into_one()
    {
        int[] dueByStep = new int[SmokeSlowWorkSchedule.CohortCount];
        for (uint slot = 0; slot < 100; slot++)
        {
            for (int step = 0; step < SmokeSlowWorkSchedule.CohortCount; step++)
            {
                if (SmokeSlowWorkSchedule.IsDue(slot, step)) dueByStep[step]++;
            }
        }

        foreach (int due in dueByStep) Assert.Equal(100 / SmokeSlowWorkSchedule.CohortCount, due);
    }

    private const uint SlotsInTest = 1000;

    [Fact]
    public void Every_parcel_moves_in_exactly_one_slice_of_each_step()
    {
        for (uint slot = 0; slot < SlotsInTest; slot++)
        {
            int dueSlices = 0;
            for (int slice = 0; slice < SmokeStepSlices.SliceCount; slice++)
            {
                if (SmokeStepSlices.IsDue(slot, slice)) dueSlices++;
            }

            Assert.Equal(1, dueSlices);
        }
    }

    [Fact]
    public void Movement_and_slow_work_are_both_shared_evenly_across_the_slices_of_a_step()
    {
        for (int step = 0; step < SmokeSlowWorkSchedule.CohortCount; step++)
        {
            int[] movedBySlice = new int[SmokeStepSlices.SliceCount];
            int[] slowWorkBySlice = new int[SmokeStepSlices.SliceCount];
            for (uint slot = 0; slot < SlotsInTest; slot++)
            {
                for (int slice = 0; slice < SmokeStepSlices.SliceCount; slice++)
                {
                    if (!SmokeStepSlices.IsDue(slot, slice)) continue;

                    movedBySlice[slice]++;
                    if (SmokeSlowWorkSchedule.IsDue(slot, step)) slowWorkBySlice[slice]++;
                }
            }

            foreach (int moved in movedBySlice) Assert.Equal(SlotsInTest / SmokeStepSlices.SliceCount, (uint)moved);
            foreach (int slowWork in slowWorkBySlice)
            {
                Assert.Equal(SlotsInTest / SmokeStepSlices.SliceCount / SmokeSlowWorkSchedule.CohortCount, (uint)slowWork);
            }
        }
    }
}
