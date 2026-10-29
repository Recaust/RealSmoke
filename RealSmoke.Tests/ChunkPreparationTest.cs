using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.Common;
using Vintagestory.Server;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class ChunkPreparationTest
{
    [Fact]
    public void Prepared_reads_use_real_blocks_when_the_engine_keeps_the_air_sentinel()
    {
        ServerChunk chunk = CreateChunkWithBlock(out BlockPos position, out int blockId);
        chunk.Unpack_ReadOnly();
        Assert.IsType<NoChunkData>(chunk.MaybeBlocks);

        Assert.Equal(blockId, SmokeChunkReads.BlockIdAt(chunk, position, BlockLayersAccess.MostSolid));
        Assert.Equal(blockId, SmokeChunkReads.BlockIdAt(chunk, position, BlockLayersAccess.Default));
        Assert.Equal(0, SmokeChunkReads.BlockIdAt(chunk, position, BlockLayersAccess.Fluid));
        Assert.Equal(0, SmokeChunkReads.BlockIdAt(chunk, position.AddCopy(1, 0, 0), BlockLayersAccess.MostSolid));
    }

    [Fact]
    public void Missing_chunk_data_reads_as_air()
    {
        BlockPos position = new BlockPos(0);
        Assert.Equal(0, SmokeChunkReads.BlockIdAt(null, position, BlockLayersAccess.MostSolid));
    }

    [Fact]
    public void Reading_real_chunk_data_allocates_nothing()
    {
        ServerChunk chunk = CreateChunkWithBlock(out BlockPos position, out int blockId);
        SmokeChunkReads.BlockIdAt(chunk, position, BlockLayersAccess.MostSolid);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        int actual = SmokeChunkReads.BlockIdAt(chunk, position, BlockLayersAccess.MostSolid);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(blockId, actual);
        Assert.Equal(0, allocated);
    }

    private sealed class FakeChunks
    {
        public readonly Dictionary<(int X, int Y, int Z), object> Loaded = new Dictionary<(int X, int Y, int Z), object>();
        public readonly List<object> Prepared = new List<object>();

        public ChunkPreparation<object> CreatePreparation() => new ChunkPreparation<object>(
            (chunkX, chunkY, chunkZ) => Loaded.TryGetValue((chunkX, chunkY, chunkZ), out object chunk) ? chunk : null,
            Prepared.Add);
    }

    [Fact]
    public void A_chunk_is_prepared_once_per_step_however_many_of_its_blocks_are_read()
    {
        FakeChunks world = new FakeChunks();
        object chunk = world.Loaded[(0, 2, 0)] = new object();
        ChunkPreparation<object> preparation = world.CreatePreparation();

        preparation.BeginStep();
        for (int x = 0; x < 32; x++) Assert.Same(chunk, preparation.ChunkAt(x, 64 + x, 31 - x));

        Assert.Equal(new[] { chunk }, world.Prepared);
    }

    [Fact]
    public void Each_step_prepares_a_chunk_again()
    {
        FakeChunks world = new FakeChunks();
        object chunk = world.Loaded[(1, 0, 1)] = new object();
        ChunkPreparation<object> preparation = world.CreatePreparation();

        for (int step = 0; step < 3; step++)
        {
            preparation.BeginStep();
            preparation.ChunkAt(40, 5, 40);
            preparation.ChunkAt(41, 5, 40);
        }

        Assert.Equal(3, world.Prepared.Count);
    }

    [Fact]
    public void Blocks_either_side_of_a_chunk_border_belong_to_different_chunks()
    {
        FakeChunks world = new FakeChunks();
        object west = world.Loaded[(0, 0, 0)] = new object();
        object east = world.Loaded[(1, 0, 0)] = new object();
        ChunkPreparation<object> preparation = world.CreatePreparation();
        preparation.BeginStep();

        Assert.Same(west, preparation.ChunkAt(31, 0, 0));
        Assert.Same(east, preparation.ChunkAt(32, 0, 0));
        Assert.Equal(new[] { west, east }, world.Prepared);
    }

    [Fact]
    public void A_chunk_reloaded_within_a_step_is_prepared_again()
    {
        FakeChunks world = new FakeChunks();
        world.Loaded[(0, 0, 0)] = new object();
        ChunkPreparation<object> preparation = world.CreatePreparation();
        preparation.BeginStep();
        preparation.ChunkAt(1, 1, 1);

        object reloaded = world.Loaded[(0, 0, 0)] = new object();
        preparation.ChunkAt(1, 1, 1);

        Assert.Same(reloaded, world.Prepared[^1]);
        Assert.Equal(2, world.Prepared.Count);
    }

    [Fact]
    public void A_chunk_that_loads_after_it_was_missing_is_still_prepared_within_the_step()
    {
        FakeChunks world = new FakeChunks();
        ChunkPreparation<object> preparation = world.CreatePreparation();
        preparation.BeginStep();

        Assert.Null(preparation.ChunkAt(1, 1, 1));
        object loaded = world.Loaded[(0, 0, 0)] = new object();

        Assert.Same(loaded, preparation.ChunkAt(1, 1, 1));
        Assert.Equal(new[] { loaded }, world.Prepared);
    }

    [Fact]
    public void Reading_prepared_chunks_allocates_nothing()
    {
        FakeChunks world = new FakeChunks();
        world.Loaded[(0, 0, 0)] = new object();
        ChunkPreparation<object> preparation = world.CreatePreparation();
        preparation.BeginStep();
        preparation.ChunkAt(1, 1, 1);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        preparation.BeginStep();
        preparation.ChunkAt(1, 1, 1);
        preparation.ChunkAt(2, 2, 2);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static ServerChunk CreateChunkWithBlock(out BlockPos position, out int blockId)
    {
        const int chunkSize = 32;
        const int localX = 7, localY = 13, localZ = 21;
        ServerChunk chunk = ServerChunk.CreateNew(new ChunkDataPool(chunkSize, null));
        position = new BlockPos(localX + chunkSize, localY + chunkSize * 2, localZ + chunkSize * 3, 0);
        blockId = 42;
        chunk.Data[(localY * chunkSize + localZ) * chunkSize + localX] = blockId;
        return chunk;
    }
}
