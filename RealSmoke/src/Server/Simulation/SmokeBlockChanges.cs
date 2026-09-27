using System;
using System.Collections.Generic;
using Vintagestory.API.Config;

namespace RealSmoke.Smoke.Simulation;

public readonly record struct BlockBox(int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ)
{
    public static BlockBox OfBlock(int x, int y, int z) => new BlockBox(x, y, z, x, y, z);

    public static BlockBox OfChunk(int chunkX, int chunkY, int chunkZ) => new BlockBox(
        chunkX * GlobalConstants.ChunkSize, chunkY * GlobalConstants.ChunkSize, chunkZ * GlobalConstants.ChunkSize,
        chunkX * GlobalConstants.ChunkSize + GlobalConstants.ChunkSize - 1, chunkY * GlobalConstants.ChunkSize + GlobalConstants.ChunkSize - 1, chunkZ * GlobalConstants.ChunkSize + GlobalConstants.ChunkSize - 1);

    public static BlockBox OfChunkColumn(int chunkX, int chunkZ) => new BlockBox(
        chunkX * GlobalConstants.ChunkSize, int.MinValue, chunkZ * GlobalConstants.ChunkSize,
        chunkX * GlobalConstants.ChunkSize + GlobalConstants.ChunkSize - 1, int.MaxValue, chunkZ * GlobalConstants.ChunkSize + GlobalConstants.ChunkSize - 1);

    public bool IsSingleBlock => MinX == MaxX && MinY == MaxY && MinZ == MaxZ;

    public long Volume => ((long)MaxX - MinX + 1) * ((long)MaxY - MinY + 1) * ((long)MaxZ - MinZ + 1);

    public BlockBox Grown(int horizontalMargin, int verticalMargin) => new BlockBox(
        MinX - horizontalMargin, MinY - verticalMargin, MinZ - horizontalMargin,
        MaxX + horizontalMargin, MaxY + verticalMargin, MaxZ + horizontalMargin);

    public bool IsNear(int x, int y, int z, int horizontalMargin, int verticalMargin) =>
        IsWithin(x, MinX, MaxX, horizontalMargin) && IsWithin(y, MinY, MaxY, verticalMargin)
        && IsWithin(z, MinZ, MaxZ, horizontalMargin);

    private static bool IsWithin(int value, int min, int max, int margin) =>
        (long)value >= (long)min - margin && (long)value <= (long)max + margin;
}

/// <summary>Block changes of the last cache lifetime, the span in which every cohort is visited once,
/// so each cached record near a change notices it exactly once.</summary>
public sealed class SmokeBlockChanges
{
    private readonly List<(BlockBox Box, long LastStep)> recentChanges = new List<(BlockBox Box, long LastStep)>();
    private readonly Predicate<(BlockBox Box, long LastStep)> isForgotten;
    private long stepIndex;

    public SmokeBlockChanges(int lifetimeSteps = BlockCohortCache<BlockBox>.VisitIntervalSteps)
    {
        if (lifetimeSteps < 1) throw new ArgumentOutOfRangeException(nameof(lifetimeSteps));

        LifetimeSteps = lifetimeSteps;
        isForgotten = IsForgotten;
    }

    public int LifetimeSteps { get; }

    public void BeginStep()
    {
        stepIndex++;
        recentChanges.RemoveAll(isForgotten);
    }

    public void Add(BlockBox box) => recentChanges.Add((box, stepIndex + LifetimeSteps - 1));

    // ponytail: linear scan of a lifetime's changes; bucket them by chunk if block-entity churn makes this list long.
    public bool IsNear(int x, int y, int z, int horizontalMargin, int verticalMargin)
    {
        foreach ((BlockBox box, _) in recentChanges)
        {
            if (box.IsNear(x, y, z, horizontalMargin, verticalMargin)) return true;
        }

        return false;
    }

    private bool IsForgotten((BlockBox Box, long LastStep) change) => change.LastStep < stepIndex;
}
