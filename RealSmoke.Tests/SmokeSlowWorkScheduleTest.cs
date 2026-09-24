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
            store.TryCreate(new SmokeParcelState(new Vec3d()), out SmokeParcelHandle parcel);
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
}
