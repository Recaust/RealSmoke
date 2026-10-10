using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke;

/// <summary>
/// Runs one cohort of emitter ticks per physics slice, so no more than a slice's share of emitters
/// ever works on the same server frame, and an emitter still ticks once per
/// <see cref="TickIntervalMilliseconds"/> however finely the step is sliced. Per-block tick listeners
/// cannot guarantee that: the engine re-phases a listener to the frame it fired on, so any hitch
/// leaves every overdue listener sharing one phase from then on.
/// </summary>
public sealed class EmitterTickSchedule
{
    public const int SliceMilliseconds = SmokeStepSlices.SliceMilliseconds;
    private const int TickIntervalMilliseconds = 1000;
    public const int CohortCount = TickIntervalMilliseconds / SliceMilliseconds;

    private const int NotVisiting = -1;

    private readonly List<Action<float>>[] cohorts = new List<Action<float>>[CohortCount];
    private readonly float[] cohortElapsedSeconds = new float[CohortCount];
    private readonly Dictionary<Action<float>, int> cohortByTick = new Dictionary<Action<float>, int>();
    private int nextCohortIndex;
    private int visitingCohortIndex = NotVisiting;
    private bool visitingCohortHasRemovals;

    public EmitterTickSchedule()
    {
        for (int cohortIndex = 0; cohortIndex < CohortCount; cohortIndex++)
        {
            cohorts[cohortIndex] = new List<Action<float>>();
        }
    }

    public void Add(Action<float> tick)
    {
        int cohortIndex = SmallestCohortIndex();
        cohorts[cohortIndex].Add(tick);
        cohortByTick[tick] = cohortIndex;
    }

    public void Remove(Action<float> tick)
    {
        if (!cohortByTick.Remove(tick, out int cohortIndex)) return;

        List<Action<float>> cohort = cohorts[cohortIndex];
        int tickIndex = cohort.IndexOf(tick);
        if (cohortIndex == visitingCohortIndex)
        {
            cohort[tickIndex] = null;
            visitingCohortHasRemovals = true;
            return;
        }

        cohort[tickIndex] = cohort[^1];
        cohort.RemoveAt(cohort.Count - 1);
    }

    public void Advance(float elapsedSeconds)
    {
        for (int cohortIndex = 0; cohortIndex < CohortCount; cohortIndex++)
        {
            cohortElapsedSeconds[cohortIndex] += elapsedSeconds;
        }

        int dueCohortIndex = nextCohortIndex;
        nextCohortIndex = (nextCohortIndex + 1) % CohortCount;
        float dueElapsedSeconds = cohortElapsedSeconds[dueCohortIndex];
        cohortElapsedSeconds[dueCohortIndex] = 0;

        List<Action<float>> cohort = cohorts[dueCohortIndex];
        visitingCohortIndex = dueCohortIndex;
        try
        {
            // Ticks added during the visit are appended past the captured count and wait a cycle.
            int dueTickCount = cohort.Count;
            for (int tickIndex = 0; tickIndex < dueTickCount; tickIndex++)
            {
                cohort[tickIndex]?.Invoke(dueElapsedSeconds);
            }
        }
        finally
        {
            visitingCohortIndex = NotVisiting;
            if (visitingCohortHasRemovals) cohort.RemoveAll(tick => tick == null);
            visitingCohortHasRemovals = false;
        }
    }

    private int SmallestCohortIndex()
    {
        int smallestIndex = 0;
        for (int cohortIndex = 1; cohortIndex < CohortCount; cohortIndex++)
        {
            if (cohorts[cohortIndex].Count < cohorts[smallestIndex].Count) smallestIndex = cohortIndex;
        }

        return smallestIndex;
    }
}
