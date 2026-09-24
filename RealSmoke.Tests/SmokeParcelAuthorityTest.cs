using System.Collections.Generic;
using System.Linq;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeParcelAuthorityTest
{
    [Fact]
    public void Empty_authority_owns_new_parcels_without_an_entity()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(1);

        Assert.True(authority.TryCreate(new SmokeParcelState(new Vec3d(1, 2, 3)), out SmokeParcelHandle parcel));
        Assert.True(authority.TryGet(parcel, out SmokeParcelState state));
        Assert.Equal(1, state.Position.X);
    }

    [Fact]
    public void Clear_range_removes_only_matching_parcels()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(2);
        authority.TryCreate(new SmokeParcelState(new Vec3d(1, 0, 0)), out SmokeParcelHandle removed);
        authority.TryCreate(new SmokeParcelState(new Vec3d(10, 0, 0)), out SmokeParcelHandle retained);

        int removedCount = authority.ClearRange(new Vec3d(), 2, 2);

        Assert.Equal(1, removedCount);
        Assert.False(authority.TryGet(removed, out _));
        Assert.True(authority.TryGet(retained, out _));
    }

    [Fact]
    public void Clear_removes_every_parcel_and_leaves_queries_empty()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(3);
        authority.TryCreate(new SmokeParcelState(new Vec3d(1, 0, 0)), out _);
        authority.TryCreate(new SmokeParcelState(new Vec3d(-900, 40, 900)), out _);

        int removedCount = authority.Clear();

        Assert.Equal(2, removedCount);
        Assert.Equal(0, authority.Count);
        List<SmokeParcelHandle> results = new List<SmokeParcelHandle>();
        authority.QueryRange(new Vec3d(1, 0, 0), 5, 5, results);
        Assert.Empty(results);
    }

    [Fact]
    public void Mixed_mutations_share_one_deferred_maintenance_pass()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(4);
        authority.TryCreate(new SmokeParcelState(new Vec3d(1, 0, 0)), out SmokeParcelHandle removed);
        authority.TryCreate(new SmokeParcelState(new Vec3d(2, 0, 0)), out SmokeParcelHandle moved);
        authority.TryRemove(removed);
        authority.TryRelocate(moved, new Vec3d(10, 0, 0), new Vec3d());

        Assert.Equal(0, authority.MaintenancePassCount);

        List<SmokeParcelHandle> results = new List<SmokeParcelHandle>();
        authority.QueryRange(new Vec3d(10, 0, 0), 1, 1, results);

        Assert.Single(results);
        Assert.Equal(moved, results[0]);
        Assert.Equal(0, authority.MaintenancePassCount);

        authority.RebuildIndex();

        Assert.Equal(1, authority.MaintenancePassCount);
    }

    [Fact]
    public void Copying_a_range_pairs_each_live_handle_with_its_state_and_drops_removed_ones()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(3);
        authority.TryCreate(new SmokeParcelState(new Vec3d(1, 0, 0)), out SmokeParcelHandle removed);
        authority.TryCreate(new SmokeParcelState(new Vec3d(2, 0, 0)), out SmokeParcelHandle first);
        authority.TryCreate(new SmokeParcelState(new Vec3d(3, 0, 0)), out SmokeParcelHandle second);
        authority.RebuildIndex();
        authority.TryRemove(removed);
        List<SmokeParcelHandle> parcels = new List<SmokeParcelHandle> { removed };
        List<SmokeParcelState> states = new List<SmokeParcelState>();

        authority.CopyStatesInRange(new Vec3d(), 10, 1, parcels, states);

        Assert.Equal(new[] { first, second }, parcels.OrderBy(parcel => parcel.SlotId));
        Assert.Equal(parcels.Count, states.Count);
        for (int index = 0; index < parcels.Count; index++)
        {
            Assert.True(authority.TryGet(parcels[index], out SmokeParcelState expected));
            Assert.Equal(expected.Position.X, states[index].Position.X);
        }
    }

    [Fact]
    public void Copying_replication_sources_keeps_them_aligned_with_their_handles()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(2);
        authority.TryCreate(new SmokeParcelState(new Vec3d(-4, 0, 0)), out SmokeParcelHandle removed);
        authority.TryCreate(new SmokeParcelState(new Vec3d(4, 0, 0)), out SmokeParcelHandle retained);
        authority.RebuildIndex();
        authority.TryRemove(removed);
        List<SmokeParcelHandle> parcels = new List<SmokeParcelHandle>();
        List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource>();

        authority.CopyReplicationSourcesInRange(new Vec3d(), 10, 1, parcels, sources);

        Assert.Equal(retained, Assert.Single(parcels));
        Assert.Equal(4, Assert.Single(sources).PositionX);
    }

    [Fact]
    public void Relocation_updates_nearest_and_amount_queries_across_negative_coordinates()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(2);
        authority.TryCreate(new SmokeParcelState(new Vec3d(-1, 0, 0)), out SmokeParcelHandle moved);
        authority.TryCreate(new SmokeParcelState(new Vec3d(-3, 0, 0)), out SmokeParcelHandle stationary);
        Assert.True(authority.TryRelocate(moved, new Vec3d(-10, 0, 0), new Vec3d(2, 0, 0)));

        Assert.True(authority.TryFindNearest(new Vec3d(-2, 0, 0), 2, 1, SmokeParcelHandle.Invalid, out SmokeParcelHandle nearest));
        Assert.Equal(stationary, nearest);
        Assert.True(authority.TryFindNearest(new Vec3d(-10, 0, 0), 0, 0, SmokeParcelHandle.Invalid, out nearest));
        Assert.Equal(moved, nearest);
        Assert.True(authority.TryGet(moved, out SmokeParcelState relocated));
        Assert.Equal(2, relocated.Velocity.X);
    }

    [Fact]
    public void Nearest_transfer_accepts_only_free_space_and_preserves_remainder()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(1);
        SmokeParcelState state = new SmokeParcelState(
            new Vec3d(-1, 2, 3), new Vec3d(), new Vec3d(), 60, 100,
            1, 0, 0, 0, 0, 0, false, false);
        authority.TryCreate(state, out SmokeParcelHandle target);

        Assert.True(authority.TryTransferIntoNearest(
            new Vec3d(-1, 2, 3), 0, 0, 10, 100, new SmokeContent(0, 1, 0),
            out int accepted, out int unaccepted));
        Assert.Equal(10, accepted + unaccepted);
        Assert.Equal(4, accepted);
        Assert.True(authority.TryGet(target, out SmokeParcelState updated));
        Assert.Equal(64, updated.Amount);
        Assert.Equal(64, authority.GetAmount(new Vec3d(-1, 2, 3), 0, 0));
        Assert.True(updated.Energy > state.Energy);

        Assert.True(authority.TryTransferIntoNearest(
            new Vec3d(-1, 2, 3), 0, 0, unaccepted, 100, new SmokeContent(0, 1, 0),
            out accepted, out int stillUnaccepted));
        Assert.Equal(0, accepted);
        Assert.Equal(unaccepted, stillUnaccepted);
    }

    [Fact]
    public void Missing_nearest_target_keeps_the_entire_offer()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(1);

        Assert.False(authority.TryTransferIntoNearest(
            new Vec3d(), 0, 0, 7, 100, new SmokeContent(1, 0, 0),
            out int accepted, out int unaccepted));
        Assert.Equal(0, accepted);
        Assert.Equal(7, unaccepted);
    }

    [Fact]
    public void Warmed_read_only_queries_do_not_allocate_per_candidate()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(64);
        for (int parcelIndex = 0; parcelIndex < 64; parcelIndex++)
        {
            authority.TryCreate(new SmokeParcelState(
                new Vec3d(parcelIndex % 8, 0, parcelIndex / 8), new Vec3d(), new Vec3d(),
                10, 100, 0, 0, 0, 0, 0, 0, false, false), out _);
        }
        authority.RebuildIndex();
        Vec3d center = new Vec3d(4, 0, 4);
        authority.TryFindNearest(center, 4, 1, SmokeParcelHandle.Invalid, out _);
        authority.GetAmount(center, 4, 1);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        authority.TryFindNearest(center, 4, 1, SmokeParcelHandle.Invalid, out _);
        authority.GetAmount(center, 4, 1);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }
}
