using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class BlockSliceCacheTest
{
    private const int VisitSteps = BlockSliceCache<string>.VisitIntervalSteps;
    private const int IdleSteps = 5 * VisitSteps / 2;

    [Fact]
    public void Offset_caches_visit_the_same_block_on_different_steps()
    {
        int firstVisits = 0;
        int secondVisits = 0;
        BlockSliceCache<string> first = new BlockSliceCache<string>(
            (x, y, z, value) => { firstVisits++; return true; }, visitIntervalSteps: VisitSteps);
        BlockSliceCache<string> second = new BlockSliceCache<string>(
            (x, y, z, value) => { secondVisits++; return true; }, visitIntervalSteps: VisitSteps, phaseOffset: 1);
        first.Add(3, 4, 5, "first");
        second.Add(3, 4, 5, "second");

        for (int step = 0; step < VisitSteps; step++)
        {
            int priorFirstVisits = firstVisits;
            int priorSecondVisits = secondVisits;
            first.BeginStep();
            second.BeginStep();
            Assert.False(firstVisits > priorFirstVisits && secondVisits > priorSecondVisits);
        }

        Assert.Equal(1, firstVisits);
        Assert.Equal(1, secondVisits);
    }

    [Fact]
    public void A_value_in_use_is_kept_through_many_visits()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>();
        cache.Add(3, 4, 5, "kept");

        StepWhileReading(cache, 5 * VisitSteps, 3, 4, 5);

        Assert.True(cache.TryGet(3, 4, 5, out string value));
        Assert.Equal("kept", value);
    }

    [Fact]
    public void A_value_no_longer_read_is_kept_for_its_idle_steps()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>(idleStepsBeforeEviction: IdleSteps);
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < IdleSteps; step++) cache.BeginStep();

        Assert.True(cache.TryPeek(3, 4, 5, out _));
    }

    [Fact]
    public void A_value_no_longer_read_is_evicted_by_the_first_visit_after_its_idle_steps()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>(idleStepsBeforeEviction: IdleSteps);
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < IdleSteps + VisitSteps; step++) cache.BeginStep();

        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void A_read_restarts_the_idle_steps()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>(idleStepsBeforeEviction: IdleSteps);
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < IdleSteps; step++) cache.BeginStep();
        cache.TryGet(3, 4, 5, out _);
        for (int step = 0; step < IdleSteps; step++) cache.BeginStep();

        Assert.True(cache.TryPeek(3, 4, 5, out _));
    }

    [Fact]
    public void An_idle_value_is_still_checked_by_its_owner_at_every_visit()
    {
        bool isStale = false;
        BlockSliceCache<string> cache = new BlockSliceCache<string>(
            (x, y, z, value) => !isStale, idleStepsBeforeEviction: IdleSteps);
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < VisitSteps; step++) cache.BeginStep();
        isStale = true;
        for (int step = 0; step < VisitSteps; step++) cache.BeginStep();

        Assert.False(cache.TryPeek(3, 4, 5, out _));
    }

    [Fact]
    public void An_idle_value_is_evicted_after_its_idle_steps_however_long_the_visit_interval()
    {
        const int longIntervalSteps = 3 * VisitSteps;
        BlockSliceCache<string> cache = new BlockSliceCache<string>(
            visitIntervalSteps: longIntervalSteps, idleStepsBeforeEviction: IdleSteps);
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < IdleSteps; step++) cache.BeginStep();
        Assert.True(cache.TryPeek(3, 4, 5, out _));

        for (int step = 0; step < longIntervalSteps; step++) cache.BeginStep();
        Assert.Equal(0, cache.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_visit_interval_shorter_than_one_step_is_rejected(int visitIntervalSteps)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new BlockSliceCache<string>(visitIntervalSteps: visitIntervalSteps));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Fewer_than_one_idle_step_is_rejected(int idleSteps)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new BlockSliceCache<string>(idleStepsBeforeEviction: idleSteps));
    }

    [Fact]
    public void Peeking_does_not_keep_a_value_alive()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>(idleStepsBeforeEviction: IdleSteps);
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < IdleSteps + VisitSteps; step++)
        {
            cache.BeginStep();
            cache.TryPeek(3, 4, 5, out _);
        }

        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void An_owner_that_refuses_to_keep_a_value_has_it_dropped_once_per_visit_even_in_use()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>((x, y, z, value) => false);
        cache.Add(3, 4, 5, "expiring");

        int missCount = 0;
        for (int step = 0; step < 3 * VisitSteps; step++)
        {
            cache.BeginStep();
            if (cache.TryGet(3, 4, 5, out _)) continue;

            missCount++;
            cache.Add(3, 4, 5, "expiring");
        }

        Assert.Equal(3, missCount);
    }

    [Fact]
    public void A_removed_value_added_again_is_kept_like_any_other()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>();
        cache.Add(3, 4, 5, "first");
        cache.Remove(3, 4, 5);
        cache.Add(3, 4, 5, "second");

        StepWhileReading(cache, 3 * VisitSteps, 3, 4, 5);

        Assert.True(cache.TryGet(3, 4, 5, out string value));
        Assert.Equal("second", value);
    }

    [Fact]
    public void A_value_removed_and_added_again_before_its_slice_is_visited_is_evicted_once_when_idle()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>(idleStepsBeforeEviction: IdleSteps);
        cache.Add(3, 4, 5, "first");
        cache.Remove(3, 4, 5);
        cache.Add(3, 4, 5, "second");
        cache.Add(6, 4, 5, "neighbor");

        for (int step = 0; step < IdleSteps + VisitSteps; step++) cache.BeginStep();

        Assert.Equal(0, cache.Count);
        cache.Add(3, 4, 5, "third");
        Assert.True(cache.TryPeek(3, 4, 5, out string value));
        Assert.Equal("third", value);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(-1, -1, -1)]
    [InlineData(512000, 4000, 512000)]
    [InlineData(-512000, 0, -512000)]
    public void Every_neighbor_of_a_block_has_a_key_of_its_own(int x, int y, int z)
    {
        HashSet<long> keys = new HashSet<long>();
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
        for (int dz = -1; dz <= 1; dz++)
        {
            Assert.True(keys.Add(BlockKey.Of(x + dx, y + dy, z + dz)));
        }

        Assert.Equal(BlockKey.Of(x, y, z), BlockKey.Of(x, y, z));
    }

    [Fact]
    public void Removing_a_box_drops_exactly_the_values_inside_it()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>();
        cache.Add(0, 0, 0, "inside");
        cache.Add(31, 31, 31, "inside");
        cache.Add(32, 0, 0, "outside");
        cache.Add(-1, 0, 0, "outside");

        cache.RemoveWithin(BlockBox.OfChunk(0, 0, 0));

        Assert.False(cache.TryPeek(0, 0, 0, out _));
        Assert.False(cache.TryPeek(31, 31, 31, out _));
        Assert.True(cache.TryPeek(32, 0, 0, out _));
        Assert.True(cache.TryPeek(-1, 0, 0, out _));
    }

    [Fact]
    public void Removing_a_box_smaller_than_the_cache_drops_exactly_the_values_inside_it()
    {
        const int cachedRowLength = 100;
        BlockSliceCache<string> cache = new BlockSliceCache<string>();
        for (int x = 0; x < cachedRowLength; x++) cache.Add(x, 0, 0, "value");

        cache.RemoveWithin(new BlockBox(10, -1, -1, 12, 1, 1));

        for (int x = 0; x < cachedRowLength; x++) Assert.Equal(x < 10 || x > 12, cache.TryPeek(x, 0, 0, out _));
    }

    [Fact]
    public void Keeping_values_in_use_allocates_nothing()
    {
        BlockSliceCache<string> cache = new BlockSliceCache<string>();
        for (int x = 0; x < 20; x++) cache.Add(x, 0, 0, "kept");
        StepWhileReadingRow(cache, VisitSteps);

        long before = GC.GetAllocatedBytesForCurrentThread();
        StepWhileReadingRow(cache, 2 * VisitSteps);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void StepWhileReading(BlockSliceCache<string> cache, int steps, int x, int y, int z)
    {
        for (int step = 0; step < steps; step++)
        {
            cache.BeginStep();
            cache.TryGet(x, y, z, out _);
        }
    }

    private static void StepWhileReadingRow(BlockSliceCache<string> cache, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            cache.BeginStep();
            for (int x = 0; x < 20; x++) cache.TryGet(x, 0, 0, out _);
        }
    }
}
