using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class SphereParticleMeshTest
{
    private const float Tolerance = 0.0001f;
    private const int Subdivisions = 1;

    [Fact]
    public void Every_vertex_sits_the_same_distance_from_the_center_so_the_particle_is_a_sphere()
    {
        MeshData particle = SphereParticleMesh.BuildParticle(Subdivisions);

        float firstDistance = DistanceFromOrigin(particle, 0);
        Assert.True(firstDistance > 0, "a particle of no radius would never be seen");

        for (int vertex = 1; vertex < particle.VerticesCount; vertex++)
        {
            Assert.Equal(firstDistance, DistanceFromOrigin(particle, vertex), Tolerance);
        }
    }

    [Fact]
    public void The_particle_has_depth_rather_than_lying_in_one_plane()
    {
        MeshData particle = SphereParticleMesh.BuildParticle(Subdivisions);

        foreach (int axis in new[] { 0, 1, 2 })
        {
            float lowest = float.MaxValue;
            float highest = float.MinValue;

            for (int vertex = 0; vertex < particle.VerticesCount; vertex++)
            {
                float coordinate = particle.xyz[vertex * 3 + axis];
                lowest = MathF.Min(lowest, coordinate);
                highest = MathF.Max(highest, coordinate);
            }

            Assert.True(highest - lowest > 0,
                $"every vertex shares one value on axis {axis}, which makes the particle flat");
        }
    }

    [Fact]
    public void Every_triangle_faces_away_from_the_center_so_the_particle_is_not_inside_out()
    {
        MeshData particle = SphereParticleMesh.BuildParticle(Subdivisions);

        for (int triangle = 0; triangle < particle.IndicesCount / 3; triangle++)
        {
            Assert.True(OutwardFacing(particle, triangle) > 0,
                $"triangle {triangle} winds inward, so back-face culling would open a hole");
        }
    }

    [Fact]
    public void The_surface_is_closed_so_no_line_of_sight_reaches_the_inside()
    {
        MeshData particle = SphereParticleMesh.BuildParticle(Subdivisions);
        Dictionary<(int, int), int> edgeUses = new Dictionary<(int, int), int>();

        for (int index = 0; index < particle.IndicesCount; index += 3)
        {
            for (int corner = 0; corner < 3; corner++)
            {
                int from = particle.Indices[index + corner];
                int to = particle.Indices[index + (corner + 1) % 3];
                (int, int) edge = from < to ? (from, to) : (to, from);

                edgeUses.TryGetValue(edge, out int uses);
                edgeUses[edge] = uses + 1;
            }
        }

        foreach (KeyValuePair<(int, int), int> edge in edgeUses)
        {
            Assert.True(edge.Value == 2,
                $"edge {edge.Key} is shared by {edge.Value} triangles, so the surface has a seam or a hole");
        }
    }

    [Fact]
    public void No_triangle_is_degenerate_enough_to_disappear()
    {
        MeshData particle = SphereParticleMesh.BuildParticle(Subdivisions);

        for (int triangle = 0; triangle < particle.IndicesCount / 3; triangle++)
        {
            Assert.True(TriangleArea(particle, triangle) > Tolerance,
                $"triangle {triangle} has no area to shade");
        }
    }

    [Fact]
    public void Every_index_addresses_a_vertex_that_exists()
    {
        MeshData particle = SphereParticleMesh.BuildParticle(Subdivisions);

        for (int index = 0; index < particle.IndicesCount; index++)
        {
            Assert.InRange(particle.Indices[index], 0, particle.VerticesCount - 1);
        }
    }

    [Fact]
    public void Subdividing_further_buys_a_rounder_particle_without_leaving_the_sphere()
    {
        MeshData coarse = SphereParticleMesh.BuildParticle(Subdivisions);
        MeshData fine = SphereParticleMesh.BuildParticle(Subdivisions + 1);

        Assert.True(fine.IndicesCount > coarse.IndicesCount);

        float radius = DistanceFromOrigin(fine, 0);
        for (int vertex = 1; vertex < fine.VerticesCount; vertex++)
        {
            Assert.Equal(radius, DistanceFromOrigin(fine, vertex), Tolerance);
        }
    }

    [Fact]
    public void Texture_coordinates_stay_inside_the_unit_square_the_sampler_assumes()
    {
        MeshData particle = SphereParticleMesh.BuildParticle(Subdivisions);

        for (int coordinate = 0; coordinate < particle.UvCount; coordinate++)
        {
            Assert.InRange(particle.Uv[coordinate], 0f, 1f);
        }
    }

    [Fact]
    public void A_subdivision_count_below_a_bare_icosahedron_is_refused_rather_than_built()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SphereParticleMesh.BuildParticle(-1));
    }

    private static float DistanceFromOrigin(MeshData particle, int vertex)
    {
        float x = particle.xyz[vertex * 3];
        float y = particle.xyz[vertex * 3 + 1];
        float z = particle.xyz[vertex * 3 + 2];
        return MathF.Sqrt(x * x + y * y + z * z);
    }

    private static Vec3f Corner(MeshData particle, int triangle, int corner)
    {
        int vertex = particle.Indices[triangle * 3 + corner];
        return new Vec3f(particle.xyz[vertex * 3], particle.xyz[vertex * 3 + 1], particle.xyz[vertex * 3 + 2]);
    }

    private static Vec3f FaceNormal(MeshData particle, int triangle)
    {
        Vec3f first = Corner(particle, triangle, 0);
        Vec3f second = Corner(particle, triangle, 1);
        Vec3f third = Corner(particle, triangle, 2);

        return (second - first).Cross(third - first);
    }

    private static float OutwardFacing(MeshData particle, int triangle)
    {
        Vec3f centroid = (Corner(particle, triangle, 0) + Corner(particle, triangle, 1) + Corner(particle, triangle, 2)) / 3f;
        return FaceNormal(particle, triangle).Dot(centroid);
    }

    private static float TriangleArea(MeshData particle, int triangle)
    {
        return FaceNormal(particle, triangle).Length() / 2f;
    }
}

