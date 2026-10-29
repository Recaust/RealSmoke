using System;
using System.Collections.Generic;
using System.IO;
using ProtoBuf;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelPacketWriterTest
{
    private const float EffectiveDistance = 240;

    [Fact]
    public void Assembled_packet_decodes_to_the_same_revision_as_direct_serialization()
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
        (SmokeParcelHandle, SmokeParcelReplicationSource)[] directRecords = new (SmokeParcelHandle, SmokeParcelReplicationSource)[handles.Count];
        for (int index = 0; index < handles.Count; index++) directRecords[index] = (handles[index], sources[index]);
        Assert.Equal(PackedRecords.Pack(directRecords), received.PackedRecords);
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
    public void A_parcel_is_encoded_again_only_once_its_state_has_changed()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(2);
        List<byte[]> packets = new List<byte[]>();
        writer.Write(1, EffectiveDistance, handles, sources, packets);

        sources[0] = Source(42);
        writer.Write(2, EffectiveDistance, handles, sources, packets);

        Assert.Equal(42, PackedRecords.Unpack(Decode(packets[0]))[0].PositionX);
        Assert.Equal(handles.Count + 1, writer.EncodedRecordCount);
    }

    [Fact]
    public void A_reused_slot_is_encoded_for_its_new_parcel_even_with_the_same_state()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource> { Source(1) };
        List<byte[]> packets = new List<byte[]>();
        writer.Write(1, EffectiveDistance, new List<SmokeParcelHandle> { new SmokeParcelHandle(4, 1) }, sources, packets);

        SmokeParcelHandle reused = new SmokeParcelHandle(4, 2);
        writer.Write(2, EffectiveDistance, new List<SmokeParcelHandle> { reused }, sources, packets);

        Assert.Equal(reused, PackedRecords.Unpack(Decode(packets[0]))[0].Handle);
    }

    [Fact]
    public void A_parcel_with_an_unknown_environment_temperature_is_not_encoded_again_while_unchanged()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        List<SmokeParcelHandle> handles = new List<SmokeParcelHandle> { new SmokeParcelHandle(1, 1) };
        List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource>
        {
            new SmokeParcelReplicationSource(1, 2, 3, 0, 0, 0, 10, 100, 0, 0, 0, false, float.NaN)
        };
        List<byte[]> packets = new List<byte[]>();

        writer.Write(1, EffectiveDistance, handles, sources, packets);
        writer.Write(2, EffectiveDistance, handles, sources, packets);

        Assert.Equal(1, writer.EncodedRecordCount);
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
    public void Parts_can_be_encoded_one_at_a_time_without_touching_later_records()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter(partRecordByteBudget: SmokeParcelRecordCodec.RecordLength);
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(3);

        byte[] first = writer.WritePart(1, EffectiveDistance, handles, sources, 0);
        Assert.Equal(1, writer.EncodedRecordCount);
        Assert.Equal(handles[0], Assert.Single(PackedRecords.Unpack(Decode(first))).Handle);

        byte[] second = writer.WritePart(1, EffectiveDistance, handles, sources, 1);
        Assert.Equal(2, writer.EncodedRecordCount);
        Assert.Equal(handles[1], Assert.Single(PackedRecords.Unpack(Decode(second))).Handle);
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
    public void A_revision_of_the_same_size_reuses_its_packets_and_allocates_nothing()
    {
        const int PartCount = 3;
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter(partRecordByteBudget: SmokeParcelRecordCodec.RecordLength * 2);
        (List<SmokeParcelHandle> handles, _) = Parcels(2 * PartCount);
        List<byte[]> packets = new List<byte[]>();
        const int SecondStateShift = 2;
        MeasureFreshStates(writer, SecondStateShift - 1, handles, packets);

        long allocated = MeasureFreshStates(writer, SecondStateShift, handles, packets);

        Assert.Equal(PartCount, packets.Count);
        Assert.Equal(0, allocated);
        Assert.Equal(handles[0].SlotId + SecondStateShift, PackedRecords.Unpack(Decode(packets[0]))[0].PositionX);
    }

    [Fact]
    public void A_part_whose_size_changed_still_decodes_whole()
    {
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        (List<SmokeParcelHandle> handles, List<SmokeParcelReplicationSource> sources) = Parcels(4);
        List<byte[]> packets = new List<byte[]>();
        writer.Write(1, EffectiveDistance, handles, sources, packets);

        writer.Write(2, EffectiveDistance, handles.GetRange(0, 2), sources.GetRange(0, 2), packets);

        Assert.Equal(handles.GetRange(0, 2), PackedRecords.Unpack(Decode(Assert.Single(packets))).ConvertAll(record => record.Handle));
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

    private static long MeasureFreshStates(SmokeParcelPacketWriter writer, int stateShift,
        List<SmokeParcelHandle> handles, List<byte[]> packets)
    {
        List<SmokeParcelReplicationSource> sources = handles.ConvertAll(handle => Source(handle.SlotId + stateShift));
        long before = GC.GetAllocatedBytesForCurrentThread();
        writer.Write(2, EffectiveDistance, handles, sources, packets);
        return GC.GetAllocatedBytesForCurrentThread() - before;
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
