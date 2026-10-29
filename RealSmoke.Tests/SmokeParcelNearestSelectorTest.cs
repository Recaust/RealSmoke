using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelNearestSelectorTest
{
    [Fact]
    public void Keeps_the_nearest_parcels_with_handles_and_sources_aligned()
    {
        SmokeParcelNearestSelector selector = new SmokeParcelNearestSelector();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(9, 1, 7, 3, 5);

        selector.SortNearestFirst(handles, sources, 0, 0, 0, limit: 3);

        Assert.Equal(3, handles.Count);
        Assert.Equal(3, sources.Count);
        Assert.Equal(new[] { 1d, 3d, 5d }, SortedDistances(sources));
        for (int index = 0; index < handles.Count; index++)
        {
            Assert.Equal(sources[index].PositionX, handles[index].SlotId);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Parcels_come_out_nearest_first_whether_capped_or_not(int limit)
    {
        SmokeParcelNearestSelector selector = new SmokeParcelNearestSelector();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(9, 1, -7, 3, 5);

        selector.SortNearestFirst(handles, sources, 0, 0, 0, limit);

        double[] expected = { 1, 3, 5, 7, 9 };
        Assert.Equal(expected[..handles.Count], sources.ConvertAll(source => Math.Abs(source.PositionX)));
        Assert.Equal(sources.ConvertAll(source => (uint)Math.Abs(source.PositionX)), handles.ConvertAll(handle => handle.SlotId));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Limit_at_or_above_the_count_or_not_positive_keeps_everything(int limit)
    {
        SmokeParcelNearestSelector selector = new SmokeParcelNearestSelector();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(9, 1, 7, 3, 5);

        selector.SortNearestFirst(handles, sources, 0, 0, 0, limit);

        Assert.Equal(5, handles.Count);
        Assert.Equal(5, sources.Count);
    }

    [Fact]
    public void Equal_distances_order_by_handle_whatever_the_input_order()
    {
        SmokeParcelNearestSelector selector = new SmokeParcelNearestSelector();
        List<SmokeParcelHandle> handles = new List<SmokeParcelHandle>
        {
            new SmokeParcelHandle(8, 0), new SmokeParcelHandle(2, 1), new SmokeParcelHandle(2, 0), new SmokeParcelHandle(5, 0)
        };
        List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource>
        {
            Source(4), Source(-4), Source(4), Source(0, 4)
        };

        selector.SortNearestFirst(handles, sources, 0, 0, 0, limit: 2);

        Assert.Equal(
            new[] { new SmokeParcelHandle(2, 0), new SmokeParcelHandle(2, 1) },
            handles);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_position_is_never_kept_ahead_of_a_finite_one(double badCoordinate)
    {
        SmokeParcelNearestSelector selector = new SmokeParcelNearestSelector();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(badCoordinate, 50, 60);

        selector.SortNearestFirst(handles, sources, 0, 0, 0, limit: 2);

        Assert.Equal(new[] { 50d, 60d }, SortedDistances(sources));
    }

    [Fact]
    public void Mismatched_parcel_and_source_counts_are_rejected()
    {
        SmokeParcelNearestSelector selector = new SmokeParcelNearestSelector();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(1, 2);
        sources.RemoveAt(0);

        Assert.Throws<ArgumentException>(() => selector.SortNearestFirst(handles, sources, 0, 0, 0, limit: 1));
    }

    [Fact]
    public void Warmed_selection_allocates_nothing()
    {
        SmokeParcelNearestSelector selector = new SmokeParcelNearestSelector();
        (List<SmokeParcelHandle> warmHandles, List<SmokeParcelReplicationSource> warmSources) = Parcels(9, 1, 7, 3, 5);
        selector.SortNearestFirst(warmHandles, warmSources, 0, 0, 0, limit: 2);
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(9, 1, 7, 3, 5);

        long before = GC.GetAllocatedBytesForCurrentThread();
        selector.SortNearestFirst(handles, sources, 0, 0, 0, limit: 2);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static double[] SortedDistances(List<SmokeParcelReplicationSource> sources)
    {
        double[] distances = sources.ConvertAll(source => Math.Abs(source.PositionX)).ToArray();
        Array.Sort(distances);
        return distances;
    }

    private static (List<SmokeParcelHandle>, List<SmokeParcelReplicationSource>) Parcels(params double[] positionsX)
    {
        List<SmokeParcelHandle> handles = new List<SmokeParcelHandle>();
        List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource>();
        foreach (double positionX in positionsX)
        {
            handles.Add(new SmokeParcelHandle(double.IsFinite(positionX) ? (uint)Math.Abs(positionX) : 0, 0));
            sources.Add(Source(positionX));
        }

        return (handles, sources);
    }

    private static SmokeParcelReplicationSource Source(double positionX, double positionZ = 0)
    {
        return new SmokeParcelReplicationSource(positionX, 0, positionZ, 0, 0, 0, 1, 1, 0, 0, 0, false);
    }
}