public class SphereInstanceBufferTest
{
    private const int PoolSize = 8;

    [Fact]
    public void A_buffer_has_room_for_every_particle_the_pool_can_hold()
    {
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);

        Assert.Equal(PoolSize * SphereParticle.FloatsPerInstance, buffer.CustomFloats.Values.Length);
        Assert.Equal(PoolSize * SphereParticle.BytesPerInstance, buffer.CustomBytes.Values.Length);
        Assert.Equal(PoolSize, buffer.Flags.Length);
    }

    [Fact]
    public void An_empty_pool_still_produces_a_buffer_rather_than_throwing()
    {
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(0);

        Assert.Empty(buffer.CustomFloats.Values);
        Assert.Empty(buffer.Flags);
    }

    [Fact]
    public void Filling_a_buffer_to_its_pool_size_stays_inside_it()
    {
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        for (int particle = 0; particle < PoolSize; particle++)
        {
            NewParticle().UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);
        }

        Assert.Equal(buffer.CustomFloats.Values.Length, floatCursor);
        Assert.Equal(buffer.CustomBytes.Values.Length, byteCursor);
        Assert.Equal(buffer.Flags.Length, flagCursor);
    }

    [Fact]
    public void One_particle_advances_each_cursor_by_exactly_one_instance()
    {
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        NewParticle().UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        Assert.Equal(SphereParticle.FloatsPerInstance, floatCursor);
        Assert.Equal(SphereParticle.BytesPerInstance, byteCursor);
        Assert.Equal(1, flagCursor);
    }

    [Fact]
    public void Positions_are_written_relative_to_the_camera_so_distant_spheres_keep_precision()
    {
        SphereParticle particle = NewParticle();
        particle.Position.Set(1_000_000.5, 1_000_050.25, 1_000_000.75);
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(1_000_000, 1_000_000, 1_000_000),
            ref floatCursor, ref byteCursor, ref flagCursor);

        Assert.Equal(0.5f, buffer.CustomFloats.Values[0], 0.001f);
        Assert.Equal(50.25f, buffer.CustomFloats.Values[1], 0.001f);
        Assert.Equal(0.75f, buffer.CustomFloats.Values[2], 0.001f);
    }

    [Fact]
    public void The_spin_angle_rides_in_the_fourth_slot_of_the_axis_vector()
    {
        SphereParticle particle = NewParticle();
        particle.SpinAxis.Set(0, 1, 0);
        particle.SpinAngle = 1.25f;
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        float[] written = buffer.CustomFloats.Values;
        Assert.Equal(0f, written[7], 0.0001f);
        Assert.Equal(1f, written[8], 0.0001f);
        Assert.Equal(0f, written[9], 0.0001f);
        Assert.Equal(1.25f, written[10], 0.0001f);
    }

    [Fact]
    public void The_noise_layer_rides_beside_the_scale_and_seed()
    {
        SphereParticle particle = NewParticle();
        particle.ContentLayer = 2;
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        Assert.Equal(2f, buffer.CustomFloats.Values[6], 0.0001f);
    }

    [Fact]
    public void The_instance_float_layout_covers_every_byte_of_an_instance_without_a_gap()
    {
        int offset = 0;
        int components = 0;

        for (int part = 0; part < SphereParticle.FloatInterleaveSizes.Length; part++)
        {
            Assert.Equal(offset, SphereParticle.FloatInterleaveOffsets[part]);
            offset += SphereParticle.FloatInterleaveSizes[part] * sizeof(float);
            components += SphereParticle.FloatInterleaveSizes[part];
        }

        Assert.Equal(SphereParticle.FloatsPerInstance, components);
        Assert.Equal(SphereParticle.FloatsPerInstance * sizeof(float), offset);
    }

    [Fact]
    public void An_axis_of_no_length_is_replaced_before_the_shader_can_normalize_it_into_nothing()
    {
        SphereParticle particle = NewParticle();
        particle.SpinAxis.Set(0, 0, 0);
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        float[] written = buffer.CustomFloats.Values;
        float axisLength = MathF.Sqrt(written[6] * written[6] + written[7] * written[7] + written[8] * written[8]);
        Assert.True(axisLength > 0.001f, "a zero axis makes the shader's normalize produce NaN");
    }

    [Fact]
    public void A_radius_reaches_the_shader_as_the_width_it_will_be_drawn_at()
    {
        SphereParticle particle = NewParticle();
        particle.Radius = 0.75f;
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        float diameter = buffer.CustomFloats.Values[3];
        Assert.Equal(SphereParticleMotion.RenderDiameter(0.75f), diameter, 0.0001f);
        Assert.True(diameter > 0, "a sphere with no width would never be seen");
    }

    [Fact]
    public void A_particles_transparency_survives_into_the_buffer_the_blend_pass_reads()
    {
        SphereParticle particle = NewParticle();
        particle.ColorAlpha = 40;
        particle.ColorRed = 10;
        particle.ColorGreen = 20;
        particle.ColorBlue = 30;
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        byte[] written = buffer.CustomBytes.Values;
        Assert.Equal(30, written[4]);
        Assert.Equal(20, written[5]);
        Assert.Equal(10, written[6]);
        Assert.Equal(40, written[7]);
    }

    [Fact]
    public void A_particles_pale_highlight_and_its_share_reach_the_buffer_after_its_body_color()
    {
        SphereParticle particle = NewParticle();
        particle.HighlightRed = 11;
        particle.HighlightGreen = 22;
        particle.HighlightBlue = 33;
        particle.HighlightShare = 44;
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        byte[] written = buffer.CustomBytes.Values;
        Assert.Equal(33, written[SphereParticleImmersion.HighlightByteOffset]);
        Assert.Equal(22, written[SphereParticleImmersion.HighlightByteOffset + 1]);
        Assert.Equal(11, written[SphereParticleImmersion.HighlightByteOffset + 2]);
        Assert.Equal(44, written[SphereParticleImmersion.HighlightByteOffset + 3]);
    }

    [Fact]
    public void A_sphere_whose_radius_went_nonsensical_still_writes_a_diameter_the_shader_can_divide_by()
    {
        SphereParticle particle = NewParticle();
        particle.Radius = float.NaN;
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        float diameter = buffer.CustomFloats.Values[3];
        Assert.True(float.IsFinite(diameter), "the camera proximity fade divides by half this diameter");
        Assert.True(diameter > 0f, "a diameter of zero makes that division produce infinity");
    }

    [Fact]
    public void The_solid_neighbors_a_particle_is_clipped_against_reach_the_shader_intact()
    {
        SphereParticle particle = NewParticle();
        particle.OcclusionMask = SphereParticleOcclusion.WithSolid(0, 0, 1, 0);
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        int carried = SphereParticleOcclusion.DecodeMask(buffer.CustomFloats.Values[5]);
        Assert.True(SphereParticleOcclusion.IsSolid(carried, 0, 1, 0));
        Assert.False(SphereParticleOcclusion.IsSolid(carried, 0, -1, 0));
    }

    [Fact]
    public void A_particle_with_nothing_solid_around_it_is_never_clipped()
    {
        SphereParticle particle = NewParticle();
        MeshData buffer = SphereParticleMesh.CreateInstanceBuffer(PoolSize);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;

        particle.UpdateBuffers(buffer, new Vec3d(), ref floatCursor, ref byteCursor, ref flagCursor);

        Assert.Equal(0, SphereParticleOcclusion.DecodeMask(buffer.CustomFloats.Values[5]));
    }

    [Fact]
    public void A_particle_keeps_its_spawn_axis_when_it_starts_fading_out()
    {
        SphereParticle particle = NewParticle();
        particle.SpinAxis.Set(0.2f, 1f, 0.1f);
        particle.RollMultiplier = 1f;
        particle.Following = new SphereParticleFollowing(new SphereParticleSpawn { HasSource = true });
        SphereParticleFollowStep step = new SphereParticleFollowStep(
            Math.Min(0.01f, SphereParticleFollowing.FadeOutSeconds / 4));
        double sourceJump = 2 * (Math.Max(particle.Radius, SphereParticleFollowing.MinimumSlackBlocks)
            + SphereParticleFollowing.MaximumExcessSeparationBlocks);
        particle.Following.Advance(new SphereParcelSnapshot(new[]
        {
            new RealSmoke.Smoke.Simulation.SmokeParcelReplica(sourceJump, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0, false)
        }), 0, particle.Position, particle.Radius, step, particle.Velocity);

        Assert.True(particle.Following.IsFadingOut);
        particle.TickNow(step.Seconds, step.Seconds, null, null);

        Assert.True(particle.Alive);
        Assert.Equal(0.2f, particle.SpinAxis.X);
        Assert.Equal(1f, particle.SpinAxis.Y);
        Assert.Equal(0.1f, particle.SpinAxis.Z);
        Assert.True(particle.SpinAngle > 0);
    }

    private static SphereParticle NewParticle()
    {
        SphereParticle particle = new SphereParticle();
        particle.Reset(0, 0, 0, 0, 0, 0, radius: 1f, lifeLength: 1f);
        return particle;
    }
}

