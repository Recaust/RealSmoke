using System;
using System.Collections.Generic;

namespace RealSmoke.Tests;

public class SphereParticleCrowdingTest
{
    private const float PuffRadius = 1f;
    private const int CrowdProbeLimit = 10_000;
    private const double FarAway = 1000;
    private const int SparsePuffsPerAxis = 30;
    private const int SparseProbeCount = 2000;
    private const double SparseSpacing = 3;
    private const double SparseOrigin = -500;
    private const float HalfFaded = 0.5f;
    private const int VanishedPuffCount = 300_000;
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
    public void Empty_space_admits_a_puff()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();

        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius));
    }

    [Fact]
    public void Puffs_piling_into_one_place_eventually_crowd_it()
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

        Assert.False(crowding.IsCrowded(FarAway, 0.5, -FarAway, PuffRadius));
    }

    [Fact]
    public void Crowding_reaches_across_a_cell_boundary()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        FillUntilCrowded(crowding, 0.99, 0.5, 0.5);

        Assert.True(crowding.IsCrowded(1.01, 0.5, 0.5, PuffRadius));
    }

    [Fact]
    public void Clearing_forgets_every_puff()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        FillUntilCrowded(crowding, -0.5, -0.5, -0.5);

        crowding.Clear();

        Assert.False(crowding.IsCrowded(-0.5, -0.5, -0.5, PuffRadius));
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
        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius));
    }

    [Fact]
    public void Unusable_position_is_refused_without_throwing()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();

        Assert.True(crowding.IsCrowded(double.NaN, 0, 0, PuffRadius));
        crowding.Add(double.PositiveInfinity, 0, 0, PuffRadius);
        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius));
    }

    [Fact]
    public void Tens_of_thousands_of_sparse_puffs_do_not_crowd_empty_space()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        AddSparseGrid(crowding);

        int falselyCrowdedCount = 0;
        for (int probe = 0; probe < SparseProbeCount; probe++)
        {
            double probeX = SparseOrigin - SparseSpacing * (probe + 1);
            if (crowding.IsCrowded(probeX + 0.5, 0.5, 0.5, PuffRadius)) falselyCrowdedCount++;
        }

        Assert.Equal(0, falselyCrowdedCount);
    }

    [Fact]
    public void Clearing_after_tens_of_thousands_of_puffs_forgets_them_all()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        AddSparseGrid(crowding);
        FillUntilCrowded(crowding, 0.5, 0.5, 0.5);

        crowding.Clear();

        Assert.Equal(FillUntilCrowded(new SphereParticleCrowding(), 0.5, 0.5, 0.5),
            FillUntilCrowded(crowding, 0.5, 0.5, 0.5));
    }

    [Fact]
    public void Warmed_step_of_tens_of_thousands_of_puffs_allocates_nothing()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        AddSparseGrid(crowding);
        crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius);
        crowding.Clear();

        long before = GC.GetAllocatedBytesForCurrentThread();
        AddSparseGrid(crowding);
        crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius);
        crowding.Clear();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    // Every puff sits alone in its own cell, three blocks from the next, as the cells of a large
    // thin plume would.
    private static void AddSparseGrid(SphereParticleCrowding crowding)
    {
        for (int x = 0; x < SparsePuffsPerAxis; x++)
        for (int y = 0; y < SparsePuffsPerAxis; y++)
        for (int z = 0; z < SparsePuffsPerAxis; z++)
        {
            crowding.Add(SparseOrigin + x * SparseSpacing + 0.5, y * SparseSpacing + 0.5, z * SparseSpacing + 0.5,
                PuffRadius);
        }
    }

    [Fact]
    public void Fading_puffs_leave_room_for_their_replacements()
    {
        SphereParticleCrowding freshCloud = new SphereParticleCrowding();
        SphereParticleCrowding fadingCloud = new SphereParticleCrowding();
        int freshCount = FillUntilCrowded(freshCloud, 0.5, 0.5, 0.5);
        for (int puff = 0; puff < freshCount; puff++) fadingCloud.Add(0.5, 0.5, 0.5, PuffRadius, HalfFaded);

        Assert.InRange(FillUntilCrowded(fadingCloud, 0.5, 0.5, 0.5), 1, CrowdProbeLimit - 1);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void Puffs_with_no_presence_neither_crowd_nor_overflow(float presence)
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        for (int puff = 0; puff < VanishedPuffCount; puff++) crowding.Add(0.5, 0.5, 0.5, PuffRadius, presence);

        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius));
        crowding.Clear();
    }

    [Fact]
    public void A_sealed_room_keeps_a_steady_cloud_instead_of_pulsing_by_generation()
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        Random random = new Random(RoomSeed);
        List<(int BornAt, int LifeSteps)> livePuffs = new List<(int, int)>();
        int fewestAlive = int.MaxValue, mostAlive = 0;

        for (int step = 0; step < RoomWarmupSteps + RoomMeasuredSteps; step++)
        {
            crowding.Clear();
            livePuffs.RemoveAll(puff => step - puff.BornAt >= puff.LifeSteps);
            foreach ((int bornAt, int lifeSteps) in livePuffs)
            {
                crowding.AddLive(0.5, 0.5, 0.5, PuffRadius, (step - bornAt) / (float)lifeSteps, 1f);
            }

            if (step % RoomSpawnIntervalSteps == 0) AdmitRoomBatch(crowding, random, livePuffs, step);
            if (step < RoomWarmupSteps) continue;

            fewestAlive = Math.Min(fewestAlive, livePuffs.Count);
            mostAlive = Math.Max(mostAlive, livePuffs.Count);
        }

        Assert.True(fewestAlive >= mostAlive * SteadyRoomShare, $"alive ranged {fewestAlive}..{mostAlive}");
    }

    [Theory]
    [InlineData(float.NaN, 1f)]
    [InlineData(0.5f, float.NaN)]
    [InlineData(1f, 1f)]
    [InlineData(2f, 1f)]
    [InlineData(0.5f, 0f)]
    public void Live_puffs_that_no_longer_show_never_crowd(float ageFraction, float opacityMultiplier)
    {
        SphereParticleCrowding crowding = new SphereParticleCrowding();
        for (int puff = 0; puff < VanishedPuffCount; puff++)
        {
            crowding.AddLive(0.5, 0.5, 0.5, PuffRadius, ageFraction, opacityMultiplier);
        }

        Assert.False(crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius));
    }

    [Fact]
    public void A_puff_that_never_grows_counts_at_its_own_size()
    {
        Assert.Equal(PuffRadius, SphereParticleCrowding.CountedRadius(PuffRadius, 0f, GrowingLifeSeconds), RadiusTolerance);
    }

    [Fact]
    public void A_growing_puff_counts_between_its_start_and_final_size()
    {
        float finalRadius = SphereParticleMotion.RadiusAt(GrowingStartRadius, GrowthPerSecond, GrowingLifeSeconds);

        float countedRadius = SphereParticleCrowding.CountedRadius(GrowingStartRadius, GrowthPerSecond, GrowingLifeSeconds);

        Assert.InRange(countedRadius, GrowingStartRadius + RadiusTolerance, finalRadius - RadiusTolerance);
    }

    [Fact]
    public void A_puff_that_reaches_full_size_early_counts_near_full_size()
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
        List<(int BornAt, int LifeSteps)> livePuffs, int step)
    {
        for (int attempt = 0; attempt < RoomBatchSize; attempt++)
        {
            if (crowding.IsCrowded(0.5, 0.5, 0.5, PuffRadius)) return;

            crowding.Add(0.5, 0.5, 0.5, PuffRadius);
            int lifeSteps = (int)(RoomLifeSteps * (1 + RoomLifeVariance * (random.NextDouble() * 2 - 1)));
            livePuffs.Add((step, lifeSteps));
        }
    }

    private static int FillUntilCrowded(SphereParticleCrowding crowding, double x, double y, double z)
    {
        int admittedCount = 0;
        while (admittedCount < CrowdProbeLimit && !crowding.IsCrowded(x, y, z, PuffRadius))
        {
            crowding.Add(x, y, z, PuffRadius);
            admittedCount++;
        }

        return admittedCount;
    }
}
