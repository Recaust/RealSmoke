using System;
using RealSmoke;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SphereSpawnPlacementTest
{
    private static readonly Cuboidd ThinWall = new Cuboidd(0.4, -1, -1, 0.5, 1, 1);

    [Fact]
    public void A_clear_proposed_position_is_retained()
    {
        Vec3d proposed = new Vec3d(0.1, 0, 0);

        Assert.True(SphereSmokeParticles.TryFindSpawnPosition(new Vec3d(), proposed, new Random(1),
            _ => true, out Vec3d selected));
        Assert.Equal(proposed.X, selected.X);
    }

    [Fact]
    public void A_blocked_proposal_uses_a_clear_nearby_position()
    {
        Vec3d origin = new Vec3d();
        Vec3d proposed = new Vec3d(0.1, 0, 0);

        Assert.True(SphereSmokeParticles.TryFindSpawnPosition(origin, proposed, new Random(1),
            candidate => candidate.X <= 0, out Vec3d selected));
        Assert.Equal(origin.X, selected.X);
    }

    [Fact]
    public void No_spawn_occurs_if_every_nearby_position_is_blocked()
    {
        Assert.False(SphereSmokeParticles.TryFindSpawnPosition(new Vec3d(), new Vec3d(0.1, 0, 0),
            new Random(1), _ => false, out _));
    }

    [Fact]
    public void A_candidate_across_a_thin_wall_is_rejected_even_when_it_is_clear()
    {
        Assert.True(SphereParticleOcclusion.BlocksSpawnPath(
            ThinWall, new Vec3d(0, 0, 0), new Vec3d(1, 0, 0), 0.1f));
    }

    [Fact]
    public void A_visible_sphere_cannot_start_partly_inside_a_thin_wall()
    {
        Assert.True(SphereParticleOcclusion.BlocksSpawnPath(
            ThinWall, new Vec3d(0, 0, 0), new Vec3d(0.3, 0, 0), 0.15f));
    }

    [Fact]
    public void A_clear_path_and_sphere_are_accepted()
    {
        Assert.False(SphereParticleOcclusion.BlocksSpawnPath(
            ThinWall, new Vec3d(0, 0, 0), new Vec3d(0.2, 0, 0), 0.1f));
    }

    [Fact]
    public void Spawn_path_checks_do_not_allocate_a_candidate_box()
    {
        Vec3d origin = new Vec3d(0, 0, 0);
        Vec3d candidate = new Vec3d(0.2, 0, 0);
        SphereParticleOcclusion.BlocksSpawnPath(ThinWall, origin, candidate, 0.1f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool blocked = SphereParticleOcclusion.BlocksSpawnPath(ThinWall, origin, candidate, 0.1f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(blocked);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Block_local_spawn_boxes_match_world_space_boxes()
    {
        Cuboidf local = new Cuboidf(0.4f, 0, 0, 0.5f, 1, 1);
        Vec3d origin = new Vec3d(-0.1, 0.5, 0.5);
        foreach (double destinationX in new[] { 0.2, 0.3, 0.4, 0.5, 0.6 })
        {
            Vec3d candidate = new Vec3d(destinationX, 0.5, 0.5);
            Cuboidd world = local.ToDouble().Translate(0, 0, 0);
            Assert.Equal(
                SphereParticleOcclusion.BlocksSpawnPath(world, origin, candidate, 0.1f),
                SphereParticleOcclusion.BlocksSpawnPath(local, 0, 0, 0, origin, candidate, 0.1f));
        }
    }

    [Fact]
    public void Candidate_overlap_keeps_engine_box_edge_semantics()
    {
        const float radius = 0.1f;
        foreach (double destinationX in new[] { 0.299, 0.3, 0.301, 0.5, 0.6, 0.601 })
        {
            Vec3d candidate = new Vec3d(destinationX, 0, 0);
            Cuboidd sphereBox = new Cuboidd(candidate.X - radius, -radius, -radius,
                candidate.X + radius, radius, radius);
            Assert.Equal(ThinWall.Intersects(sphereBox),
                SphereParticleOcclusion.BlocksSpawnPath(ThinWall, candidate, candidate, radius));
        }
    }
}
