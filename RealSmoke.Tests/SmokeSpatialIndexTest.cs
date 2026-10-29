using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeSpatialIndexTest
{
    [Fact]
    public void Player_scale_queries_visit_only_occupied_buckets()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        List<SmokeParcelHandle> results = new List<SmokeParcelHandle>();

        index.Rebuild(store);
        index.Query(store, new SmokeQueryCylinder(new Vec3d(), 500, 500), results, out SmokeSpatialQueryMetrics emptyMetrics);

        Assert.Empty(results);
        Assert.Equal(0, emptyMetrics.BucketProbes);

        store.TryCreate(new SmokeParcelState(new FastVec3d(-10.25, 3, 4.5)), out SmokeParcelHandle inside);
        store.TryCreate(new SmokeParcelState(new FastVec3d(600, 0, 0)), out _);
        index.Rebuild(store);
        index.Query(store, new SmokeQueryCylinder(new Vec3d(), 500, 500), results, out SmokeSpatialQueryMetrics sparseMetrics);

        Assert.Equal(new[] { inside }, results);
        Assert.Equal(2, sparseMetrics.BucketProbes);
        Assert.Equal(1, sparseMetrics.ParcelCandidates);
        Assert.Equal(1, sparseMetrics.Results);
    }

    [Fact]
    public void A_parcel_added_between_rebuilds_is_found_until_the_index_is_cleared()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        List<SmokeParcelHandle> results = new List<SmokeParcelHandle>();
        index.Rebuild(store);
        store.TryCreate(new SmokeParcelState(new FastVec3d(-3.5, 1, 2)), out SmokeParcelHandle added);

        index.Add(store, added);
        index.Query(store, new SmokeQueryCylinder(new Vec3d(-3, 1, 2), 1, 1), results, out _);

        Assert.Equal(new[] { added }, results);
        index.Clear();
        index.Query(store, new SmokeQueryCylinder(new Vec3d(-3, 1, 2), 1, 1), results, out _);
        Assert.Empty(results);
    }

    [Fact]
    public void Amount_in_a_cell_sums_the_parcels_inside_it()
    {
        SmokeParcelStore store = new SmokeParcelStore(3);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        store.TryCreate(new SmokeParcelState(new FastVec3d(-0.5, 2.1, 3.9)) with { Amount = 10 }, out _);
        store.TryCreate(new SmokeParcelState(new FastVec3d(-0.1, 2.9, 3.0)) with { Amount = 15 }, out _);
        store.TryCreate(new SmokeParcelState(new FastVec3d(0.1, 2.5, 3.5)) with { Amount = 7 }, out _);

        index.Rebuild(store);

        Assert.Equal(25, index.AmountInCell(-1, 2, 3));
        Assert.Equal(7, index.AmountInCell(0, 2, 3));
        Assert.Equal(0, index.AmountInCell(5, 5, 5));
    }

    [Fact]
    public void Amount_in_a_cell_forgets_parcels_that_left_it()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        store.TryCreate(new SmokeParcelState(new FastVec3d(0.5, 0.5, 0.5)) with { Amount = 10 }, out _);
        index.Rebuild(store);
        store.SetPosition(0, 4.5, 0.5, 0.5);

        index.Rebuild(store);

        Assert.Equal(0, index.AmountInCell(0, 0, 0));
        Assert.Equal(10, index.AmountInCell(4, 0, 0));
    }

    [Fact]
    public void Range_query_handles_negative_coordinates_and_exact_boundaries()
    {
        SmokeParcelStore store = new SmokeParcelStore(4);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        List<SmokeParcelHandle> results = new List<SmokeParcelHandle>();
        store.TryCreate(new SmokeParcelState(new FastVec3d(-2, -1, -2)), out SmokeParcelHandle boundary);
        store.TryCreate(new SmokeParcelState(new FastVec3d(-2.01, -1, -2)), out _);
        store.TryCreate(new SmokeParcelState(new FastVec3d(-2, -1.01, -2)), out _);
        index.Rebuild(store);

        index.Query(store, new SmokeQueryCylinder(new Vec3d(-1, 0, -2), 1, 1), results, out SmokeSpatialQueryMetrics metrics);

        Assert.Equal(new[] { boundary }, results);
        Assert.Equal(1, metrics.ParcelCandidates);
    }

    [Fact]
    public void Range_query_matches_brute_force_filter()
    {
        FastVec3d[] positions =
        {
            new FastVec3d(-3, 2, 1),
            new FastVec3d(1, 2, 3),
            new FastVec3d(4, 2, 1),
            new FastVec3d(0, -4, 0),
            new FastVec3d(30, 30, 30)
        };
        Vec3d center = new Vec3d(-1, 1, 1);
        const double horizontalRange = 5;
        const double verticalRange = 3;
        SmokeParcelStore store = new SmokeParcelStore(positions.Length);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        List<SmokeParcelHandle> expected = new List<SmokeParcelHandle>();
        List<SmokeParcelHandle> actual = new List<SmokeParcelHandle>();
        for (int indexPosition = 0; indexPosition < positions.Length; indexPosition++)
        {
            store.TryCreate(new SmokeParcelState(positions[indexPosition]), out SmokeParcelHandle handle);
            double xDistance = positions[indexPosition].X - center.X;
            double zDistance = positions[indexPosition].Z - center.Z;
            if (xDistance * xDistance + zDistance * zDistance <= horizontalRange * horizontalRange
                && Math.Abs(positions[indexPosition].Y - center.Y) <= verticalRange)
            {
                expected.Add(handle);
            }
        }
        index.Rebuild(store);

        index.Query(store, new SmokeQueryCylinder(center, horizontalRange, verticalRange), actual, out _);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Over_one_slow_interval_every_nearby_pair_is_visited_exactly_once()
    {
        SmokeParcelStore store = GridOfParcelPairs(out SmokeSpatialIndex index);
        HashSet<(uint, uint)> expected = NearbyPairsByBruteForce(store);
        List<(uint, uint)> visited = new List<(uint, uint)>();

        for (long step = 0; step < SmokeSlowWorkSchedule.SliceCount; step++)
        {
            index.ForEachNearbyPairDueAt(store, PairRadius, step, (first, second) => visited.Add(PairKey(first, second)));
        }

        Assert.Equal(expected.Count, visited.Count);
        Assert.Equal(expected, new HashSet<(uint, uint)>(visited));
    }

    [Fact]
    public void Nearby_pairs_are_shared_out_across_the_steps_of_a_slow_interval()
    {
        SmokeParcelStore store = GridOfParcelPairs(out SmokeSpatialIndex index);
        int totalPairs = NearbyPairsByBruteForce(store).Count;

        for (long step = 0; step < SmokeSlowWorkSchedule.SliceCount; step++)
        {
            int visitedThisStep = 0;
            index.ForEachNearbyPairDueAt(store, PairRadius, step, (_, _) => visitedThisStep++);
            Assert.InRange(visitedThisStep, 1, totalPairs / 2);
        }
    }

    private const double PairRadius = 1;
    private const int GridEdge = 6;

    private static SmokeParcelStore GridOfParcelPairs(out SmokeSpatialIndex index)
    {
        SmokeParcelStore store = new SmokeParcelStore(2 * GridEdge * GridEdge);
        for (int x = 0; x < GridEdge; x++)
        {
            for (int z = 0; z < GridEdge; z++)
            {
                store.TryCreate(new SmokeParcelState(new FastVec3d(x + 0.2, 0.5, z + 0.5)), out _);
                store.TryCreate(new SmokeParcelState(new FastVec3d(x + 0.9, 0.5, z + 0.5)), out _);
            }
        }

        index = new SmokeSpatialIndex();
        index.Rebuild(store);
        return store;
    }

    private static HashSet<(uint, uint)> NearbyPairsByBruteForce(SmokeParcelStore store)
    {
        HashSet<(uint, uint)> pairs = new HashSet<(uint, uint)>();
        for (int first = 0; first < store.Count; first++)
        {
            for (int second = first + 1; second < store.Count; second++)
            {
                store.GetPosition(first, out double firstX, out double firstY, out double firstZ);
                store.GetPosition(second, out double secondX, out double secondY, out double secondZ);
                double x = firstX - secondX, y = firstY - secondY, z = firstZ - secondZ;
                if (x * x + y * y + z * z > PairRadius * PairRadius) continue;

                pairs.Add(PairKey(store.GetHandleAtDenseIndex(first), store.GetHandleAtDenseIndex(second)));
            }
        }

        return pairs;
    }

    private static (uint, uint) PairKey(SmokeParcelHandle first, SmokeParcelHandle second) =>
        (Math.Min(first.SlotId, second.SlotId), Math.Max(first.SlotId, second.SlotId));

    [Fact]
    public void Nearby_pairs_are_visited_in_the_same_order_after_every_rebuild()
    {
        SmokeParcelStore store = new SmokeParcelStore(6);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        for (int parcel = 0; parcel < 6; parcel++)
        {
            store.TryCreate(new SmokeParcelState(new FastVec3d(0.3 * parcel, 0.5, 0.5)), out _);
        }

        List<(SmokeParcelHandle, SmokeParcelHandle)> firstVisits = VisitAllPairs(store, index);
        List<(SmokeParcelHandle, SmokeParcelHandle)> secondVisits = VisitAllPairs(store, index);

        Assert.NotEmpty(firstVisits);
        Assert.Equal(firstVisits, secondVisits);
    }

    private static List<(SmokeParcelHandle, SmokeParcelHandle)> VisitAllPairs(SmokeParcelStore store, SmokeSpatialIndex index)
    {
        List<(SmokeParcelHandle, SmokeParcelHandle)> visits = new List<(SmokeParcelHandle, SmokeParcelHandle)>();
        index.Rebuild(store);
        for (long step = 0; step < SmokeSlowWorkSchedule.SliceCount; step++)
        {
            index.ForEachNearbyPairDueAt(store, 1.0, step, (first, second) => visits.Add((first, second)));
        }

        return visits;
    }
}
