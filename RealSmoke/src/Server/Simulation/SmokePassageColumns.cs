using System;
using System.Numerics;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Which voxel columns of one block lead smoke cleanly out through one face, and where a parcel in
/// a blocked column should go instead. Columns run along the face's axis at voxel resolution, so a
/// lip of a stair, slab or chiseled block blocks exactly the columns beneath it, and the detour is
/// to the nearest column a clearance past the lip's edge, diagonally out of a corner under two lips.
/// Each depth level's detours are worked out the first time a parcel there needs one, then kept.
/// </summary>
public sealed class SmokePassageColumns
{
    private const int VoxelsPerBlock = BlockVoxels.PerBlock;
    private const int HighestVoxel = BlockVoxels.LastIndex;
    private const int ColumnCount = VoxelsPerBlock * VoxelsPerBlock;
    private const int DepthLevelCount = VoxelsPerBlock + 1;
    private const byte NeverClear = byte.MaxValue;
    private const int FarFromEveryObstruction = int.MaxValue / 2;
    private const int AxisCount = 3;
    private const int PastLowU = 1, PastHighU = 2, PastLowV = 4, PastHighV = 8;
    // A column's center this many columns from an obstruction lies at least a clearance from its edge.
    private static readonly int DetourMarginColumns =
        (int)Math.Ceiling(SmokeDisplacement.SurfaceClearance * VoxelsPerBlock) + 1;

    public static readonly SmokePassageColumns AllClear = new SmokePassageColumns();

    private readonly int depthAxis;
    private readonly int planeAxisU;
    private readonly int planeAxisV;
    private readonly bool depthRunsAlongAxis;
    private readonly int closedPlaneSides;
    private readonly byte[] clearFromDepthLevel;
    private int depthLevelsWhereColumnsClear;
    private readonly DetourLevel[] detourLevels;

    private SmokePassageColumns()
    {
    }

    private SmokePassageColumns(int face, int openFaces)
    {
        Vec3i normal = BlockFacing.ALLFACES[face].Normali;
        depthAxis = normal.X != 0 ? 0 : normal.Y != 0 ? 1 : 2;
        depthRunsAlongAxis = normal.X + normal.Y + normal.Z > 0;
        planeAxisU = (depthAxis + 1) % AxisCount;
        planeAxisV = (depthAxis + 2) % AxisCount;
        closedPlaneSides = ClosedSideBit(openFaces, planeAxisU, -1, PastLowU) | ClosedSideBit(openFaces, planeAxisU, 1, PastHighU)
            | ClosedSideBit(openFaces, planeAxisV, -1, PastLowV) | ClosedSideBit(openFaces, planeAxisV, 1, PastHighV);
        clearFromDepthLevel = new byte[ColumnCount];
        detourLevels = new DetourLevel[DepthLevelCount];
    }

    public static SmokePassageColumns Build(int face, Cuboidf[] nearBoxes, int openFaces)
    {
        SmokePassageColumns columns = new SmokePassageColumns(face, openFaces);
        return columns.Rasterize(nearBoxes) ? columns : AllClear;
    }

    /// <returns>whether the parcel's column is blocked and a clear one was found; the target keeps
    /// the parcel's depth and moves it across the face's plane</returns>
    public bool TryFindDetour(double localX, double localY, double localZ,
        out double targetX, out double targetY, out double targetZ)
    {
        targetX = localX;
        targetY = localY;
        targetZ = localZ;
        if (clearFromDepthLevel == null) return false;

        double along = Component(depthAxis, localX, localY, localZ);
        int depthLevel = VoxelIndex(depthRunsAlongAxis ? along : 1 - along, DepthLevelCount - 1);
        int column = VoxelIndex(Component(planeAxisU, localX, localY, localZ), HighestVoxel) * VoxelsPerBlock
            + VoxelIndex(Component(planeAxisV, localX, localY, localZ), HighestVoxel);
        if (clearFromDepthLevel[column] <= depthLevel) return false;

        DetourLevel level = detourLevels[depthLevel] ?? ShareDetourLevel(depthLevel);
        int detour = level.DetourFor(column);
        if (detour < 0) return false;

        SetComponent(planeAxisU, ref targetX, ref targetY, ref targetZ, ColumnCenter(detour / VoxelsPerBlock));
        SetComponent(planeAxisV, ref targetX, ref targetY, ref targetZ, ColumnCenter(detour % VoxelsPerBlock));
        return true;
    }

