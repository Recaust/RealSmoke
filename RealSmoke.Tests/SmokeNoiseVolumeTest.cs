using System;
using RealSmoke;

namespace RealSmoke.Tests;

// The fragment shader reads its noise from a texture baked once by SmokeNoiseVolume and sampled
// with wrapping, so the field has to repeat exactly at the texture's edge, stay smooth where it
// does, and land on the texel centers the hardware filter interpolates between.
public class SmokeNoiseVolumeTest
{
    private const int Period = 4;
    private const int TexelsPerCell = 3;
    private const float SeamTolerance = 1e-4f;

    [Fact]
    public void The_field_repeats_after_one_period_so_the_texture_tiles_without_a_seam()
    {
        Random random = new Random(1);

        for (int trial = 0; trial < 200; trial++)
        {
            float x = (float)random.NextDouble() * Period;
            float y = (float)random.NextDouble() * Period;
            float z = (float)random.NextDouble() * Period;

            float here = SmokeNoiseVolume.Sample(x, y, z, Period);

            Assert.InRange(SmokeNoiseVolume.Sample(x + Period, y, z, Period), here - SeamTolerance, here + SeamTolerance);
            Assert.InRange(SmokeNoiseVolume.Sample(x, y + Period, z, Period), here - SeamTolerance, here + SeamTolerance);
            Assert.InRange(SmokeNoiseVolume.Sample(x, y, z + Period, Period), here - SeamTolerance, here + SeamTolerance);
        }
    }

    [Fact]
    public void The_field_changes_smoothly_across_cell_boundaries_and_the_wrap()
    {
        const float step = 1e-3f;
        const float largestStepChange = 0.02f;

        float previous = SmokeNoiseVolume.Sample(-1f, 0.37f, 0.61f, Period);

        for (float x = -1f + step; x < Period + 1f; x += step)
        {
            float current = SmokeNoiseVolume.Sample(x, 0.37f, 0.61f, Period);
            Assert.True(Math.Abs(current - previous) < largestStepChange,
                $"the field jumps by {Math.Abs(current - previous)} at x = {x}");
            previous = current;
        }
    }

    [Fact]
    public void The_field_varies_around_zero_as_the_shader_remaps_it_to_zero_to_one()
    {
        float[] texels = SmokeNoiseVolume.Bake(Period, TexelsPerCell);

        double mean = 0;
        foreach (float texel in texels) mean += texel;
        mean /= texels.Length;

        double variance = 0;
        foreach (float texel in texels) variance += (texel - mean) * (texel - mean);
        variance /= texels.Length;

        Assert.InRange(mean, -0.1, 0.1);
        Assert.True(Math.Sqrt(variance) > 0.1, $"a spread of {Math.Sqrt(variance)} leaves the smoke featureless");
    }

    [Fact]
    public void Every_texel_holds_a_finite_value_the_filter_can_interpolate()
    {
        float[] texels = SmokeNoiseVolume.Bake(Period, TexelsPerCell);

        int side = Period * TexelsPerCell;
        Assert.Equal(side * side * side, texels.Length);
        Assert.All(texels, texel => Assert.True(float.IsFinite(texel)));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 2, 9)]
    [InlineData(11, 11, 11)]
    public void A_texel_holds_the_field_at_its_center_in_the_order_OpenGL_reads_a_3D_texture(int x, int y, int z)
    {
        float[] texels = SmokeNoiseVolume.Bake(Period, TexelsPerCell);
        int side = Period * TexelsPerCell;

        float expected = SmokeNoiseVolume.Sample(
            (x + 0.5f) / TexelsPerCell, (y + 0.5f) / TexelsPerCell, (z + 0.5f) / TexelsPerCell, Period);

        Assert.Equal(expected, texels[x + side * (y + side * z)], 5);
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(16, 0)]
    [InlineData(-1, 8)]
    public void A_volume_with_no_cells_or_no_texels_is_refused(int cells, int texelsPerCell)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SmokeNoiseVolume.Bake(cells, texelsPerCell));
    }
}