public class SphereParticleBudgetTest
{
    private const int Maximum = 4000;
    private const int QueueLimit = 100;
    private const int Batch = 10;

    [Fact]
    public void A_batch_that_exactly_fills_the_queue_fits_and_one_more_particle_does_not()
    {
        Assert.True(SphereParticleBudget.HasQueueRoomFor(QueueLimit - Batch, Batch, QueueLimit));
        Assert.False(SphereParticleBudget.HasQueueRoomFor(QueueLimit - Batch + 1, Batch, QueueLimit));
    }

    [Fact]
    public void Demand_within_the_pool_gets_everything_it_asks_for()
    {
        Assert.Equal(1f, SphereParticleBudget.ShareOfDemand(Maximum, Maximum / 10.0));
    }

    [Fact]
    public void Doubling_an_oversized_demand_halves_each_parcels_share()
    {
        float share = SphereParticleBudget.ShareOfDemand(Maximum, Maximum * 10.0);
        float halved = SphereParticleBudget.ShareOfDemand(Maximum, Maximum * 20.0);

        Assert.InRange(share, float.Epsilon, 1f);
        Assert.Equal(share / 2, halved, 5);
    }

    [Fact]
    public void Demand_over_the_pool_is_shared_out_below_the_pool_so_spikes_fit()
    {
        double demand = Maximum * 10.0;

        Assert.True(SphereParticleBudget.ShareOfDemand(Maximum, demand) * demand < Maximum);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void No_measurable_demand_leaves_spawning_unscaled(double demand)
    {
        Assert.Equal(1f, SphereParticleBudget.ShareOfDemand(Maximum, demand));
    }

    [Fact]
    public void No_pool_leaves_no_share()
    {
        Assert.Equal(0f, SphereParticleBudget.ShareOfDemand(0, Maximum));
        Assert.Equal(0f, SphereParticleBudget.ShareOfDemand(Maximum, double.PositiveInfinity));
    }

    [Fact]
    public void Counts_near_int_max_do_not_wrap_into_room()
    {
        Assert.False(SphereParticleBudget.HasQueueRoomFor(int.MaxValue, Batch, int.MaxValue));
    }

    [Fact]
    public void Disabling_particles_leaves_no_pool_to_draw_from()
    {
        Assert.Equal(0, SphereParticleBudget.PoolSizeFor(0, Maximum));
    }

    [Fact]
    public void A_higher_particle_level_draws_more_spheres()
    {
        Assert.True(SphereParticleBudget.PoolSizeFor(25, Maximum) < SphereParticleBudget.PoolSizeFor(75, Maximum));
    }

    [Fact]
    public void The_pool_stays_within_the_selected_budget_and_its_buffer()
    {
        int poolSize = SphereParticleBudget.PoolSizeFor(50, Maximum);

        Assert.InRange(poolSize, 0, Maximum);
        Assert.InRange(SphereParticleBudget.PoolSizeFor(int.MaxValue, Maximum), 0, Maximum);
    }

    [Fact]
    public void A_nonsense_setting_never_produces_a_negative_pool()
    {
        Assert.Equal(0, SphereParticleBudget.PoolSizeFor(-50, Maximum));
        Assert.Equal(0, SphereParticleBudget.PoolSizeFor(int.MinValue, Maximum));
        Assert.Equal(0, SphereParticleBudget.PoolSizeFor(100, 0));
    }
}

public class SphereParticleMotionTest
{
    [Fact]
    public void Faster_travel_rolls_farther_and_a_stationary_particle_still_turns()
    {
        float still = SphereParticleMotion.AdvanceRoll(0f, 0f, 1f, 1f, 0.1f);
        float slow = SphereParticleMotion.AdvanceRoll(0f, 0.01f, 1f, 1f, 0.1f);
        float fast = SphereParticleMotion.AdvanceRoll(0f, 0.02f, 1f, 1f, 0.1f);

        Assert.True(0f < still && still < slow && slow < fast);
    }

