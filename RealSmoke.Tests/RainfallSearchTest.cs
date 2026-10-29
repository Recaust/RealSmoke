using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class RainfallSearchTest
{
    private const int RoofHeight = 100;
    private const int SearchWidth = 6;

    private sealed class FakeWorld
    {
        public readonly HashSet<(int X, int Y, int Z)> BlockedCells = new HashSet<(int X, int Y, int Z)>();
        public readonly Dictionary<(int X, int Z), int> RainHeightByColumn = new Dictionary<(int X, int Z), int>();

        public RainfallSearch CreateSearch()
        {
            return new RainfallSearch(
                (x, y, z, faceIndex) => !BlockedCells.Contains((x, y, z)),
                (x, z) => RainHeightByColumn.TryGetValue((x, z), out int height) ? height : RoofHeight);
        }

        public void WallInStartCell()
        {
            BlockedCells.Add((1, 0, 0));
            BlockedCells.Add((-1, 0, 0));
            BlockedCells.Add((0, 0, 1));
            BlockedCells.Add((0, 0, -1));
            BlockedCells.Add((0, 1, 0));
            BlockedCells.Add((0, -1, 0));
        }
    }

    [Fact]
    public void Open_sky_over_the_start_is_distance_zero()
    {
        FakeWorld world = new FakeWorld();
        world.RainHeightByColumn[(0, 0)] = 0;

        Assert.Equal(0, world.CreateSearch().DistanceToRainfall(0, 0, 0, SearchWidth, 1));
    }

    [Fact]
    public void A_walled_room_never_finds_rain()
    {
        FakeWorld world = new FakeWorld();
        world.WallInStartCell();
        world.RainHeightByColumn[(2, 0)] = 0;

        Assert.Equal(RainfallSearch.NotFoundDistance, world.CreateSearch().DistanceToRainfall(0, 0, 0, SearchWidth, 1));
    }

    [Fact]
    public void An_open_doorway_reports_the_distance_to_the_exposed_cell()
    {
        FakeWorld world = new FakeWorld();
        world.WallInStartCell();
        world.BlockedCells.Remove((1, 0, 0));
        world.RainHeightByColumn[(3, 0)] = 0;

        Assert.Equal(3, world.CreateSearch().DistanceToRainfall(0, 0, 0, SearchWidth, 1));
    }

    [Fact]
    public void A_blocking_cell_on_the_only_path_stops_the_search()
    {
        FakeWorld world = new FakeWorld();
        world.WallInStartCell();
        world.BlockedCells.Remove((1, 0, 0));
        world.BlockedCells.Add((2, 0, 0));
        world.BlockedCells.Add((1, 0, 1));
        world.BlockedCells.Add((1, 0, -1));
        world.RainHeightByColumn[(3, 0)] = 0;

        Assert.Equal(RainfallSearch.NotFoundDistance, world.CreateSearch().DistanceToRainfall(0, 0, 0, SearchWidth, 1));
    }

    [Fact]
    public void A_vertical_width_of_one_searches_only_the_start_layer()
    {
        FakeWorld world = new FakeWorld();
        world.RainHeightByColumn[(1, 0)] = 1;
        RainfallSearch search = world.CreateSearch();

        Assert.Equal(RainfallSearch.NotFoundDistance, search.DistanceToRainfall(0, 0, 0, 2, 1));
        Assert.Equal(2, search.DistanceToRainfall(0, 0, 0, 2, 2));
    }

    [Theory]
    [InlineData(SearchWidth - 1, SearchWidth - 1)]
    [InlineData(SearchWidth, RainfallSearch.NotFoundDistance)]
    public void The_horizontal_width_is_exclusive(int exposedColumnX, int expectedDistance)
    {
        FakeWorld world = new FakeWorld();
        world.RainHeightByColumn[(exposedColumnX, 0)] = 0;

        Assert.Equal(expectedDistance, world.CreateSearch().DistanceToRainfall(0, 0, 0, SearchWidth, 1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(SearchWidth, 0)]
    [InlineData(SearchWidth, -2)]
    public void A_degenerate_width_finds_nothing_rather_than_throwing(int horizontalWidth, int verticalWidth)
    {
        FakeWorld world = new FakeWorld();
        world.RainHeightByColumn[(1, 0)] = 0;

        Assert.Equal(RainfallSearch.NotFoundDistance, world.CreateSearch().DistanceToRainfall(0, 0, 0, horizontalWidth, verticalWidth));
    }

    [Fact]
    public void A_search_after_a_wider_one_does_not_see_the_earlier_visits()
    {
        FakeWorld world = new FakeWorld();
        world.RainHeightByColumn[(1, 0)] = 0;
        RainfallSearch search = world.CreateSearch();

        search.DistanceToRainfall(0, 0, 0, SearchWidth, 1);
        search.DistanceToRainfall(5, 0, 0, SearchWidth, 1);

        Assert.Equal(1, search.DistanceToRainfall(0, 0, 0, 2, 1));
    }

    [Fact]
    public void A_warmed_indoor_search_allocates_nothing()
    {
        FakeWorld world = new FakeWorld();
        RainfallSearch search = world.CreateSearch();
        search.DistanceToRainfall(0, 0, 0, SearchWidth, 1);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        int distance = search.DistanceToRainfall(0, 0, 0, SearchWidth, 1);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(RainfallSearch.NotFoundDistance, distance);
        Assert.Equal(0, allocated);
    }
}
