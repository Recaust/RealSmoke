using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke;

/// <summary>
/// Runs one slice of emitter ticks per physics slice, so no more than a slice's share of emitters
/// ever works on the same server frame, and an emitter still ticks once per
/// <see cref="TickIntervalMilliseconds"/> however finely the step is sliced. Per-block tick listeners
/// cannot guarantee that: the engine re-phases a listener to the frame it fired on, so any hitch
/// leaves every overdue listener sharing one phase from then on.
/// </summary>
public sealed class EmitterTickSchedule
{
    public const int SliceMilliseconds = SmokeStepSlices.SliceMilliseconds;
    private const int TickIntervalMilliseconds = 1000;
    public const int SliceCount = TickIntervalMilliseconds / SliceMilliseconds;

    private const int NotVisiting = -1;

    private readonly List<Action<float>>[] slices = new List<Action<float>>[SliceCount];
    private readonly float[] sliceElapsedSeconds = new float[SliceCount];
    private readonly Dictionary<Action<float>, int> sliceByTick = new Dictionary<Action<float>, int>();
    private int nextSliceIndex;
    private int visitingSliceIndex = NotVisiting;
    private bool visitingSliceHasRemovals;

    public EmitterTickSchedule()
    {
        for (int sliceIndex = 0; sliceIndex < SliceCount; sliceIndex++)
        {
            slices[sliceIndex] = new List<Action<float>>();
        }
    }

    public void Add(Action<float> tick)
    {
        int sliceIndex = SmallestSliceIndex();
        slices[sliceIndex].Add(tick);
        sliceByTick[tick] = sliceIndex;
    }

    public void Remove(Action<float> tick)
    {
        if (!sliceByTick.Remove(tick, out int sliceIndex)) return;

        List<Action<float>> slice = slices[sliceIndex];
        int tickIndex = slice.IndexOf(tick);
        if (sliceIndex == visitingSliceIndex)
        {
            slice[tickIndex] = null;
            visitingSliceHasRemovals = true;
            return;
        }

        slice[tickIndex] = slice[^1];
        slice.RemoveAt(slice.Count - 1);
    }

    public void Advance(float elapsedSeconds)
    {
        for (int sliceIndex = 0; sliceIndex < SliceCount; sliceIndex++)
        {
            sliceElapsedSeconds[sliceIndex] += elapsedSeconds;
        }

        int dueSliceIndex = nextSliceIndex;
        nextSliceIndex = (nextSliceIndex + 1) % SliceCount;
        float dueElapsedSeconds = sliceElapsedSeconds[dueSliceIndex];
        sliceElapsedSeconds[dueSliceIndex] = 0;

        List<Action<float>> slice = slices[dueSliceIndex];
        visitingSliceIndex = dueSliceIndex;
        try
        {
            // Ticks added during the visit are appended past the captured count and wait a cycle.
            int dueTickCount = slice.Count;
            for (int tickIndex = 0; tickIndex < dueTickCount; tickIndex++)
            {
                slice[tickIndex]?.Invoke(dueElapsedSeconds);
            }
        }
        finally
        {
            visitingSliceIndex = NotVisiting;
            if (visitingSliceHasRemovals) slice.RemoveAll(tick => tick == null);
            visitingSliceHasRemovals = false;
        }
    }

    private int SmallestSliceIndex()
    {
        int smallestIndex = 0;
        for (int sliceIndex = 1; sliceIndex < SliceCount; sliceIndex++)
        {
            if (slices[sliceIndex].Count < slices[smallestIndex].Count) smallestIndex = sliceIndex;
        }

        return smallestIndex;
    }
}
