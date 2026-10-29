using System.Collections.Generic;
using System.Linq;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelAuthorityTest
{
    [Fact]
    public void Empty_authority_owns_new_parcels_without_an_entity()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(1);

        Assert.True(authority.TryCreate(new SmokeParcelState(new FastVec3d(1, 2, 3)), out SmokeParcelHandle parcel));
        Assert.True(authority.TryGet(parcel, out SmokeParcelState state));
        Assert.Equal(1, state.Position.X);
    }

    [Fact]
    public void Lowering_the_limit_removes_evicted_parcels_from_queries()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(2);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(),
            1, 400, 0, 0, 0, 0, 0, 0, false, false), out SmokeParcelHandle evicted);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(), new FastVec3d(), new FastVec3d(),
            9, 3600, 0, 0, 0, 0, 0, 0, false, false), out SmokeParcelHandle kept);
        List<SmokeParcelHandle> found = new List<SmokeParcelHandle>();

        authority.SetCapacityLimit(1);
        authority.QueryRange(new Vec3d(), 1, 1, found);

        Assert.Equal(1, authority.Count);
        Assert.Equal(kept, Assert.Single(found));
        Assert.False(authority.TryGet(evicted, out _));
    }

    [Fact]
    public void Clear_removes_every_parcel_and_leaves_queries_empty()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(3);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)), out _);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(-900, 40, 900)), out _);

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
        authority.TryCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)), out SmokeParcelHandle removed);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(2, 0, 0)), out SmokeParcelHandle moved);
        authority.TryRemove(removed);
        authority.TryRelocate(moved, new FastVec3d(10, 0, 0), new FastVec3d());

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
    public void A_query_before_the_next_rebuild_looks_only_at_new_parcels_near_it()
    {
        const int distantParcelCount = 100;
        SmokeParcelAuthority authority = new SmokeParcelAuthority(distantParcelCount + 1);
        authority.RebuildIndex();
        for (int parcelIndex = 0; parcelIndex < distantParcelCount; parcelIndex++)
        {
            authority.TryCreate(new SmokeParcelState(new FastVec3d(1000 + parcelIndex, 0, 0)), out _);
        }
        authority.TryCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)), out SmokeParcelHandle nearby);
        List<SmokeParcelHandle> results = new List<SmokeParcelHandle>();

        authority.QueryRange(new Vec3d(), 2, 2, results, out SmokeSpatialQueryMetrics metrics);

        Assert.Equal(nearby, Assert.Single(results));
        Assert.Equal(1, metrics.ParcelCandidates);
    }

    [Fact]
    public void A_new_parcel_relocated_before_the_next_rebuild_is_found_once_at_its_latest_position()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(1);
        authority.RebuildIndex();
        authority.TryCreate(new SmokeParcelState(new FastVec3d(0.5, 0, 0.5)), out SmokeParcelHandle moved);
        authority.TryRelocate(moved, new FastVec3d(0.6, 0, 0.5), new FastVec3d());
        authority.TryRelocate(moved, new FastVec3d(-7, 0, 0), new FastVec3d());
        List<SmokeParcelHandle> results = new List<SmokeParcelHandle>();

        authority.QueryRange(new Vec3d(0.5, 0, 0.5), 1, 1, results);
        Assert.Empty(results);
        authority.QueryRange(new Vec3d(-7, 0, 0), 20, 1, results);
        Assert.Equal(moved, Assert.Single(results));
    }

    [Fact]
    public void Copying_a_range_pairs_each_live_handle_with_its_state_and_drops_removed_ones()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(3);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(1, 0, 0)), out SmokeParcelHandle removed);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(2, 0, 0)), out SmokeParcelHandle first);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(3, 0, 0)), out SmokeParcelHandle second);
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
        authority.TryCreate(new SmokeParcelState(new FastVec3d(-4, 0, 0)), out SmokeParcelHandle removed);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(4, 0, 0)), out SmokeParcelHandle retained);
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
        authority.TryCreate(new SmokeParcelState(new FastVec3d(-1, 0, 0)), out SmokeParcelHandle moved);
        authority.TryCreate(new SmokeParcelState(new FastVec3d(-3, 0, 0)), out SmokeParcelHandle stationary);
        Assert.True(authority.TryRelocate(moved, new FastVec3d(-10, 0, 0), new FastVec3d(2, 0, 0)));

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
            new FastVec3d(-1, 2, 3), new FastVec3d(), new FastVec3d(), 60, 100,
            1, 0, 0, 0, 0, 0, false, false);
        authority.TryCreate(state, out SmokeParcelHandle target);

        Assert.True(authority.TryTransferIntoNearest(
            new SmokeQueryCylinder(new Vec3d(-1, 2, 3), 0, 0), 10, 100, new SmokeContent(0, 1, 0),
            out int accepted, out int unaccepted));
        Assert.Equal(10, accepted + unaccepted);
        Assert.Equal(4, accepted);
        Assert.True(authority.TryGet(target, out SmokeParcelState updated));
        Assert.Equal(64, updated.Amount);
        Assert.Equal(64, authority.GetAmount(new SmokeQueryCylinder(new Vec3d(-1, 2, 3), 0, 0)));
        Assert.True(updated.Energy > state.Energy);

        Assert.True(authority.TryTransferIntoNearest(
            new SmokeQueryCylinder(new Vec3d(-1, 2, 3), 0, 0), unaccepted, 100, new SmokeContent(0, 1, 0),
            out accepted, out int stillUnaccepted));
        Assert.Equal(0, accepted);
        Assert.Equal(unaccepted, stillUnaccepted);
    }

    [Fact]
    public void Missing_nearest_target_keeps_the_entire_offer()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(1);

        Assert.False(authority.TryTransferIntoNearest(
            new SmokeQueryCylinder(new Vec3d(), 0, 0), 7, 100, new SmokeContent(1, 0, 0),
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
                new FastVec3d(parcelIndex % 8, 0, parcelIndex / 8), new FastVec3d(), new FastVec3d(),
                10, 100, 0, 0, 0, 0, 0, 0, false, false), out _);
        }
        authority.RebuildIndex();
        Vec3d center = new Vec3d(4, 0, 4);
        authority.TryFindNearest(center, 4, 1, SmokeParcelHandle.Invalid, out _);
        authority.GetAmount(new SmokeQueryCylinder(center, 4, 1));
        authority.GetAmount(new SmokeQueryBox(3, -1, 3, 5, 1, 5));

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        authority.TryFindNearest(center, 4, 1, SmokeParcelHandle.Invalid, out _);
        authority.GetAmount(new SmokeQueryCylinder(center, 4, 1));
        authority.GetAmount(new SmokeQueryBox(3, -1, 3, 5, 1, 5));
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void A_box_query_counts_only_parcels_inside_it_whether_indexed_created_or_relocated()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(8);
        CreateWithAmount(authority, new FastVec3d(0.5, 0.25, 0.5), 1, out _);
        CreateWithAmount(authority, new FastVec3d(0.5, 0.75, 0.5), 2, out SmokeParcelHandle relocated);
        authority.RebuildIndex();
        CreateWithAmount(authority, new FastVec3d(0.9, 0.1, 0.9), 4, out _);
        CreateWithAmount(authority, new FastVec3d(0.5, 1.05, 0.5), 8, out _);
        SmokeQueryBox lowerHalf = new SmokeQueryBox(0, 0, 0, 1, 0.5, 1);

        Assert.Equal(1 + 4, authority.GetAmount(lowerHalf));

        authority.TryRelocate(relocated, new FastVec3d(0.2, 0.4, 0.2), new FastVec3d());
        Assert.Equal(1 + 2 + 4, authority.GetAmount(lowerHalf));
    }

    [Fact]
    public void A_box_transfer_refuses_a_parcel_outside_the_box()
    {
        SmokeParcelAuthority authority = new SmokeParcelAuthority(1);
        CreateWithAmount(authority, new FastVec3d(0.5, 0.55, 0.5), 10, out _);

        Assert.False(authority.TryTransferIntoNearest(
            new SmokeQueryBox(0, 0, 0, 1, 0.5, 1), 5, 100, new SmokeContent(0, 1, 0),
            out int accepted, out int unaccepted));
        Assert.Equal(0, accepted);
        Assert.Equal(5, unaccepted);
    }

    private static void CreateWithAmount(SmokeParcelAuthority authority, FastVec3d position, int amount,
        out SmokeParcelHandle parcel)
    {
        authority.TryCreate(new SmokeParcelState(position, new FastVec3d(), new FastVec3d(),
            amount, 100, 0, 0, 0, 0, 0, 0, false, false), out parcel);
    }
}