    [Fact]
    public void Tiny_fast_particles_reach_a_roll_limit_that_is_independent_of_tick_size()
    {
        float capped = SphereParticleMotion.AdvanceRoll(0f, 1f, 0.02f, 1f, 0.1f);
        float faster = SphereParticleMotion.AdvanceRoll(0f, 2f, 0.01f, 2f, 0.1f);
        float halfTick = SphereParticleMotion.AdvanceRoll(0f, 0.5f, 0.02f, 1f, 0.05f);
        float twoTicks = SphereParticleMotion.AdvanceRoll(halfTick, 0.5f, 0.02f, 1f, 0.05f);
        float extreme = SphereParticleMotion.AdvanceRoll(0f, float.MaxValue, float.Epsilon, float.MaxValue, 0.1f);

        Assert.True(capped > 0f);
        Assert.Equal(capped, faster, 5);
        Assert.Equal(capped, twoTicks, 5);
        Assert.Equal(capped, extreme, 5);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Roll_does_not_advance_without_a_valid_elapsed_time(float elapsed)
    {
        Assert.Equal(1f, SphereParticleMotion.AdvanceRoll(1f, 1f, 0.02f, 1f, elapsed));
    }

    [Fact]
    public void Invalid_travel_keeps_a_finite_roll_angle()
    {
        Assert.True(float.IsFinite(SphereParticleMotion.AdvanceRoll(0f, float.NaN, 0f, 1f, 0.1f)));
    }

    [Fact]
    public void Spin_stays_within_one_turn_however_long_a_particle_lives()
    {
        float angle = 0;

        for (int tick = 0; tick < 100_000; tick++)
        {
            angle = SphereParticleMotion.AdvanceSpin(angle, spinRate: 7.5f, dt: 0.05f);
        }

        Assert.InRange(angle, 0f, MathF.Tau);
    }

    [Fact]
    public void Spin_advances_in_the_direction_it_is_given()
    {
        Assert.True(SphereParticleMotion.AdvanceSpin(1f, spinRate: 1f, dt: 0.1f) > 1f);
        Assert.True(SphereParticleMotion.AdvanceSpin(1f, spinRate: -1f, dt: 0.1f) < 1f);
    }

    [Fact]
    public void A_spin_that_has_gone_nonsensical_is_brought_back_rather_than_spread()
    {
        Assert.InRange(SphereParticleMotion.AdvanceSpin(float.NaN, 1f, 0.1f), 0f, MathF.Tau);
        Assert.InRange(SphereParticleMotion.AdvanceSpin(0f, float.NaN, 0.1f), 0f, MathF.Tau);
    }

    // The engine builds a particle's collision box as the position widened by the size it is given,
    // so a box sized from the growing radius rises into whatever is overhead as the particle swells.
    // Nothing pushes an already overlapping box back out, so a particle that grew into terrain would
    // pass through it freely for the rest of its life.
    [Fact]
    public void The_collision_proxy_does_not_swell_with_the_particle_that_carries_it()
    {
        Assert.True(SphereParticleMotion.CollisionSize < SphereParticleMotion.SmallestVisibleRadius * 2f,
            "a proxy wider than the smallest particle is no longer standing in for its center");
    }

    [Fact]
    public void The_collision_proxy_still_has_enough_width_for_the_collision_tester_to_use()
    {
        Assert.True(SphereParticleMotion.CollisionSize > 0f);
        Assert.True(float.IsFinite(SphereParticleMotion.CollisionSize));
    }

    [Fact]
    public void The_drawn_diameter_grows_with_the_radius_so_a_bigger_particle_looks_bigger()
    {
        Assert.True(SphereParticleMotion.RenderDiameter(1f) > SphereParticleMotion.RenderDiameter(0.5f));
        Assert.Equal(1f, SphereParticleMotion.RenderDiameter(0.5f), 0.0001f);
    }

    [Fact]
    public void A_nonsense_radius_still_draws_a_diameter_the_shader_can_divide_a_distance_by()
    {
        Assert.True(float.IsFinite(SphereParticleMotion.RenderDiameter(float.NaN)));
        Assert.True(SphereParticleMotion.RenderDiameter(float.NaN) > 0f);
        Assert.True(float.IsFinite(SphereParticleMotion.RenderDiameter(float.PositiveInfinity)));
        Assert.True(SphereParticleMotion.RenderDiameter(0f) > 0f);
        Assert.True(SphereParticleMotion.RenderDiameter(-1f) > 0f);
    }
}
