using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

/// <summary>Which face smoke should leave its block through, and the direction to travel.</summary>
public readonly struct SmokeFlow
{
    public static readonly SmokeFlow None = new SmokeFlow(SmokeEscapeSearch.NoFlow, 0, 0, 0);

    public SmokeFlow(int face, float x, float y, float z)
    {
        Face = face;
        X = x;
        Y = y;
        Z = z;
    }

    public int Face { get; }
    public float X { get; }
    public float Y { get; }
    public float Z { get; }

    public static SmokeFlow AlongFace(int face)
    {
        if (face == SmokeEscapeSearch.NoFlow) return None;

        Vec3i normal = BlockFacing.ALLFACES[face].Normali;
        return new SmokeFlow(face, normal.X, normal.Y, normal.Z);
    }
}

/// <summary>
/// Finds which face buoyant smoke should leave its cell through: the first step of the shortest
/// path that climbs <c>climbGoal</c> cells, moving only sideways or with buoyancy. Requiring a
/// climb rather than one open cell overhead keeps smoke from settling into a shallow recess beside
/// the real way out. Among equally short paths, one that rises first wins, because the buoyant
/// face is always explored first and breadth-first order preserves that at every depth. The flow's
/// direction aims a few cells along that path rather than at the first face, so smoke cuts across a
/// stepped funnel instead of stair-stepping into each of its corners.
/// </summary>
public sealed class SmokeEscapeSearch
{
    public const int NoFlow = -1;
    private const int FlowLookahead = 2;
    private const int NoParent = -1;

    private static readonly int[] HorizontalFaces =
    {
        BlockFacing.indexNORTH, BlockFacing.indexEAST, BlockFacing.indexSOUTH, BlockFacing.indexWEST
    };

    private readonly Func<int, int, int, int, bool> isFaceOpen;
    private readonly int horizontalReach;
    private readonly int climbGoal;
    private readonly int searchSpan;
    private readonly int[] visitedStampByCell;
    private readonly sbyte[] firstFaceByCell;
    private readonly int[] parentByCell;
    private readonly int[] queuedCells;
    private int searchStamp;

    public SmokeEscapeSearch(Func<int, int, int, int, bool> isFaceOpen, int horizontalReach, int climbGoal)
    {
        this.isFaceOpen = isFaceOpen ?? throw new ArgumentNullException(nameof(isFaceOpen));
        if (horizontalReach < 0) throw new ArgumentOutOfRangeException(nameof(horizontalReach));
        if (climbGoal < 1) throw new ArgumentOutOfRangeException(nameof(climbGoal));

        this.horizontalReach = horizontalReach;
        this.climbGoal = climbGoal;
        searchSpan = 2 * horizontalReach + 1;
        int windowCellCount = searchSpan * searchSpan * (climbGoal + 1);
        visitedStampByCell = new int[windowCellCount];
        firstFaceByCell = new sbyte[windowCellCount];
        parentByCell = new int[windowCellCount];
        queuedCells = new int[windowCellCount];
    }

    public SmokeFlow FindFlow(int startX, int startY, int startZ, int buoyancySign)
    {
        if (buoyancySign == 0) return SmokeFlow.None;

        int buoyantFace = SmokeCellFaces.AlongBuoyancy(buoyancySign);
        if (IsColumnOpen(startX, startY, startZ, buoyancySign, buoyantFace)) return SmokeFlow.AlongFace(buoyantFace);

        BeginSearch();
        int queueHead = 0;
        int queueTail = 0;
        int startCell = EncodeCell(0, 0, 0);
        visitedStampByCell[startCell] = searchStamp;
        parentByCell[startCell] = NoParent;
        queuedCells[queueTail++] = startCell;
        while (queueHead < queueTail)
        {
            int cell = queuedCells[queueHead++];
            DecodeCell(cell, out int offsetX, out int climbed, out int offsetZ);
            int worldX = startX + offsetX;
            int worldY = startY + climbed * buoyancySign;
            int worldZ = startZ + offsetZ;
            int firstFace = cell == startCell ? NoFlow : firstFaceByCell[cell];

            if (isFaceOpen(worldX, worldY, worldZ, buoyantFace))
            {
                int faceOut = firstFace == NoFlow ? buoyantFace : firstFace;
                if (climbed + 1 == climbGoal)
                {
                    return FlowAlongPath(cell, offsetX, climbed + 1, offsetZ, faceOut, startX, startY, startZ,
                        buoyancySign);
                }

                TryQueue(offsetX, climbed + 1, offsetZ, faceOut, cell, ref queueTail);
            }

            foreach (int face in HorizontalFaces)
            {
                Vec3i normal = BlockFacing.ALLFACES[face].Normali;
                int neighborX = offsetX + normal.X;
                int neighborZ = offsetZ + normal.Z;
                if (Math.Abs(neighborX) > horizontalReach || Math.Abs(neighborZ) > horizontalReach) continue;
                if (visitedStampByCell[EncodeCell(neighborX, climbed, neighborZ)] == searchStamp) continue;
                if (!isFaceOpen(worldX, worldY, worldZ, face)) continue;
                TryQueue(neighborX, climbed, neighborZ, firstFace == NoFlow ? face : firstFace, cell, ref queueTail);
            }
        }

        return SmokeFlow.None;
    }

