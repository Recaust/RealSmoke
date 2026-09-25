using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Keeps a per-block value while it is read. Blocks are split into cohorts by a coordinate hash and
/// one cohort is visited per step, so the upkeep is spread evenly instead of landing in one spike. A
/// visit evicts a value not read since the last one, and asks the owner's <c>keepWhileUsed</c>
/// whether a value still read is still true; with no owner check, a value is kept for as long as it
/// is read.
/// </summary>
public sealed class BlockCohortCache<T>
{
    private const int LifetimeMilliseconds = 1000;
    internal const int LifetimeSteps = LifetimeMilliseconds / SmokeController.PhysicsStepMilliseconds;

    private struct Entry
    {
        public T Value;
        public bool WasRead;
    }

    private readonly Dictionary<(int X, int Y, int Z), Entry> entriesByBlock = new Dictionary<(int X, int Y, int Z), Entry>();
    private readonly HashSet<(int X, int Y, int Z)>[] blocksByCohort = new HashSet<(int X, int Y, int Z)>[LifetimeSteps];
    private readonly List<(int X, int Y, int Z)> leavingBlocks = new List<(int X, int Y, int Z)>();
    private readonly Func<int, int, int, T, bool> keepWhileUsed;
    private long stepIndex = -1;

    public BlockCohortCache(Func<int, int, int, T, bool> keepWhileUsed = null)
    {
        this.keepWhileUsed = keepWhileUsed;
        for (int cohort = 0; cohort < LifetimeSteps; cohort++) blocksByCohort[cohort] = new HashSet<(int X, int Y, int Z)>();
    }

    public int Count => entriesByBlock.Count;

    public void BeginStep()
    {
        stepIndex++;
        HashSet<(int X, int Y, int Z)> visitedBlocks = blocksByCohort[stepIndex % LifetimeSteps];
        foreach ((int X, int Y, int Z) block in visitedBlocks)
        {
            ref Entry entry = ref CollectionsMarshal.GetValueRefOrNullRef(entriesByBlock, block);
            if (!entry.WasRead || keepWhileUsed != null && !keepWhileUsed(block.X, block.Y, block.Z, entry.Value))
            {
                leavingBlocks.Add(block);
                continue;
            }

            entry.WasRead = false;
        }

        foreach ((int X, int Y, int Z) block in leavingBlocks) Remove(block.X, block.Y, block.Z);
        leavingBlocks.Clear();
    }

    public bool TryGet(int x, int y, int z, out T value)
    {
        ref Entry entry = ref CollectionsMarshal.GetValueRefOrNullRef(entriesByBlock, (x, y, z));
        if (Unsafe.IsNullRef(ref entry))
        {
            value = default;
            return false;
        }

        entry.WasRead = true;
        value = entry.Value;
        return true;
    }

    public bool TryPeek(int x, int y, int z, out T value)
    {
        bool isCached = entriesByBlock.TryGetValue((x, y, z), out Entry entry);
        value = entry.Value;
        return isCached;
    }

    public void Add(int x, int y, int z, T value)
    {
        if (!entriesByBlock.TryAdd((x, y, z), new Entry { Value = value, WasRead = true })) return;
        blocksByCohort[CohortOf(x, y, z)].Add((x, y, z));
    }

    public void Remove(int x, int y, int z)
    {
        if (entriesByBlock.Remove((x, y, z))) blocksByCohort[CohortOf(x, y, z)].Remove((x, y, z));
    }

    // A small box is cheaper probed block by block than found by walking the whole cache.
    public void RemoveWithin(BlockBox box)
    {
        if (box.Volume <= entriesByBlock.Count)
        {
            RemoveEachBlockOf(box);
            return;
        }

        foreach ((int X, int Y, int Z) block in entriesByBlock.Keys)
        {
            if (box.IsNear(block.X, block.Y, block.Z, 0, 0)) leavingBlocks.Add(block);
        }

        foreach ((int X, int Y, int Z) block in leavingBlocks) Remove(block.X, block.Y, block.Z);
        leavingBlocks.Clear();
    }

    private void RemoveEachBlockOf(BlockBox box)
    {
        for (int y = box.MinY; y <= box.MaxY; y++)
        {
            for (int z = box.MinZ; z <= box.MaxZ; z++)
            {
                for (int x = box.MinX; x <= box.MaxX; x++) Remove(x, y, z);
            }
        }
    }

    private static int CohortOf(int x, int y, int z) => (int)(BlockHash.Of(x, y, z) % LifetimeSteps);
}

/// <summary>Spreads blocks evenly across cohorts, whatever their spacing.</summary>
public static class BlockHash
{
    private const int PrimeX = 73856093;
    private const int PrimeY = 19349663;
    private const int PrimeZ = 83492791;

    public static uint Of(int x, int y, int z) => unchecked((uint)(x * PrimeX ^ y * PrimeY ^ z * PrimeZ));
}
