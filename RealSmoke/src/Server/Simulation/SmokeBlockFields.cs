using System;
using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Everything a parcel's step needs to know about one block, gathered once per cache lifetime so
/// the step itself is a single lookup: which faces smoke may cross, the voxel boxes close enough
/// to keep clear of (a neighbor's already moved into this block's coordinates), the flow, and
/// which of its voxel columns lead cleanly out through each face.
/// </summary>
public sealed class SmokeBlockField
{
    private readonly Cuboidf[][] neighborBoxesByFace;
    private SmokePassageColumns[] passageColumnsByFace;

    internal SmokeBlockField(int x, int y, int z, SmokeCell cell, int openFaces, Cuboidf[] nearBoxes,
        Cuboidf[][] neighborBoxesByFace)
    {
        this.neighborBoxesByFace = neighborBoxesByFace;
        X = x;
        Y = y;
        Z = z;
        Cell = cell;
        OpenFaces = openFaces;
        NearBoxes = nearBoxes;
    }

    public int X { get; }
    public int Y { get; }
    public int Z { get; }
    public SmokeCell Cell { get; }
    public int OpenFaces { get; }
    public Cuboidf[] NearBoxes { get; }
    public bool NeedsClearance => OpenFaces != SmokeCellFaces.AllFaces || NearBoxes != null;
    internal SmokeFlow? RisingFlow { get; set; }
    internal SmokeFlow? SinkingFlow { get; set; }
    internal SmokeFlow?[] FlowByRegion { get; set; }

    public bool IsOpen(int face) => (OpenFaces & 1 << face) != 0;

    public int RegionAt(double localX, double localY, double localZ) => Cell.Regions?.At(localX, localY, localZ) ?? 0;

    internal Cuboidf[] NeighborBoxes(int face) => neighborBoxesByFace?[face];

    public SmokePassageColumns PassageColumns(int face)
    {
        if (NearBoxes == null) return SmokePassageColumns.AllClear;

        passageColumnsByFace ??= new SmokePassageColumns[SmokeCellFaces.FaceCount];
        return passageColumnsByFace[face] ??= SmokePassageColumns.Build(face, NearBoxes, OpenFaces);
    }
}

/// <summary>
/// The per-block cache of <see cref="SmokeBlockField"/>. A record in use is kept without reading
/// anything until a change is reported within reach of its flow search; it is then rebuilt if its
/// own cells read differently, and otherwise kept with its tables and only its flow found again.
/// </summary>
public sealed class SmokeBlockFields
{
    private readonly Func<int, int, int, SmokeCell> cellAt;
    private readonly SmokeBlockChanges changes;
    private readonly SmokeEscapeSearch escapeSearch;
    private readonly SearchWindowCells searchCells;
    private readonly BlockSliceCache<SmokeBlockField> fields;
    private readonly int horizontalChangeReach;
    private readonly int verticalChangeReach;
    private readonly List<Cuboidf> nearBoxScratch = new List<Cuboidf>();

    public SmokeBlockFields(Func<int, int, int, SmokeCell> cellAt, SmokeBlockChanges changes, int horizontalReach,
        int climbGoal, int phaseOffset = 0)
    {
        this.cellAt = cellAt ?? throw new ArgumentNullException(nameof(cellAt));
        this.changes = changes ?? throw new ArgumentNullException(nameof(changes));
        escapeSearch = new SmokeEscapeSearch(IsFaceOpen, EntersPumpIntake, RegionsOnFace, horizontalReach, climbGoal);
        searchCells = new SearchWindowCells(cellAt, horizontalReach + 1, climbGoal + 1);
        fields = new BlockSliceCache<SmokeBlockField>(KeepUnlessChanged, changes.LifetimeSteps,
            phaseOffset: phaseOffset);
        horizontalChangeReach = horizontalReach + 1;
        verticalChangeReach = climbGoal + 1;
    }

    public void BeginStep() => fields.BeginStep();

    public SmokeBlockField FieldAt(int x, int y, int z)
    {
        if (fields.TryGet(x, y, z, out SmokeBlockField field)) return field;

        field = Build(x, y, z);
        fields.Add(x, y, z, field);
        return field;
    }

