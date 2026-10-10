using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;
using static RealSmoke.SphereParticleFollowing;
using static RealSmoke.SphereParticleFollowStep;

namespace RealSmoke.Tests;

public class SphereParticleFollowingTest
{
    private static readonly SmokeParcelHandle Source = new SmokeParcelHandle(3, 7);

    [Fact]
    public void Parcel_refreshes_are_spread_across_groups_even_when_the_snapshot_changes()
    {
        int groupCount = SphereParticleFollowStep.UpdateGroupCount;
        SphereParticleFollowing[] puffs = new SphereParticleFollowing[groupCount];
        Vec3f velocity = new Vec3f();
        Vec3d position = new Vec3d();
        for (int group = 0; group < groupCount; group++)
            puffs[group] = new SphereParticleFollowing(Spawn(), group);

        for (int tick = 0; tick < groupCount; tick++)
        {
            SphereParcelSnapshot empty = new SphereParcelSnapshot(Array.Empty<SmokeParcelReplica>());
            SphereParticleFollowStep step = new SphereParticleFollowStep(0.01f, tick);
            for (int group = 0; group < groupCount; group++)
            {
                puffs[group].Advance(empty, 0, position, 0.1f, step, velocity);
                Assert.Equal(group <= tick, puffs[group].IsCoasting);
            }
        }
    }

    [Fact]
    public void Between_refreshes_velocity_still_smooths_and_stale_data_starts_coasting()
    {
        SphereParticleFollowing puff = Following();
        Vec3f velocity = new Vec3f();
        Vec3d position = new Vec3d();
        puff.Advance(Snapshot(velocityY: 1), 0, position, 0.1f,
            new SphereParticleFollowStep(0.01f, 0), velocity);
        float firstVelocity = velocity.Y;
        puff.Advance(Snapshot(velocityY: -1), 0, position, 0.1f,
            new SphereParticleFollowStep(0.01f, 1), velocity);
        Assert.True(velocity.Y > firstVelocity);
        Assert.False(puff.IsRetiring);

        puff.Advance(Snapshot(), MaximumSnapshotAgeSeconds * 2, position, 0.1f,
            new SphereParticleFollowStep(0.01f, 2), velocity);
        Assert.True(puff.IsCoasting);
        Assert.True(velocity.Y > 0);
        float firstOpacity = puff.OpacityMultiplier;
        puff.Advance(Snapshot(), 0, position, 0.1f,
            new SphereParticleFollowStep(0.01f, 3), velocity);
        Assert.Equal(firstOpacity, puff.OpacityMultiplier);
    }

    [Fact]
    public void Missing_source_preserves_motion_and_leaves_fading_to_each_puffs_age()
    {
        SphereParticleFollowing puff = Following();
        Vec3f before = Advance(ref puff, Snapshot(BlockedDistance, velocityY: 1), new Vec3d());
        Vec3f after = Advance(ref puff, null, new Vec3d());
        Assert.Equal(before.X, after.X, 5);
        Assert.Equal(before.Y, after.Y, 5);
        Assert.True(puff.IsCoasting);
        Assert.False(puff.IsRetiring);
        puff.RecordCollisionSquared(1, 1, true, MaximumBlockedSeconds * 2);
        Advance(ref puff, Snapshot(10, velocityY: -1), new Vec3d(), dt: 2);
        Assert.False(puff.IsRetiring);
        Assert.Equal(1f, puff.OpacityMultiplier);
        float youngerOpacity = SphereParticleMotion.OpacityAt(1, SphereParticleMotion.AgeFraction(2, 4));
        float olderOpacity = SphereParticleMotion.OpacityAt(1, SphereParticleMotion.AgeFraction(3.9f, 4));
        Assert.True(youngerOpacity > olderOpacity);
    }

    [Fact]
    public void A_new_puff_keeps_its_initial_transport_until_its_group_is_due()
    {
        SphereParticleSpawn spawn = Spawn();
        spawn.VelocityY = 0.5f;
        SphereParticleFollowing puff = new SphereParticleFollowing(spawn, 1);
        Vec3f velocity = new Vec3f();
        puff.Advance(Snapshot(velocityY: -1), 0, new Vec3d(), 0.1f,
            new SphereParticleFollowStep(0.01f, 0), velocity);
        Assert.Equal(spawn.VelocityY, velocity.Y);
        puff.Advance(Snapshot(velocityY: -1), 0, new Vec3d(), 0.1f,
            new SphereParticleFollowStep(0.01f, 1), velocity);
        Assert.True(velocity.Y < spawn.VelocityY);
    }