    private bool IsColumnOpen(int x, int y, int z, int buoyancySign, int buoyantFace)
    {
        for (int climbed = 0; climbed < climbGoal; climbed++)
        {
            if (!isFaceOpen(x, y + climbed * buoyancySign, z, buoyantFace)) return false;
        }

        return true;
    }

    // The goal lies one cell past the last queued cell, so the path is one step longer than the
    // chain of parents; a path shorter than the lookahead aims at the goal itself. A path that
    // leaves sideways passed over the face overhead for a reason, usually a dead end the search
    // must not lift smoke into, so its direction keeps no buoyant component.
    private SmokeFlow FlowAlongPath(int lastCell, int goalX, int goalClimbed, int goalZ, int firstFace,
        int startX, int startY, int startZ, int buoyancySign)
    {
        int stepsToLastCell = 0;
        for (int cell = lastCell; parentByCell[cell] != NoParent; cell = parentByCell[cell]) stepsToLastCell++;

        int aimX = goalX, aimClimbed = goalClimbed, aimZ = goalZ;
        if (stepsToLastCell >= FlowLookahead)
        {
            int aimCell = lastCell;
            for (int step = stepsToLastCell; step > FlowLookahead; step--) aimCell = parentByCell[aimCell];
            DecodeCell(aimCell, out aimX, out aimClimbed, out aimZ);
        }

        double directionX = OpenComponent(aimX, startX, startY, startZ, BlockFacing.indexEAST, BlockFacing.indexWEST);
        bool leavesAlongBuoyancy = firstFace == SmokeCellFaces.AlongBuoyancy(buoyancySign);
        double directionY = leavesAlongBuoyancy
            ? OpenComponent(aimClimbed * buoyancySign, startX, startY, startZ, BlockFacing.indexUP, BlockFacing.indexDOWN)
            : 0;
        double directionZ = OpenComponent(aimZ, startX, startY, startZ, BlockFacing.indexSOUTH, BlockFacing.indexNORTH);
        double length = Math.Sqrt(directionX * directionX + directionY * directionY + directionZ * directionZ);
        if (!(length > 0)) return SmokeFlow.AlongFace(firstFace);

        return new SmokeFlow(firstFace, (float)(directionX / length), (float)(directionY / length),
            (float)(directionZ / length));
    }

    private double OpenComponent(int offset, int startX, int startY, int startZ, int positiveFace, int negativeFace)
    {
        if (offset == 0) return 0;
        return isFaceOpen(startX, startY, startZ, offset > 0 ? positiveFace : negativeFace) ? offset : 0;
    }

    private void TryQueue(int offsetX, int climbed, int offsetZ, int firstFace, int parent, ref int queueTail)
    {
        int cell = EncodeCell(offsetX, climbed, offsetZ);
        if (visitedStampByCell[cell] == searchStamp) return;

        visitedStampByCell[cell] = searchStamp;
        firstFaceByCell[cell] = (sbyte)firstFace;
        parentByCell[cell] = parent;
        queuedCells[queueTail++] = cell;
    }

    private void BeginSearch()
    {
        if (searchStamp == int.MaxValue)
        {
            Array.Clear(visitedStampByCell);
            searchStamp = 0;
        }

        searchStamp++;
    }

    private int EncodeCell(int offsetX, int climbed, int offsetZ)
    {
        return (climbed * searchSpan + offsetZ + horizontalReach) * searchSpan + offsetX + horizontalReach;
    }

    private void DecodeCell(int cell, out int offsetX, out int climbed, out int offsetZ)
    {
        offsetX = cell % searchSpan - horizontalReach;
        int layerAndRow = cell / searchSpan;
        offsetZ = layerAndRow % searchSpan - horizontalReach;
        climbed = layerAndRow / searchSpan;
    }
}