    public SmokeFlow FlowOf(SmokeBlockField field, int buoyancySign, int region = 0)
    {
        if (buoyancySign == 0) return SmokeFlow.None;
        if (field.Cell.Regions != null) return FlowOfRegion(field, Math.Sign(buoyancySign), region);
        if (buoyancySign > 0) return field.RisingFlow ??= FindFlow(field, 1);
        return field.SinkingFlow ??= FindFlow(field, -1);
    }

    private SmokeFlow FlowOfRegion(SmokeBlockField field, int buoyancySign, int region)
    {
        if (region < 0 || region >= SmokeVoxelRegions.MaximumRegions) return SmokeFlow.None;

        field.FlowByRegion ??= new SmokeFlow?[2 * SmokeVoxelRegions.MaximumRegions];
        int slot = 2 * region + (buoyancySign > 0 ? 1 : 0);
        return field.FlowByRegion[slot] ??= FindFlow(field, buoyancySign, region);
    }

    private SmokeFlow FindFlow(SmokeBlockField field, int buoyancySign, int region = 0)
    {
        searchCells.BeginSearch(field.X, field.Y, field.Z);
        return escapeSearch.FindFlow(field.X, field.Y, field.Z, buoyancySign, region);
    }

    private SmokeBlockField Build(int x, int y, int z)
    {
        SmokeCell cell = cellAt(x, y, z);
        nearBoxScratch.Clear();
        int openFaces = 0;
        Cuboidf[][] neighborBoxesByFace = null;
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            SmokeCell neighbor = NeighborOf(x, y, z, face);
            if (!SmokeCellFaces.IsOpen(cell.SealedFaces, neighbor.SealedFaces, face)) continue;

            openFaces |= 1 << face;
            if (neighbor.CollisionBoxes == null) continue;

            (neighborBoxesByFace ??= new Cuboidf[SmokeCellFaces.FaceCount][])[face] = neighbor.CollisionBoxes;
            AddBoxesNearSharedFace(neighbor.CollisionBoxes, normal);
        }

