using System;
using System.Collections.Generic;
using RealSmoke.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeController : IDisposable
{
    internal const int PhysicsStepMilliseconds = 100;
    internal const int SlowStepMilliseconds = 500;
    internal const float StepSeconds = PhysicsStepMilliseconds / 1000f;
    private const int MaximumCatchUpSteps = 5;
    private const int InteractionSlice = SmokeStepSlices.SliceCount / 2;
    private const int LastSlice = SmokeStepSlices.SliceCount - 1;

    private readonly ICoreServerAPI serverApi;
    private readonly FixedStepAccumulator sliceSchedule = new FixedStepAccumulator(
        SmokeStepSlices.SliceMilliseconds / 1000.0,
        MaximumCatchUpSteps * SmokeStepSlices.SliceCount);
    private readonly SmokeParcelAuthority parcelAuthority;
    private readonly SmokeParcelSimulator parcelSimulator;
    private readonly List<SmokeParcelHandle> createdParcels;
    private readonly long tickListenerId;

    public SmokeController(ICoreServerAPI serverApi)
    {
        this.serverApi = serverApi ?? throw new ArgumentNullException(nameof(serverApi));
        parcelAuthority = new SmokeParcelAuthority(Math.Max(RealSmokeConfig.Instance.MaxSmokeParcels, 1));
        parcelSimulator = new SmokeParcelSimulator(serverApi);
        createdParcels = new List<SmokeParcelHandle>(Math.Max(RealSmokeConfig.Instance.MaxSmokeParcels, 1));
        tickListenerId = serverApi.Event.RegisterGameTickListener(OnServerTick, SmokeStepSlices.SliceMilliseconds);
    }

    public long PhysicsStepCount { get; private set; }
    public long SliceCount { get; private set; }
    public int ParcelCount => parcelAuthority.Count;
    public int CapacityLimit => parcelAuthority.CapacityLimit;

    public bool TryFindNearestParcel(
        Vec3d center,
        float horizontalRange,
        float verticalRange,
        SmokeParcelHandle excluded,
        out SmokeParcelHandle nearest)
    {
        return parcelAuthority.TryFindNearest(center, horizontalRange, verticalRange, excluded, out nearest);
    }

    public bool TryGetParcel(SmokeParcelHandle parcel, out SmokeParcelState state)
    {
        return parcelAuthority.TryGet(parcel, out state);
    }

    public bool TryGetParcelAmount(SmokeParcelHandle parcel, out float amount)
    {
        return parcelAuthority.TryGetAmount(parcel, out amount);
    }

    public void CopyParcelsInRange(Vec3d center, float horizontalRange, float verticalRange,
        List<SmokeParcelHandle> parcels, List<SmokeParcelState> states)
    {
        parcelAuthority.CopyStatesInRange(center, horizontalRange, verticalRange, parcels, states);
    }

    public void CopyReplicationSourcesInRange(Vec3d center, float horizontalRange, float verticalRange,
        List<SmokeParcelHandle> parcels, List<SmokeParcelReplicationSource> sources)
    {
        parcelAuthority.CopyReplicationSourcesInRange(center, horizontalRange, verticalRange, parcels, sources);
    }

    public void QueryParcels(Vec3d center, float horizontalRange, float verticalRange, List<SmokeParcelHandle> results)
    {
        parcelAuthority.QueryRange(center, horizontalRange, verticalRange, results);
    }

    public bool TryEmitParcel(SmokeParcelState state, out SmokeParcelHandle parcel)
    {
        return parcelAuthority.TryCreate(state, out parcel);
    }

    public bool TryMoveParcel(SmokeParcelHandle source, int amount, Vec3d position, Vec3d velocity)
    {
        if (!parcelAuthority.TryGetAmount(source, out float sourceAmount) || amount <= 0 || amount > sourceAmount)
        {
            return false;
        }

        FastVec3d destination = new FastVec3d(position.X, position.Y, position.Z);
        FastVec3d destinationVelocity = new FastVec3d(velocity.X, velocity.Y, velocity.Z);
        if (amount == sourceAmount)
        {
            return parcelAuthority.TryRelocate(source, destination, destinationVelocity);
        }

        return parcelAuthority.TrySplit(source, amount, destination, destinationVelocity, out _);
    }

    public bool TryTransferIntoNearestParcel(
        Vec3d center,
        float horizontalRange,
        float verticalRange,
        int offeredAmount,
        float temperature,
        SmokeContent content,
        out int transferredAmount,
        out int remainingAmount)
    {
        return parcelAuthority.TryTransferIntoNearest(
            center,
            horizontalRange,
            verticalRange,
            offeredAmount,
            temperature,
            content,
            out transferredAmount,
            out remainingAmount);
    }

    public int GetSmokeAmount(Vec3d center, float horizontalRange, float verticalRange)
    {
        return parcelAuthority.GetAmount(center, horizontalRange, verticalRange);
    }

    public bool SmokeAmountExceeds(Vec3d center, float horizontalRange, float verticalRange, int limit)
    {
        return GetSmokeAmount(center, horizontalRange, verticalRange) > limit;
    }

    public int DespawnAllSmoke() => parcelAuthority.Clear();

    public void Dispose()
    {
        serverApi.Event.UnregisterGameTickListener(tickListenerId);
        parcelSimulator.Dispose();
    }

    // Config editors such as AutoConfigLib mutate RealSmokeConfig.Instance in place, so the file
    // poll never sees a change; the limit is therefore applied from the live instance every tick.
    private void OnServerTick(float elapsedSeconds)
    {
        ApplyConfiguredCapacityLimit();
        if (!RealSmokeConfig.Instance.Enabled)
        {
            if (parcelAuthority.Count > 0) parcelAuthority.Clear();
            return;
        }

        sliceSchedule.Advance(elapsedSeconds, AdvanceSlice);
    }

    private void ApplyConfiguredCapacityLimit()
    {
        int configuredLimit = Math.Max(RealSmokeConfig.Instance.MaxSmokeParcels, 0);
        if (configuredLimit != parcelAuthority.CapacityLimit) parcelAuthority.SetCapacityLimit(configuredLimit);
    }

    // The step's fixed work is spread too: cache expiry opens it, the merge share sits mid-step,
    // and the index and pressure map are rebuilt once every parcel has moved.
    private void AdvanceSlice(double sliceSeconds)
    {
        _ = sliceSeconds;
        long startedTimestamp = SmokePerformanceInstrumentation.BeginMeasurement();
        int slice = (int)(SliceCount % SmokeStepSlices.SliceCount);
        if (slice == 0) parcelSimulator.BeginStep();

        int advancedCount = parcelAuthority.AdvanceSlice(parcelSimulator, StepSeconds, PhysicsStepCount, slice,
            createdParcels);
        if (slice == InteractionSlice)
        {
            long interactionStartedTimestamp = SmokePerformanceInstrumentation.BeginMeasurement();
            parcelAuthority.ProcessInteractions(parcelSimulator, PhysicsStepCount);
            SmokePerformanceInstrumentation.CompleteInteraction(interactionStartedTimestamp);
        }

        if (slice == LastSlice)
        {
            parcelAuthority.CompleteStep(parcelSimulator);
            PhysicsStepCount++;
        }

        SliceCount++;
        SmokePerformanceInstrumentation.CompleteSmokeWork(startedTimestamp, advancedCount);
    }
}
