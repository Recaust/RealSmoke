using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Block reads that skip the engine's per-chunk lock, which other server threads hold to read,
/// pack or save. Each chunk's first read in a step unpacks it through the lock and marks it used.
/// Reads use Data because MaybeBlocks can remain an air sentinel even after unpacking. Packed blocks are
/// freed only on the main thread, where the step runs, after the chunk goes unused for seconds.
/// </summary>
public sealed class SmokeChunkReads
{
    private const int ChunkSize = GlobalConstants.ChunkSize;
    private const int ChunkMask = ChunkSize - 1;

    private readonly IBlockAccessor blockLookup;
    private readonly ChunkPreparation<IWorldChunk> preparation;

    public SmokeChunkReads(IWorldAccessor world)
    {
        if (world == null) throw new ArgumentNullException(nameof(world));

        blockLookup = world.GetLockFreeBlockAccessor();
        preparation = new ChunkPreparation<IWorldChunk>(blockLookup.GetChunk, UnpackForReading);
    }

    public void BeginStep() => preparation.BeginStep();

    public IWorldChunk PrepareChunkAt(int x, int y, int z) => preparation.ChunkAt(x, y, z);

    public Block GetBlock(IWorldChunk preparedChunk, BlockPos position, int layer = BlockLayersAccess.Default) =>
        blockLookup.GetBlock(BlockIdAt(preparedChunk, position, layer));

    internal static int BlockIdAt(IWorldChunk preparedChunk, BlockPos position, int layer)
    {
        int blockIndex = ((position.Y & ChunkMask) * ChunkSize + (position.Z & ChunkMask)) * ChunkSize
            + (position.X & ChunkMask);
        return preparedChunk?.Data?.GetBlockId(blockIndex, layer) ?? 0;
    }

    private static void UnpackForReading(IWorldChunk chunk) => chunk.Unpack_ReadOnly();
}

public sealed class ChunkPreparation<TChunk> where TChunk : class
{
    private const int ChunkSizeBits = 5;

    private readonly System.Func<int, int, int, TChunk> chunkAt;
    private readonly Action<TChunk> prepare;
    private readonly Dictionary<long, TChunk> preparedByChunkKey = new Dictionary<long, TChunk>();

    public ChunkPreparation(System.Func<int, int, int, TChunk> chunkAtChunkCoordinates, Action<TChunk> prepare)
    {
        chunkAt = chunkAtChunkCoordinates ?? throw new ArgumentNullException(nameof(chunkAtChunkCoordinates));
        this.prepare = prepare ?? throw new ArgumentNullException(nameof(prepare));
    }

    public void BeginStep() => preparedByChunkKey.Clear();

    public TChunk ChunkAt(int x, int y, int z)
    {
        int chunkX = x >> ChunkSizeBits, chunkY = y >> ChunkSizeBits, chunkZ = z >> ChunkSizeBits;
        TChunk chunk = chunkAt(chunkX, chunkY, chunkZ);
        if (chunk == null) return null;

        ref TChunk prepared = ref CollectionsMarshal.GetValueRefOrAddDefault(
            preparedByChunkKey, BlockKey.Of(chunkX, chunkY, chunkZ), out _);
        if (!ReferenceEquals(prepared, chunk))
        {
            prepare(chunk);
            prepared = chunk;
        }

        return chunk;
    }
}
