using System;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class BlockCohortCacheTest
{
    private const int LifetimeSteps = BlockCohortCache<string>.LifetimeSteps;

    [Fact]
    public void A_value_in_use_is_kept_through_many_lifetimes()
    {
        BlockCohortCache<string> cache = new BlockCohortCache<string>();
        cache.Add(3, 4, 5, "kept");

        StepWhileReading(cache, 5 * LifetimeSteps, 3, 4, 5);

        Assert.True(cache.TryGet(3, 4, 5, out string value));
        Assert.Equal("kept", value);
    }

    [Fact]
    public void A_value_no_longer_read_is_evicted_within_two_lifetimes()
    {
        BlockCohortCache<string> cache = new BlockCohortCache<string>();
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < 2 * LifetimeSteps; step++) cache.BeginStep();

        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void Peeking_does_not_keep_a_value_alive()
    {
        BlockCohortCache<string> cache = new BlockCohortCache<string>();
        cache.Add(3, 4, 5, "idle");

        for (int step = 0; step < 2 * LifetimeSteps; step++)
        {
            cache.BeginStep();
            cache.TryPeek(3, 4, 5, out _);
        }

        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void An_owner_that_refuses_to_keep_a_value_has_it_dropped_once_per_lifetime_even_in_use()
    {
        BlockCohortCache<string> cache = new BlockCohortCache<string>((x, y, z, value) => false);
        cache.Add(3, 4, 5, "expiring");

        int missCount = 0;
        for (int step = 0; step < 3 * LifetimeSteps; step++)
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
        BlockCohortCache<string> cache = new BlockCohortCache<string>();
        cache.Add(3, 4, 5, "first");
        cache.Remove(3, 4, 5);
        cache.Add(3, 4, 5, "second");

        StepWhileReading(cache, 3 * LifetimeSteps, 3, 4, 5);

        Assert.True(cache.TryGet(3, 4, 5, out string value));
        Assert.Equal("second", value);
    }

    [Fact]
    public void Removing_a_box_drops_exactly_the_values_inside_it()
    {
        BlockCohortCache<string> cache = new BlockCohortCache<string>();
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
        BlockCohortCache<string> cache = new BlockCohortCache<string>();
        for (int x = 0; x < cachedRowLength; x++) cache.Add(x, 0, 0, "value");

        cache.RemoveWithin(new BlockBox(10, -1, -1, 12, 1, 1));

        for (int x = 0; x < cachedRowLength; x++) Assert.Equal(x < 10 || x > 12, cache.TryPeek(x, 0, 0, out _));
    }

    [Fact]
    public void Keeping_values_in_use_allocates_nothing()
    {
        BlockCohortCache<string> cache = new BlockCohortCache<string>();
        for (int x = 0; x < 20; x++) cache.Add(x, 0, 0, "kept");
        StepWhileReadingRow(cache, LifetimeSteps);

        long before = GC.GetAllocatedBytesForCurrentThread();
        StepWhileReadingRow(cache, 2 * LifetimeSteps);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void StepWhileReading(BlockCohortCache<string> cache, int steps, int x, int y, int z)
    {
        for (int step = 0; step < steps; step++)
        {
            cache.BeginStep();
            cache.TryGet(x, y, z, out _);
        }
    }

    private static void StepWhileReadingRow(BlockCohortCache<string> cache, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            cache.BeginStep();
            for (int x = 0; x < 20; x++) cache.TryGet(x, 0, 0, out _);
        }
    }
}
