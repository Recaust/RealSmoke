using System;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeVoxelRegionsTest
{
    private const float Voxel = 1f / 16;

    private static readonly Cuboidf[] BottomSlab = { new Cuboidf(0, 0, 0, 1, 0.5f, 1) };
    private static readonly Cuboidf[] MidWallAcrossX = { new Cuboidf(7 * Voxel, 0, 0, 9 * Voxel, 1, 1) };
    private static readonly Cuboidf[] MidWallWithAHole =
    {
        new Cuboidf(7 * Voxel, 0, 0, 9 * Voxel, 6 * Voxel, 1),
        new Cuboidf(7 * Voxel, 10 * Voxel, 0, 9 * Voxel, 1, 1),
        new Cuboidf(7 * Voxel, 6 * Voxel, 0, 9 * Voxel, 10 * Voxel, 6 * Voxel),
        new Cuboidf(7 * Voxel, 6 * Voxel, 10 * Voxel, 9 * Voxel, 10 * Voxel, 1)
    };
    private static readonly Cuboidf[] LShapedPartition =
    {
        new Cuboidf(7 * Voxel, 0, 0, 9 * Voxel, 1, 9 * Voxel),
        new Cuboidf(7 * Voxel, 0, 7 * Voxel, 1, 1, 9 * Voxel)
    };
    private static readonly Cuboidf[] HollowShell =
    {
        new Cuboidf(0, 0, 0, 1, 0.25f, 1),
        new Cuboidf(0, 0.75f, 0, 1, 1, 1),
        new Cuboidf(0, 0.25f, 0, 0.25f, 0.75f, 1),
        new Cuboidf(0.75f, 0.25f, 0, 1, 0.75f, 1),
        new Cuboidf(0.25f, 0.25f, 0, 0.75f, 0.75f, 0.25f),
        new Cuboidf(0.25f, 0.25f, 0.75f, 0.75f, 0.75f, 1)
    };

    [Fact]
    public void A_box_array_read_again_is_divided_once()
    {
        Assert.Same(SmokeVoxelRegions.Of(MidWallAcrossX), SmokeVoxelRegions.Of(MidWallAcrossX));
    }

    [Fact]
    public void Reading_a_box_array_again_allocates_nothing()
    {
        Cuboidf[] partition = (Cuboidf[])LShapedPartition.Clone();
        SmokeVoxelRegions.Of(partition);
        SmokeVoxelRegions.Of(BottomSlab);

        long before = GC.GetAllocatedBytesForCurrentThread();
        SmokeVoxelRegions.Of(partition);
        SmokeVoxelRegions.Of(BottomSlab);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void A_block_without_boxes_or_with_one_open_space_is_not_divided()
    {
        Assert.Null(SmokeVoxelRegions.Of(null));
        Assert.Null(SmokeVoxelRegions.Of(new Cuboidf[0]));
        Assert.Null(SmokeVoxelRegions.Of(BottomSlab));
        Assert.Null(SmokeVoxelRegions.Of(HollowShell));
    }

    [Fact]
    public void A_wall_through_the_middle_divides_the_faces_either_side_of_it()
    {
        SmokeVoxelRegions regions = SmokeVoxelRegions.Of(MidWallAcrossX);

        Assert.NotNull(regions);
        Assert.Equal(0, regions.OnFace(BlockFacing.indexWEST) & regions.OnFace(BlockFacing.indexEAST));
    }

    [Fact]
    public void A_face_the_wall_runs_into_touches_both_sides_of_it()
    {
        SmokeVoxelRegions regions = SmokeVoxelRegions.Of(MidWallAcrossX);
        int bothSides = regions.OnFace(BlockFacing.indexWEST) | regions.OnFace(BlockFacing.indexEAST);

        Assert.Equal(bothSides, regions.OnFace(BlockFacing.indexNORTH));
        Assert.Equal(bothSides, regions.OnFace(BlockFacing.indexUP));
    }

    [Fact]
    public void A_hole_in_the_wall_joins_the_two_sides()
    {
        Assert.Null(SmokeVoxelRegions.Of(MidWallWithAHole));
    }

    [Fact]
    public void An_L_shaped_partition_cuts_off_the_corner_it_encloses()
    {
        SmokeVoxelRegions regions = SmokeVoxelRegions.Of(LShapedPartition);
        int enclosedCorner = 1 << regions.At(0.8, 0.5, 0.2);

        Assert.NotEqual(0, regions.OnFace(BlockFacing.indexNORTH) & enclosedCorner);
        Assert.NotEqual(0, regions.OnFace(BlockFacing.indexEAST) & enclosedCorner);
        Assert.Equal(0, regions.OnFace(BlockFacing.indexWEST) & enclosedCorner);
        Assert.Equal(0, regions.OnFace(BlockFacing.indexSOUTH) & enclosedCorner);
    }

    [Fact]
    public void A_point_is_in_the_region_of_the_side_of_the_wall_it_is_on()
    {
        SmokeVoxelRegions regions = SmokeVoxelRegions.Of(MidWallAcrossX);

        Assert.Equal(regions.OnFace(BlockFacing.indexWEST), 1 << regions.At(0.2, 0.5, 0.5));
        Assert.Equal(regions.OnFace(BlockFacing.indexEAST), 1 << regions.At(0.8, 0.5, 0.5));
    }

    [Theory]
    [InlineData(0.5, 0.5, 0.5)]
    [InlineData(-3, 0.5, 0.5)]
    [InlineData(0.5, 7, 0.5)]
    [InlineData(double.NaN, 0.5, double.PositiveInfinity)]
    public void A_point_in_solid_or_outside_the_block_still_gets_a_region_on_one_of_its_faces(double x, double y,
        double z)
    {
        SmokeVoxelRegions regions = SmokeVoxelRegions.Of(MidWallAcrossX);
        int region = regions.At(x, y, z);

        Assert.InRange(region, 0, SmokeVoxelRegions.MaximumRegions - 1);
        Assert.NotEqual(0, regions.OnFace(BlockFacing.indexNORTH) & 1 << region);
    }

    [Fact]
    public void Boxes_reaching_past_the_block_are_read_only_within_it()
    {
        Cuboidf[] tallWall = { new Cuboidf(7 * Voxel, -0.5f, -1, 9 * Voxel, 1.5f, 2) };

        Assert.NotNull(SmokeVoxelRegions.Of(tallWall));
    }

    [Fact]
    public void More_separate_spaces_than_can_be_told_apart_are_merged_rather_than_lost()
    {
        const int slatCount = 7;
        Cuboidf[] slats = new Cuboidf[slatCount + 1];
        for (int slat = 0; slat < slatCount; slat++)
        {
            slats[slat] = new Cuboidf((2 * slat + 1) * Voxel, 0, 0, (2 * slat + 2) * Voxel, 1, 1);
        }

        slats[slatCount] = new Cuboidf(0, 7 * Voxel, 0, 1, 9 * Voxel, 1);

        SmokeVoxelRegions regions = SmokeVoxelRegions.Of(slats);
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++) Assert.NotEqual(0, regions.OnFace(face));
        Assert.InRange(regions.At(15.5 * Voxel, 0.5, 0.5), 0, SmokeVoxelRegions.MaximumRegions - 1);
    }
}
