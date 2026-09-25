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
        index.QueryRange(store, new Vec3d(), 500, 500, results, out SmokeSpatialQueryMetrics emptyMetrics);

        Assert.Empty(results);
        Assert.Equal(0, emptyMetrics.BucketProbes);

        store.TryCreate(new SmokeParcelState(new Vec3d(-10.25, 3, 4.5)), out SmokeParcelHandle inside);
        store.TryCreate(new SmokeParcelState(new Vec3d(600, 0, 0)), out _);
        index.Rebuild(store);
        index.QueryRange(store, new Vec3d(), 500, 500, results, out SmokeSpatialQueryMetrics sparseMetrics);

        Assert.Equal(new[] { inside }, results);
        Assert.Equal(2, sparseMetrics.BucketProbes);
        Assert.Equal(1, sparseMetrics.ParcelCandidates);
        Assert.Equal(1, sparseMetrics.Results);
    }

    [Fact]
    public void Amount_in_a_cell_sums_the_parcels_inside_it()
    {
        SmokeParcelStore store = new SmokeParcelStore(3);
        SmokeSpatialIndex index = new SmokeSpatialIndex();
        store.TryCreate(new SmokeParcelState(new Vec3d(-0.5, 2.1, 3.9)) with { Amount = 10 }, out _);
        store.TryCreate(new SmokeParcelState(new Vec3d(-0.1, 2.9, 3.0)) with { Amount = 15 }, out _);
        store.TryCreate(new SmokeParcelState(new Vec3d(0.1, 2.5, 3.5)) with { Amount = 7 }, out _);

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
        store.TryCreate(new SmokeParcelState(new Vec3d(0.5, 0.5, 0.5)) with { Amount = 10 }, out _);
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
        store.TryCreate(new SmokeParcelState(new Vec3d(-2, -1, -2)), out SmokeParcelHandle boundary);
        store.TryCreate(new SmokeParcelState(new Vec3d(-2.01, -1, -2)), out _);
        store.TryCreate(new SmokeParcelState(new Vec3d(-2, -1.01, -2)), out _);
        index.Rebuild(store);

        index.QueryRange(store, new Vec3d(-1, 0, -2), 1, 1, results, out SmokeSpatialQueryMetrics metrics);

        Assert.Equal(new[] { boundary }, results);
        Assert.Equal(1, metrics.ParcelCandidates);
    }

    [Fact]
    public void Range_query_matches_brute_force_filter()
    {
        Vec3d[] positions =
        {
            new Vec3d(-3, 2, 1),
            new Vec3d(1, 2, 3),
            new Vec3d(4, 2, 1),
            new Vec3d(0, -4, 0),
            new Vec3d(30, 30, 30)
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

        index.QueryRange(store, center, horizontalRange, verticalRange, actual, out _);

        Assert.Equal(expected, actual);
    }
}
