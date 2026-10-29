using System.Collections.Generic;
using System;
using RealSmoke.Smoke.Simulation;
using Xunit;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelReplicaStoreTest
{
    [Fact]
    public void Server_session_builds_a_revision_every_interval_while_parcels_are_in_interest()
    {
        SmokeParcelServerSession session = new SmokeParcelServerSession();
        List<SmokeParcelHandle> handles = new List<SmokeParcelHandle> { new SmokeParcelHandle(1, 0) };

        Assert.True(session.BeginRevision(handles, 240));
        Assert.True(session.BeginRevision(handles, 240));
        Assert.Equal(2u, session.Revision);
    }

    [Fact]
    public void Idle_player_builds_no_revision_until_something_changes()
    {
        SmokeParcelServerSession session = new SmokeParcelServerSession();
        List<SmokeParcelHandle> none = new List<SmokeParcelHandle>();

        Assert.True(session.BeginRevision(none, 240));
        Assert.False(session.BeginRevision(none, 240));
        Assert.True(session.BeginRevision(none, 360));
        Assert.False(session.BeginRevision(none, 360));
        Assert.True(session.BeginRevision(new List<SmokeParcelHandle> { new SmokeParcelHandle(1, 0) }, 360));
        Assert.True(session.BeginRevision(none, 360));
        Assert.False(session.BeginRevision(none, 360));
    }

    [Fact]
    public void Interest_hysteresis_keeps_parcels_sent_in_the_previous_revision()
    {
        SmokeParcelServerSession session = new SmokeParcelServerSession();
        SmokeParcelHandle handle = new SmokeParcelHandle(1, 0);
        List<SmokeParcelHandle> handles = new List<SmokeParcelHandle> { handle };
        List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource> { Source(10.5) };

        session.RetainInterest(0, 2, 3, 10, handles, sources);
        Assert.Empty(handles);

        handles.Add(handle);
        sources.Add(Source(9));
        session.RetainInterest(0, 2, 3, 10, handles, sources);
        session.BeginRevision(handles, 10);
        sources[0] = Source(10.5);
        session.RetainInterest(0, 2, 3, 10, handles, sources);
        Assert.Single(handles);
    }

    [Fact]
    public void Warmed_server_revision_allocates_nothing_per_parcel()
    {
        SmokeParcelServerSession session = new SmokeParcelServerSession();
        List<SmokeParcelHandle> handles = new List<SmokeParcelHandle>
        {
            new SmokeParcelHandle(1, 0),
            new SmokeParcelHandle(2, 0)
        };
        session.BeginRevision(handles, 10);
        session.BeginRevision(handles, 10);

        long before = GC.GetAllocatedBytesForCurrentThread();
        session.BeginRevision(handles, 10);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Complete_revision_replaces_every_replica()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle kept = new SmokeParcelHandle(4, 2);
        SmokeParcelHandle dropped = new SmokeParcelHandle(5, 2);

        Assert.True(replicas.TryApply(Batch(1, 0, 1, Record(kept, 1, 4), Record(dropped, 2, 4))));
        Assert.True(replicas.TryApply(Batch(2, 0, 1, Record(kept, 3, 8))));

        Assert.False(replicas.TryGet(dropped, out _));
        Assert.True(replicas.TryGet(kept, out SmokeParcelReplica replica));
        Assert.Equal(3, replica.PositionX, 3);
        Assert.Equal(8, replica.VelocityX, 3);
        Assert.Equal(2u, replicas.Revision);
    }

    [Fact]
    public void Revision_stays_invisible_until_every_part_arrives()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle first = new SmokeParcelHandle(1, 0);
        SmokeParcelHandle second = new SmokeParcelHandle(2, 0);

        Assert.False(replicas.TryApply(Batch(1, 1, 2, Record(second, 2, 0))));
        Assert.False(replicas.TryGet(second, out _));

        Assert.True(replicas.TryApply(Batch(1, 0, 2, Record(first, 1, 0))));
        Assert.True(replicas.TryGet(first, out _));
        Assert.True(replicas.TryGet(second, out _));
    }

    [Fact]
    public void Incremental_decode_publishes_only_a_complete_revision()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle old = new SmokeParcelHandle(9, 0);
        SmokeParcelHandle first = new SmokeParcelHandle(1, 0);
        SmokeParcelHandle second = new SmokeParcelHandle(2, 0);
        Assert.True(replicas.TryApply(Batch(1, 0, 1, Record(old, 0, 0))));

        replicas.Queue(Batch(2, 0, 1, Record(first, 1, 0), Record(second, 2, 0)));
        Assert.False(replicas.AdvancePending(1));
        Assert.Equal(1u, replicas.Revision);
        Assert.True(replicas.TryGet(old, out _));
        Assert.False(replicas.TryGet(first, out _));

        Assert.True(replicas.AdvancePending(1));
        Assert.Equal(2u, replicas.Revision);
        Assert.False(replicas.TryGet(old, out _));
        Assert.True(replicas.TryGet(first, out _));
        Assert.True(replicas.TryGet(second, out _));
    }

    [Fact]
    public void A_complete_newer_revision_cuts_the_decode_short_keeping_what_was_decoded()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle nearest = new SmokeParcelHandle(1, 0);
        SmokeParcelHandle near = new SmokeParcelHandle(2, 0);
        SmokeParcelHandle farther = new SmokeParcelHandle(3, 0);
        SmokeParcelHandle farthest = new SmokeParcelHandle(4, 0);
        SmokeParcelHandle newer = new SmokeParcelHandle(5, 0);

        replicas.Queue(Batch(1, 0, 1, Record(nearest, 1, 0), Record(near, 2, 0), Record(farther, 3, 0),
            Record(farthest, 4, 0)));
        Assert.False(replicas.AdvancePending(1));
        replicas.Queue(Batch(2, 0, 2, Record(newer, 5, 0)));
        Assert.False(replicas.AdvancePending(1));
        replicas.Queue(Batch(3, 0, 1, Record(newer, 5, 0)));

        Assert.True(replicas.AdvancePending(1));
        Assert.Equal(1u, replicas.Revision);
        Assert.True(replicas.TryGet(farther, out _));
        Assert.False(replicas.TryGet(farthest, out _));

        Assert.True(replicas.AdvancePending(int.MaxValue));
        Assert.Equal(3u, replicas.Revision);
        Assert.True(replicas.TryGet(newer, out _));
        Assert.False(replicas.TryGet(nearest, out _));
    }

    [Fact]
    public void Newer_revision_discards_an_incomplete_older_one()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle older = new SmokeParcelHandle(1, 0);
        SmokeParcelHandle newer = new SmokeParcelHandle(2, 0);

        Assert.False(replicas.TryApply(Batch(1, 0, 2, Record(older, 1, 0))));
        Assert.True(replicas.TryApply(Batch(2, 0, 1, Record(newer, 2, 0))));
        Assert.False(replicas.TryApply(Batch(1, 1, 2, Record(older, 1, 0))));

        Assert.Equal(2u, replicas.Revision);
        Assert.False(replicas.TryGet(older, out _));
        Assert.True(replicas.TryGet(newer, out _));
    }

    [Fact]
    public void Malformed_or_stale_parts_leave_the_store_unchanged()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle handle = new SmokeParcelHandle(1, 0);
        SmokeParcelHandle intruder = new SmokeParcelHandle(9, 0);
        Assert.True(replicas.TryApply(Batch(3, 0, 1, Record(handle, 1, 0))));

        Assert.False(replicas.TryApply(null));
        Assert.False(replicas.TryApply(Batch(4, -1, 1, Record(intruder, 1, 0))));
        Assert.False(replicas.TryApply(Batch(4, 0, 0, Record(intruder, 1, 0))));
        Assert.False(replicas.TryApply(Batch(4, 1, 1, Record(intruder, 1, 0))));
        Assert.False(replicas.TryApply(Batch(3, 0, 1, Record(intruder, 1, 0))));
        Assert.False(replicas.TryApply(Batch(2, 0, 1, Record(intruder, 1, 0))));

        Assert.Equal(3u, replicas.Revision);
        Assert.True(replicas.TryGet(handle, out _));
        Assert.False(replicas.TryGet(intruder, out _));
    }

    [Fact]
    public void Part_count_disagreement_within_a_revision_is_dropped()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle handle = new SmokeParcelHandle(1, 0);

        Assert.False(replicas.TryApply(Batch(1, 0, 3, Record(handle, 1, 0))));
        Assert.False(replicas.TryApply(Batch(1, 1, 2, Record(handle, 1, 0))));
        Assert.False(replicas.TryApply(Batch(1, 1, 3, Record(handle, 1, 0))));
        Assert.True(replicas.TryApply(Batch(1, 2, 3, Record(handle, 1, 0))));
    }

    [Fact]
    public void Composition_and_spawn_context_survive_the_client_store()
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle handle = new SmokeParcelHandle(4, 2);
        SmokeParcelReplicationSource source =
            new SmokeParcelReplicationSource(1, 2, 3, 0, 0, 0, 20, 9000, 1, 0, 0, true, 18, 4, 12, true);

        Assert.True(replicas.TryApply(Batch(1, 0, 1, (handle, source))));

        Assert.True(replicas.TryGet(handle, out SmokeParcelReplica replica));
        Assert.Equal(handle, replica.Handle);
        Assert.Equal(18, replica.EnvironmentTemperature);
        Assert.Equal(4, replica.SourceBlockHeight);
        Assert.Equal(12, replica.HighestBlockHeightReached);
        Assert.True(replica.IsSemiporous);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void A_truncated_or_overlong_record_buffer_is_rejected(int byteError)
    {
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        SmokeParcelHandle handle = new SmokeParcelHandle(1, 0);
        Assert.True(replicas.TryApply(Batch(1, 0, 1, Record(handle, 1, 0))));
        SmokeParcelReplicationBatch malformed = Batch(2, 0, 1, Record(new SmokeParcelHandle(9, 0), 1, 0));
        malformed.PackedRecords = new byte[malformed.PackedRecords.Length + byteError];

        Assert.False(replicas.TryApply(malformed));
        Assert.Equal(1u, replicas.Revision);
        Assert.True(replicas.TryGet(handle, out _));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(200)]
    public void A_warmed_revision_decodes_without_allocating(int recordCount)
    {
        const int WarmedRecordCount = 200;
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        replicas.TryApply(ManyRecordBatch(1, WarmedRecordCount));
        SmokeParcelReplicationBatch measured = ManyRecordBatch(2, recordCount);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool applied = replicas.TryApply(measured);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(applied);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Interest_uses_one_distance_with_exit_hysteresis()
    {
        Assert.True(SmokeParcelInterest.Contains(distanceSquared: 100, effectiveDistance: 10, wasInterested: false));
        Assert.False(SmokeParcelInterest.Contains(distanceSquared: 101, effectiveDistance: 10, wasInterested: false));
        Assert.True(SmokeParcelInterest.Contains(distanceSquared: 120, effectiveDistance: 10, wasInterested: true));
        Assert.False(SmokeParcelInterest.Contains(distanceSquared: 122, effectiveDistance: 10, wasInterested: true));
    }

    [Fact]
    public void Client_selection_culls_then_orders_nearest_first_with_stable_ties()
    {
        List<SmokeParcelReplica> replicas = new List<SmokeParcelReplica>
        {
            Replica(20, 0),
            Replica(3, 1),
            Replica(3, -1),
            Replica(1, 0)
        };

        int culled = SmokeParcelReplicaSelection.CullAndSort(replicas, 0, 0, 0, 10);

        Assert.Equal(1, culled);
        Assert.Equal(1, replicas[0].PositionX);
        Assert.Equal(-1, replicas[1].PositionZ);
        Assert.Equal(1, replicas[2].PositionZ);
    }

    [Fact]
    public void Unsorted_client_selection_culls_without_changing_parcel_order()
    {
        List<SmokeParcelReplica> replicas = new List<SmokeParcelReplica>
        {
            Replica(3, 1), Replica(20, 0), Replica(1, 0), Replica(3, -1)
        };

        int culled = SmokeParcelReplicaSelection.CullAndSort(replicas, 0, 0, 0, 10, sortByDistance: false);

        Assert.Equal(1, culled);
        Assert.Equal(new[] { 3d, 1d, 3d }, replicas.ConvertAll(replica => replica.PositionX));
        Assert.Equal(new[] { 1d, 0d, -1d }, replicas.ConvertAll(replica => replica.PositionZ));
    }

    [Fact]
    public void Interrupted_unsorted_selection_resumes_after_the_last_attempted_parcel()
    {
        Assert.Equal(2, SmokeParcelReplicaSelection.NextStartIndex(1, 3));
        Assert.Equal(0, SmokeParcelReplicaSelection.NextStartIndex(2, 3));
        Assert.Equal(0, SmokeParcelReplicaSelection.NextStartIndex(0, 0));
    }

    private static SmokeParcelReplicationBatch Batch(
        uint revision, int partIndex, int partCount, params (SmokeParcelHandle, SmokeParcelReplicationSource)[] records)
    {
        return new SmokeParcelReplicationBatch
        {
            Revision = revision,
            PartIndex = partIndex,
            PartCount = partCount,
            PackedRecords = PackedRecords.Pack(records)
        };
    }

    private static (SmokeParcelHandle, SmokeParcelReplicationSource) Record(
        SmokeParcelHandle handle, double positionX, double velocityX)
    {
        return (handle, new SmokeParcelReplicationSource(positionX, 2, 3, velocityX, 5, 6, 8, 900, 0.4f, 0.2f, 0.1f, true));
    }

    private static SmokeParcelReplicationBatch ManyRecordBatch(uint revision, int recordCount)
    {
        (SmokeParcelHandle, SmokeParcelReplicationSource)[] records = new (SmokeParcelHandle, SmokeParcelReplicationSource)[recordCount];
        for (int index = 0; index < recordCount; index++) records[index] = Record(new SmokeParcelHandle((uint)index, 1), index, 0);
        return Batch(revision, 0, 1, records);
    }

    private static SmokeParcelReplicationSource Source(double positionX)
    {
        return new SmokeParcelReplicationSource(positionX, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, false);
    }

    private static SmokeParcelReplica Replica(double positionX, double positionZ)
    {
        return new SmokeParcelReplica(positionX, 0, positionZ, 0, 0, 0, 1, 1, 0, 0, 0, false);
    }
}
