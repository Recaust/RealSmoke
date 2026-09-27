using System;
using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelAuthority
{
    private readonly SmokeParcelCommands commands;
    private readonly SmokeParcelStore store;
    private readonly SmokeSpatialIndex spatialIndex = new SmokeSpatialIndex();
    private readonly List<SmokeParcelHandle> queryResults = new List<SmokeParcelHandle>();
    private readonly SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();
    private readonly HashSet<SmokeParcelHandle>[] interactedParcelsByCohort =
        new HashSet<SmokeParcelHandle>[SmokeSlowWorkSchedule.CohortCount];
    private readonly Action<SmokeParcelHandle, SmokeParcelHandle> interactionVisitor;
    private readonly SmokeSpatialIndex createdSinceRebuild = new SmokeSpatialIndex();
    private readonly List<SmokeParcelHandle> createdQueryResults = new List<SmokeParcelHandle>();
    private readonly HashSet<SmokeParcelHandle> relocatedSinceRebuild = new HashSet<SmokeParcelHandle>();
    private readonly Predicate<SmokeParcelHandle> wasRelocated;
    private bool maintenancePending;
    private SmokeParcelSimulator interactingSimulator;
    private long interactingStepIndex;
    private readonly Func<SmokeParcelState, SmokeParcelState, bool> isPairObstructed;
    private readonly Func<SmokeParcelState, bool> isParcelTrapped;
    private HashSet<SmokeParcelHandle> interactedThisStep;

    public SmokeParcelAuthority(int capacity)
    {
        store = new SmokeParcelStore(capacity);
        commands = new SmokeParcelCommands(store);
        for (int cohort = 0; cohort < interactedParcelsByCohort.Length; cohort++)
        {
            interactedParcelsByCohort[cohort] = new HashSet<SmokeParcelHandle>();
        }

        interactionVisitor = Interact;
        wasRelocated = relocatedSinceRebuild.Contains;
        isPairObstructed = (first, second) => interactingSimulator.IsObstructed(first, second);
        isParcelTrapped = state => interactingSimulator.IsTrapped(state, interactingStepIndex);
    }

    public int Count => store.Count;
    public int CapacityLimit => store.CapacityLimit;
    public void SetCapacityLimit(int capacity)
    {
        if (store.SetCapacityLimit(capacity) > 0) maintenancePending = true;
    }
    public int MaintenancePassCount { get; private set; }

    public bool TryCreate(SmokeParcelState state, out SmokeParcelHandle parcel)
    {
        parcel = SmokeParcelHandle.Invalid;
        if (!store.TryCreate(state, out parcel))
        {
            return false;
        }

        maintenancePending = true;
        createdSinceRebuild.Add(store, parcel);
        return true;
    }

    public bool TryRemove(SmokeParcelHandle parcel)
    {
        if (!store.Remove(parcel))
        {
            return false;
        }

        maintenancePending = true;
        relocatedSinceRebuild.Remove(parcel);
        return true;
    }

    public int Clear()
    {
        int removedCount = store.Count;
        while (store.Count > 0)
        {
            store.Remove(store.GetHandleAtDenseIndex(store.Count - 1));
        }

        relocatedSinceRebuild.Clear();
        foreach (HashSet<SmokeParcelHandle> interacted in interactedParcelsByCohort) interacted.Clear();
        maintenancePending = true;
        FlushMaintenance();
        return removedCount;
    }

    public bool TryGet(SmokeParcelHandle parcel, out SmokeParcelState state)
    {
        return store.TryGet(parcel, out state);
    }

    public bool TryGetAmount(SmokeParcelHandle parcel, out float amount)
    {
        return store.TryGetAmount(parcel, out amount);
    }

    public bool TryGetReplicationSource(SmokeParcelHandle parcel, out SmokeParcelReplicationSource source)
    {
        return store.TryGetReplicationSource(parcel, out source);
    }

    public void CopyStatesInRange(Vec3d center, double horizontalRange, double verticalRange,
        List<SmokeParcelHandle> parcels, List<SmokeParcelState> states)
    {
        CopyInRange(center, horizontalRange, verticalRange, parcels, states, store.TryGet);
    }

    public void CopyReplicationSourcesInRange(Vec3d center, double horizontalRange, double verticalRange,
        List<SmokeParcelHandle> parcels, List<SmokeParcelReplicationSource> sources)
    {
        CopyInRange(center, horizontalRange, verticalRange, parcels, sources, store.TryGetReplicationSource);
    }

    public bool TryFindNearest(
        Vec3d center,
        double horizontalRange,
        double verticalRange,
        SmokeParcelHandle excluded,
        out SmokeParcelHandle nearest)
    {
        nearest = SmokeParcelHandle.Invalid;
        QueryRange(center, horizontalRange, verticalRange, queryResults);
        double nearestDistanceSquared = double.MaxValue;
        for (int parcelIndex = 0; parcelIndex < queryResults.Count; parcelIndex++)
        {
            SmokeParcelHandle parcel = queryResults[parcelIndex];
            if (parcel.Equals(excluded)
                || !store.TryGetPosition(parcel, out double x, out _, out double z))
            {
                continue;
            }

            double xDistance = center.X - x;
            double zDistance = center.Z - z;
            double distanceSquared = xDistance * xDistance + zDistance * zDistance;
            if (!nearest.Equals(SmokeParcelHandle.Invalid) && distanceSquared >= nearestDistanceSquared)
            {
                continue;
            }

            nearest = parcel;
            nearestDistanceSquared = distanceSquared;
        }

        return !nearest.Equals(SmokeParcelHandle.Invalid);
    }

    public int GetAmount(Vec3d center, double horizontalRange, double verticalRange)
    {
        QueryRange(center, horizontalRange, verticalRange, queryResults);
        int totalAmount = 0;
        for (int parcelIndex = 0; parcelIndex < queryResults.Count; parcelIndex++)
        {
            if (store.TryGetAmount(queryResults[parcelIndex], out float amount))
            {
                totalAmount += (int)amount;
            }
        }

        return totalAmount;
    }

    public bool TryTransferIntoNearest(
        Vec3d center,
        double horizontalRange,
        double verticalRange,
        int offeredAmount,
        float temperature,
        SmokeContent arrivingContent,
        out int transferredAmount,
        out int remainingAmount)
    {
        transferredAmount = 0;
        remainingAmount = offeredAmount;
        return TryFindNearest(center, horizontalRange, verticalRange, SmokeParcelHandle.Invalid, out SmokeParcelHandle nearest)
            && commands.TryTransferInto(nearest, offeredAmount, temperature, arrivingContent, out transferredAmount, out remainingAmount);
    }

    public bool TryRelocate(SmokeParcelHandle parcel, FastVec3d position, FastVec3d velocity)
    {
        if (!store.TryGet(parcel, out SmokeParcelState state))
        {
            return false;
        }

        if (!store.TrySet(parcel, state with { Position = position, Velocity = velocity }))
        {
            return false;
        }

        maintenancePending = true;
        relocatedSinceRebuild.Add(parcel);
        return true;
    }

    public bool TrySplit(
        SmokeParcelHandle source,
        int amount,
        FastVec3d position,
        FastVec3d velocity,
        out SmokeParcelHandle created)
    {
        created = SmokeParcelHandle.Invalid;
        if (!commands.TrySplit(source, amount, position, velocity, out created))
        {
            return false;
        }

        maintenancePending = true;
        createdSinceRebuild.Add(store, created);
        return true;
    }

    /// <summary>
    /// Each step takes the share of nearby pairs due at it, so the whole merge pass is spread over a
    /// slow interval; a parcel counts as recently interacted if it was in a pair at any step of it.
    /// </summary>
    public void ProcessInteractions(SmokeParcelSimulator simulator, long physicsStepIndex)
    {
        interactingSimulator = simulator ?? throw new ArgumentNullException(nameof(simulator));
        interactingStepIndex = physicsStepIndex;
        interactedThisStep = interactedParcelsByCohort[physicsStepIndex % SmokeSlowWorkSchedule.CohortCount];
        interactedThisStep.Clear();
        spatialIndex.ForEachNearbyPairDueAt(store, 1, physicsStepIndex, interactionVisitor);
        maintenancePending = true;
    }

    private void Interact(SmokeParcelHandle first, SmokeParcelHandle second)
    {
        if (!store.TryGet(first, out SmokeParcelState firstState)
            || !store.TryGet(second, out SmokeParcelState secondState))
        {
            return;
        }

        interactedThisStep.Add(first);
        interactedThisStep.Add(second);

        if (SmokeParcelInteraction.ShouldMerge(firstState, secondState, SmokeParcelLimits.MaximumAmount, isPairObstructed,
                isParcelTrapped))
        {
            commands.TryMerge(first, second, firstState, secondState);
        }
    }

    private bool WasRecentlyInteracted(SmokeParcelHandle parcel)
    {
        foreach (HashSet<SmokeParcelHandle> interacted in interactedParcelsByCohort)
        {
            if (interacted.Contains(parcel)) return true;
        }

        return false;
    }

    public void RebuildIndex()
    {
        maintenancePending = true;
        FlushMaintenance();
    }

    /// <summary>
    /// Parcels created meanwhile are found by queries through the index of new parcels until the
    /// step's maintenance pass.
    /// </summary>
    public int AdvanceSlice(
        SmokeParcelSimulator simulator,
        float deltaTime,
        long physicsStepIndex,
        int slice,
        List<SmokeParcelHandle> createdParcels)
    {
        if (simulator == null) throw new ArgumentNullException(nameof(simulator));
        if (createdParcels == null) throw new ArgumentNullException(nameof(createdParcels));

        int advancedCount = 0;
        for (int denseIndex = 0; denseIndex < store.Count; denseIndex++)
        {
            SmokeParcelHandle parcel = store.GetHandleAtDenseIndex(denseIndex);
            if (!SmokeStepSlices.IsDue(parcel.SlotId, slice)) continue;

            bool slowWorkDue = SmokeSlowWorkSchedule.IsDue(parcel, physicsStepIndex);
            simulator.Advance(store, denseIndex, deltaTime, physicsStepIndex, slowWorkDue,
                slowWorkDue && WasRecentlyInteracted(parcel), spatialIndex, commandBuffer);
            advancedCount++;
        }

        createdParcels.Clear();
        commandBuffer.Drain(store, createdParcels);
        foreach (SmokeParcelHandle created in createdParcels) createdSinceRebuild.Add(store, created);
        maintenancePending = true;
        return advancedCount;
    }

    public void CompleteStep(SmokeParcelSimulator simulator)
    {
        if (simulator == null) throw new ArgumentNullException(nameof(simulator));

        simulator.RecordEnvironmentMetrics();
        FlushMaintenance();
    }

    public void QueryRange(Vec3d center, double horizontalRange, double verticalRange, List<SmokeParcelHandle> results)
    {
        QueryRange(center, horizontalRange, verticalRange, results, out _);
    }

    /// <summary>
    /// Parcels created since the last rebuild have an index of their own; relocated ones are left
    /// out of both indexes, where their old position is recorded, and checked where they are now.
    /// </summary>
    public void QueryRange(Vec3d center, double horizontalRange, double verticalRange, List<SmokeParcelHandle> results,
        out SmokeSpatialQueryMetrics metrics)
    {
        if (results == null)
        {
            throw new ArgumentNullException(nameof(results));
        }

        spatialIndex.QueryRange(store, center, horizontalRange, verticalRange, results, out SmokeSpatialQueryMetrics indexed);
        createdSinceRebuild.QueryRange(store, center, horizontalRange, verticalRange, createdQueryResults,
            out SmokeSpatialQueryMetrics created);
        results.AddRange(createdQueryResults);
        long relocatedCandidates = relocatedSinceRebuild.Count > 0
            ? AddRelocatedInRange(center, horizontalRange, verticalRange, results)
            : 0;

        metrics = new SmokeSpatialQueryMetrics(
            indexed.BucketProbes + created.BucketProbes,
            indexed.ParcelCandidates + created.ParcelCandidates + relocatedCandidates,
            results.Count);
        SmokePerformanceInstrumentation.RecordSpatialQuery(metrics);
    }

    private int AddRelocatedInRange(Vec3d center, double horizontalRange, double verticalRange,
        List<SmokeParcelHandle> results)
    {
        results.RemoveAll(wasRelocated);
        double horizontalRangeSquared = horizontalRange * horizontalRange;
        foreach (SmokeParcelHandle parcel in relocatedSinceRebuild)
        {
            if (store.TryGetPosition(parcel, out double x, out double y, out double z)
                && HorizontalDistanceSquared(center.X, center.Z, x, z) <= horizontalRangeSquared
                && Math.Abs(y - center.Y) <= verticalRange)
            {
                results.Add(parcel);
            }
        }

        return relocatedSinceRebuild.Count;
    }

    private delegate bool ParcelReader<T>(SmokeParcelHandle parcel, out T value);

    private void CopyInRange<T>(Vec3d center, double horizontalRange, double verticalRange,
        List<SmokeParcelHandle> parcels, List<T> values, ParcelReader<T> read)
    {
        if (parcels == null) throw new ArgumentNullException(nameof(parcels));
        if (values == null) throw new ArgumentNullException(nameof(values));

        values.Clear();
        QueryRange(center, horizontalRange, verticalRange, parcels);
        int retainedCount = 0;
        for (int parcelIndex = 0; parcelIndex < parcels.Count; parcelIndex++)
        {
            if (!read(parcels[parcelIndex], out T value)) continue;
            parcels[retainedCount++] = parcels[parcelIndex];
            values.Add(value);
        }

        parcels.RemoveRange(retainedCount, parcels.Count - retainedCount);
    }

    private void FlushMaintenance()
    {
        if (!maintenancePending) return;

        spatialIndex.Rebuild(store);
        createdSinceRebuild.Clear();
        relocatedSinceRebuild.Clear();
        maintenancePending = false;
        MaintenancePassCount++;
        SmokePerformanceInstrumentation.RecordMaintenancePass();
    }

    private static double HorizontalDistanceSquared(double firstX, double firstZ, double secondX, double secondZ)
    {
        double x = firstX - secondX;
        double z = firstZ - secondZ;
        return x * x + z * z;
    }
}
