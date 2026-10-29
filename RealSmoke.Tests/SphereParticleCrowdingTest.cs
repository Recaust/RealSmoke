using System;
using System.Collections.Generic;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SphereParticleCrowdingTest
{
    private const float ParticleRadius = 1f;
    private const int CrowdProbeLimit = 10_000;
    private const double FarAway = 1000;
    private const int SparseParticlesPerAxis = 30;
    private const int SparseProbeCount = 2000;
    private const double SparseSpacing = 3;
    private const double SparseOrigin = -500;
    private const float HalfFaded = 0.5f;
    private const int VanishedParticleCount = 300_000;
    private const float RadiusTolerance = 1e-3f;
    private const float GrowingStartRadius = 0.5f;
    private const float GrowthPerSecond = 0.25f;
    private const float SuddenGrowthPerSecond = 100f;
    private const float GrowingLifeSeconds = 6f;
    private const float NearlyFullShare = 0.95f;
    private const int RoomSeed = 7;
    private const int RoomLifeSteps = 800;
    private const double RoomLifeVariance = 0.25;
    private const int RoomSpawnIntervalSteps = 80;
    private const int RoomBatchSize = 24;
    private const int RoomWarmupSteps = 4000;
    private const int RoomMeasuredSteps = 4000;
    private const double SteadyRoomShare = 0.7;

    [Fact]
    public void Empty_space_admits_a_particle()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();

        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius));
    }

    [Fact]
    public void Particles_piling_into_one_place_eventually_crowd_it()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();

        int admittedCount = FillUntilCrowded(crowding, 0.5, 0.5, 0.5);

        Assert.InRange(admittedCount, 1, CrowdProbeLimit - 1);
    }

    [Fact]
    public void Crowding_in_one_place_leaves_distant_space_open()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        FillUntilCrowded(crowding, 0.5, 0.5, 0.5);

        Assert.False(crowding.IsCrowded(FarAway, 0.5, -FarAway, ParticleRadius));
    }

    [Fact]
    public void Crowding_reaches_across_a_cell_boundary()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        FillUntilCrowded(crowding, 0.99, 0.5, 0.5);

        Assert.True(crowding.IsCrowded(1.01, 0.5, 0.5, ParticleRadius));
    }

    [Fact]
    public void Clearing_forgets_every_particle()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        FillUntilCrowded(crowding, -0.5, -0.5, -0.5);

        crowding.Clear();

        Assert.False(crowding.IsCrowded(-0.5, -0.5, -0.5, ParticleRadius));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-1f)]
    public void Unusable_radius_is_refused_and_does_not_poison_the_grid(float radius)
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();

        Assert.True(crowding.IsCrowded(0.5, 0.5, 0.5, radius));
        crowding.Add(0.5, 0.5, 0.5, radius);
        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius));
    }

    [Fact]
    public void Unusable_position_is_refused_without_throwing()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();

        Assert.True(crowding.IsCrowded(double.NaN, 0, 0, ParticleRadius));
        crowding.Add(double.PositiveInfinity, 0, 0, ParticleRadius);
        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius));
    }

    [Fact]
    public void Tens_of_thousands_of_sparse_particles_do_not_crowd_empty_space()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        AddSparseGrid(crowding);

        int falselyCrowdedCount = 0;
        for (int probe = 0; probe < SparseProbeCount; probe++)
        {
            double probeX = SparseOrigin - SparseSpacing * (probe + 1);
            if (crowding.IsCrowded(probeX + 0.5, 0.5, 0.5, ParticleRadius)) falselyCrowdedCount++;
        }

        Assert.Equal(0, falselyCrowdedCount);
    }

    [Fact]
    public void Clearing_after_tens_of_thousands_of_particles_forgets_them_all()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        AddSparseGrid(crowding);
        FillUntilCrowded(crowding, 0.5, 0.5, 0.5);

        crowding.Clear();

        Assert.Equal(FillUntilCrowded(new SphereParticleCrowding(), 0.5, 0.5, 0.5),
            FillUntilCrowded(crowding, 0.5, 0.5, 0.5));
    }

    [Fact]
    public void Warmed_step_of_tens_of_thousands_of_particles_allocates_nothing()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        AddSparseGrid(crowding);
        crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius);
        crowding.Clear();

        long before = GC.GetAllocatedBytesForCurrentThread();
        AddSparseGrid(crowding);
        crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius);
        crowding.Clear();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    // Every particle sits alone in its own cell, three blocks from the next, as the cells of a large
    // thin plume would.
    private static void AddSparseGrid(SphereParticleCrowding crowding)
    {
        for (int x = 0; x < SparseParticlesPerAxis; x++)
        for (int y = 0; y < SparseParticlesPerAxis; y++)
        for (int z = 0; z < SparseParticlesPerAxis; z++)
        {
            crowding.Add(SparseOrigin + x * SparseSpacing + 0.5, y * SparseSpacing + 0.5, z * SparseSpacing + 0.5,
                ParticleRadius);
        }
    }

    [Fact]
    public void Fading_particles_leave_room_for_their_replacements()
    {
        SphereParticleCrowding freshCloud = new SphereParticleCrowding();
        SphereParticleCrowding fadingCloud = new SphereParticleCrowding();
        int freshCount = FillUntilCrowded(freshCloud, 0.5, 0.5, 0.5);
        for (int particle = 0; particle < freshCount; particle++) fadingCloud.Add(0.5, 0.5, 0.5, ParticleRadius, HalfFaded);

        Assert.InRange(FillUntilCrowded(fadingCloud, 0.5, 0.5, 0.5), 1, CrowdProbeLimit - 1);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void Particles_with_no_presence_neither_crowd_nor_overflow(float presence)
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        for (int particle = 0; particle < VanishedParticleCount; particle++) crowding.Add(0.5, 0.5, 0.5, ParticleRadius, presence);

        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius));
        crowding.Clear();
    }

    [Fact]
    public void A_sealed_room_keeps_a_steady_cloud_instead_of_pulsing_by_generation()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        Random random = new Random(RoomSeed);
        List<(int BornAt, int LifeSteps)> liveParticles = new List<(int, int)>();
        int fewestAlive = int.MaxValue, mostAlive = 0;

        for (int step = 0; step < RoomWarmupSteps + RoomMeasuredSteps; step++)
        {
            crowding.Clear();
            liveParticles.RemoveAll(particle => step - particle.BornAt >= particle.LifeSteps);
            foreach ((int bornAt, int lifeSteps) in liveParticles)
            {
                crowding.AddLive(0.5, 0.5, 0.5, ParticleRadius, (step - bornAt) / (float)lifeSteps, 1f);
            }

            if (step % RoomSpawnIntervalSteps == 0) AdmitRoomBatch(crowding, random, liveParticles, step);
            if (step < RoomWarmupSteps) continue;

            fewestAlive = Math.Min(fewestAlive, liveParticles.Count);
            mostAlive = Math.Max(mostAlive, liveParticles.Count);
        }

        Assert.True(fewestAlive >= mostAlive * SteadyRoomShare, $"alive ranged {fewestAlive}..{mostAlive}");
    }

    [Theory]
    [InlineData(float.NaN, 1f)]
    [InlineData(0.5f, float.NaN)]
    [InlineData(1f, 1f)]
    [InlineData(2f, 1f)]
    [InlineData(0.5f, 0f)]
    public void Live_particles_that_no_longer_show_never_crowd(float ageFraction, float opacityMultiplier)
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        for (int particle = 0; particle < VanishedParticleCount; particle++)
        {
            crowding.AddLive(0.5, 0.5, 0.5, ParticleRadius, ageFraction, opacityMultiplier);
        }

        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius));
    }

    [Fact]
    public void A_particle_that_never_grows_counts_at_its_own_size()
    {
        Assert.Equal(ParticleRadius, SphereParticleCrowding.CountedRadius(ParticleRadius, 0f, GrowingLifeSeconds), RadiusTolerance);
    }

    [Fact]
    public void A_growing_particle_counts_between_its_start_and_final_size()
    {
        float finalRadius = SphereParticleMotion.RadiusAt(GrowingStartRadius, GrowthPerSecond, GrowingLifeSeconds);

        float countedRadius = SphereParticleCrowding.CountedRadius(GrowingStartRadius, GrowthPerSecond, GrowingLifeSeconds);

        Assert.InRange(countedRadius, GrowingStartRadius + RadiusTolerance, finalRadius - RadiusTolerance);
    }

    [Fact]
    public void A_particle_that_reaches_full_size_early_counts_near_full_size()
    {
        float countedRadius = SphereParticleCrowding.CountedRadius(GrowingStartRadius, SuddenGrowthPerSecond, GrowingLifeSeconds);

        Assert.InRange(countedRadius, SphereParticleMotion.MaximumRadius * NearlyFullShare, SphereParticleMotion.MaximumRadius);
    }

    [Theory]
    [InlineData(float.NaN, 0.2f, 4f)]
    [InlineData(0.5f, float.NaN, 4f)]
    [InlineData(0.5f, float.PositiveInfinity, 4f)]
    [InlineData(0.5f, -1f, 4f)]
    [InlineData(0.5f, 0.2f, float.NaN)]
    [InlineData(0.5f, 0.2f, 0f)]
    [InlineData(0.5f, 0.2f, float.PositiveInfinity)]
    public void Unusable_growth_inputs_still_count_a_usable_size(float startRadius, float growthRate, float lifeSeconds)
    {
        float countedRadius = SphereParticleCrowding.CountedRadius(startRadius, growthRate, lifeSeconds);

        Assert.InRange(countedRadius, SphereParticleMotion.SmallestVisibleRadius, SphereParticleMotion.MaximumRadius);
    }

    private static void AdmitRoomBatch(SphereParticleCrowding crowding, Random random,
        List<(int BornAt, int LifeSteps)> liveParticles, int step)
    {
        for (int attempt = 0; attempt < RoomBatchSize; attempt++)
        {
            if (crowding.IsCrowded(0.5, 0.5, 0.5, ParticleRadius)) return;

            crowding.Add(0.5, 0.5, 0.5, ParticleRadius);
            int lifeSteps = (int)(RoomLifeSteps * (1 + RoomLifeVariance * (random.NextDouble() * 2 - 1)));
            liveParticles.Add((step, lifeSteps));
        }
    }

    private static int FillUntilCrowded(SphereParticleCrowding crowding, double x, double y, double z)
    {
        int admittedCount = 0;
        while (admittedCount < CrowdProbeLimit && !crowding.IsCrowded(x, y, z, ParticleRadius))
        {
            crowding.Add(x, y, z, ParticleRadius);
            admittedCount++;
        }

        return admittedCount;
    }
}
