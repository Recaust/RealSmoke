using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// An allocation-free port of <c>IBlockAccessor.GetDistanceToRainFall</c>. It keeps the engine's
/// quirks: the distance returned is the Manhattan distance of the first exposed cell in
/// breadth-first order, both widths are exclusive, and a cell is marked visited before its
/// passability is tested, so a cell refused through one face is never retried through another.
/// </summary>
public sealed class RainfallSearch
{
    public const int NotFoundDistance = 99;

    private readonly Func<int, int, int, int, bool> isPassableThroughFace;
    private readonly Func<int, int, int> rainHeightAtColumn;
    private int[] visitedStampByCell = Array.Empty<int>();
    private int[] queuedCells = Array.Empty<int>();
    private int searchStamp;
    private int searchSpan;
    private int horizontalReach;
    private int verticalReach;

    /// <param name="isPassableThroughFace">(x, y, z, BlockFacing index entered through)</param>
    /// <param name="rainHeightAtColumn">(x, z) to the rain-map height of that column</param>
    public RainfallSearch(Func<int, int, int, int, bool> isPassableThroughFace, Func<int, int, int> rainHeightAtColumn)
    {
        this.isPassableThroughFace = isPassableThroughFace ?? throw new ArgumentNullException(nameof(isPassableThroughFace));
        this.rainHeightAtColumn = rainHeightAtColumn ?? throw new ArgumentNullException(nameof(rainHeightAtColumn));
    }

    public int DistanceToRainfall(int startX, int startY, int startZ, int horizontalWidth, int verticalWidth)
    {
        if (rainHeightAtColumn(startX, startZ) <= startY) return 0;
        if (horizontalWidth <= 0 || verticalWidth <= 0) return NotFoundDistance;

        PrepareSearch(horizontalWidth, verticalWidth);
        int queueHead = 0;
        int queueTail = 0;
        queuedCells[queueTail++] = EncodeCell(0, 0, 0);
        while (queueHead < queueTail)
        {
            DecodeCell(queuedCells[queueHead++], out int offsetX, out int offsetY, out int offsetZ);
            for (int faceIndex = 0; faceIndex < BlockFacing.ALLFACES.Length; faceIndex++)
            {
                Vec3i normal = BlockFacing.ALLFACES[faceIndex].Normali;
                int neighbourX = offsetX + normal.X;
                int neighbourY = offsetY + normal.Y;
                int neighbourZ = offsetZ + normal.Z;
                int horizontalDistance = Math.Abs(neighbourX) + Math.Abs(neighbourZ);
                int verticalDistance = Math.Abs(neighbourY);
                if (horizontalDistance >= horizontalWidth || verticalDistance >= verticalWidth) continue;
                if (!TryVisit(EncodeCell(neighbourX, neighbourY, neighbourZ))) continue;

                int worldX = startX + neighbourX;
                int worldY = startY + neighbourY;
                int worldZ = startZ + neighbourZ;
                if (!isPassableThroughFace(worldX, worldY, worldZ, faceIndex)) continue;
                if (rainHeightAtColumn(worldX, worldZ) <= worldY) return horizontalDistance + verticalDistance;
                queuedCells[queueTail++] = EncodeCell(neighbourX, neighbourY, neighbourZ);
            }
        }

        return NotFoundDistance;
    }

    private void PrepareSearch(int horizontalWidth, int verticalWidth)
    {
        horizontalReach = horizontalWidth - 1;
        verticalReach = verticalWidth - 1;
        searchSpan = 2 * horizontalReach + 1;
        int boxCellCount = searchSpan * searchSpan * (2 * verticalReach + 1);
        if (visitedStampByCell.Length < boxCellCount)
        {
            visitedStampByCell = new int[boxCellCount];
            // The start cell is never marked visited, so the engine can queue it a second time.
            queuedCells = new int[boxCellCount + 1];
            searchStamp = 0;
        }

        if (searchStamp == int.MaxValue)
        {
            Array.Clear(visitedStampByCell);
            searchStamp = 0;
        }
        searchStamp++;
    }

    private bool TryVisit(int cell)
    {
        if (visitedStampByCell[cell] == searchStamp) return false;
        visitedStampByCell[cell] = searchStamp;
        return true;
    }

    private int EncodeCell(int offsetX, int offsetY, int offsetZ)
    {
        return ((offsetY + verticalReach) * searchSpan + offsetZ + horizontalReach) * searchSpan + offsetX + horizontalReach;
    }

    private void DecodeCell(int cell, out int offsetX, out int offsetY, out int offsetZ)
    {
        offsetX = cell % searchSpan - horizontalReach;
        int layerAndRow = cell / searchSpan;
        offsetZ = layerAndRow % searchSpan - horizontalReach;
        offsetY = layerAndRow / searchSpan - verticalReach;
    }
}
