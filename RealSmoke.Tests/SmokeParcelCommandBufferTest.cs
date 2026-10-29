using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelCommandBufferTest
{
    [Fact]
    public void Draining_applies_every_queued_creation_to_the_store()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        SmokeParcelCommandBuffer buffer = new SmokeParcelCommandBuffer();
        List<SmokeParcelHandle> created = new List<SmokeParcelHandle>();

        buffer.QueueCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)));
        buffer.QueueCreate(new SmokeParcelState(new FastVec3d(2, 0, 0)));
        buffer.Drain(store, created);

        Assert.Equal(2, store.Count);
        Assert.Equal(2, created.Count);
        Assert.True(store.TryGet(created[0], out SmokeParcelState first));
        Assert.Equal(1, first.Position.X);
    }

    [Fact]
    public void Draining_applies_every_queued_removal_to_the_store()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        store.TryCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)), out SmokeParcelHandle first);
        store.TryCreate(new SmokeParcelState(new FastVec3d(2, 0, 0)), out SmokeParcelHandle second);
        SmokeParcelCommandBuffer buffer = new SmokeParcelCommandBuffer();

        buffer.QueueRemove(first);
        buffer.Drain(store, null);

        Assert.False(store.Contains(first));
        Assert.True(store.Contains(second));
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void A_removal_frees_its_slot_for_a_creation_queued_in_the_same_drain()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)), out SmokeParcelHandle existing);
        SmokeParcelCommandBuffer buffer = new SmokeParcelCommandBuffer();
        List<SmokeParcelHandle> created = new List<SmokeParcelHandle>();

        buffer.QueueRemove(existing);
        buffer.QueueCreate(new SmokeParcelState(new FastVec3d(2, 0, 0)));
        buffer.Drain(store, created);

        Assert.Equal(1, store.Count);
        Assert.Single(created);
        Assert.True(store.TryGet(created[0], out SmokeParcelState state));
        Assert.Equal(2, state.Position.X);
    }

    [Fact]
    public void Draining_clears_pending_work_so_it_is_not_reapplied()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        SmokeParcelCommandBuffer buffer = new SmokeParcelCommandBuffer();
        buffer.QueueCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)));

        buffer.Drain(store, null);
        buffer.Drain(store, null);

        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void A_creation_beyond_capacity_evicts_rather_than_being_dropped()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        SmokeParcelCommandBuffer buffer = new SmokeParcelCommandBuffer();
        List<SmokeParcelHandle> created = new List<SmokeParcelHandle>();

        buffer.QueueCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)));
        buffer.QueueCreate(new SmokeParcelState(new FastVec3d(2, 0, 0)));
        buffer.Drain(store, created);

        Assert.Equal(1, store.Count);
        Assert.Equal(2, created.Count);
        Assert.True(store.TryGet(created[1], out SmokeParcelState survivor));
        Assert.Equal(2, survivor.Position.X);
    }

    [Fact]
    public void A_warmed_drain_with_no_pending_work_allocates_no_garbage()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        SmokeParcelCommandBuffer buffer = new SmokeParcelCommandBuffer();
        buffer.Drain(store, null);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        buffer.Drain(store, null);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }
}
