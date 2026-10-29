using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokeCell
{
    public static readonly SmokeCell Unloaded = new SmokeCell(SmokeCellFaces.AllFaces, null, false);

    public SmokeCell(int sealedFaces, Cuboidf[] collisionBoxes, bool isSemiporous, int pumpIntakeFaces = 0,
        SmokeVoxelRegions regions = null)
    {
        SealedFaces = sealedFaces;
        CollisionBoxes = collisionBoxes;
        IsSemiporous = isSemiporous;
        PumpIntakeFaces = pumpIntakeFaces;
        Regions = regions;
    }

    // Chiseled faces are sealed only when their voxels fill them; the engine's own rule for
    // chiseled blocks seals a face with up to an eighth of it open.
    public static SmokeCell OfVoxels(Cuboidf[] voxelBoxes, int pumpIntakeFaces) =>
        new SmokeCell(SmokeCellFaces.SealedByVoxels(voxelBoxes), voxelBoxes, false, pumpIntakeFaces,
            SmokeVoxelRegions.Of(voxelBoxes));

    public int SealedFaces { get; }
    public Cuboidf[] CollisionBoxes { get; }
    public bool IsSemiporous { get; }
    // The faces of a block whose pump is able to pump that lead to its intake; none when it cannot.
    public int PumpIntakeFaces { get; }
    public SmokeVoxelRegions Regions { get; }

    public int RegionsOnFace(int face) => Regions?.OnFace(face) ?? SmokeVoxelRegions.UndividedRegions;

    // The engine hands back the same box array until a block changes, so identity is the comparison.
    public bool ReadsSameAs(SmokeCell other) =>
        SealedFaces == other.SealedFaces && CollisionBoxes == other.CollisionBoxes && IsSemiporous == other.IsSemiporous
        && PumpIntakeFaces == other.PumpIntakeFaces;
}

/// <summary>
/// Smoke moves between whole block cells, gated at the faces the way the engine gates liquids: a
/// crossing is open only when neither the face being left nor the face being entered is sealed.
/// Face indices are <see cref="BlockFacing"/> indices; a mask carries one bit per face.
/// </summary>
public static class SmokeCellFaces
{
    public const int FaceCount = 6;
    public const int AllFaces = (1 << FaceCount) - 1;
    internal const int VoxelsPerBlock = BlockVoxels.PerBlock;
    private const float FlushTolerance = 1e-4f;

    public static int FaceBit(int face) => 1 << face;

    public static int SealedBit(int face) => FaceBit(face);

    public static bool IsOpen(int sealedFacesHere, int sealedFacesOfNeighbor, int face)
    {
        return (sealedFacesHere & SealedBit(face)) == 0
            && (sealedFacesOfNeighbor & SealedBit(Opposite(face))) == 0;
    }

    // A pump carries smoke on through its own sealed face, so reaching its intake is a way out even
    // though the parcel itself stops against that face and waits to be pumped.
    public static bool EntersPumpIntake(SmokeCell here, SmokeCell neighbor, int face)
    {
        return (neighbor.PumpIntakeFaces & FaceBit(Opposite(face))) != 0 && (here.SealedFaces & SealedBit(face)) == 0;
    }

    public static int Opposite(int face) => BlockFacing.ALLFACES[face].Opposite.Index;

    // A face is sealed only where voxel boxes flush with it cover every voxel of it.
    public static int SealedByVoxels(Cuboidf[] boxes)
    {
        if (boxes == null) return 0;

        int sealedFaces = 0;
        Span<bool> coveredVoxels = stackalloc bool[VoxelsPerBlock * VoxelsPerBlock];
        for (int face = 0; face < FaceCount; face++)
        {
            coveredVoxels.Clear();
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            foreach (Cuboidf box in boxes)
            {
                if (box != null && IsFlushWith(box, normal)) Cover(coveredVoxels, box, normal);
            }

            if (!coveredVoxels.Contains(false)) sealedFaces |= SealedBit(face);
        }

        return sealedFaces;
    }

    public static int AlongBuoyancy(int buoyancySign) => buoyancySign > 0 ? BlockFacing.indexUP : BlockFacing.indexDOWN;

    private static bool IsFlushWith(Cuboidf box, Vec3i normal)
    {
        int axis = AxisOf(normal);
        return normal.X + normal.Y + normal.Z > 0
            ? Component(axis, box.X2, box.Y2, box.Z2) >= 1 - FlushTolerance
            : Component(axis, box.X1, box.Y1, box.Z1) <= FlushTolerance;
    }

    // Only voxels the box covers entirely count, so a box stopping short of the grid leaves a gap.
    private static void Cover(Span<bool> coveredVoxels, Cuboidf box, Vec3i normal)
    {
        int axisU = (AxisOf(normal) + 1) % 3, axisV = (AxisOf(normal) + 2) % 3;
        int firstU = FirstWholeVoxel(Component(axisU, box.X1, box.Y1, box.Z1));
        int endU = EndOfWholeVoxels(Component(axisU, box.X2, box.Y2, box.Z2));
        int firstV = FirstWholeVoxel(Component(axisV, box.X1, box.Y1, box.Z1));
        int endV = EndOfWholeVoxels(Component(axisV, box.X2, box.Y2, box.Z2));
        for (int u = firstU; u < endU; u++)
        {
            for (int v = firstV; v < endV; v++) coveredVoxels[u * VoxelsPerBlock + v] = true;
        }
    }

    internal static int FirstWholeVoxel(float local) =>
        Math.Clamp((int)Math.Ceiling(local * VoxelsPerBlock - FlushTolerance), 0, VoxelsPerBlock);

    internal static int EndOfWholeVoxels(float local) =>
        Math.Clamp((int)Math.Floor(local * VoxelsPerBlock + FlushTolerance), 0, VoxelsPerBlock);

    private static int AxisOf(Vec3i normal) => normal.X != 0 ? 0 : normal.Y != 0 ? 1 : 2;

    private static float Component(int axis, float x, float y, float z) => axis == 0 ? x : axis == 1 ? y : z;
}
