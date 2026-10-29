using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelLifecycleTest
{
    [Fact]
    public void Advance_tracks_lifetime_timers_and_the_highest_reached_block()
    {
        SmokeParcelState state = new SmokeParcelState(
            new FastVec3d(0, 12.75, 0),
            new FastVec3d(),
            new FastVec3d(),
            10,
            100,
            0,
            0,
            0,
            2,
            0,
            9,
            false,
            false,
            timeSinceDissipation: 3,
            timeSinceSpread: 4);

        SmokeParcelState advanced = SingleParcelStore.Run(
            state, (store, denseIndex) => SmokeParcelLifecycle.Advance(store, denseIndex, 0.5f));

        Assert.Equal(2.5f, advanced.Lifetime);
        Assert.Equal(3.5f, advanced.TimeSinceDissipation);
        Assert.Equal(4.5f, advanced.TimeSinceSpread);
        Assert.Equal(12, advanced.HighestBlockHeightReached);
    }

    [Fact]
    public void Advance_ignores_invalid_duration_without_producing_non_finite_state()
    {
        SmokeParcelState state = new SmokeParcelState(
            new FastVec3d(0, double.NaN, 0),
            new FastVec3d(),
            new FastVec3d(),
            10,
            100,
            0,
            0,
            0,
            2,
            0,
            9,
            false,
            false,
            timeSinceDissipation: 3,
            timeSinceSpread: 4);

        SmokeParcelState advanced = SingleParcelStore.Run(
            state, (store, denseIndex) => SmokeParcelLifecycle.Advance(store, denseIndex, float.NaN));

        Assert.Equal(state.Lifetime, advanced.Lifetime);
        Assert.Equal(state.TimeSinceDissipation, advanced.TimeSinceDissipation);
        Assert.Equal(state.TimeSinceSpread, advanced.TimeSinceSpread);
        Assert.Equal(state.HighestBlockHeightReached, advanced.HighestBlockHeightReached);
    }

    [Fact]
    public void The_store_overload_allocates_no_garbage()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new FastVec3d(0, 12.75, 0)), out _);
        SmokeParcelLifecycle.Advance(store, 0, 0.5f);

        long allocatedBefore = System.GC.GetAllocatedBytesForCurrentThread();
        SmokeParcelLifecycle.Advance(store, 0, 0.5f);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }
}