    // A box's column stays blocked up to the depth of its far side; one beyond the face, which is a
    // neighbor's lip within the clearance, blocks its columns at every depth.
    private bool Rasterize(Cuboidf[] boxes)
    {
        bool blocksAnyColumn = false;
        foreach (Cuboidf box in boxes)
        {
            if (box == null) continue;

            double near = Component(depthAxis, box.X1, box.Y1, box.Z1);
            double far = Component(depthAxis, box.X2, box.Y2, box.Z2);
            double depthNear = depthRunsAlongAxis ? near : 1 - far;
            double depthFar = depthRunsAlongAxis ? far : 1 - near;
            if (!(depthFar > 0)) continue;

            byte clearFrom = depthNear >= 1
                ? NeverClear
                : (byte)Math.Clamp((int)Math.Ceiling(depthFar * VoxelsPerBlock), 1, VoxelsPerBlock);
            int firstU = FirstColumn(Component(planeAxisU, box.X1, box.Y1, box.Z1));
            int endU = EndColumn(Component(planeAxisU, box.X2, box.Y2, box.Z2));
            int firstV = FirstColumn(Component(planeAxisV, box.X1, box.Y1, box.Z1));
            int endV = EndColumn(Component(planeAxisV, box.X2, box.Y2, box.Z2));
            for (int u = firstU; u < endU; u++)
            {
                for (int v = firstV; v < endV; v++)
                {
                    ref byte columnClearFrom = ref clearFromDepthLevel[u * VoxelsPerBlock + v];
                    columnClearFrom = Math.Max(columnClearFrom, clearFrom);
                    blocksAnyColumn = true;
                }
            }
        }

        foreach (byte clearFrom in clearFromDepthLevel)
        {
            if (clearFrom < DepthLevelCount) depthLevelsWhereColumnsClear |= 1 << clearFrom;
        }

        return blocksAnyColumn;
    }

    // Every depth between two levels at which some column clears blocks the same columns, so they
    // share one level's detours.
    private DetourLevel ShareDetourLevel(int depthLevel)
    {
        int levelsUpToHere = depthLevelsWhereColumnsClear & (2 << depthLevel) - 1;
        int levelsBeyond = depthLevelsWhereColumnsClear & ~((2 << depthLevel) - 1);
        int firstSharingLevel = levelsUpToHere == 0 ? 0 : BitOperations.Log2((uint)levelsUpToHere);
        int endOfSharingLevels = levelsBeyond == 0 ? DepthLevelCount : BitOperations.TrailingZeroCount(levelsBeyond);

        DetourLevel level = BuildDetourLevel(depthLevel);
        for (int sharing = firstSharingLevel; sharing < endOfSharingLevels; sharing++) detourLevels[sharing] = level;
        return level;
    }

    // Detour targets are the clear columns at least a clearance from every blocked column and
    // closed side, or the clearest there are when the passage is narrower than that.
    private DetourLevel BuildDetourLevel(int depthLevel)
    {
        Span<int> distance = stackalloc int[ColumnCount];
        for (int column = 0; column < ColumnCount; column++)
        {
            distance[column] = clearFromDepthLevel[column] <= depthLevel ? FarFromEveryObstruction : 0;
        }

        MeasureDistanceToObstructions(distance);
        int greatestDistance = 0;
        foreach (int columnDistance in distance) greatestDistance = Math.Max(greatestDistance, columnDistance);
        if (greatestDistance == 0) return DetourLevel.NoPassage;

        int targetDistance = Math.Min(DetourMarginColumns, greatestDistance);
        int targetCount = 0;
        foreach (int columnDistance in distance) targetCount += columnDistance >= targetDistance ? 1 : 0;

        byte[] targetColumns = new byte[targetCount];
        targetCount = 0;
        for (int column = 0; column < ColumnCount; column++)
        {
            if (distance[column] >= targetDistance) targetColumns[targetCount++] = (byte)column;
        }

        return new DetourLevel(targetColumns);
    }

