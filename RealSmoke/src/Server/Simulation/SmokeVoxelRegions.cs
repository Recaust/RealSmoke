using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// The separate open spaces inside a chiseled block: empty voxels that no path through empty voxels
/// joins belong to different regions, each known by the faces it reaches. The flow search treats each
/// region as a cell of its own, so a voxel wall through the middle of a block is a wall to it too.
/// Only spaces reaching a face count; a hollow sealed inside the block is solid to smoke.
/// </summary>
public sealed class SmokeVoxelRegions
{
    public const int MaximumRegions = 8;
    public const int UndividedRegions = 1;
    private const int VoxelsPerBlock = BlockVoxels.PerBlock;
    private const int VoxelCount = VoxelsPerBlock * VoxelsPerBlock * VoxelsPerBlock;
    private const int LastVoxel = BlockVoxels.LastIndex;
    private const byte OutsideAnyRegion = byte.MaxValue;

    // The engine hands back one box array per block until the block changes, so the array itself
    // names the shape, and a block smoke returns to is not flood-filled again.
    private static readonly ConditionalWeakTable<Cuboidf[], SmokeVoxelRegions> regionsByBoxes =
        new ConditionalWeakTable<Cuboidf[], SmokeVoxelRegions>();

    private readonly byte[] regionByVoxel;
    private readonly int[] regionsByFace;

    private SmokeVoxelRegions(byte[] regionByVoxel, int[] regionsByFace)
    {
        this.regionByVoxel = regionByVoxel;
        this.regionsByFace = regionsByFace;
    }

    /// <returns>null when the block's open space is all one region</returns>
    public static SmokeVoxelRegions Of(Cuboidf[] boxes)
    {
        if (boxes == null || boxes.Length == 0) return null;

        return regionsByBoxes.GetValue(boxes, Divide);
    }

    private static SmokeVoxelRegions Divide(Cuboidf[] boxes)
    {
        Span<bool> solid = stackalloc bool[VoxelCount];
        foreach (Cuboidf box in boxes)
        {
            if (box != null) FillWholeVoxels(solid, box);
        }

        Span<byte> regionByVoxel = stackalloc byte[VoxelCount];
        regionByVoxel.Fill(OutsideAnyRegion);
        Span<short> pendingVoxels = stackalloc short[VoxelCount];
        int regionCount = 0;
        for (int voxel = 0; voxel < VoxelCount; voxel++)
        {
            if (solid[voxel] || regionByVoxel[voxel] != OutsideAnyRegion || !IsOnBlockFace(voxel)) continue;

            // Past the limit, spaces share the last region: treating them as joined can only let
            // smoke through, never trap it behind a wall that is not there.
            byte region = (byte)Math.Min(regionCount, MaximumRegions - 1);
            FloodFill(voxel, region, solid, regionByVoxel, pendingVoxels);
            regionCount++;
        }

        if (regionCount <= 1) return null;

        return new SmokeVoxelRegions(regionByVoxel.ToArray(), RegionsByFace(regionByVoxel));
    }

    /// <returns>a mask with one bit per region reaching the face</returns>
    public int OnFace(int face) => regionsByFace[face];

    // A point in solid voxels, or not in the block at all, takes a region from its nearest face
    // that has one, so a parcel pushed into the voxels still gets a flow.
    public int At(double localX, double localY, double localZ)
    {
        byte region = regionByVoxel[VoxelIndex(VoxelOf(localX), VoxelOf(localY), VoxelOf(localZ))];
        if (region != OutsideAnyRegion) return region;

        return BitOperations.TrailingZeroCount(regionsByFace[NearestFaceWithRegions(localX, localY, localZ)]);
    }

    private int NearestFaceWithRegions(double localX, double localY, double localZ)
    {
        int nearestFace = -1;
        double nearestDistance = double.PositiveInfinity;
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            if (regionsByFace[face] == 0) continue;

            double distance = DistanceToFace(face, localX, localY, localZ);
            if (nearestFace >= 0 && !(distance < nearestDistance)) continue;

            nearestFace = face;
            nearestDistance = distance;
        }

