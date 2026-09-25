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
    private SmokePassageColumns[] passageColumnsByFace;

    internal SmokeBlockField(int x, int y, int z, SmokeCell cell, int openFaces, Cuboidf[] nearBoxes)
    {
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

    public bool IsOpen(int face) => (OpenFaces & 1 << face) != 0;

    public SmokePassageColumns PassageColumns(int face)
    {
        if (NearBoxes == null) return SmokePassageColumns.AllClear;

        passageColumnsByFace ??= new SmokePassageColumns[SmokeCellFaces.FaceCount];
        return passageColumnsByFace[face] ??= SmokePassageColumns.Build(face, NearBoxes, OpenFaces);
    }
}

/// <summary>
/// The per-block cache of <see cref="SmokeBlockField"/>. A record is built from cached cell
/// readings, which expire on their own cohorts, so a block placed beside smoke can take up to two
/// cache lifetimes to be seen; that is the price of not reading the engine again per record.
/// </summary>
public sealed class SmokeBlockFields
{
    private readonly Func<int, int, int, SmokeCell> cellAt;
    private readonly SmokeEscapeSearch escapeSearch;
    private readonly BlockCohortCache<SmokeBlockField> fields = new BlockCohortCache<SmokeBlockField>();
    private readonly List<Cuboidf> nearBoxScratch = new List<Cuboidf>();

    public SmokeBlockFields(Func<int, int, int, SmokeCell> cellAt, int horizontalReach, int climbGoal)
    {
        this.cellAt = cellAt ?? throw new ArgumentNullException(nameof(cellAt));
        escapeSearch = new SmokeEscapeSearch(IsFaceOpen, horizontalReach, climbGoal);
    }

    public void BeginStep() => fields.BeginStep();

    public SmokeBlockField FieldAt(int x, int y, int z)
    {
        if (fields.TryGet(x, y, z, out SmokeBlockField field)) return field;

        field = Build(x, y, z);
        fields.Add(x, y, z, field);
        return field;
    }

    public SmokeFlow FlowOf(SmokeBlockField field, int buoyancySign)
    {
        if (buoyancySign == 0) return SmokeFlow.None;
        if (buoyancySign > 0) return field.RisingFlow ??= escapeSearch.FindFlow(field.X, field.Y, field.Z, 1);
        return field.SinkingFlow ??= escapeSearch.FindFlow(field.X, field.Y, field.Z, -1);
    }

    private SmokeBlockField Build(int x, int y, int z)
    {
        SmokeCell cell = cellAt(x, y, z);
        nearBoxScratch.Clear();
        if (cell.CollisionBoxes != null)
        {
            foreach (Cuboidf box in cell.CollisionBoxes)
            {
                if (box != null) nearBoxScratch.Add(box);
            }
        }

        int openFaces = 0;
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            SmokeCell neighbor = cellAt(x + normal.X, y + normal.Y, z + normal.Z);
            if (!SmokeCellFaces.IsOpen(cell.SealedFaces, neighbor.SealedFaces, face)) continue;

            openFaces |= 1 << face;
            AddBoxesNearSharedFace(neighbor.CollisionBoxes, normal);
        }

        Cuboidf[] nearBoxes = nearBoxScratch.Count > 0 ? nearBoxScratch.ToArray() : null;
        return new SmokeBlockField(x, y, z, cell, openFaces, nearBoxes);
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

    private bool IsFaceOpen(int x, int y, int z, int face)
    {
        Vec3i normal = BlockFacing.ALLFACES[face].Normali;
        return SmokeCellFaces.IsOpen(cellAt(x, y, z).SealedFaces,
            cellAt(x + normal.X, y + normal.Y, z + normal.Z).SealedFaces, face);
    }

    private static float AlongNormal(Vec3i normal, float x, float y, float z) =>
        normal.X != 0 ? x : normal.Y != 0 ? y : z;
}
