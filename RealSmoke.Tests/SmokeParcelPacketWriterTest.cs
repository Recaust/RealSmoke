using System;
using System.Collections.Generic;
using System.IO;
using ProtoBuf;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeParcelPacketWriterTest
{
    private const float EffectiveDistance = 240;

    [Fact]
    public void Assembled_packet_decodes_to_the_same_revision_as_direct_serialisation()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(3);
        List<byte[]> packets = new List<byte[]>();

        writer.Write(7, EffectiveDistance, handles, sources, packets);

        SmokeParcelReplicationBatch received = Decode(Assert.Single(packets));
        Assert.Equal(7u, received.Revision);
        Assert.Equal(0, received.PartIndex);
        Assert.Equal(1, received.PartCount);
        Assert.Equal(EffectiveDistance, received.EffectiveDistance);
        List<SmokeParcelReplica> records = PackedRecords.Unpack(received);
        Assert.Equal(handles, records.ConvertAll(record => record.Handle));
        for (int index = 0; index < handles.Count; index++)
        {
            SmokeParcelReplicationSource expected = sources[index];
            SmokeParcelReplica actual = records[index];
            Assert.Equal(expected.PositionX, actual.PositionX);
            Assert.Equal((float)expected.VelocityY, actual.VelocityY);
            Assert.Equal(expected.Amount, actual.Amount);
            Assert.Equal(expected.HighestBlockHeightReached, actual.HighestBlockHeightReached);
            Assert.Equal(expected.IsSemiporous, actual.IsSemiporous);
        }
    }

    [Fact]
    public void Second_player_in_the_same_step_reuses_every_encoded_record()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(5);
        List<byte[]> packets = new List<byte[]>();

        writer.Write(1, EffectiveDistance, handles, sources, packets);
        long encodedForFirstPlayer = writer.EncodedRecordCount;
        writer.Write(1, EffectiveDistance, handles.GetRange(1, 3), sources.GetRange(1, 3), packets);

        Assert.Equal(handles.Count, encodedForFirstPlayer);
        Assert.Equal(encodedForFirstPlayer, writer.EncodedRecordCount);
    }

    [Fact]
    public void New_physics_step_encodes_the_current_state()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(1);
        List<byte[]> packets = new List<byte[]>();
        writer.SyncToPhysicsStep(1);
        writer.Write(1, EffectiveDistance, handles, sources, packets);

        sources[0] = Source(42);
        writer.SyncToPhysicsStep(1);
        writer.Write(2, EffectiveDistance, handles, sources, packets);
        Assert.NotEqual(42, PackedRecords.Unpack(Decode(packets[0]))[0].PositionX);

        writer.SyncToPhysicsStep(2);
        writer.Write(3, EffectiveDistance, handles, sources, packets);
        Assert.Equal(42, PackedRecords.Unpack(Decode(packets[0]))[0].PositionX);
    }

    [Fact]
    public void Parts_stay_within_the_byte_budget_and_carry_every_record_once()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter(partRecordByteBudget: SmokeParcelRecordCodec.RecordLength * 3);
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(10);
        List<byte[]> packets = new List<byte[]>();

        writer.Write(1, EffectiveDistance, handles, sources, packets);

        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        List<SmokeParcelHandle> received = new List<SmokeParcelHandle>();
        for (int partIndex = 0; partIndex < packets.Count; partIndex++)
        {
            SmokeParcelReplicationBatch part = Decode(packets[partIndex]);
            Assert.Equal(partIndex, part.PartIndex);
            Assert.Equal(packets.Count, part.PartCount);
            List<SmokeParcelReplica> records = PackedRecords.Unpack(part);
            Assert.InRange(records.Count, 1, 3);
            received.AddRange(records.ConvertAll(record => record.Handle));
            Assert.Equal(partIndex == packets.Count - 1, replicas.TryApply(part));
        }

        Assert.Equal(4, packets.Count);
        Assert.Equal(handles, received);
    }

    [Fact]
    public void Record_larger_than_the_budget_still_travels_alone()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter(partRecordByteBudget: 1);
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(2);
        List<byte[]> packets = new List<byte[]>();

        writer.Write(1, EffectiveDistance, handles, sources, packets);

        Assert.Equal(2, packets.Count);
        Assert.All(packets, packet => Assert.Single(PackedRecords.Unpack(Decode(packet))));
    }

    [Fact]
    public void Encoding_allocates_only_the_packet_it_returns()
    {
        const int SmallRevision = 100;
        const int LargeRevision = 2 * SmallRevision;
        const int ArrayRoundingBytes = 16;
        // The minimum over several runs discards one-off runtime allocation (JIT, lazy caches).
        const int MeasurementAttempts = 5;
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(LargeRevision);
        List<byte[]> packets = new List<byte[]>();
        writer.SyncToPhysicsStep(0);
        writer.Write(1, EffectiveDistance, handles, sources, packets);

        List<SmokeParcelHandle> smallHandles = handles.GetRange(0, SmallRevision);
        List<SmokeParcelReplicationSource> smallSources = sources.GetRange(0, SmallRevision);
        long smallAllocated = long.MaxValue;
        long largeAllocated = long.MaxValue;
        int smallPacketBytes = 0;
        int largePacketBytes = 0;
        for (int attempt = 1; attempt <= MeasurementAttempts; attempt++)
        {
            (long small, smallPacketBytes) = MeasureFreshStep(writer, 2 * attempt, smallHandles, smallSources, packets);
            (long large, largePacketBytes) = MeasureFreshStep(writer, 2 * attempt + 1, handles, sources, packets);
            smallAllocated = Math.Min(smallAllocated, small);
            largeAllocated = Math.Min(largeAllocated, large);
        }

        Assert.Single(packets);
        Assert.InRange(largeAllocated - smallAllocated - (largePacketBytes - smallPacketBytes), -ArrayRoundingBytes, ArrayRoundingBytes);
    }

    [Fact]
    public void Budget_below_one_byte_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SmokeParcelPacketWriter(partRecordByteBudget: 0));
    }

    [Fact]
    public void Empty_revision_is_one_valid_part_that_clears_the_client()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(2);
        List<byte[]> packets = new List<byte[]>();
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
        writer.Write(1, EffectiveDistance, handles, sources, packets);
        Assert.True(replicas.TryApply(Decode(packets[0])));

        writer.Write(2, EffectiveDistance, new List<SmokeParcelHandle>(), new List<SmokeParcelReplicationSource>(), packets);

        SmokeParcelReplicationBatch empty = Decode(Assert.Single(packets));
        Assert.Equal(1, empty.PartCount);
        Assert.True(replicas.TryApply(empty));
        Assert.False(replicas.TryGet(handles[0], out _));
    }

    [Fact]
    public void Mismatched_parcel_and_source_counts_are_rejected()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(2);
        sources.RemoveAt(0);

        Assert.Throws<ArgumentException>(() => writer.Write(1, EffectiveDistance, handles, sources, new List<byte[]>()));
    }

    private static (long Allocated, int PacketBytes) MeasureFreshStep(SmokeParcelPacketWriter writer, long physicsStep,
        List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources, List<byte[]> packets)
    {
        writer.SyncToPhysicsStep(physicsStep);
        long before = GC.GetAllocatedBytesForCurrentThread();
        writer.Write(2, EffectiveDistance, handles, sources, packets);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        return (allocated, packets[0].Length);
    }

    private static SmokeParcelReplicationBatch Decode(byte[] packet)
    {
        using MemoryStream wire = new MemoryStream(packet);
        return Serializer.Deserialize<SmokeParcelReplicationBatch>(wire);
    }

    private static (List<SmokeParcelHandle>, List<SmokeParcelReplicationSource>) Parcels(int count)
    {
        List<SmokeParcelHandle> handles = new List<SmokeParcelHandle>();
        List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource>();
        for (int index = 0; index < count; index++)
        {
            handles.Add(new SmokeParcelHandle((uint)index + 1, 3));
            sources.Add(Source(index + 0.5));
        }

        return (handles, sources);
    }

    private static SmokeParcelReplicationSource Source(double positionX)
    {
        return new SmokeParcelReplicationSource(
            positionX, 70.25, -512.5, 0.1, 0.6, -0.2, 12, 9000, 0.7f, 0.1f, 0.2f, true, 18, 64, 71, true);
    }
}
