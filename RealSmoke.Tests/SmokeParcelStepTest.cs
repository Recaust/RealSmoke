using System;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelStepTest
{
    [Fact]
    public void Prepare_leaves_a_wind_sheltered_parcel_in_still_air()
    {
        SmokeParcelState state = new SmokeParcelState(
            new FastVec3d(0, 5, 0), new FastVec3d(-0.25, 0, 0), new FastVec3d(), 10,
            (100 + 273.15f) * 10 * 1.5f, 1, 0, 0, 1, 0, 0, true, false, 0) { WindShelteredSteps = 1 };
        SmokeEnvironmentSample windy = new SmokeEnvironmentSample(0, 0.2, 0, true);
        SmokeEnvironmentSample still = new SmokeEnvironmentSample(0, 0, 0, true);

        SmokeParcelState inWind = SingleParcelStore.Run(state,
            (store, denseIndex) => SmokeParcelStep.Prepare(store, denseIndex, 1, windy, 0.5, 0.5, 0.5, isSettling: false));
        SmokeParcelState inStillAir = SingleParcelStore.Run(state,
            (store, denseIndex) => SmokeParcelStep.Prepare(store, denseIndex, 1, still, 0.5, 0.5, 0.5, isSettling: false));

        Assert.Equal(inStillAir.Velocity.X, inWind.Velocity.X, 0.0001);
    }

    [Fact]
    public void A_parcel_split_off_by_spreading_inherits_its_sources_wind_shelter()
    {
        SmokeParcelStore store = new SmokeParcelStore(8);
        store.TryCreate(
            new SmokeParcelState(new FastVec3d(1, 2, 3), new FastVec3d(), new FastVec3d(1, 2, 3), 30, 600, 0, 0, 0, 0, 0, 0, true, false, timeSinceSpread: 4)
            {
                WindShelteredSteps = 12
            },
            out _);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        SmokeParcelStep.ApplySpread(store, 0, false, () => 1, commandBuffer);
        System.Collections.Generic.List<SmokeParcelHandle> created = new System.Collections.Generic.List<SmokeParcelHandle>();
        commandBuffer.Drain(store, created);

        Assert.NotEmpty(created);
        Assert.True(store.TryGet(created[0], out SmokeParcelState createdState));
        Assert.Equal(12, createdState.WindShelteredSteps);
    }
    [Fact]
    public void Prepare_stamps_environment_and_applies_buoyancy_and_wind()
    {
        SmokeParcelState state = new SmokeParcelState(
            new FastVec3d(), new FastVec3d(), new FastVec3d(), 10, (100 + 273.15f) * 10 * 1.5f,
            0, 0, 0, 0, 0, 0, false, false);
        SmokeEnvironmentSample environment = new SmokeEnvironmentSample(0, 2, 0, true);

        SmokeParcelState prepared = SingleParcelStore.Run(state,
            (store, denseIndex) => SmokeParcelStep.Prepare(store, denseIndex, 0.1f, environment, 0.5, 0.5, 0.5, isSettling: false));

        Assert.Equal(0, prepared.EnvironmentTemperature);
        Assert.True(prepared.IsOutside);
        Assert.True(prepared.Velocity.Y > 0);
        Assert.True(prepared.Velocity.X > 0);
    }

    [Fact]
    public void Complete_advances_lifecycle_and_content_without_touching_velocity()
    {
        SmokeParcelState state = new SmokeParcelState(
            new FastVec3d(0, 5, 0), new FastVec3d(-0.25, 0, 0), new FastVec3d(), 10,
            (100 + 273.15f) * 10 * 1.5f, 1, 0, 0, 1, 0, 0, true, false, 0);

        SmokeParcelState completed = SingleParcelStore.Run(
            state, (store, denseIndex) => SmokeParcelStep.Complete(store, denseIndex, 1));

        Assert.Equal(-0.25, completed.Velocity.X, 0.0001);
        Assert.Equal(2, completed.Lifetime);
        Assert.True(completed.CarbonContent < state.CarbonContent);
        Assert.Equal(5, completed.HighestBlockHeightReached);
    }

    [Fact]
    public void The_store_overloads_allocate_no_garbage()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new FastVec3d(1, 2, 3), new FastVec3d(-0.1, 0.2, 0.3), new FastVec3d(1, 2, 3), 10, 5000, 0.4f, 0, 0, 0, 0, 0, false, false), out _);
        SmokeEnvironmentSample environment = new SmokeEnvironmentSample(5, 2, -4, true);
        int denseIndex = 0;
        SmokeParcelStep.Prepare(store, denseIndex, 0.1f, environment, 0.5, 0.5, 0.5, isSettling: false);
        SmokeParcelStep.Complete(store, denseIndex, 0.1f);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        SmokeParcelStep.Prepare(store, denseIndex, 0.1f, environment, 0.5, 0.5, 0.5, isSettling: false);
        SmokeParcelStep.Complete(store, denseIndex, 0.1f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void A_full_warmed_sweep_over_every_parcel_allocates_no_per_parcel_garbage()
    {
        Assert.Equal(AllocatedByWarmedSweep(1), AllocatedByWarmedSweep(2));
    }

    private static long AllocatedByWarmedSweep(int parcelCount)
    {
        SmokeParcelStore store = new SmokeParcelStore(parcelCount);
        for (int parcelIndex = 0; parcelIndex < parcelCount; parcelIndex++)
        {
            store.TryCreate(
                new SmokeParcelState(new FastVec3d(parcelIndex, 2, 3), new FastVec3d(-0.1, 0.2, 0.3), new FastVec3d(parcelIndex, 2, 3), 10, 5000, 0.4f, 0, 0, 0, 0, 0, false, false),
                out _);
        }

        SmokeEnvironmentSample environment = new SmokeEnvironmentSample(5, 2, -4, true);
        Sweep(store, environment);
        long allocatedBeforeSweep = GC.GetAllocatedBytesForCurrentThread();
        Sweep(store, environment);
        return GC.GetAllocatedBytesForCurrentThread() - allocatedBeforeSweep;
    }

    private static void Sweep(SmokeParcelStore store, SmokeEnvironmentSample environment)
    {
        for (int denseIndex = 0; denseIndex < store.Count; denseIndex++)
        {
            SmokeParcelStep.Prepare(store, denseIndex, 0.1f, environment, 0.5, 0.5, 0.5, isSettling: false);
            SmokeParcelStep.Complete(store, denseIndex, 0.1f);
        }
    }

    [Fact]
    public void ApplyDissipation_queues_removal_for_a_parcel_below_the_minimum_amount()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(), 2, 100, 0, 0, 0, 0, 0, 0, false, false), out SmokeParcelHandle handle);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        bool removed = SmokeParcelStep.ApplyDissipation(store, 0, 0, 100, 0, false, 1, () => 1, commandBuffer);

        Assert.True(removed);
        Assert.Equal(1, commandBuffer.PendingRemovalCount);
        Assert.Equal(0, commandBuffer.PendingCreationCount);
        commandBuffer.Drain(store, null);
        Assert.False(store.Contains(handle));
    }

    [Fact]
    public void ApplyDissipation_reduces_amount_in_place_and_resets_the_timer_when_the_population_limit_is_exceeded()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new FastVec3d(), new FastVec3d(1, 0, 0), new FastVec3d(), 10, 600, 0, 0, 0, 0, 0, 0, false, false, timeSinceDissipation: 1), out SmokeParcelHandle handle);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        bool removed = SmokeParcelStep.ApplyDissipation(store, 0, 200, 100, 0, false, 1, () => 1, commandBuffer);

        Assert.False(removed);
        Assert.Equal(0, commandBuffer.PendingRemovalCount);
        Assert.True(store.TryGet(handle, out SmokeParcelState reduced));
        Assert.True(reduced.Amount < 10);
        Assert.Equal(0, store.DissipationTimes[0]);
    }

    [Fact]
    public void ApplyDissipation_queues_removal_when_the_reduction_empties_the_parcel()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new FastVec3d(), new FastVec3d(1, 0, 0), new FastVec3d(), 3, 100, 0, 0, 0, 0, 0, 0, false, false, timeSinceDissipation: 1), out SmokeParcelHandle handle);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        bool removed = SmokeParcelStep.ApplyDissipation(store, 0, 110, 100, 0, false, 1, () => 1, commandBuffer);

        Assert.True(removed);
        Assert.Equal(1, commandBuffer.PendingRemovalCount);
    }

    [Fact]
    public void ApplyDissipation_allocates_no_garbage_when_the_parcel_is_retained()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(), 10, 600, 0, 0, 0, 0, 0, 0, false, false), out _);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();
        Func<double> nextRandom = () => 1;
        SmokeParcelStep.ApplyDissipation(store, 0, 0, 100, 0, false, 1, nextRandom, commandBuffer);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        SmokeParcelStep.ApplyDissipation(store, 0, 0, 100, 0, false, 1, nextRandom, commandBuffer);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void ApplySpread_queues_a_created_parcel_and_reduces_the_source_in_place()
    {
        SmokeParcelStore store = new SmokeParcelStore(8);
        store.TryCreate(
            new SmokeParcelState(new FastVec3d(1, 2, 3), new FastVec3d(0.1, 0, 0), new FastVec3d(1, 2, 3), 30, 600, 0.2f, 0.1f, 0.05f, 5, 4, 6, true, false, timeSinceSpread: 4),
            out SmokeParcelHandle source);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        SmokeParcelStep.ApplySpread(store, 0, false, () => 1, commandBuffer);

        Assert.True(commandBuffer.PendingCreationCount >= 1);
        Assert.True(store.TryGet(source, out SmokeParcelState remainingSource));
        Assert.InRange(remainingSource.Amount, 1, 29);
        Assert.Equal(0, remainingSource.TimeSinceSpread);

        System.Collections.Generic.List<SmokeParcelHandle> created = new System.Collections.Generic.List<SmokeParcelHandle>();
        commandBuffer.Drain(store, created);
        Assert.True(store.TryGet(created[0], out SmokeParcelState createdState));
        Assert.True(createdState.Amount > 0);
        Assert.Equal(30, remainingSource.Amount + TotalAmount(store, created));
        Assert.Equal(1, createdState.Position.X);
        Assert.Equal(2, createdState.Position.Y);
        Assert.Equal(3, createdState.Position.Z);
    }

    [Fact]
    public void ApplySpread_does_nothing_for_an_ineligible_parcel()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(
            new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(), 30, 600, 0, 0, 0, 0, 0, 0, false, false, timeSinceSpread: 4),
            out SmokeParcelHandle source);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        SmokeParcelStep.ApplySpread(store, 0, false, () => 1, commandBuffer);

        Assert.Equal(0, commandBuffer.PendingCreationCount);
        Assert.True(store.TryGet(source, out SmokeParcelState unchanged));
        Assert.Equal(30, unchanged.Amount);
    }

    [Fact]
    public void ApplySpread_keeps_splitting_while_the_roll_passes_and_conserves_smoke()
    {
        SmokeParcelStore store = new SmokeParcelStore(8);
        store.TryCreate(
            new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(), 60, 6000, 0, 0, 0, 0, 0, 0, true, false, timeSinceSpread: 4),
            out SmokeParcelHandle source);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        SmokeParcelStep.ApplySpread(store, 0, false, () => 1, commandBuffer);

        Assert.True(commandBuffer.PendingCreationCount > 1);
        System.Collections.Generic.List<SmokeParcelHandle> created = new System.Collections.Generic.List<SmokeParcelHandle>();
        commandBuffer.Drain(store, created);
        Assert.True(store.TryGet(source, out SmokeParcelState remaining));
        Assert.Equal(60, remaining.Amount + TotalAmount(store, created), 0.001);
    }

    [Fact]
    public void ApplySpread_pushes_the_new_parcel_and_its_source_apart()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        store.TryCreate(
            new SmokeParcelState(new FastVec3d(1, 2, 3), new FastVec3d(), new FastVec3d(1, 2, 3), 30, (100 + 273.15f) * 30 * 1.5f, 0, 0, 0, 0, 0, 0, true, false, timeSinceSpread: 4),
            out SmokeParcelHandle source);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();
        double calls = 0;

        SmokeParcelStep.ApplySpread(store, 0, false, () => calls++ == 0 ? 1 : 0, commandBuffer);

        System.Collections.Generic.List<SmokeParcelHandle> created = new System.Collections.Generic.List<SmokeParcelHandle>();
        commandBuffer.Drain(store, created);
        Assert.True(store.TryGet(source, out SmokeParcelState parent));
        Assert.True(store.TryGet(created[0], out SmokeParcelState child));
        double separationX = parent.Velocity.X - child.Velocity.X;
        double separationZ = parent.Velocity.Z - child.Velocity.Z;
        Assert.True(Math.Sqrt(separationX * separationX + separationZ * separationZ) > 0);
        Assert.Equal(parent.Velocity.Y, child.Velocity.Y);
    }

    [Fact]
    public void ApplySpread_does_not_split_a_recently_interacting_parcel()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        store.TryCreate(
            new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(), 30, 600, 0, 0, 0, 0, 0, 0, true, false, timeSinceSpread: 4),
            out SmokeParcelHandle source);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        SmokeParcelStep.ApplySpread(store, 0, true, () => 1, commandBuffer);

        Assert.Equal(0, commandBuffer.PendingCreationCount);
        Assert.True(store.TryGet(source, out SmokeParcelState unchanged));
        Assert.Equal(30, unchanged.Amount);
    }

    [Fact]
    public void A_parcel_kept_among_others_still_becomes_able_to_merge()
    {
        const float SlowIntervalSeconds = 0.5f;
        SmokeParcelState crowded = new SmokeParcelState(
            new FastVec3d(), new FastVec3d(), new FastVec3d(), 20, 4500, 0, 0, 0, 0, 0, 0, false, false);

        crowded = SingleParcelStore.Run(crowded, (store, denseIndex) =>
        {
            for (float elapsed = 0; elapsed <= 2 * SmokeParcelSpread.SettleSeconds; elapsed += SlowIntervalSeconds)
            {
                SmokeParcelLifecycle.Advance(store, denseIndex, SlowIntervalSeconds);
                SmokeParcelStep.ApplySpread(store, denseIndex, true, () => 1, new SmokeParcelCommandBuffer());
            }
        });

        Assert.True(SmokeParcelInteraction.CanMerge(crowded, SmokeParcelLimits.MaximumAmount));
    }

    [Fact]
    public void A_parcel_released_from_a_crowd_spreads_no_faster_than_one_just_settled()
    {
        SmokeParcelState longCrowded = new SmokeParcelState(
            new FastVec3d(), new FastVec3d(), new FastVec3d(), 30, 600, 0, 0, 0, 0, 0, 0, true, false, timeSinceSpread: 100);

        SmokeParcelState released = SingleParcelStore.Run(longCrowded,
            (store, denseIndex) => SmokeParcelStep.ApplySpread(store, denseIndex, true, () => 1, new SmokeParcelCommandBuffer()));

        Assert.True(released.TimeSinceSpread <= SmokeParcelSpread.SettleSeconds);
    }

    [Fact]
    public void Prepare_keeps_the_previous_environment_temperature_when_the_climate_reading_is_missing()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(
            new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(), 10, 5000, 0, 0, 0, 0, 0, 0, false, false, environmentTemperature: 25),
            out SmokeParcelHandle handle);
        SmokeEnvironmentSample missingClimate = new SmokeEnvironmentSample(float.NaN, 0, 0, true);

        SmokeParcelStep.Prepare(store, 0, 0.1f, missingClimate, 0.5, 0.5, 0.5, isSettling: false);

        Assert.Equal(25, store.EnvironmentTemperatures[0]);
        Assert.True(store.TryGet(handle, out SmokeParcelState state));
        Assert.True(double.IsFinite(state.Velocity.Y));
    }

    [Fact]
    public void A_parcel_in_an_unloaded_chunk_is_queued_for_removal()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        store.TryCreate(new SmokeParcelState(new FastVec3d()), out _);
        SmokeParcelCommandBuffer commandBuffer = new SmokeParcelCommandBuffer();

        bool loadedRemoved = SmokeParcelStep.RemoveIfUnloaded(store, 0, new SmokeEnvironmentSample(5, 0, 0, false), commandBuffer);
        bool unloadedRemoved = SmokeParcelStep.RemoveIfUnloaded(store, 0, SmokeEnvironmentSample.Unloaded, commandBuffer);

        Assert.False(loadedRemoved);
        Assert.True(unloadedRemoved);
        Assert.Equal(1, commandBuffer.PendingRemovalCount);
    }

    private static float TotalAmount(SmokeParcelStore store, System.Collections.Generic.List<SmokeParcelHandle> handles)
    {
        float total = 0;
        foreach (SmokeParcelHandle handle in handles)
        {
            if (store.TryGet(handle, out SmokeParcelState state)) total += state.Amount;
        }

        return total;
    }
}