        return nearestFace;
    }

    private static double DistanceToFace(int face, double localX, double localY, double localZ)
    {
        Vec3i normal = BlockFacing.ALLFACES[face].Normali;
        double along = normal.X != 0 ? localX : normal.Y != 0 ? localY : localZ;
        return normal.X + normal.Y + normal.Z > 0 ? 1 - along : along;
    }

    private static void FillWholeVoxels(Span<bool> solid, Cuboidf box)
    {
        int endX = SmokeCellFaces.EndOfWholeVoxels(box.X2);
        int endY = SmokeCellFaces.EndOfWholeVoxels(box.Y2);
        int endZ = SmokeCellFaces.EndOfWholeVoxels(box.Z2);
        for (int y = SmokeCellFaces.FirstWholeVoxel(box.Y1); y < endY; y++)
        {
            for (int z = SmokeCellFaces.FirstWholeVoxel(box.Z1); z < endZ; z++)
            {
                for (int x = SmokeCellFaces.FirstWholeVoxel(box.X1); x < endX; x++) solid[VoxelIndex(x, y, z)] = true;
            }
        }
    }

    private static void FloodFill(int firstVoxel, byte region, Span<bool> solid, Span<byte> regionByVoxel,
        Span<short> pendingVoxels)
    {
        int pendingCount = 0;
        regionByVoxel[firstVoxel] = region;
        pendingVoxels[pendingCount++] = (short)firstVoxel;
        while (pendingCount > 0)
        {
            int voxel = pendingVoxels[--pendingCount];
            DecodeVoxel(voxel, out int x, out int y, out int z);
            foreach (BlockFacing facing in BlockFacing.ALLFACES)
            {
                Vec3i normal = facing.Normali;
                int neighborX = x + normal.X, neighborY = y + normal.Y, neighborZ = z + normal.Z;
                if (!IsInBlock(neighborX) || !IsInBlock(neighborY) || !IsInBlock(neighborZ)) continue;

                int neighbor = VoxelIndex(neighborX, neighborY, neighborZ);
                if (solid[neighbor] || regionByVoxel[neighbor] != OutsideAnyRegion) continue;

                regionByVoxel[neighbor] = region;
                pendingVoxels[pendingCount++] = (short)neighbor;
            }
        }
    }

    private static int[] RegionsByFace(ReadOnlySpan<byte> regionByVoxel)
    {
        int[] regionsByFace = new int[SmokeCellFaces.FaceCount];
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            int facePlane = normal.X + normal.Y + normal.Z > 0 ? LastVoxel : 0;
            for (int u = 0; u < VoxelsPerBlock; u++)
            {
                for (int v = 0; v < VoxelsPerBlock; v++)
                {
                    int x = normal.X != 0 ? facePlane : u;
                    int y = normal.Y != 0 ? facePlane : normal.X != 0 ? u : v;
                    int z = normal.Z != 0 ? facePlane : v;
                    byte region = regionByVoxel[VoxelIndex(x, y, z)];
                    if (region != OutsideAnyRegion) regionsByFace[face] |= 1 << region;
                }
            }
        }

        return regionsByFace;
    }

    private static bool IsOnBlockFace(int voxel)
    {
        DecodeVoxel(voxel, out int x, out int y, out int z);
        return x == 0 || x == LastVoxel || y == 0 || y == LastVoxel || z == 0 || z == LastVoxel;
    }

    private static bool IsInBlock(int voxelCoordinate) => voxelCoordinate >= 0 && voxelCoordinate < VoxelsPerBlock;

    private static int VoxelOf(double local) =>
        double.IsFinite(local) ? (int)Math.Clamp(Math.Floor(local * VoxelsPerBlock), 0, LastVoxel) : 0;

    private static int VoxelIndex(int x, int y, int z) => (y * VoxelsPerBlock + z) * VoxelsPerBlock + x;

    private static void DecodeVoxel(int voxel, out int x, out int y, out int z)
    {
        x = voxel % VoxelsPerBlock;
        z = voxel / VoxelsPerBlock % VoxelsPerBlock;
        y = voxel / (VoxelsPerBlock * VoxelsPerBlock);
    }
}
