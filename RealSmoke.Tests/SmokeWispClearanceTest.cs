using System;
using System.Collections.Generic;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class SmokeWispClearanceTest
{
    private const float Height = 1.5f;
    private const float Tolerance = 0.0001f;

    private static readonly Cuboidf FullBlock = new Cuboidf(0, 0, 0, 1, 1, 1);
    private static readonly Cuboidf UpperSlab = new Cuboidf(0, 0.5f, 0, 1, 1, 1);
    private static readonly Cuboidf WestPost = new Cuboidf(0, 0, 0, 0.2f, 1, 1);

    [Fact]
    public void A_wisp_in_open_air_keeps_its_full_height()
    {
        Assert.Equal(Height, Measure(10.5, 64.3, 10.5, Height, new()), Tolerance);
    }

    [Fact]
    public void A_block_above_stops_the_wisp_before_it()
    {
        float clear = Measure(10.5, 64.3, 10.5, Height, new() { [(10, 65, 10)] = [FullBlock] });

        Assert.InRange(clear, 0.5f, 0.7f);
    }

    [Fact]
    public void A_wisp_stops_at_the_underside_of_a_partial_block()
    {
        float clear = Measure(10.5, 64.3, 10.5, Height, new() { [(10, 65, 10)] = [UpperSlab] });

        Assert.InRange(clear, 1.0f, 1.2f);
    }

    [Fact]
    public void A_box_beside_the_wisps_column_does_not_stop_it()
    {
        Assert.Equal(Height, Measure(10.5, 64.3, 10.5, Height, new() { [(10, 65, 10)] = [WestPost] }), Tolerance);
    }

    [Fact]
    public void The_fires_own_block_does_not_stop_its_wisp()
    {
        Assert.Equal(Height, Measure(10.5, 64.3, 10.5, Height, new() { [(10, 64, 10)] = [FullBlock] }), Tolerance);
    }

    [Fact]
    public void The_lowest_obstacle_wins()
    {
        float clear = Measure(10.5, 64.3, 10.5, 3f, new()
        {
            [(10, 65, 10)] = [UpperSlab],
            [(10, 66, 10)] = [FullBlock]
        });

        Assert.InRange(clear, 1.0f, 1.2f);
    }

    [Fact]
    public void Columns_at_negative_coordinates_are_found_in_the_right_block()
    {
        float clear = Measure(-0.5, -1.7, -0.5, Height, new() { [(-1, -1, -1)] = [FullBlock] });

        Assert.InRange(clear, 0.5f, 0.7f);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.PositiveInfinity)]
    public void A_nonsensical_height_is_never_clear(float height)
    {
        Assert.Equal(0f, Measure(10.5, 64.3, 10.5, height, new()));
    }

    [Fact]
    public void Null_boxes_and_null_entries_are_open_air()
    {
        Assert.Equal(Height, Measure(10.5, 64.3, 10.5, Height, new() { [(10, 65, 10)] = [null] }), Tolerance);
    }

    private static float Measure(double x, double y, double z, float height, Dictionary<(int, int, int), Cuboidf[]> world) =>
        SmokeWispClearance.Measure(x, y, z, height, (blockX, blockY, blockZ) =>
            world.TryGetValue((blockX, blockY, blockZ), out Cuboidf[] boxes) ? boxes : null);
}
