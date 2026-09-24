using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeParcelStoreBoundaryTest
{
    [Fact]
    public void Scratch_state_read_matches_boundary_read_without_allocating()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(
            new Vec3d(1, 2, 3), new Vec3d(4, 5, 6), new Vec3d(7, 8, 9),
            10, 11, 0.2f, 0.3f, 0.5f, 12, 13, 14, true, false), out SmokeParcelHandle handle);
        store.TryGet(handle, out SmokeParcelState expected);
        Vec3d position = new Vec3d();
        Vec3d velocity = new Vec3d();
        Vec3d previousPosition = new Vec3d();
        store.TryGetInto(handle, position, velocity, previousPosition, out _);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        bool found = store.TryGetInto(handle, position, velocity, previousPosition, out SmokeParcelState actual);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(found);
        Assert.Equal(0, allocated);
        Assert.Equal(expected.Position.X, actual.Position.X);
        Assert.Equal(expected.Velocity.Y, actual.Velocity.Y);
        Assert.Equal(expected.PreviousPosition.Z, actual.PreviousPosition.Z);
        Assert.Equal(expected.Amount, actual.Amount);
        Assert.Equal(expected.Energy, actual.Energy);
        Assert.Equal(expected.HighestBlockHeightReached, actual.HighestBlockHeightReached);
    }
    [Fact]
    public void Growing_store_keeps_live_handles_and_allows_new_parcels()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new Vec3d(1, 2, 3)), out SmokeParcelHandle original);

        store.EnsureCapacity(3);

        Assert.True(store.TryGet(original, out SmokeParcelState retained));
        Assert.Equal(2, retained.Position.Y);
        Assert.True(store.TryCreate(new SmokeParcelState(new Vec3d(4, 5, 6)), out _));
        Assert.True(store.TryCreate(new SmokeParcelState(new Vec3d(7, 8, 9)), out _));
        Assert.Equal(3, store.Count);
    }

    [Fact]
    public void Lowering_limit_preserves_parcels_until_the_next_creation_trims_to_the_limit()
    {
        SmokeParcelStore store = new SmokeParcelStore(3);
        store.TryCreate(new SmokeParcelState(new Vec3d(1, 0, 0)), out SmokeParcelHandle first);
        store.TryCreate(new SmokeParcelState(new Vec3d(2, 0, 0)), out SmokeParcelHandle second);

        store.SetCapacityLimit(1);

        Assert.True(store.Contains(first));
        Assert.True(store.Contains(second));
        Assert.True(store.TryCreate(new SmokeParcelState(new Vec3d()), out SmokeParcelHandle admitted));
        Assert.Equal(1, store.Count);
        Assert.True(store.Contains(admitted));
    }

    [Fact]
    public void Full_store_evicts_the_smallest_parcel_to_admit_a_new_one()
    {
        SmokeParcelStore store = new SmokeParcelStore(3);
        store.TryCreate(StateWithAmount(20), out SmokeParcelHandle large);
        store.TryCreate(StateWithAmount(4), out SmokeParcelHandle smallest);
        store.TryCreate(StateWithAmount(9), out SmokeParcelHandle medium);

        Assert.True(store.TryCreate(StateWithAmount(30), out SmokeParcelHandle admitted));

        Assert.Equal(3, store.Count);
        Assert.False(store.Contains(smallest));
        Assert.True(store.Contains(large));
        Assert.True(store.Contains(medium));
        Assert.True(store.TryGet(admitted, out SmokeParcelState admittedState));
        Assert.Equal(30, admittedState.Amount);
    }

    [Fact]
    public void A_zero_limit_refuses_creation_rather_than_evicting()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(StateWithAmount(5), out SmokeParcelHandle live);
        store.SetCapacityLimit(0);

        Assert.False(store.TryCreate(StateWithAmount(5), out SmokeParcelHandle rejected));
        Assert.Equal(SmokeParcelHandle.Invalid, rejected);
        Assert.True(store.Contains(live));
    }

    private static SmokeParcelState StateWithAmount(float amount)
    {
        return new SmokeParcelState(new Vec3d(), new Vec3d(), new Vec3d(), amount, amount * 400, 0, 0, 0, 0, 0, 0, false, false);
    }

    [Fact]
    public void Reused_slot_rejects_stale_reads_writes_and_removal()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(new SmokeParcelState(new Vec3d(1, 0, 0)), out SmokeParcelHandle stale);
        Assert.True(store.Remove(stale));
        Assert.True(store.TryCreate(new SmokeParcelState(new Vec3d(2, 0, 0)), out SmokeParcelHandle current));

        Assert.NotEqual(stale, current);
        Assert.False(store.Contains(stale));
        Assert.False(store.TryGet(stale, out _));
        Assert.False(store.TrySet(stale, new SmokeParcelState(new Vec3d(9, 0, 0))));
        Assert.False(store.Remove(stale));
        Assert.True(store.TryGet(current, out SmokeParcelState retained));
        Assert.Equal(2, retained.Position.X);
    }

    [Fact]
    public void Swap_remove_preserves_every_field_of_the_moved_parcel()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        store.TryCreate(new SmokeParcelState(new Vec3d()), out SmokeParcelHandle removed);
        SmokeParcelState original = new SmokeParcelState(
            new Vec3d(-3, 4, 5), new Vec3d(6, -7, 8), new Vec3d(9, 10, -11),
            12, 13, 0.2f, 0.3f, 0.4f, 14, 15, 16, true, true, 17, true, 18, 19);
        store.TryCreate(original, out SmokeParcelHandle moved);

        Assert.True(store.Remove(removed));
        Assert.True(store.TryGet(moved, out SmokeParcelState actual));
        Assert.Equal(1, store.Count);
        Assert.Equal(original.Position.X, actual.Position.X);
        Assert.Equal(original.Position.Y, actual.Position.Y);
        Assert.Equal(original.Position.Z, actual.Position.Z);
        Assert.Equal(original.Velocity.X, actual.Velocity.X);
        Assert.Equal(original.Velocity.Y, actual.Velocity.Y);
        Assert.Equal(original.Velocity.Z, actual.Velocity.Z);
        Assert.Equal(original.PreviousPosition.X, actual.PreviousPosition.X);
        Assert.Equal(original.PreviousPosition.Y, actual.PreviousPosition.Y);
        Assert.Equal(original.PreviousPosition.Z, actual.PreviousPosition.Z);
        Assert.Equal(original.Amount, actual.Amount);
        Assert.Equal(original.Energy, actual.Energy);
        Assert.Equal(original.CarbonContent, actual.CarbonContent);
        Assert.Equal(original.MoistureContent, actual.MoistureContent);
        Assert.Equal(original.UnburntContent, actual.UnburntContent);
        Assert.Equal(original.Lifetime, actual.Lifetime);
        Assert.Equal(original.SourceBlockHeight, actual.SourceBlockHeight);
        Assert.Equal(original.HighestBlockHeightReached, actual.HighestBlockHeightReached);
        Assert.Equal(original.IsOutside, actual.IsOutside);
        Assert.Equal(original.IsSemiporous, actual.IsSemiporous);
        Assert.Equal(original.EnvironmentTemperature, actual.EnvironmentTemperature);
        Assert.Equal(original.HasCollided, actual.HasCollided);
        Assert.Equal(original.TimeSinceDissipation, actual.TimeSinceDissipation);
        Assert.Equal(original.TimeSinceSpread, actual.TimeSinceSpread);
    }
}
