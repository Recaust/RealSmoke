using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class SmokeWispsTest
{
    private const int Segments = 8;
    private const int Capacity = 16;
    private const float Tolerance = 0.0001f;
    private const float RangeBlocks = 48f;
    private const int SeedOffset = 5;
    private const int FullLight = unchecked((int)0xFFFFFFFF);

    private static readonly SmokeWispShape ThreeWisps = SmokeWispShape.Create(3, 1.5f, 0.2f, 0.5f, 0.3f, 0.5f);

    [Fact]
    public void Every_ribbon_index_points_at_a_real_vertex()
    {
        MeshData ribbon = SmokeWisps.BuildRibbon(Segments);

        Assert.True(ribbon.IndicesCount > 0);
        for (int index = 0; index < ribbon.IndicesCount; index++)
        {
            Assert.InRange(ribbon.Indices[index], 0, ribbon.VerticesCount - 1);
        }
    }

    [Fact]
    public void The_ribbon_runs_from_the_fire_to_its_tip_with_both_edges()
    {
        MeshData ribbon = SmokeWisps.BuildRibbon(Segments);
        float lowest = float.MaxValue;
        float highest = float.MinValue;
        HashSet<float> sides = new HashSet<float>();

        for (int vertex = 0; vertex < ribbon.VerticesCount; vertex++)
        {
            sides.Add(ribbon.xyz[vertex * 3]);
            lowest = MathF.Min(lowest, ribbon.xyz[vertex * 3 + 1]);
            highest = MathF.Max(highest, ribbon.xyz[vertex * 3 + 1]);
        }

        Assert.Equal(0f, lowest, Tolerance);
        Assert.Equal(1f, highest, Tolerance);
        Assert.Equal(new HashSet<float> { -1f, 1f }, sides);
    }

    [Fact]
    public void A_ribbon_of_no_segments_still_builds_a_drawable_strip()
    {
        MeshData ribbon = SmokeWisps.BuildRibbon(0);

        Assert.True(ribbon.IndicesCount > 0);
    }

    [Theory]
    [InlineData("north")]
    [InlineData("east")]
    [InlineData("south")]
    [InlineData("west")]
    public void A_rotated_origin_stays_inside_its_block(string facing)
    {
        foreach ((float x, float z) in new[] { (0f, 0f), (1f, 0f), (0.5f, 0.1f), (0.2f, 0.9f), (1f, 1f) })
        {
            (float rotatedX, float rotatedZ) = BlockVariantPoints.RotateToFacing(x, z, facing);

            Assert.InRange(rotatedX, 0f, 1f);
            Assert.InRange(rotatedZ, 0f, 1f);
        }
    }

    [Fact]
    public void Each_facing_puts_an_oven_mouth_on_a_different_side()
    {
        HashSet<(float, float)> mouths = new HashSet<(float, float)>();

        foreach (string facing in new[] { "north", "east", "south", "west" })
        {
            mouths.Add(BlockVariantPoints.RotateToFacing(0.5f, 0.1f, facing));
        }

        Assert.Equal(4, mouths.Count);
    }

    [Theory]
    [InlineData("up")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sideways")]
    public void An_unrotatable_facing_leaves_the_origin_where_it_was(string facing)
    {
        Assert.Equal((0.2f, 0.7f), BlockVariantPoints.RotateToFacing(0.2f, 0.7f, facing));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Quarter_turns_match_the_engines_own_model_rotation(int quarterTurns)
    {
        Matrixf engineRotation = new Matrixf().Translate(0.5f, 0.5f, 0.5f).RotateYDeg(quarterTurns * 90f).Translate(-0.5f, -0.5f, -0.5f);

        foreach ((float x, float z) in new[] { (0.1f, 0.2f), (0.9f, 0.4f), (0.5f, 0.66f) })
        {
            Vec4f expected = engineRotation.TransformVector(new Vec4f(x, 0.3f, z, 1f));
            (float rotatedX, float rotatedZ) = BlockVariantPoints.RotateQuarterTurns(x, z, quarterTurns);

            Assert.Equal(expected.X, rotatedX, Tolerance);
            Assert.Equal(expected.Z, rotatedZ, Tolerance);
        }
    }

    [Theory]
    [InlineData("north", 0)]
    [InlineData("west", 1)]
    [InlineData("south", 2)]
    [InlineData("east", 3)]
    public void A_facing_turns_an_origin_as_far_as_the_blocktype_turns_its_model(string facing, int quarterTurns)
    {
        Assert.Equal(BlockVariantPoints.RotateQuarterTurns(0.2f, 0.7f, quarterTurns), BlockVariantPoints.RotateToFacing(0.2f, 0.7f, facing));
    }

    [Theory]
    [InlineData("candle3", 3)]
    [InlineData("7", 7)]
    [InlineData("candle0", 0)]
    [InlineData("candle", -1)]
    [InlineData("", -1)]
    [InlineData(null, -1)]
    public void A_candle_count_is_read_from_the_end_of_its_variant(string variant, int expected)
    {
        Assert.Equal(expected, SmokeWisps.TrailingNumber(variant));
    }

    [Fact]
    public void The_first_matching_pattern_chooses_a_variants_value()
    {
        (string, int)[] candidates = [("*-crude-*-up", 1), ("*-crude-*", 2), ("*-up", 3)];

        Assert.Equal(1, BlockVariantPoints.FirstMatch(candidates, "torch-crude-lit-up", 0));
        Assert.Equal(2, BlockVariantPoints.FirstMatch(candidates, "torch-crude-lit-north", 0));
        Assert.Equal(3, BlockVariantPoints.FirstMatch(candidates, "torch-basic-lit-up", 0));
        Assert.Equal(0, BlockVariantPoints.FirstMatch(candidates, "torch-basic-lit-north", 0));
        Assert.Equal(0, BlockVariantPoints.FirstMatch(candidates, null, 0));
    }

    [Fact]
    public void Separate_wicks_in_one_block_do_not_sway_in_step()
    {
        SmokeWispShape wick = SmokeWispShape.Create(1, 0.4f, 0f, 0.5f, 0.3f, 0.5f);
        float[] instances = NewInstances();

        int written = SmokeWisps.Write(instances, 0, Capacity, wick, 0, 5, 5, 5, 0.0, 0.0, 0.0, FullLight);
        written = SmokeWisps.Write(instances, written, Capacity, wick, 1, 5, 5, 5, 0.0, 0.0, 0.0, FullLight);

        Assert.NotEqual(instances[SeedOffset], instances[SmokeWisps.FloatsPerInstance + SeedOffset]);
    }

    [Fact]
    public void A_wisp_clipped_below_a_visible_height_is_not_drawn()
    {
        Assert.Equal(0, ThreeWisps.ClippedTo(0.01f).Count);
        Assert.Equal(0, ThreeWisps.ClippedTo(float.NaN).Count);
    }

    [Fact]
    public void Clipping_only_ever_shortens_a_wisp()
    {
        Assert.Equal(ThreeWisps.Height, ThreeWisps.ClippedTo(100f).Height);
        Assert.Equal(0.5f, ThreeWisps.ClippedTo(0.5f).Height);
        Assert.Equal(ThreeWisps.Count, ThreeWisps.ClippedTo(0.5f).Count);
    }

    [Fact]
    public void Seeds_are_stable_for_one_fire_so_its_wisps_do_not_jump_between_frames()
    {
        Assert.Equal(SmokeWisps.Seed(10, 64, -20, 1), SmokeWisps.Seed(10, 64, -20, 1));
    }

    [Fact]
    public void Neighboring_fires_and_sibling_wisps_do_not_share_a_seed()
    {
        float seed = SmokeWisps.Seed(10, 64, -20, 0);

        Assert.NotEqual(seed, SmokeWisps.Seed(11, 64, -20, 0));
        Assert.NotEqual(seed, SmokeWisps.Seed(10, 65, -20, 0));
        Assert.NotEqual(seed, SmokeWisps.Seed(10, 64, -19, 0));
        Assert.NotEqual(seed, SmokeWisps.Seed(10, 64, -20, 1));
    }

    [Fact]
    public void Seeds_stay_in_the_unit_range_even_at_extreme_coordinates()
    {
        foreach (int coordinate in new[] { int.MinValue, -1, 0, 1, 512000, int.MaxValue })
        for (int wisp = 0; wisp < 4; wisp++)
        {
            float seed = SmokeWisps.Seed(coordinate, coordinate, coordinate, wisp);
            Assert.True(seed >= 0f && seed < 1f, $"seed {seed} escaped [0, 1)");
        }
    }

    [Fact]
    public void Writing_a_fire_adds_one_instance_per_wisp()
    {
        float[] instances = NewInstances();

        int written = Write(instances, 0, ThreeWisps);

        Assert.Equal(3, written);
    }

    [Fact]
    public void Writing_never_passes_the_capacity()
    {
        float[] instances = NewInstances();
        int written = 0;

        for (int fire = 0; fire < Capacity; fire++) written = Write(instances, written, ThreeWisps);

        Assert.Equal(Capacity, written);
    }

    [Fact]
    public void A_full_buffer_is_left_untouched()
    {
        float[] instances = NewInstances();
        Array.Fill(instances, 7f);

        Assert.Equal(Capacity, Write(instances, Capacity, ThreeWisps));
        Assert.All(instances, value => Assert.Equal(7f, value));
    }

    [Theory]
    [InlineData(0, 1f)]
    [InlineData(-3, 1f)]
    [InlineData(3, 0f)]
    [InlineData(3, -1f)]
    [InlineData(3, float.NaN)]
    [InlineData(3, float.PositiveInfinity)]
    public void A_shape_that_cannot_draw_a_wisp_writes_nothing(int count, float height)
    {
        float[] instances = NewInstances();

        Assert.Equal(0, Write(instances, 0, SmokeWispShape.Create(count, height, 0.2f, 0.5f, 0.3f, 0.5f)));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-1f)]
    [InlineData(float.PositiveInfinity)]
    public void A_nonsensical_spread_still_writes_only_finite_values(float spread)
    {
        float[] instances = NewInstances();

        int written = Write(instances, 0, SmokeWispShape.Create(3, 1f, spread, 0.5f, 0.3f, 0.5f));

        Assert.Equal(3, written);
        AssertFinite(instances, written);
    }

    [Fact]
    public void Wisps_rise_from_near_their_fire_relative_to_the_eye()
    {
        float[] instances = NewInstances();

        int written = SmokeWisps.Write(instances, 0, Capacity, ThreeWisps, 0, 100, 64, 100, 90.0, 60.0, 95.0, FullLight);

        for (int wisp = 0; wisp < written; wisp++)
        {
            int slot = wisp * SmokeWisps.FloatsPerInstance;
            Assert.InRange(instances[slot], 10f, 11f);
            Assert.InRange(instances[slot + 1], 4f, 5f);
            Assert.InRange(instances[slot + 2], 5f, 6f);
        }
        AssertFinite(instances, written);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void A_fires_wisps_surround_its_origin_rather_than_gathering_on_one_side(int wispCount)
    {
        const float spread = 1f;
        const float balancedWithin = spread / 3;
        SmokeWispShape shape = SmokeWispShape.Create(wispCount, 1f, spread, 0f, 0f, 0f);
        float[] instances = NewInstances();

        for (int blockX = -20; blockX < 20; blockX++)
        for (int blockZ = -20; blockZ < 20; blockZ++)
        {
            int written = SmokeWisps.Write(instances, 0, Capacity, shape, 0, blockX, 0, blockZ, blockX, 0.0, blockZ, FullLight);
            float centroidX = 0;
            float centroidZ = 0;
            for (int wisp = 0; wisp < written; wisp++)
            {
                centroidX += instances[wisp * SmokeWisps.FloatsPerInstance] / written;
                centroidZ += instances[wisp * SmokeWisps.FloatsPerInstance + 2] / written;
            }

            Assert.True(MathF.Sqrt(centroidX * centroidX + centroidZ * centroidZ) < balancedWithin,
                $"the wisps of the fire at {blockX}, {blockZ} gather to one side");
        }
    }

    [Fact]
    public void Block_light_reaches_the_shader_as_unit_range_channels()
    {
        float[] instances = NewInstances();

        int written = Write(instances, 0, ThreeWisps);

        for (int wisp = 0; wisp < written; wisp++)
        {
            int lightSlot = wisp * SmokeWisps.FloatsPerInstance + SmokeWisps.FloatInterleaveOffsets[^1] / sizeof(float);
            for (int channel = 0; channel < 4; channel++) Assert.Equal(1f, instances[lightSlot + channel], Tolerance);
        }
    }

    [Fact]
    public void The_interleave_layout_covers_each_instance_exactly()
    {
        int floats = 0;
        for (int part = 0; part < SmokeWisps.FloatInterleaveSizes.Length; part++)
        {
            Assert.Equal(floats * sizeof(float), SmokeWisps.FloatInterleaveOffsets[part]);
            floats += SmokeWisps.FloatInterleaveSizes[part];
        }

        Assert.Equal(SmokeWisps.FloatsPerInstance, floats);
    }

    [Fact]
    public void A_wisp_never_bends_tighter_than_it_is_wide_so_its_inner_edge_cannot_fold()
    {
        Assert.True(SmokeWisps.WidestHalfWidthPerHeight < SmokeWisps.TightestBendRadiusPerHeight,
            $"a half-width of {SmokeWisps.WidestHalfWidthPerHeight} heights folds around a bend of radius "
            + $"{SmokeWisps.TightestBendRadiusPerHeight} heights");
    }

    [Theory]
    [InlineData(0.0, 0.0, 0.0, true)]
    [InlineData(30.0, 0.0, 0.0, true)]
    [InlineData(300.0, 0.0, 0.0, false)]
    [InlineData(0.0, -300.0, 0.0, false)]
    [InlineData(double.NaN, 0.0, 0.0, false)]
    public void Only_fires_within_range_are_drawn(double dx, double dy, double dz, bool expected)
    {
        Assert.Equal(expected, SmokeWisps.IsInRange(dx, dy, dz, RangeBlocks));
    }

    private static float[] NewInstances() => new float[Capacity * SmokeWisps.FloatsPerInstance];

    private static int Write(float[] instances, int written, SmokeWispShape shape) =>
        SmokeWisps.Write(instances, written, Capacity, shape, 0, 0, 0, 0, 0.0, 0.0, 0.0, FullLight);

    private static void AssertFinite(float[] instances, int written)
    {
        for (int value = 0; value < written * SmokeWisps.FloatsPerInstance; value++)
        {
            Assert.True(float.IsFinite(instances[value]), $"instance value {value} is {instances[value]}");
        }
    }
}