        return new SmokeBlockField(x, y, z, cell, openFaces, NearBoxesOf(cell.CollisionBoxes), neighborBoxesByFace);
    }

    // The block's own box array is shared rather than copied whenever nothing needs adding to it.
    private Cuboidf[] NearBoxesOf(Cuboidf[] ownBoxes)
    {
        bool isOwnArrayWhole = ownBoxes == null || Array.IndexOf(ownBoxes, null) < 0;
        if (nearBoxScratch.Count == 0 && isOwnArrayWhole) return ownBoxes;

        if (ownBoxes != null)
        {
            foreach (Cuboidf box in ownBoxes)
            {
                if (box != null) nearBoxScratch.Add(box);
            }
        }

        return nearBoxScratch.Count > 0 ? nearBoxScratch.ToArray() : null;
    }

    private bool KeepUnlessChanged(int x, int y, int z, SmokeBlockField field)
    {
        if (!changes.IsNear(x, y, z, horizontalChangeReach, verticalChangeReach)) return true;
        if (!IsUnchanged(field)) return false;

        field.RisingFlow = null;
        field.SinkingFlow = null;
        field.FlowByRegion = null;
        return true;
    }

    private bool IsUnchanged(SmokeBlockField field)
    {
        SmokeCell cell = cellAt(field.X, field.Y, field.Z);
        if (!cell.ReadsSameAs(field.Cell)) return false;

        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            SmokeCell neighbor = NeighborOf(field.X, field.Y, field.Z, face);
            bool isOpen = SmokeCellFaces.IsOpen(cell.SealedFaces, neighbor.SealedFaces, face);
            if (isOpen != field.IsOpen(face) || isOpen && neighbor.CollisionBoxes != field.NeighborBoxes(face)) return false;
        }

        return true;
    }

    private SmokeCell NeighborOf(int x, int y, int z, int face)
    {
        Vec3i normal = BlockFacing.ALLFACES[face].Normali;
        return cellAt(x + normal.X, y + normal.Y, z + normal.Z);
    }

    private void AddBoxesNearSharedFace(Cuboidf[] neighborBoxes, Vec3i normal)
    {
        if (neighborBoxes == null) return;

        foreach (Cuboidf box in neighborBoxes)
        {
            if (box == null) continue;

            int direction = normal.X + normal.Y + normal.Z;
            double gapToSharedFace = direction > 0 ? AlongNormal(normal, box.X1, box.Y1, box.Z1)
                : 1 - AlongNormal(normal, box.X2, box.Y2, box.Z2);
            if (gapToSharedFace >= SmokeDisplacement.SurfaceClearance) continue;

            nearBoxScratch.Add(new Cuboidf(box.X1 + normal.X, box.Y1 + normal.Y, box.Z1 + normal.Z,
                box.X2 + normal.X, box.Y2 + normal.Y, box.Z2 + normal.Z));
        }
    }

    private int RegionsOnFace(int x, int y, int z, int face) => searchCells.CellAt(x, y, z).RegionsOnFace(face);

    private bool IsFaceOpen(int x, int y, int z, int face)
    {
        Vec3i normal = BlockFacing.ALLFACES[face].Normali;
        return SmokeCellFaces.IsOpen(searchCells.CellAt(x, y, z).SealedFaces,
            searchCells.CellAt(x + normal.X, y + normal.Y, z + normal.Z).SealedFaces, face);
    }

    private bool EntersPumpIntake(int x, int y, int z, int face)
    {
        Vec3i normal = BlockFacing.ALLFACES[face].Normali;
        return SmokeCellFaces.EntersPumpIntake(searchCells.CellAt(x, y, z),
            searchCells.CellAt(x + normal.X, y + normal.Y, z + normal.Z), face);
    }

    private static float AlongNormal(Vec3i normal, float x, float y, float z) =>
        normal.X != 0 ? x : normal.Y != 0 ? y : z;
}

/// <summary>
/// The cells one flow search has read, since it asks after each cell once per face it tries. The
/// window reaches one cell past the search so the neighbors of its edge cells are kept too.
/// </summary>
internal sealed class SearchWindowCells
{
    private readonly Func<int, int, int, SmokeCell> cellAt;
    private readonly int horizontalRadius;
    private readonly int verticalRadius;
    private readonly int horizontalSpan;
    private readonly SmokeCell[] cells;
    private readonly int[] readStamps;
    private int searchStamp;
    private int originX, originY, originZ;

    public SearchWindowCells(Func<int, int, int, SmokeCell> cellAt, int horizontalRadius, int verticalRadius)
    {
        this.cellAt = cellAt;
        this.horizontalRadius = horizontalRadius;
        this.verticalRadius = verticalRadius;
        horizontalSpan = 2 * horizontalRadius + 1;
        int windowSize = horizontalSpan * horizontalSpan * (2 * verticalRadius + 1);
        cells = new SmokeCell[windowSize];
        readStamps = new int[windowSize];
    }

    public void BeginSearch(int x, int y, int z)
    {
        if (searchStamp == int.MaxValue)
        {
            Array.Clear(readStamps);
            searchStamp = 0;
        }

        searchStamp++;
        originX = x;
        originY = y;
        originZ = z;
    }

    public SmokeCell CellAt(int x, int y, int z)
    {
        int offsetX = x - originX, offsetY = y - originY, offsetZ = z - originZ;
        if (Math.Abs(offsetX) > horizontalRadius || Math.Abs(offsetZ) > horizontalRadius
            || Math.Abs(offsetY) > verticalRadius)
        {
            return cellAt(x, y, z);
        }

        int index = ((offsetY + verticalRadius) * horizontalSpan + offsetZ + horizontalRadius) * horizontalSpan
            + offsetX + horizontalRadius;
        if (readStamps[index] == searchStamp) return cells[index];

        cells[index] = cellAt(x, y, z);
        readStamps[index] = searchStamp;
        return cells[index];
    }
}
