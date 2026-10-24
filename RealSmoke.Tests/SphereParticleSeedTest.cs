using System.Collections.Generic;
using RealSmoke;

namespace RealSmoke.Tests;

public class SphereParticleSeedTest
{
    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    [InlineData(1_000_003L)]
    [InlineData(long.MaxValue)]
    [InlineData(-7L)]
    public void A_seed_always_lands_inside_the_range_the_shader_indexes_its_noise_field_with(long ordinal)
    {
        float seed = SphereParticleMotion.NoiseSeedFor(ordinal);

        Assert.True(seed >= 0f && seed < 1f, $"seed {seed} would leave the noise field");
    }

    [Fact]
    public void Spheres_spawned_one_after_another_never_share_a_pattern()
    {
        for (long ordinal = 0; ordinal < 64; ordinal++)
        {
            Assert.NotEqual(SphereParticleMotion.NoiseSeedFor(ordinal), SphereParticleMotion.NoiseSeedFor(ordinal + 1));
        }
    }

    [Fact]
    public void A_particle_worth_of_spheres_spreads_across_the_field_rather_than_clustering_in_one_corner()
    {
        const int particleSize = 16;
        const float evenSpacing = 1f / particleSize;

        List<float> seeds = new List<float>();
        for (long ordinal = 0; ordinal < particleSize; ordinal++) seeds.Add(SphereParticleMotion.NoiseSeedFor(ordinal));
        seeds.Sort();

        for (int seed = 1; seed < seeds.Count; seed++)
        {
            float gap = seeds[seed] - seeds[seed - 1];

            Assert.True(gap > 0, "two spheres in one particle landed on the same slice of the noise field");
            Assert.True(gap < 2 * evenSpacing,
                $"a gap of {gap} leaves a stretch of the noise field no sphere in the particle ever reaches");
        }
    }
}
