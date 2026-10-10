using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Keeps a per-block value while it is read. Blocks are split into cohorts by a coordinate hash and
/// one cohort is visited per step, so the upkeep is spread evenly instead of landing in one spike. A
/// visit evicts a value left unread for its idle steps, and asks the owner's <c>keepWhileUsed</c>
/// whether any value it keeps is still true, so an idle value is checked as often as one in use.
/// </summary>
public sealed class BlockCohortCache<T>
{
    private const int VisitIntervalMilliseconds = 1000;
    private const int IdleLifetimeMilliseconds = 5000;
    internal const int VisitIntervalSteps = VisitIntervalMilliseconds / SmokeController.PhysicsStepMilliseconds;
    internal const int IdleStepsBeforeEviction = IdleLifetimeMilliseconds / SmokeController.PhysicsStepMilliseconds;

    // A removed entry stays listed in its cohort until the next visit returns it to the pool, so a
    // block added again meanwhile is listed a second time under an entry of its own.
    private sealed class Entry
    {
        public T Value;
        public long Block;
        public int X, Y, Z;
        public long LastReadStep;
        public bool IsRemoved;
    }

    private readonly Dictionary<long, Entry> entriesByBlock = new Dictionary<long, Entry>();
    private readonly List<Entry>[] entriesByCohort;
    private readonly Stack<Entry> freeEntries = new Stack<Entry>();
    private readonly List<long> leavingBlocks = new List<long>();
    private readonly Func<int, int, int, T, bool> keepWhileUsed;
    private readonly int visitIntervalSteps;
    private readonly int idleStepsBeforeEviction;
    private readonly int phaseOffset;
    private long stepIndex = -1;

    public BlockCohortCache(Func<int, int, int, T, bool> keepWhileUsed = null, int visitIntervalSteps = VisitIntervalSteps,
        int idleStepsBeforeEviction = IdleStepsBeforeEviction, int phaseOffset = 0)
    {
        if (visitIntervalSteps < 1) throw new ArgumentOutOfRangeException(nameof(visitIntervalSteps));
        if (idleStepsBeforeEviction < 1) throw new ArgumentOutOfRangeException(nameof(idleStepsBeforeEviction));

        this.keepWhileUsed = keepWhileUsed;
        this.visitIntervalSteps = visitIntervalSteps;
        this.idleStepsBeforeEviction = idleStepsBeforeEviction;
        this.phaseOffset = phaseOffset % visitIntervalSteps;
        if (this.phaseOffset < 0) this.phaseOffset += visitIntervalSteps;
        entriesByCohort = new List<Entry>[visitIntervalSteps];
        for (int cohort = 0; cohort < visitIntervalSteps; cohort++) entriesByCohort[cohort] = new List<Entry>();
    }

    public int Count => entriesByBlock.Count;

    public void BeginStep()
    {
        stepIndex++;
        List<Entry> visitedEntries = entriesByCohort[(stepIndex + phaseOffset) % visitIntervalSteps];
        int keptCount = 0;
        for (int listing = 0; listing < visitedEntries.Count; listing++)
        {
            Entry entry = visitedEntries[listing];
            if (!entry.IsRemoved && IsStillWanted(entry))
            {
                visitedEntries[keptCount++] = entry;
                continue;
            }

            if (!entry.IsRemoved) entriesByBlock.Remove(entry.Block);
            Release(entry);
        }

        visitedEntries.RemoveRange(keptCount, visitedEntries.Count - keptCount);
    }

    public bool TryGet(int x, int y, int z, out T value)
    {
        if (!entriesByBlock.TryGetValue(BlockKey.Of(x, y, z), out Entry entry))
        {
            value = default;
            return false;
        }

        entry.LastReadStep = stepIndex;
        value = entry.Value;
        return true;
    }

    public bool TryPeek(int x, int y, int z, out T value)
    {
        bool isCached = entriesByBlock.TryGetValue(BlockKey.Of(x, y, z), out Entry entry);
        value = isCached ? entry.Value : default;
        return isCached;
    }

    public void Add(int x, int y, int z, T value)
    {
        long block = BlockKey.Of(x, y, z);
        ref Entry entry = ref CollectionsMarshal.GetValueRefOrAddDefault(entriesByBlock, block, out bool exists);
        if (exists) return;

        entry = Rent(block, x, y, z, value);
        entriesByCohort[CohortOf(x, y, z)].Add(entry);
    }

    public void Remove(int x, int y, int z)
    {
        if (entriesByBlock.Remove(BlockKey.Of(x, y, z), out Entry entry)) entry.IsRemoved = true;
    }

    // A small box is cheaper probed block by block than found by walking the whole cache.
    public void RemoveWithin(BlockBox box)
    {
        if (box.Volume <= entriesByBlock.Count)
        {
            RemoveEachBlockOf(box);
            return;
        }

        foreach (KeyValuePair<long, Entry> cached in entriesByBlock)
        {
            if (box.IsNear(cached.Value.X, cached.Value.Y, cached.Value.Z, 0, 0)) leavingBlocks.Add(cached.Key);
        }

        foreach (long block in leavingBlocks)
        {
            if (entriesByBlock.Remove(block, out Entry entry)) entry.IsRemoved = true;
        }

        leavingBlocks.Clear();
    }

    private bool IsStillWanted(Entry entry) =>
        stepIndex - entry.LastReadStep <= idleStepsBeforeEviction
        && (keepWhileUsed == null || keepWhileUsed(entry.X, entry.Y, entry.Z, entry.Value));

    private Entry Rent(long block, int x, int y, int z, T value)
    {
        Entry entry = freeEntries.Count > 0 ? freeEntries.Pop() : new Entry();
        entry.Value = value;
        entry.Block = block;
        entry.X = x;
        entry.Y = y;
        entry.Z = z;
        entry.LastReadStep = stepIndex;
        entry.IsRemoved = false;
        return entry;
    }

    private void Release(Entry entry)
    {
        entry.Value = default;
        freeEntries.Push(entry);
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

    private int CohortOf(int x, int y, int z) => (int)(BlockHash.Of(x, y, z) % (uint)visitIntervalSteps);
}

public static class SmokeCachePhases
{
    public const int Cells = 0;
    public const int Fields = 1;
    public const int Environment = 2;
    public const int Temperature = 3;
    public const int Wind = 4;
}

/// <summary>Spreads blocks evenly across cohorts, whatever their spacing.</summary>
public static class BlockHash
{
    private const int PrimeX = 73856093;
    private const int PrimeY = 19349663;
    private const int PrimeZ = 83492791;

    public static uint Of(int x, int y, int z) => unchecked((uint)(x * PrimeX ^ y * PrimeY ^ z * PrimeZ));
}

/// <summary>One block's coordinates packed into a dictionary key that hashes cheaply.</summary>
public static class BlockKey
{
    private const int HorizontalBits = 26;
    private const int VerticalBits = 12;
    private const long HorizontalMask = (1L << HorizontalBits) - 1;
    private const long VerticalMask = (1L << VerticalBits) - 1;

    public static long Of(int x, int y, int z) =>
        (x & HorizontalMask) << (HorizontalBits + VerticalBits) | (z & HorizontalMask) << VerticalBits | y & VerticalMask;
}
