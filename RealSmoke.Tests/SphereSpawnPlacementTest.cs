using System;
using RealSmoke;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SphereSpawnPlacementTest
{
    private const int TakesPerProperty = 200;
    private const int SmokeThickness = 5;
    private const float GrowthRate = 0.6f;
    private static readonly Cuboidf[] CloseWalls =
    {
        new Cuboidf(-1, -1, -1, 0.2f, 2, 2), new Cuboidf(0.8f, -1, -1, 2, 2, 2),
        new Cuboidf(-1, -1, -1, 2, 0.2f, 2), new Cuboidf(-1, 0.8f, -1, 2, 2, 2)
    };
    private const float RequestedRadius = 0.5f;
    private static readonly Cuboidf FullBlock = new Cuboidf(0, 0, 0, 1, 1, 1);
    private const double RoomTolerance = 1e-9;
    private static readonly Cuboidd ThinWall = new Cuboidd(0.4, -1, -1, 0.5, 1, 1);

    [Fact]
    public void Puffs_in_open_air_keep_their_size_and_scatter_around_the_parcel()
    {
        SphereSpawnSites sites = Measured(new Vec3d(10.5, 5.5, 7.5));
        Random random = new Random(1);

        Assert.True(TryTake(sites, RequestedRadius, random, out Vec3d first, out float firstRadius));
        Assert.True(TryTake(sites, RequestedRadius, random, out Vec3d second, out _));
        Assert.Equal(RequestedRadius, firstRadius);
        Assert.NotEqual(first.X, second.X);
        Assert.True(first.DistanceTo(new Vec3d(10.5, 5.5, 7.5)) < 1);
    }

    [Fact]
    public void Puffs_near_a_thin_wall_never_touch_it_or_start_beyond_it()
    {
        Vec3d parcel = new Vec3d(0.2, 0.5, 0.5);
        Cuboidf wall = new Cuboidf(0.4f, -1, -1, 0.5f, 2, 2);
        SphereSpawnSites sites = Measured(parcel, wall);
        Random random = new Random(1);

        for (int take = 0; take < TakesPerProperty; take++)
        {
            Assert.True(TryTake(sites, RequestedRadius, random, out Vec3d position, out float radius));
            Assert.False(Touches(wall, position, radius));
            Assert.True(position.X < wall.X1);
        }
    }

    [Theory]
    [InlineData(-0.45, -0.45)]
    [InlineData(0, 0)]
    [InlineData(0.45, 0.2)]
    public void Puffs_from_smoke_vented_up_out_of_a_row_of_full_blocks_spawn_whole(double scatterX, double scatterZ)
    {
        BlockPos kiln = new BlockPos(0, 0, 0);
        SmokeUtils.VentPosition(kiln, kiln.UpCopy(), SmokeUtils.SolidTop(new[] { FullBlock }),
            out double ventX, out double ventY, out double ventZ);
        Vec3d parcel = new Vec3d(ventX + scatterX, ventY, ventZ + scatterZ);
        SpherePuffPlan plan = SmokeParcels.Plan(SmokeParcels.Parcel(temperature: 950f, climb: 0));
        Random random = new Random(1);

        for (int take = 0; take < TakesPerProperty; take++)
        {
            SphereParticleSpawn request = SphereSmokeParticles.CreateSpawn(plan, random, SmokeThickness);
            float requested = request.Radius;
            SphereSpawnSites sites = new SphereSpawnSites();
            sites.Begin(parcel, requested);
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                sites.AddObstacle(FullBlock, x, 0, z);
            sites.Measure();

            Assert.True(sites.TryPlace(ref request, random));
            Assert.Equal(requested, request.Radius);
        }
    }

    [Fact]
    public void A_cramped_parcel_shrinks_its_puffs_to_fit()
    {
        Vec3d parcel = new Vec3d(0.5, 0.5, 0.5);
        SphereSpawnSites sites = Measured(parcel, CloseWalls);
        Random random = new Random(1);

        for (int take = 0; take < TakesPerProperty; take++)
        {
            Assert.True(TryTake(sites, RequestedRadius, random, out Vec3d position, out float radius));
            Assert.True(radius < RequestedRadius);
            foreach (Cuboidf wall in CloseWalls) Assert.False(Touches(wall, position, radius));
        }
    }

    [Fact]
    public void A_puff_shrunk_to_fit_does_not_grow()
    {
        SphereSpawnSites sites = Measured(new Vec3d(0.5, 0.5, 0.5), CloseWalls);
        SphereParticleSpawn request = new SphereParticleSpawn { Radius = RequestedRadius, GrowthRate = GrowthRate };

        Assert.True(sites.TryPlace(ref request, new Random(1)));
        Assert.True(request.Radius < RequestedRadius);
        Assert.Equal(0f, request.GrowthRate);
    }

    [Fact]
    public void A_puff_shrunk_to_fit_carries_the_same_matter_packed_into_less_room()
    {
        const float PersistentDepth = 1f;
        const float SteamDepth = 0.5f;
        SphereSpawnSites sites = Measured(new Vec3d(0.5, 0.5, 0.5), CloseWalls);
        SphereParticleSpawn request = new SphereParticleSpawn
        {
            Radius = RequestedRadius, PersistentDepth = PersistentDepth, SteamDepth = SteamDepth
        };

        Assert.True(sites.TryPlace(ref request, new Random(1)));
        float requestedArea = RequestedRadius * RequestedRadius;
        float shrunkArea = request.Radius * request.Radius;
        Assert.Equal(PersistentDepth * requestedArea, request.PersistentDepth * shrunkArea, 0.0001f);
        Assert.Equal(SteamDepth * requestedArea, request.SteamDepth * shrunkArea, 0.0001f);
    }

    [Fact]
    public void A_puff_placed_at_full_size_keeps_growing()
    {
        SphereSpawnSites sites = Measured(new Vec3d(0.5, 0.5, 0.5));
        SphereParticleSpawn request = new SphereParticleSpawn { Radius = RequestedRadius, GrowthRate = GrowthRate };

        Assert.True(sites.TryPlace(ref request, new Random(1)));
        Assert.Equal(RequestedRadius, request.Radius);
        Assert.Equal(GrowthRate, request.GrowthRate);
        Assert.True(double.IsFinite(request.PositionX) && double.IsFinite(request.PositionY) && double.IsFinite(request.PositionZ));
    }

    [Fact]
    public void A_full_size_site_is_preferred_over_a_cramped_one()
    {
        Vec3d parcel = new Vec3d(0.5, 0.5, 0.5);
        Cuboidf wall = new Cuboidf(0.8f, -1, -1, 2, 2, 2);
        float radius = 0.2f;
        SphereSpawnSites sites = Measured(parcel, wall);
        Random random = new Random(1);

        for (int take = 0; take < TakesPerProperty; take++)
        {
            Assert.True(TryTake(sites, radius, random, out _, out float fitted));
            Assert.Equal(radius, fitted);
        }
    }

    [Fact]
    public void A_parcel_with_less_room_than_the_smallest_opening_spawns_nothing()
    {
        float gap = SphereParticleOcclusion.MinimumSpawnRadius;
        Vec3d parcel = new Vec3d(0.5, 0.5, 0.5);
        SphereSpawnSites sites = Measured(parcel,
            new Cuboidf(-1, -1, -1, 0.5f - gap / 2, 2, 2), new Cuboidf(0.5f + gap / 2, -1, -1, 2, 2, 2));

        Assert.False(TryTake(sites, RequestedRadius, new Random(1), out _, out _));
    }

    [Fact]
    public void A_parcel_buried_in_a_block_spawns_nothing()
    {
        SphereSpawnSites sites = Measured(new Vec3d(0.5, 0.5, 0.5), new Cuboidf(-1, -1, -1, 2, 2, 2));

        Assert.False(TryTake(sites, RequestedRadius, new Random(1), out _, out _));
    }

    [Fact]
    public void Measuring_again_forgets_the_previous_parcels_obstacles()
    {
        SphereSpawnSites sites = Measured(new Vec3d(0.5, 0.5, 0.5), new Cuboidf(-1, -1, -1, 2, 2, 2));
        sites.Begin(new Vec3d(10.5, 0.5, 0.5), RequestedRadius);
        sites.Measure();

        Assert.True(TryTake(sites, RequestedRadius, new Random(1), out _, out _));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(0f)]
    [InlineData(-1f)]
    public void An_unusable_radius_spawns_nothing(float radius)
    {
        SphereSpawnSites sites = Measured(new Vec3d(0.5, 0.5, 0.5));

        Assert.False(TryTake(sites, radius, new Random(1), out _, out _));
    }

    [Fact]
    public void A_puff_larger_than_the_measured_radius_is_shrunk_but_not_below_it()
    {
        SphereSpawnSites sites = Measured(new Vec3d(0.5, 0.5, 0.5));

        Assert.True(TryTake(sites, RequestedRadius * 2, new Random(1), out _, out float radius));
        Assert.InRange(radius, RequestedRadius, RequestedRadius * 2 - float.Epsilon);
    }

    [Fact]
    public void Room_is_the_distance_to_the_nearest_face_of_the_obstacle()
    {
        Vec3d candidate = new Vec3d(0.1, 0, 0);

        Assert.Equal(ThinWall.X1 - candidate.X,
            SphereParticleOcclusion.SpawnRoom(ThinWall, candidate, candidate), RoomTolerance);
    }

    [Fact]
    public void A_candidate_across_a_thin_wall_has_no_room_even_when_it_is_clear()
    {
        Assert.Equal(0, SphereParticleOcclusion.SpawnRoom(ThinWall, new Vec3d(0, 0, 0), new Vec3d(1, 0, 0)));
    }

    [Fact]
    public void A_candidate_inside_an_obstacle_has_no_room()
    {
        Vec3d inside = new Vec3d(0.45, 0, 0);

        Assert.Equal(0, SphereParticleOcclusion.SpawnRoom(ThinWall, inside, inside));
    }

    [Fact]
    public void A_non_finite_candidate_has_no_room()
    {
        Vec3d lost = new Vec3d(double.NaN, 0, 0);

        Assert.Equal(0, SphereParticleOcclusion.SpawnRoom(ThinWall, new Vec3d(), lost));
    }

    [Fact]
    public void Room_checks_do_not_allocate()
    {
        Vec3d origin = new Vec3d(0, 0, 0);
        Vec3d candidate = new Vec3d(0.2, 0, 0);
        SphereParticleOcclusion.SpawnRoom(ThinWall, origin, candidate);

        long before = GC.GetAllocatedBytesForCurrentThread();
        SphereParticleOcclusion.SpawnRoom(ThinWall, origin, candidate);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void A_sphere_given_exactly_its_room_does_not_intersect_the_obstacle_by_engine_semantics()
    {
        foreach (double destinationX in new[] { 0.1, 0.25, 0.3, 0.6, 0.75 })
        {
            Vec3d candidate = new Vec3d(destinationX, 0, 0);
            double room = SphereParticleOcclusion.SpawnRoom(ThinWall, candidate, candidate);
            Cuboidd sphereBox = new Cuboidd(candidate.X - room, -room, -room,
                candidate.X + room, room, room);

            Assert.False(ThinWall.Intersects(sphereBox));
        }
    }

    private static bool TryTake(SphereSpawnSites sites, float requestedRadius, Random random, out Vec3d position, out float radius)
    {
        bool placed = sites.TryTake(requestedRadius, random, out double x, out double y, out double z, out radius);
        position = new Vec3d(x, y, z);
        return placed;
    }

    private static SphereSpawnSites Measured(Vec3d parcel, params Cuboidf[] obstacles)
    {
        SphereSpawnSites sites = new SphereSpawnSites();
        sites.Begin(parcel, RequestedRadius);
        foreach (Cuboidf obstacle in obstacles) sites.AddObstacle(obstacle, 0, 0, 0);
        sites.Measure();
        return sites;
    }

    private static bool Touches(Cuboidf obstacle, Vec3d position, float radius)
    {
        return obstacle.ToDouble().Intersects(new Cuboidd(position.X - radius, position.Y - radius, position.Z - radius,
            position.X + radius, position.Y + radius, position.Z + radius));
    }
}
