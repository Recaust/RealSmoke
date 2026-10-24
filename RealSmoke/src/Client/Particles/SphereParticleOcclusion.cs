using System;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// A particle is a sphere with a point-sized collision proxy, so its surface freely overlaps the blocks
// around it. The depth buffer hides whatever lies behind a wall but cannot hide the bulge that
// emerges on the far side, because a screen-space test knows only what is in front of a fragment,
// never which side of it the fragment sits on. The cells around a particle are therefore carried to the
// shader as a bitmask and the particle is clipped against them in world space, which is the same from
// every camera angle and from either side of the wall by construction.
//
// The mask rides in a spare channel of an existing instance attribute, so it has to fit a float's
// 24 bit mantissa. Face and edge neighbors are tracked and the eight corners are not; a corner
// contributes a sliver that is almost always cut by a face or edge neighbor as well.
public static class SphereParticleOcclusion
{
    public const int NoCell = -1;
    public const int FaceCellCount = 6;
    public const int EdgeCellCount = 12;
    public const float SpawnOpeningVoxels = 4f;
    public const float VoxelsPerBlock = BlockVoxels.PerBlock;
    public const float MinimumSpawnRadius = SpawnOpeningVoxels / VoxelsPerBlock / 2f;
    public const int TrackedCellCount = FaceCellCount + EdgeCellCount;

    private const int FurthestTrackedCell = 1;
    private const int SignsPerEdgePair = 4;

    public static int BitFor(int dx, int dy, int dz)
    {
        if (Math.Abs(dx) > FurthestTrackedCell
            || Math.Abs(dy) > FurthestTrackedCell
            || Math.Abs(dz) > FurthestTrackedCell)
        {
            return NoCell;
        }

        int axesCrossed = Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz);

        if (axesCrossed == 1) return FaceBit(dx, dy, dz);
        if (axesCrossed == 2) return EdgeBit(dx, dy, dz);

        return NoCell;
    }

    public static int WithSolid(int mask, int dx, int dy, int dz)
    {
        int bit = BitFor(dx, dy, dz);
        return bit == NoCell ? mask : mask | (1 << bit);
    }

    public static bool IsSolid(int mask, int dx, int dy, int dz)
    {
        int bit = BitFor(dx, dy, dz);
        return bit != NoCell && (mask & (1 << bit)) != 0;
    }

    public static float EncodeMask(int mask)
    {
        return mask & ((1 << TrackedCellCount) - 1);
    }

    public static int DecodeMask(float carried)
    {
        return (int)carried & ((1 << TrackedCellCount) - 1);
    }

    public static bool FillsWholeCell(Cuboidf[] collisionBoxes)
    {
        if (collisionBoxes == null) return false;

        foreach (Cuboidf box in collisionBoxes)
        {
            if (box == null) continue;
            if (box.X1 <= 0f && box.Y1 <= 0f && box.Z1 <= 0f
                && box.X2 >= 1f && box.Y2 >= 1f && box.Z2 >= 1f)
            {
                return true;
            }
        }

        return false;
    }

    public static bool ContainsPoint(Cuboidf[] collisionBoxes, float x, float y, float z)
    {
        if (collisionBoxes == null) return false;

        foreach (Cuboidf box in collisionBoxes)
        {
            if (box == null) continue;
            if (x >= box.X1 && x <= box.X2
                && y >= box.Y1 && y <= box.Y2
                && z >= box.Z1 && z <= box.Z2)
            {
                return true;
            }
        }

        return false;
    }

    public static double SpawnRoom(Cuboidd obstacle, Vec3d origin, Vec3d candidate)
    {
        return SpawnRoom(obstacle.X1, obstacle.Y1, obstacle.Z1, obstacle.X2, obstacle.Y2, obstacle.Z2,
            origin, candidate);
    }

    // Spheres are tested as their bounding boxes, which clear an obstacle as soon as any one axis
    // separates them, so the room is the widest of the three axis gaps rather than a true distance.
    public static double SpawnRoom(double x1, double y1, double z1, double x2, double y2, double z2,
        Vec3d origin, Vec3d candidate)
    {
        double entry = 0;
        double exit = 1;
        bool pathCrossesObstacle = CrossesSlab(origin.X, candidate.X, x1, x2, ref entry, ref exit)
                                   && CrossesSlab(origin.Y, candidate.Y, y1, y2, ref entry, ref exit)
                                   && CrossesSlab(origin.Z, candidate.Z, z1, z2, ref entry, ref exit);
        if (pathCrossesObstacle) return 0;

        double room = Math.Max(
            Math.Max(AxisGap(candidate.X, x1, x2), AxisGap(candidate.Y, y1, y2)),
            AxisGap(candidate.Z, z1, z2));
        return room > 0 ? room : 0;
    }

    private static double AxisGap(double coordinate, double lower, double upper) =>
        Math.Max(lower - coordinate, coordinate - upper);

    public static bool ReachesNeighboringCell(float radius, float offsetX, float offsetY, float offsetZ)
    {
        if (!float.IsFinite(radius)) return true;

        float nearestFace = Math.Min(
            Math.Min(Math.Min(offsetX, 1f - offsetX), Math.Min(offsetY, 1f - offsetY)),
            Math.Min(offsetZ, 1f - offsetZ));

        return radius > nearestFace;
    }

    public static float OffsetWithinBlock(double coordinate)
    {
        if (!double.IsFinite(coordinate)) return 0f;

        return (float)(coordinate - Math.Floor(coordinate));
    }

    private static bool CrossesSlab(double start, double end, double lower, double upper,
        ref double entry, ref double exit)
    {
        double travel = end - start;
        if (travel == 0) return start >= lower && start <= upper;

        double first = (lower - start) / travel;
        double second = (upper - start) / travel;
        entry = Math.Max(entry, Math.Min(first, second));
        exit = Math.Min(exit, Math.Max(first, second));
        return entry <= exit;
    }

    private static int FaceBit(int dx, int dy, int dz)
    {
        int axis = dx != 0 ? 0 : dy != 0 ? 1 : 2;
        int towardsPositive = dx + dy + dz > 0 ? 1 : 0;

        return axis * 2 + towardsPositive;
    }

    private static int EdgeBit(int dx, int dy, int dz)
    {
        int pair = dz == 0 ? 0 : dy == 0 ? 1 : 2;
        int first = pair == 2 ? dy : dx;
        int second = pair == 0 ? dy : dz;

        return FaceCellCount + pair * SignsPerEdgePair + (first > 0 ? 2 : 0) + (second > 0 ? 1 : 0);
    }
}
