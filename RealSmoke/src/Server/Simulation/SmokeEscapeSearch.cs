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
/// direction aims a few cells along that path rather than at the first face, so smoke turned along
/// a ceiling cuts corners instead of stair-stepping into each of them. A block divided by a voxel wall
/// is searched as one cell per <see cref="SmokeVoxelRegions">region</see>, left only through the faces
/// the region it was entered by reaches. Stepping into a working pump's intake is a way out too,
/// however little it climbs, since the pump carries the smoke on.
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
    private readonly Func<int, int, int, int, bool> entersPumpIntake;
    private readonly Func<int, int, int, int, int> regionsOnFace;
    private readonly int horizontalReach;
    private readonly int climbGoal;
    private readonly int searchSpan;
    private readonly int[] visitedStampByState;
    private readonly sbyte[] firstFaceByState;
    private readonly int[] parentByState;
    private readonly int[] queuedStates;
    private int searchStamp;

    /// <param name="regionsOnFace">the mask of a block's regions reaching one of its faces</param>
    public SmokeEscapeSearch(Func<int, int, int, int, bool> isFaceOpen, Func<int, int, int, int, bool> entersPumpIntake,
        Func<int, int, int, int, int> regionsOnFace, int horizontalReach, int climbGoal)
    {
        this.isFaceOpen = isFaceOpen ?? throw new ArgumentNullException(nameof(isFaceOpen));
        this.entersPumpIntake = entersPumpIntake ?? throw new ArgumentNullException(nameof(entersPumpIntake));
        this.regionsOnFace = regionsOnFace ?? throw new ArgumentNullException(nameof(regionsOnFace));
        if (horizontalReach < 0) throw new ArgumentOutOfRangeException(nameof(horizontalReach));
        if (climbGoal < 1) throw new ArgumentOutOfRangeException(nameof(climbGoal));

        this.horizontalReach = horizontalReach;
        this.climbGoal = climbGoal;
        searchSpan = 2 * horizontalReach + 1;
        int windowStateCount = searchSpan * searchSpan * (climbGoal + 1) * SmokeVoxelRegions.MaximumRegions;
        visitedStampByState = new int[windowStateCount];
        firstFaceByState = new sbyte[windowStateCount];
        parentByState = new int[windowStateCount];
        queuedStates = new int[windowStateCount];
    }

    public SmokeFlow FindFlow(int startX, int startY, int startZ, int buoyancySign, int startRegion = 0)
    {
        if (buoyancySign == 0 || startRegion < 0 || startRegion >= SmokeVoxelRegions.MaximumRegions)
        {
            return SmokeFlow.None;
        }

        int buoyantFace = SmokeCellFaces.AlongBuoyancy(buoyancySign);
        if (IsColumnOpen(startX, startY, startZ, buoyancySign, buoyantFace, startRegion))
        {
            return SmokeFlow.AlongFace(buoyantFace);
        }

        BeginSearch();
        int queueHead = 0;
        int queueTail = 0;
        int startState = EncodeState(EncodeCell(0, 0, 0), startRegion);
        TryQueue(startState, NoFlow, NoParent, ref queueTail);
        while (queueHead < queueTail)
        {
            int state = queuedStates[queueHead++];
            int region = RegionOf(state);
            DecodeCell(CellOf(state), out int offsetX, out int climbed, out int offsetZ);
            int worldX = startX + offsetX;
            int worldY = startY + climbed * buoyancySign;
            int worldZ = startZ + offsetZ;
            int firstFace = firstFaceByState[state];

            if (LeadsIntoPump(worldX, worldY, worldZ, buoyantFace, region))
            {
                return FlowAlongPath(state, offsetX, climbed + 1, offsetZ, firstFace == NoFlow ? buoyantFace : firstFace,
                    startX, startY, startZ, buoyancySign, startRegion);
            }

            if (CanLeave(worldX, worldY, worldZ, buoyantFace, region))
            {
                int faceOut = firstFace == NoFlow ? buoyantFace : firstFace;
                if (climbed + 1 == climbGoal)
                {
                    return FlowAlongPath(state, offsetX, climbed + 1, offsetZ, faceOut, startX, startY, startZ,
                        buoyancySign, startRegion);
                }

                QueueEntered(offsetX, climbed + 1, offsetZ, worldX, worldY + buoyancySign, worldZ,
                    SmokeCellFaces.Opposite(buoyantFace), faceOut, state, ref queueTail);
            }

            foreach (int face in HorizontalFaces)
            {
                Vec3i normal = BlockFacing.ALLFACES[face].Normali;
                int neighborX = offsetX + normal.X;
                int neighborZ = offsetZ + normal.Z;
                if (LeadsIntoPump(worldX, worldY, worldZ, face, region))
                {
                    return FlowAlongPath(state, neighborX, climbed, neighborZ, firstFace == NoFlow ? face : firstFace,
                        startX, startY, startZ, buoyancySign, startRegion);
                }

                if (Math.Abs(neighborX) > horizontalReach || Math.Abs(neighborZ) > horizontalReach) continue;
                if (!CanLeave(worldX, worldY, worldZ, face, region)) continue;

                QueueEntered(neighborX, climbed, neighborZ, worldX + normal.X, worldY, worldZ + normal.Z,
                    SmokeCellFaces.Opposite(face), firstFace == NoFlow ? face : firstFace, state, ref queueTail);
            }
        }

        return SmokeFlow.None;
    }

    private bool IsColumnOpen(int x, int y, int z, int buoyancySign, int buoyantFace, int startRegion)
    {
        int regionsHere = 1 << startRegion;
        for (int climbed = 0; climbed < climbGoal; climbed++)
        {
            int cellY = y + climbed * buoyancySign;
            if (!isFaceOpen(x, cellY, z, buoyantFace) || (regionsOnFace(x, cellY, z, buoyantFace) & regionsHere) == 0)
            {
                return false;
            }

            regionsHere = regionsOnFace(x, cellY + buoyancySign, z, SmokeCellFaces.Opposite(buoyantFace));
        }

        return true;
    }

    private bool CanLeave(int x, int y, int z, int face, int region) =>
        isFaceOpen(x, y, z, face) && (regionsOnFace(x, y, z, face) & 1 << region) != 0;

    private bool LeadsIntoPump(int x, int y, int z, int face, int region) =>
        entersPumpIntake(x, y, z, face) && (regionsOnFace(x, y, z, face) & 1 << region) != 0;

    // A face can reach more than one region of the block beyond it, and each is searched onward.
    private void QueueEntered(int offsetX, int climbed, int offsetZ, int worldX, int worldY, int worldZ, int entryFace,
        int firstFace, int parent, ref int queueTail)
    {
        int cell = EncodeCell(offsetX, climbed, offsetZ);
        int enteredRegions = regionsOnFace(worldX, worldY, worldZ, entryFace);
        for (int region = 0; region < SmokeVoxelRegions.MaximumRegions; region++)
        {
            if ((enteredRegions & 1 << region) != 0) TryQueue(EncodeState(cell, region), firstFace, parent, ref queueTail);
        }
    }

    // The goal lies one cell past the last queued cell, so the path is one step longer than the
    // chain of parents; a path shorter than the lookahead aims at the goal itself. A path that
    // leaves sideways passed over the face overhead for a reason, usually a dead end the search
    // must not lift smoke into, so its direction keeps no buoyant component.
    private SmokeFlow FlowAlongPath(int lastState, int goalX, int goalClimbed, int goalZ, int firstFace,
        int startX, int startY, int startZ, int buoyancySign, int startRegion)
    {
        int stepsToLastCell = 0;
        for (int state = lastState; parentByState[state] != NoParent; state = parentByState[state]) stepsToLastCell++;

        int aimX = goalX, aimClimbed = goalClimbed, aimZ = goalZ;
        if (stepsToLastCell >= FlowLookahead)
        {
            int aimState = lastState;
            for (int step = stepsToLastCell; step > FlowLookahead; step--) aimState = parentByState[aimState];
            DecodeCell(CellOf(aimState), out aimX, out aimClimbed, out aimZ);
        }

        (int X, int Y, int Z, int Region) start = (startX, startY, startZ, startRegion);
        double directionX = OpenComponent(aimX, start, BlockFacing.indexEAST, BlockFacing.indexWEST);
        bool leavesAlongBuoyancy = firstFace == SmokeCellFaces.AlongBuoyancy(buoyancySign);
        double directionY = leavesAlongBuoyancy
            ? OpenComponent(aimClimbed * buoyancySign, start, BlockFacing.indexUP, BlockFacing.indexDOWN)
            : 0;
        double directionZ = OpenComponent(aimZ, start, BlockFacing.indexSOUTH, BlockFacing.indexNORTH);
        double length = Math.Sqrt(directionX * directionX + directionY * directionY + directionZ * directionZ);
        if (!(length > 0)) return SmokeFlow.AlongFace(firstFace);

        return new SmokeFlow(firstFace, (float)(directionX / length), (float)(directionY / length),
            (float)(directionZ / length));
    }

    private double OpenComponent(int offset, (int X, int Y, int Z, int Region) start, int positiveFace, int negativeFace)
    {
        if (offset == 0) return 0;
        return CanLeave(start.X, start.Y, start.Z, offset > 0 ? positiveFace : negativeFace, start.Region) ? offset : 0;
    }

    private void TryQueue(int state, int firstFace, int parent, ref int queueTail)
    {
        if (visitedStampByState[state] == searchStamp) return;

        visitedStampByState[state] = searchStamp;
        firstFaceByState[state] = (sbyte)firstFace;
        parentByState[state] = parent;
        queuedStates[queueTail++] = state;
    }

    private void BeginSearch()
    {
        if (searchStamp == int.MaxValue)
        {
            Array.Clear(visitedStampByState);
            searchStamp = 0;
        }

        searchStamp++;
    }

    private static int EncodeState(int cell, int region) => cell * SmokeVoxelRegions.MaximumRegions + region;

    private static int CellOf(int state) => state / SmokeVoxelRegions.MaximumRegions;

    private static int RegionOf(int state) => state % SmokeVoxelRegions.MaximumRegions;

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