    [Fact]
    public void Attaching_replaces_planned_rise_but_preserves_random_drift_and_placement()
    {
        SphereParticleSpawn spawn = new SphereParticleSpawn { PositionX = 4.2, VelocityY = 0.9f };
        SpherePuffPlan plan = new SpherePuffPlan { VelocityY = 0.8f };
        SmokeParcelReplica source = Replica(4, velocityY: 0.2);
        SphereParticleFollowing.AttachSource(ref spawn, plan, source);

        Assert.True(spawn.HasSource);
        Assert.Equal(Source, spawn.SourceHandle);
        Assert.Equal(4.2, spawn.PositionX);
        Assert.Equal(0.1f, spawn.LocalDriftY, 5);
        Assert.Equal(0.3f, spawn.VelocityY, 5);
        SphereParticleFollowing puff = new SphereParticleFollowing(spawn);
        Vec3f velocity = Advance(ref puff, Snapshot(5, velocityY: 0.2), new Vec3d(5.2, 0, 0));
        Assert.Equal(0f, velocity.X);
        Assert.InRange(velocity.Y, 0.2f, 0.3f);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(0.001, 0)]
    public void Spawn_sides_produce_opposite_tangential_roll_axes(double offsetX, double offsetZ)
    {
        SpherePuffPlan plan = default;
        SmokeParcelReplica source = Replica(100);
        SphereParticleSpawn first = new SphereParticleSpawn
        {
            PositionX = 100 + offsetX, PositionZ = offsetZ, Radius = 0.1f, RollAxisY = 1
        };
        SphereParticleSpawn opposite = first;
        opposite.PositionX = 100 - offsetX;
        opposite.PositionZ = -offsetZ;
        SphereParticleFollowing.AttachSource(ref first, plan, source);
        SphereParticleFollowing.AttachSource(ref opposite, plan, source);

        Assert.Equal(-first.RollAxisX, opposite.RollAxisX);
        Assert.Equal(-first.RollAxisZ, opposite.RollAxisZ);
        Assert.Equal(0, first.RollAxisX * offsetX + first.RollAxisZ * offsetZ, 5);
        Assert.True(first.RollAxisX * offsetZ - first.RollAxisZ * offsetX > 0);
        Assert.Equal(0f, first.RollAxisY);
        Assert.Equal(1f, first.RollAxisX * first.RollAxisX + first.RollAxisZ * first.RollAxisZ, 5);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Centered_or_invalid_spawn_offsets_keep_an_upright_finite_axis(double offset)
    {
        SphereParticleSpawn spawn = new SphereParticleSpawn
        {
            PositionX = offset, RollAxisX = 0.2f, RollAxisY = 1, RollAxisZ = -0.1f
        };
        SphereParticleFollowing.AttachSource(ref spawn, default, Replica());

        Assert.Equal(0f, spawn.RollAxisX);
        Assert.Equal(1f, spawn.RollAxisY);
        Assert.Equal(0f, spawn.RollAxisZ);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recycling_clears_source_coasting_and_retirement_state(bool coasting)
    {
        SphereParticle particle = new SphereParticle { Following = Following() };
        Advance(ref particle.Following, coasting ? null : Snapshot(RetirementDistance * 2), new Vec3d());
        Assert.Equal(coasting, particle.Following.IsCoasting);
        Assert.Equal(!coasting, particle.Following.IsRetiring);

        particle.Reset(0, 0, 0, 0, 0, 0, 0.1f, 1f);
        Assert.False(particle.Following.IsAttached);
        Assert.False(particle.Following.IsCoasting);
        Assert.False(particle.Following.IsRetiring);
        Assert.Equal(1f, particle.Following.OpacityMultiplier);
    }

    [Fact]
    public void Spawn_offsets_and_spacing_inside_slack_do_not_attract_puffs()
    {
        SphereParticleFollowing left = Following(-1);
        SphereParticleFollowing right = Following(1);
        SphereParcelSnapshot snapshot = Snapshot(10);
        Vec3f leftVelocity = Advance(ref left, snapshot, new Vec3d(9 + MinimumSlackBlocks / 2, 0, 0));
        Vec3f rightVelocity = Advance(ref right, snapshot, new Vec3d(11 - MinimumSlackBlocks / 2, 0, 0));

        Assert.Equal(0f, leftVelocity.Length());
        Assert.Equal(0f, rightVelocity.Length());
        Assert.False(left.IsRetiring);
        Assert.False(right.IsRetiring);
    }

    [Fact]
    public void Growing_radius_expands_slack_and_correction_outside_it_is_bounded()
    {
        SphereParticleFollowing puff = Following();
        double distance = MinimumSlackBlocks + MaximumExcessSeparationBlocks / 2;
        SphereParcelSnapshot snapshot = Snapshot(distance);
        Assert.Equal(0f, Advance(ref puff, snapshot, new Vec3d(), radius: (float)(distance * 2)).Length());
        Vec3f velocity = Advance(ref puff, snapshot, new Vec3d(), radius: 0);
        Assert.False(puff.IsRetiring);
        Assert.True(velocity.X > 0);
        Assert.True(velocity.X <= MaximumCorrectionSpeed);
        Assert.Equal(0f, velocity.Y);
        Assert.Equal(0f, velocity.Z);
    }

    [Fact]
    public void Transport_turns_gradually_and_subdividing_time_preserves_velocity()
    {
        SphereParticleFollowing whole = Following();
        SphereParticleFollowing halves = Following();
        SphereParcelSnapshot snapshot = Snapshot(0, velocityY: 1);
        Vec3f wholeVelocity = Advance(ref whole, snapshot, new Vec3d(), dt: TransportResponseSeconds);
        Advance(ref halves, snapshot, new Vec3d(), dt: TransportResponseSeconds / 2);
        Vec3f halfVelocity = Advance(ref halves, snapshot, new Vec3d(), dt: TransportResponseSeconds / 2);

        Assert.True(wholeVelocity.Y > 0 && wholeVelocity.Y < 1);
        Assert.Equal(wholeVelocity.Y, halfVelocity.Y, 5);
    }

    [Fact]
    public void Local_drift_decays_without_pulling_the_puff_back_inside_slack()
    {
        SphereParticleSpawn spawn = Spawn();
        spawn.VelocityX = spawn.LocalDriftX = 0.2f;
        SphereParticleFollowing puff = new SphereParticleFollowing(spawn);
        float first = Advance(ref puff, Snapshot(), new Vec3d(), dt: DriftDecaySeconds / 2).X;
        float later = Advance(ref puff, Snapshot(), new Vec3d(MinimumSlackBlocks / 2, 0, 0),
            dt: DriftDecaySeconds / 2).X;
        Assert.True(later > 0 && later < first);
        Assert.True(first < spawn.LocalDriftX);
    }

    [Fact]
    public void Collision_does_not_erase_transport_and_clear_motion_resets_blocked_time()
    {
        SphereParticleFollowing puff = Following();
        SphereParcelSnapshot snapshot = Snapshot(BlockedDistance, velocityY: 1);
        Vec3f before = Advance(ref puff, snapshot, new Vec3d());
        puff.RecordCollisionSquared(1, 1, true, MaximumBlockedSeconds * 0.6f);
        puff.RecordCollisionSquared(1, 0, false, 0.1f);
        puff.RecordCollisionSquared(1, 1, true, MaximumBlockedSeconds * 0.6f);
        Vec3f after = Advance(ref puff, snapshot, new Vec3d());

        Assert.False(puff.IsRetiring);
        Assert.True(after.Y > before.Y);
        puff.RecordCollisionSquared(1, 1, true, MaximumBlockedSeconds * 0.6f);
        Assert.True(puff.IsRetiring);
        Assert.Equal(0f, Advance(ref puff, snapshot, new Vec3d(), dt: RetirementSeconds / 2).Length());
        Assert.True(puff.OpacityMultiplier > 0 && puff.OpacityMultiplier < 1);
        Advance(ref puff, snapshot, new Vec3d(), dt: RetirementSeconds);
        Assert.Equal(0f, puff.OpacityMultiplier);
    }

    [Fact]
    public void Ceiling_contact_inside_slack_does_not_retire_a_puff()
    {
        SphereParticleFollowing puff = Following();
        Advance(ref puff, Snapshot(velocityY: 1), new Vec3d());
        puff.RecordCollisionSquared(1, 1, true, MaximumBlockedSeconds * 2);
        Assert.False(puff.IsRetiring);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void Blockage_uses_the_removed_motion_share(int thresholdSide, bool retires)
    {
        SphereParticleFollowing puff = Following();
        Advance(ref puff, Snapshot(BlockedDistance), new Vec3d());
        double requestedDistance = 2;
        double requestedLengthSquared = requestedDistance * requestedDistance;
        double thresholdSquared = requestedLengthSquared * (BlockedMotionShare * BlockedMotionShare);
        double removedLengthSquared = thresholdSide switch
        {
            < 0 => thresholdSquared / 2,
            > 0 => (thresholdSquared + requestedLengthSquared) / 2,
            _ => thresholdSquared
        };
        puff.RecordCollisionSquared(requestedLengthSquared,
            removedLengthSquared, true, MaximumBlockedSeconds * 2);
        Assert.Equal(retires, puff.IsRetiring);
    }

    [Fact]
    public void Returning_inside_slack_clears_excess_separation_before_a_collision()
    {
        SphereParticleFollowing puff = Following();
        Advance(ref puff, Snapshot(BlockedDistance), new Vec3d());
        Advance(ref puff, Snapshot(), new Vec3d());
        puff.RecordCollisionSquared(1, 1, true, MaximumBlockedSeconds * 2);
        Assert.False(puff.IsRetiring);
    }

    [Fact]
    public void Snapshot_rejects_invalid_motion_before_particles_look_it_up()
    {
        SphereParcelSnapshot snapshot = new SphereParcelSnapshot(new[] { Replica(), Replica(double.NaN) });
        Assert.False(snapshot.TryGet(Source, out _));
        Assert.False(Snapshot(velocityY: double.PositiveInfinity).TryGet(Source, out _));
    }

    [Fact]
    public void Snapshot_copies_its_input_and_matches_the_full_source_handle()
    {
        List<SmokeParcelReplica> sources = new List<SmokeParcelReplica> { Replica() };
        SphereParcelSnapshot snapshot = new SphereParcelSnapshot(sources);
        sources.Clear();
        Assert.True(snapshot.TryGet(Source, out _));
        Assert.False(snapshot.TryGet(new SmokeParcelHandle(Source.SlotId, Source.Generation + 1), out _));

        SphereParticleFollowing puff = Following();
        Advance(ref puff, new SphereParcelSnapshot(sources), new Vec3d());
        Assert.True(puff.IsCoasting);
        Advance(ref puff, snapshot, new Vec3d());
        Assert.True(puff.IsCoasting);
    }

    [Fact]
    public void Publishing_reuses_buffers_without_mutating_the_consumers_current_revision()
    {
        SphereParcelSnapshot.Exchange exchange = new SphereParcelSnapshot.Exchange();
        List<SmokeParcelReplica> sources = new List<SmokeParcelReplica> { Replica(1) };
        Assert.False(exchange.Consume());
        exchange.Publish(sources);
        Assert.True(exchange.Consume());
        SphereParcelSnapshot current = exchange.Current;
        sources[0] = Replica(2);
        exchange.Publish(sources);
        sources[0] = Replica(3);
        exchange.Publish(sources);
        Assert.True(current.TryGet(Source, out SmokeParcelReplica held));
        Assert.Equal(1d, held.PositionX);
        Assert.True(exchange.Consume());
        Assert.True(exchange.Current.TryGet(Source, out SmokeParcelReplica latest));
        Assert.Equal(3d, latest.PositionX);
        Assert.False(exchange.Consume());

        sources.Clear();
        exchange.Publish(sources);
        Assert.True(exchange.Consume());
        Assert.False(exchange.Current.TryGet(Source, out _));
    }

    [Fact]
    public void Staged_snapshot_becomes_visible_only_when_committed()
    {
        SphereParcelSnapshot.Exchange exchange = new SphereParcelSnapshot.Exchange();
        exchange.Publish(new[] { Replica(1) });
        Assert.True(exchange.Consume());

        exchange.BeginPublish();
        exchange.Append(Replica(2));
        Assert.False(exchange.Consume());
        Assert.True(exchange.Current.TryGet(Source, out SmokeParcelReplica old));
        Assert.Equal(1d, old.PositionX);

        exchange.CommitPublish();
        Assert.True(exchange.Consume());
        Assert.True(exchange.Current.TryGet(Source, out SmokeParcelReplica current));
        Assert.Equal(2d, current.PositionX);
    }

    [Fact]
    public void Publishing_and_consuming_allocate_nothing_after_buffers_reach_capacity()
    {
        SphereParcelSnapshot.Exchange exchange = new SphereParcelSnapshot.Exchange();
        SmokeParcelReplica[] sources = { Replica() };
        for (int revision = 0; revision < 12; revision++)
        {
            exchange.Publish(sources);
            exchange.Consume();
            exchange.Current.TryGet(Source, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int revision = 0; revision < 100; revision++)
        {
            exchange.Publish(sources);
            exchange.Consume();
            exchange.Current.TryGet(Source, out _);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Extrapolation_stops_before_the_snapshot_expires()
    {
        SphereParticleFollowing early = Following();
        SphereParticleFollowing later = Following();
        double distance = MinimumSlackBlocks + MaximumExcessSeparationBlocks / 2;
        double sourceSpeed = MaximumExcessSeparationBlocks / (4 * MaximumExtrapolationSeconds);
        SphereParcelSnapshot snapshot = Snapshot(distance, velocityY: sourceSpeed);
        float remainingAge = MaximumSnapshotAgeSeconds - MaximumExtrapolationSeconds;
        Vec3f earlyVelocity = Advance(ref early, snapshot, new Vec3d(),
            snapshotAge: MaximumExtrapolationSeconds + remainingAge / 3);
        Vec3f laterVelocity = Advance(ref later, snapshot, new Vec3d(),
            snapshotAge: MaximumExtrapolationSeconds + remainingAge * 2 / 3);
        Assert.False(early.IsRetiring);
        Assert.False(later.IsRetiring);
        Assert.True(earlyVelocity.X > 0);
        Assert.Equal(earlyVelocity.X, laterVelocity.X);
        Assert.Equal(earlyVelocity.Y, laterVelocity.Y);
        Advance(ref later, snapshot, new Vec3d(), snapshotAge: MaximumSnapshotAgeSeconds * 2);
        Assert.True(later.IsCoasting);
    }

    [Fact]
    public void Large_source_jumps_fade_without_teleporting()
    {
        SphereParticleFollowing puff = Following();
        Assert.Equal(0f, Advance(ref puff, Snapshot(RetirementDistance * 2), new Vec3d()).Length());
        Assert.True(puff.IsRetiring);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Invalid_time_cannot_advance_or_poison_following(float dt)
    {
        SphereParticleFollowing puff = Following();
        Assert.Equal(0f, Advance(ref puff, Snapshot(1), new Vec3d(), dt: dt).Length());
        Assert.False(puff.IsRetiring);
        Assert.True(float.IsFinite(Advance(ref puff, Snapshot(1), new Vec3d()).X));
    }

    [Fact]
    public void Invalid_source_values_start_coasting_without_producing_invalid_motion()
    {
        SphereParticleFollowing puff = Following();
        Vec3f velocity = Advance(ref puff, Snapshot(double.NaN), new Vec3d());
        Assert.Equal(0f, velocity.Length());
        Assert.True(puff.IsCoasting);
    }

    [Fact]
    public void Default_state_is_unattached_and_does_not_change_independent_velocity()
    {
        SphereParticleFollowing puff = default;
        Vec3f velocity = new Vec3f(1, 2, 3);
        puff.Advance(null, 0, new Vec3d(), 1, new SphereParticleFollowStep(0.1f), velocity);
        Assert.Equal(2f, velocity.Y);
        Assert.False(puff.IsAttached);
        Assert.Equal(1f, puff.OpacityMultiplier);
    }

    private static double BlockedDistance => MinimumSlackBlocks
        + (BlockedExcessSeparationBlocks + MaximumExcessSeparationBlocks) / 2;

    private static double RetirementDistance => MinimumSlackBlocks + MaximumExcessSeparationBlocks;

    private static Vec3f Advance(ref SphereParticleFollowing puff, SphereParcelSnapshot snapshot,
        Vec3d position, float radius = 0, float dt = 0.1f, float snapshotAge = 0)
    {
        Vec3f velocity = new Vec3f();
        puff.Advance(snapshot, snapshotAge, position, radius, new SphereParticleFollowStep(dt), velocity);
        return velocity;
    }

    private static SphereParticleFollowing Following(double offset = 0) => new SphereParticleFollowing(Spawn(offset));

    private static SphereParticleSpawn Spawn(double offset = 0) => new SphereParticleSpawn
    {
        HasSource = true, SourceHandle = Source, PositionX = offset, Radius = 0.1f
    };

    private static SphereParcelSnapshot Snapshot(double x = 0, double velocityY = 0) =>
        new SphereParcelSnapshot(new[] { Replica(x, velocityY) });

    private static SmokeParcelReplica Replica(double x = 0, double velocityY = 0) =>
        new SmokeParcelReplica(x, 0, 0, 0, velocityY, 0, 1, 1, 1, 0, 0, false, handle: Source);
}
