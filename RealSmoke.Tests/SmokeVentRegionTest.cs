using System;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeVentRegionTest
{
    private const double JustInside = 0.01;
    private const double JustPastCenter = 0.51;
    private static readonly BlockPos Target = new BlockPos(10, 20, 30);

    [Theory]
    [InlineData(0, -1, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 0, 1)]
    [InlineData(0, 0, -1)]
    public void The_vent_region_is_the_half_of_the_target_block_beside_the_emitter(int sourceX, int sourceY, int sourceZ)
    {
        BlockPos source = Target.AddCopy(sourceX, sourceY, sourceZ);
        SmokeQueryBox region = SmokeUtils.EmitterSideHalf(source, Target);

        Assert.True(Contains(region, DepthFromSharedFace(sourceX, sourceY, sourceZ, JustInside)));
        Assert.False(Contains(region, DepthFromSharedFace(sourceX, sourceY, sourceZ, JustPastCenter)));
        Assert.False(Contains(region, DepthFromSharedFace(sourceX, sourceY, sourceZ, -JustInside)));
    }

    [Fact]
    public void The_vent_region_spans_the_whole_face_it_shares_with_the_emitter()
    {
        SmokeQueryBox region = SmokeUtils.EmitterSideHalf(Target.DownCopy(), Target);

        Assert.True(Contains(region, new Vec3d(Target.X + JustInside, Target.Y + JustInside, Target.Z + 1 - JustInside)));
        Assert.True(Contains(region, new Vec3d(Target.X + 1 - JustInside, Target.Y + JustInside, Target.Z + JustInside)));
        Assert.False(Contains(region, new Vec3d(Target.X + 1 + JustInside, Target.Y + JustInside, Target.Z + BlockVoxels.BlockCenter)));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    public void Smoke_vented_sideways_starts_out_of_the_emitter_inside_its_vent_region(int sourceX, int sourceZ)
    {
        BlockPos source = Target.AddCopy(sourceX, 0, sourceZ);

        SmokeUtils.VentPosition(source, Target, 0, null, out double x, out double y, out double z);

        Assert.Equal((Target.X, Target.Y, Target.Z), ((int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(z)));
        Assert.True(SmokeUtils.EmitterSideHalf(source, Target).Contains(x, y, z));
    }

    private static bool Contains(SmokeQueryBox region, Vec3d point) => region.Contains(point.X, point.Y, point.Z);

    private static Vec3d DepthFromSharedFace(int sourceX, int sourceY, int sourceZ, double depth)
    {
        return new Vec3d(
            Target.X + AlongAxis(sourceX, depth),
            Target.Y + AlongAxis(sourceY, depth),
            Target.Z + AlongAxis(sourceZ, depth));
    }

    private static double AlongAxis(int sourceOffset, double depth) => sourceOffset switch
    {
        < 0 => depth,
        > 0 => 1 - depth,
        _ => BlockVoxels.BlockCenter,
    };
}
