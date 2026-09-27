using System.Collections.Generic;
using System.Threading.Tasks;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeCellCacheTest
{
    private const int LifetimeSteps = BlockCohortCache<SmokeCell>.VisitIntervalSteps;
    private const int EvictionDeadlineSteps = BlockCohortCache<SmokeCell>.IdleStepsBeforeEviction + LifetimeSteps;
    private static readonly Cuboidf[] Slab = { new Cuboidf(0, 0, 0, 1, 0.5f, 1) };
    private static readonly SmokeCell OpenDoor =
        new SmokeCell(SmokeCellFaces.SealedBit(BlockFacing.indexEAST), new[] { new Cuboidf(0.875f, 0, 0, 1, 1, 1) }, false);
    private static readonly SmokeCell ClosedDoor =
        new SmokeCell(SmokeCellFaces.SealedBit(BlockFacing.indexSOUTH), new[] { new Cuboidf(0, 0, 0.875f, 1, 1, 1) }, false);

    private sealed class FakeWorld
    {
        private readonly Dictionary<(int X, int Y, int Z), SmokeCell> cells = new Dictionary<(int X, int Y, int Z), SmokeCell>();

        public int CellReads { get; private set; }

        public void Set(int x, int y, int z, SmokeCell cell) => cells[(x, y, z)] = cell;

        public SmokeCell Read(int x, int y, int z)
        {
            CellReads++;
            return cells.TryGetValue((x, y, z), out SmokeCell cell) ? cell : default;
        }
    }

    [Fact]
    public void A_cell_in_use_is_never_read_again_while_nothing_changes()
    {
        FakeWorld world = new FakeWorld();
        SmokeCellCache cache = new SmokeCellCache(world.Read);
        cache.CellAt(1, 2, 3);

        StepWhileReading(cache, 5 * LifetimeSteps, 1, 2, 3);

        Assert.Equal(1, world.CellReads);
    }

    [Fact]
    public void A_reported_block_change_is_read_on_the_next_step_and_recorded()
    {
        FakeWorld world = new FakeWorld();
        SmokeCellCache cache = new SmokeCellCache(world.Read);
        cache.CellAt(1, 2, 3);

        world.Set(1, 2, 3, new SmokeCell(0, Slab, false));
        cache.Report(BlockBox.OfBlock(1, 2, 3));
        cache.BeginStep();

        Assert.Same(Slab, cache.CellAt(1, 2, 3).CollisionBoxes);
        Assert.True(cache.Changes.IsNear(1, 2, 3, 0, 0));
    }

    [Fact]
    public void A_reported_block_that_reads_the_same_is_not_recorded_as_a_change()
    {
        FakeWorld world = new FakeWorld();
        world.Set(1, 2, 3, new SmokeCell(0, Slab, false));
        SmokeCellCache cache = new SmokeCellCache(world.Read);
        cache.CellAt(1, 2, 3);

        cache.Report(BlockBox.OfBlock(1, 2, 3));
        cache.Report(BlockBox.OfBlock(1, 2, 3));
        cache.BeginStep();

        Assert.False(cache.Changes.IsNear(1, 2, 3, 0, 0));
        Assert.Equal(2, world.CellReads);
    }

    [Fact]
    public void A_reported_block_not_in_the_cache_is_recorded_as_a_change()
    {
        SmokeCellCache cache = new SmokeCellCache(new FakeWorld().Read);

        cache.Report(BlockBox.OfBlock(1, 2, 3));
        cache.BeginStep();

        Assert.True(cache.Changes.IsNear(1, 2, 3, 0, 0));
    }

    [Fact]
    public void A_door_closing_is_read_again_in_its_upper_half_though_only_its_lower_half_reports_it()
    {
        FakeWorld world = new FakeWorld();
        world.Set(0, 0, 0, OpenDoor);
        world.Set(0, 1, 0, OpenDoor);
        SmokeCellCache cache = new SmokeCellCache(world.Read);
        cache.CellAt(0, 0, 0);
        cache.CellAt(0, 1, 0);

        world.Set(0, 0, 0, ClosedDoor);
        world.Set(0, 1, 0, ClosedDoor);
        cache.Report(BlockBox.OfBlock(0, 0, 0));
        cache.BeginStep();

        Assert.Equal(ClosedDoor.SealedFaces, cache.CellAt(0, 1, 0).SealedFaces);
        Assert.True(cache.Changes.IsNear(0, 1, 0, 0, 0));
    }

    [Fact]
    public void A_reported_block_not_in_the_cache_still_drops_the_cached_parts_around_it()
    {
        FakeWorld world = new FakeWorld();
        world.Set(0, 1, 0, OpenDoor);
        SmokeCellCache cache = new SmokeCellCache(world.Read);
        cache.CellAt(0, 1, 0);

        world.Set(0, 1, 0, ClosedDoor);
        cache.Report(BlockBox.OfBlock(0, 0, 0));
        cache.BeginStep();

        Assert.Equal(ClosedDoor.SealedFaces, cache.CellAt(0, 1, 0).SealedFaces);
    }

    [Fact]
    public void A_block_change_leaves_readings_well_away_from_it_alone()
    {
        FakeWorld world = new FakeWorld();
        world.Set(0, 0, 0, OpenDoor);
        SmokeCellCache cache = new SmokeCellCache(world.Read);
        cache.CellAt(0, 0, 0);
        cache.CellAt(10, 0, 0);
        int readsBefore = world.CellReads;

        world.Set(0, 0, 0, ClosedDoor);
        cache.Report(BlockBox.OfBlock(0, 0, 0));
        cache.BeginStep();
        cache.CellAt(10, 0, 0);

        Assert.Equal(readsBefore + 1, world.CellReads);
    }

    [Fact]
    public void A_reported_chunk_drops_every_cell_inside_it()
    {
        FakeWorld world = new FakeWorld();
        SmokeCellCache cache = new SmokeCellCache(world.Read);
        cache.CellAt(0, 0, 0);
        cache.CellAt(31, 31, 31);
        cache.CellAt(32, 0, 0);

        world.Set(0, 0, 0, SmokeCell.Unloaded);
        cache.Report(BlockBox.OfChunk(0, 0, 0));
        cache.BeginStep();

        Assert.Equal(SmokeCell.Unloaded.SealedFaces, cache.CellAt(0, 0, 0).SealedFaces);
        Assert.True(cache.Changes.IsNear(31, 31, 31, 0, 0));
        Assert.False(cache.Changes.IsNear(32, 0, 0, 0, 0));
    }

    [Fact]
    public void Reports_from_other_threads_all_arrive()
    {
        SmokeCellCache cache = new SmokeCellCache(new FakeWorld().Read);

        Parallel.For(0, 64, x => cache.Report(BlockBox.OfBlock(x * 10, 0, 0)));
        cache.BeginStep();

        for (int x = 0; x < 64; x++) Assert.True(cache.Changes.IsNear(x * 10, 0, 0, 0, 0));
    }

    [Fact]
    public void A_cell_no_longer_read_is_evicted()
    {
        SmokeCellCache cache = new SmokeCellCache(new FakeWorld().Read);
        cache.CellAt(1, 2, 3);

        for (int step = 0; step < EvictionDeadlineSteps; step++) cache.BeginStep();

        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void Cells_and_their_changes_share_the_lifetime_the_cache_was_given()
    {
        const int longLifetimeSteps = 3 * LifetimeSteps;
        SmokeCellCache cache = new SmokeCellCache(new FakeWorld().Read, longLifetimeSteps);
        cache.CellAt(1, 2, 3);

        for (int step = 0; step < longLifetimeSteps; step++) cache.BeginStep();

        Assert.Equal(1, cache.Count);
        Assert.Equal(longLifetimeSteps, cache.Changes.LifetimeSteps);
    }

    private static void StepWhileReading(SmokeCellCache cache, int steps, int x, int y, int z)
    {
        for (int step = 0; step < steps; step++)
        {
            cache.BeginStep();
            cache.CellAt(x, y, z);
        }
    }
}