    // Two raster passes give each column its exact chessboard distance to the nearest obstruction.
    private void MeasureDistanceToObstructions(Span<int> distance)
    {
        for (int u = 0; u < VoxelsPerBlock; u++)
        {
            for (int v = 0; v < VoxelsPerBlock; v++)
            {
                ref int here = ref distance[u * VoxelsPerBlock + v];
                here = Math.Min(here, 1 + Math.Min(
                    Math.Min(DistanceAt(distance, u - 1, v - 1), DistanceAt(distance, u - 1, v)),
                    Math.Min(DistanceAt(distance, u - 1, v + 1), DistanceAt(distance, u, v - 1))));
            }
        }

        for (int u = HighestVoxel; u >= 0; u--)
        {
            for (int v = HighestVoxel; v >= 0; v--)
            {
                ref int here = ref distance[u * VoxelsPerBlock + v];
                here = Math.Min(here, 1 + Math.Min(
                    Math.Min(DistanceAt(distance, u + 1, v + 1), DistanceAt(distance, u + 1, v)),
                    Math.Min(DistanceAt(distance, u + 1, v - 1), DistanceAt(distance, u, v + 1))));
            }
        }
    }

    private int DistanceAt(Span<int> distance, int u, int v)
    {
        bool isPastLowU = u < 0, isPastHighU = u > HighestVoxel, isPastLowV = v < 0, isPastHighV = v > HighestVoxel;
        if (!isPastLowU && !isPastHighU && !isPastLowV && !isPastHighV) return distance[u * VoxelsPerBlock + v];

        int sidesPast = (isPastLowU ? PastLowU : 0) | (isPastHighU ? PastHighU : 0) | (isPastLowV ? PastLowV : 0)
            | (isPastHighV ? PastHighV : 0);
        return (sidesPast & closedPlaneSides) != 0 ? 0 : FarFromEveryObstruction;
    }

    private static int ClosedSideBit(int openFaces, int axis, int sign, int sideBit)
    {
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            if (Component(axis, normal.X, normal.Y, normal.Z) == sign) return (openFaces & 1 << face) != 0 ? 0 : sideBit;
        }

        return sideBit;
    }

    private static int VoxelIndex(double local, int highest) =>
        Math.Clamp((int)Math.Floor(local * VoxelsPerBlock), 0, highest);

    private static int FirstColumn(double local) =>
        Math.Clamp((int)Math.Floor(local * VoxelsPerBlock), 0, VoxelsPerBlock);

    private static int EndColumn(double local) =>
        Math.Clamp((int)Math.Ceiling(local * VoxelsPerBlock), 0, VoxelsPerBlock);

    private static double ColumnCenter(int column) => (column + 0.5) / VoxelsPerBlock;

    private static double Component(int axis, double x, double y, double z) => axis == 0 ? x : axis == 1 ? y : z;

    private static void SetComponent(int axis, ref double x, ref double y, ref double z, double value)
    {
        if (axis == 0) x = value;
        else if (axis == 1) y = value;
        else z = value;
    }

    private sealed class DetourLevel
    {
        public static readonly DetourLevel NoPassage = new DetourLevel(Array.Empty<byte>());

        private const short NotYetFound = -1;
        private const int NoDetour = -1;

        private readonly byte[] targetColumns;
        private readonly short[] detourByColumn;

        public DetourLevel(byte[] targetColumns)
        {
            this.targetColumns = targetColumns;
            detourByColumn = new short[targetColumns.Length == 0 ? 0 : ColumnCount];
            Array.Fill(detourByColumn, NotYetFound);
        }

        public int DetourFor(int column)
        {
            if (targetColumns.Length == 0) return NoDetour;

            ref short detour = ref detourByColumn[column];
            if (detour == NotYetFound) detour = (short)NearestTarget(column);
            return detour;
        }

        private int NearestTarget(int column)
        {
            int nearest = targetColumns[0];
            int nearestSquaredDistance = int.MaxValue;
            foreach (byte target in targetColumns)
            {
                int acrossU = target / VoxelsPerBlock - column / VoxelsPerBlock;
                int acrossV = target % VoxelsPerBlock - column % VoxelsPerBlock;
                int squaredDistance = acrossU * acrossU + acrossV * acrossV;
                if (squaredDistance >= nearestSquaredDistance) continue;

                nearest = target;
                nearestSquaredDistance = squaredDistance;
            }

            return nearest;
        }
    }
}
