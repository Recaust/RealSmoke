using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeCellFacesTest
{
    private const int Unsealed = 0;
    private const float Voxel = 1f / BlockVoxels.PerBlock;

    private static readonly Cuboidf[] WestWallWithAHole =
    {
        new Cuboidf(0, 0, 0, 4 * Voxel, 6 * Voxel, 1),
        new Cuboidf(0, 10 * Voxel, 0, 4 * Voxel, 1, 1),
        new Cuboidf(0, 6 * Voxel, 0, 4 * Voxel, 10 * Voxel, 6 * Voxel),
        new Cuboidf(0, 6 * Voxel, 10 * Voxel, 4 * Voxel, 10 * Voxel, 1)
    };

    [Fact]
    public void A_voxel_face_with_a_hole_in_it_is_not_sealed()
    {
        int sealedFaces = SmokeCellFaces.SealedByVoxels(WestWallWithAHole);

        Assert.Equal(0, sealedFaces & SmokeCellFaces.SealedBit(BlockFacing.indexWEST));
        Assert.Equal(0, sealedFaces & SmokeCellFaces.SealedBit(BlockFacing.indexEAST));
    }

    [Fact]
    public void A_voxel_face_filled_completely_is_sealed_even_when_split_across_boxes()
    {
        Cuboidf[] touchingHalves = { new Cuboidf(0, 0, 0, 0.5f, 1, 1), new Cuboidf(0.5f, 0, 0, 1, 1, 1) };

        Assert.Equal(SmokeCellFaces.AllFaces, SmokeCellFaces.SealedByVoxels(touchingHalves));
    }

    [Fact]
    public void A_crack_one_voxel_wide_leaves_its_faces_open()
    {
        Cuboidf[] crack = { new Cuboidf(0, 0, 0, 1, 8 * Voxel, 1), new Cuboidf(0, 9 * Voxel, 0, 1, 1, 1) };
        int sealedFaces = SmokeCellFaces.SealedByVoxels(crack);

        Assert.Equal(SmokeCellFaces.SealedBit(BlockFacing.indexUP) | SmokeCellFaces.SealedBit(BlockFacing.indexDOWN),
            sealedFaces);
    }

    [Fact]
    public void No_voxels_or_awkward_boxes_seal_nothing_they_do_not_cover()
    {
        Cuboidf[] awkward = { new Cuboidf(-0.3f, float.NaN, 0.1f, 0.99f, 1.7f, 0.91f) };

        Assert.Equal(0, SmokeCellFaces.SealedByVoxels(null));
        Assert.Equal(0, SmokeCellFaces.SealedByVoxels(new Cuboidf[] { null }));
        Assert.Equal(0, SmokeCellFaces.SealedByVoxels(awkward));
    }

    [Fact]
    public void A_face_is_open_only_when_neither_side_of_it_is_sealed()
    {
        int eastSealed = SmokeCellFaces.SealedBit(BlockFacing.indexEAST);
        int westSealed = SmokeCellFaces.SealedBit(BlockFacing.indexWEST);

        Assert.True(SmokeCellFaces.IsOpen(Unsealed, Unsealed, BlockFacing.indexEAST));
        Assert.False(SmokeCellFaces.IsOpen(eastSealed, Unsealed, BlockFacing.indexEAST));
        Assert.False(SmokeCellFaces.IsOpen(Unsealed, westSealed, BlockFacing.indexEAST));
    }

    [Fact]
    public void A_seal_on_an_unrelated_face_does_not_close_the_crossing()
    {
        int upSealed = SmokeCellFaces.SealedBit(BlockFacing.indexUP);
        int eastSealed = SmokeCellFaces.SealedBit(BlockFacing.indexEAST);

        Assert.True(SmokeCellFaces.IsOpen(upSealed, eastSealed, BlockFacing.indexEAST));
    }

    [Fact]
    public void Every_face_pairs_with_the_face_it_meets()
    {
        foreach (BlockFacing facing in BlockFacing.ALLFACES)
        {
            Assert.Equal(facing.Opposite.Index, SmokeCellFaces.Opposite(facing.Index));
        }
    }
}
