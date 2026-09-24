using System.Collections.Generic;
using System.IO;
using ProtoBuf;
using RealSmoke.Smoke.Simulation;
using Xunit.Abstractions;

namespace RealSmoke.Tests;

public class SmokeParcelWireTest
{
    private readonly ITestOutputHelper output;

    public SmokeParcelWireTest(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void Record_is_smaller_than_the_delta_era_layout_it_replaced()
    {
        SmokeParcelReplicationSource source = new SmokeParcelReplicationSource(
            51234.37, 118.62, -20481.11, 0.013, 0.42, -0.027, 23.5f, 18000, 0.62f, 0.08f, 0.21f, true, 14, 110, 121, true);
        DeltaEraRecord previous = DeltaEraRecord.From(1837, 12, source, lifetime: 37.3f);

        long currentBytes = SmokeParcelRecordCodec.RecordLength;
        long previousBytes = EncodedLength(previous);
        output.WriteLine($"record bytes: current {currentBytes}, delta-era {previousBytes}");

        Assert.True(currentBytes < previousBytes);
    }

    [Fact]
    public void Every_field_survives_the_record_round_trip()
    {
        SmokeParcelHandle handle = new SmokeParcelHandle(1837, 12);
        SmokeParcelReplicationSource source = new SmokeParcelReplicationSource(
            51234.37, 118.62, -20481.11, 0.013, 0.42, -0.027, 23.5f, 18000, 0.62f, 0.08f, 0.21f, true, 14, 110, 121, true);

        SmokeParcelReplica replica = RoundTrip(handle, source);

        Assert.Equal(handle, replica.Handle);
        Assert.Equal(source.PositionX, replica.PositionX);
        Assert.Equal(source.PositionY, replica.PositionY);
        Assert.Equal(source.PositionZ, replica.PositionZ);
        Assert.Equal((float)source.VelocityX, replica.VelocityX);
        Assert.Equal((float)source.VelocityY, replica.VelocityY);
        Assert.Equal((float)source.VelocityZ, replica.VelocityZ);
        Assert.Equal(source.Amount, replica.Amount);
        Assert.Equal(source.Energy, replica.Energy);
        Assert.Equal(source.CarbonContent, replica.CarbonContent);
        Assert.Equal(source.MoistureContent, replica.MoistureContent);
        Assert.Equal(source.UnburntContent, replica.UnburntContent);
        Assert.Equal(source.IsOutside, replica.IsOutside);
        Assert.Equal(source.EnvironmentTemperature, replica.EnvironmentTemperature);
        Assert.Equal(source.SourceBlockHeight, replica.SourceBlockHeight);
        Assert.Equal(source.HighestBlockHeightReached, replica.HighestBlockHeightReached);
        Assert.Equal(source.IsSemiporous, replica.IsSemiporous);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Each_flag_travels_independently(bool isOutside, bool isSemiporous)
    {
        SmokeParcelReplica replica = RoundTrip(default, new SmokeParcelReplicationSource(
            0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 0, isOutside, isSemiporous: isSemiporous));

        Assert.Equal(isOutside, replica.IsOutside);
        Assert.Equal(isSemiporous, replica.IsSemiporous);
    }

    [Fact]
    public void Non_finite_values_pass_through_unchanged_as_they_did_under_protobuf()
    {
        SmokeParcelReplica replica = RoundTrip(default, new SmokeParcelReplicationSource(
            double.NaN, double.PositiveInfinity, 0, double.NegativeInfinity, 0, 0, float.NaN, 1, 0, 0, 0, false));

        Assert.True(double.IsNaN(replica.PositionX));
        Assert.True(double.IsPositiveInfinity(replica.PositionY));
        Assert.True(double.IsNegativeInfinity(replica.VelocityX));
        Assert.True(float.IsNaN(replica.Amount));
    }

    [Fact]
    public void Velocity_survives_the_float_wire_within_float_precision()
    {
        SmokeParcelReplicationSource source = new SmokeParcelReplicationSource(
            0, 0, 0, 0.0123456789, -3.3333333, 1e-9, 1, 1, 0, 0, 0, false);

        SmokeParcelReplica replica = RoundTrip(default, source);

        Assert.Equal(source.VelocityX, replica.VelocityX, 1e-7);
        Assert.Equal(source.VelocityY, replica.VelocityY, 1e-6);
        Assert.Equal(source.VelocityZ, replica.VelocityZ, 1e-12);
    }

    private static long EncodedLength<T>(T message)
    {
        using MemoryStream wire = new MemoryStream();
        Serializer.Serialize(wire, message);
        return wire.Length;
    }

    private static SmokeParcelReplica RoundTrip(SmokeParcelHandle handle, SmokeParcelReplicationSource source)
    {
        return SmokeParcelRecordCodec.Read(PackedRecords.Pack((handle, source)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(128)]
    [InlineData(129)]
    public void Serialized_snapshot_round_trips_every_record_at_packet_boundaries(int recordCount)
    {
        (SmokeParcelHandle, SmokeParcelReplicationSource)[] records = new (SmokeParcelHandle, SmokeParcelReplicationSource)[recordCount];
        for (int index = 0; index < recordCount; index++)
        {
            records[index] = (new SmokeParcelHandle((uint)index, 1), new SmokeParcelReplicationSource(
                -index, 2, 3, 4, 5, 6, 7, 8, 0.2f, 0.3f, 0.4f, true, 10, 11, 12, true));
        }
        SmokeParcelReplicationBatch outgoing = new SmokeParcelReplicationBatch
        {
            Revision = 1,
            PartCount = 1,
            EffectiveDistance = 200,
            PackedRecords = PackedRecords.Pack(records)
        };

        using MemoryStream wire = new MemoryStream();
        Serializer.Serialize(wire, outgoing);
        wire.Position = 0;
        SmokeParcelReplicationBatch received = Serializer.Deserialize<SmokeParcelReplicationBatch>(wire);
        SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();

        List<SmokeParcelReplica> receivedRecords = PackedRecords.Unpack(received);
        Assert.Equal(recordCount, receivedRecords.Count);
        Assert.True(replicas.TryApply(received));
        List<SmokeParcelReplica> copied = new List<SmokeParcelReplica>();
        replicas.Copy(copied);
        Assert.Equal(recordCount, copied.Count);
        if (recordCount == 0) return;

        SmokeParcelHandle last = receivedRecords[recordCount - 1].Handle;
        Assert.True(replicas.TryGet(last, out SmokeParcelReplica replica));
        Assert.Equal(-(recordCount - 1), replica.PositionX);
        Assert.Equal(11, replica.SourceBlockHeight);
        Assert.True(replica.IsSemiporous);
    }

    [ProtoContract]
    public sealed class DeltaEraRecord
    {
        [ProtoMember(1)] public uint SlotId { get; set; }
        [ProtoMember(2)] public uint Generation { get; set; }
        [ProtoMember(3)] public bool IsRemoval { get; set; }
        [ProtoMember(4)] public DeltaEraState State { get; set; }

        public static DeltaEraRecord From(uint slotId, uint generation, SmokeParcelReplicationSource source, float lifetime)
        {
            return new DeltaEraRecord
            {
                SlotId = slotId,
                Generation = generation,
                State = new DeltaEraState
                {
                    PositionX = source.PositionX, PositionY = source.PositionY, PositionZ = source.PositionZ,
                    VelocityX = source.VelocityX, VelocityY = source.VelocityY, VelocityZ = source.VelocityZ,
                    Amount = source.Amount, Energy = source.Energy, CarbonContent = source.CarbonContent,
                    MoistureContent = source.MoistureContent, UnburntContent = source.UnburntContent, Lifetime = lifetime,
                    IsOutside = source.IsOutside, EnvironmentTemperature = source.EnvironmentTemperature,
                    SourceBlockHeight = source.SourceBlockHeight,
                    HighestBlockHeightReached = source.HighestBlockHeightReached, IsSemiporous = source.IsSemiporous
                }
            };
        }
    }

    [ProtoContract]
    public sealed class DeltaEraState
    {
        [ProtoMember(1)] public double PositionX { get; set; }
        [ProtoMember(2)] public double PositionY { get; set; }
        [ProtoMember(3)] public double PositionZ { get; set; }
        [ProtoMember(4)] public double VelocityX { get; set; }
        [ProtoMember(5)] public double VelocityY { get; set; }
        [ProtoMember(6)] public double VelocityZ { get; set; }
        [ProtoMember(7)] public float Amount { get; set; }
        [ProtoMember(8)] public float Energy { get; set; }
        [ProtoMember(9)] public float CarbonContent { get; set; }
        [ProtoMember(10)] public float MoistureContent { get; set; }
        [ProtoMember(11)] public float UnburntContent { get; set; }
        [ProtoMember(12)] public float Lifetime { get; set; }
        [ProtoMember(13)] public bool IsOutside { get; set; }
        [ProtoMember(14)] public float EnvironmentTemperature { get; set; }
        [ProtoMember(15)] public float SourceBlockHeight { get; set; }
        [ProtoMember(16)] public int HighestBlockHeightReached { get; set; }
        [ProtoMember(17)] public bool IsSemiporous { get; set; }
    }
}
