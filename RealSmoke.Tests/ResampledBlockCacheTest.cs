using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class ResampledBlockCacheTest
{
    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    public void A_block_in_use_is_resampled_exactly_once_per_lifetime(int lifetimeSteps)
    {
        int samples = 0;
        ResampledBlockCache<int> cache = new ResampledBlockCache<int>((x, y, z) => ++samples, lifetimeSteps);
        List<int> resampleSteps = new List<int>();

        for (int step = 0; step < 4 * lifetimeSteps; step++)
        {
            int samplesBefore = samples;
            cache.BeginStep();
            cache.Sample(7, 64, -3);
            if (samples > samplesBefore) resampleSteps.Add(step);
        }

        Assert.Equal(0, resampleSteps[0]);
        Assert.InRange(resampleSteps[1], 1, lifetimeSteps);
        for (int i = 2; i < resampleSteps.Count; i++) Assert.Equal(lifetimeSteps, resampleSteps[i] - resampleSteps[i - 1]);
    }

    [Fact]
    public void A_block_is_sampled_once_within_a_step()
    {
        int samples = 0;
        ResampledBlockCache<int> cache = new ResampledBlockCache<int>((x, y, z) => ++samples, lifetimeSteps: 30);

        cache.BeginStep();
        cache.Sample(1, 2, 3);
        int reused = cache.Sample(1, 2, 3);

        Assert.Equal(1, reused);
        Assert.Equal(1, cache.Hits);
        Assert.Equal(1, cache.Misses);
    }
}
