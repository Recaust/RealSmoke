using System;
using System.Collections.Generic;
using System.IO;
using ProtoBuf;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Xunit.Abstractions;

namespace RealSmoke.Tests;

public class SmokeParcelWireTest
{
    private const double HalfPositionStep = SmokeParcelRecordCodec.PositionResolution / 2;
    private const double HalfShareStep = 0.5 / byte.MaxValue;
    private const double HalfFloatRelativeError = 1.0 / 1024;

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
    public void Every_field_survives_the_record_round_trip_within_its_resolution()
    {
        SmokeParcelHandle handle = new SmokeParcelHandle(1837, 12);
        SmokeParcelReplicationSource source = new SmokeParcelReplicationSource(
            51234.37, 118.62, -20481.11, 0.013, 0.42, -0.027, 23.5f, 18000, 0.62f, 0.08f, 0.21f, true, 14, 110, 121, true);

        SmokeParcelReplica replica = RoundTrip(handle, source);

        Assert.Equal(handle, replica.Handle);
        Assert.Equal(source.PositionX, replica.PositionX, HalfPositionStep);
        Assert.Equal(source.PositionY, replica.PositionY, HalfPositionStep);
        Assert.Equal(source.PositionZ, replica.PositionZ, HalfPositionStep);
        Assert.Equal(source.VelocityX, replica.VelocityX, HalfFloatRelativeError);
        Assert.Equal(source.VelocityY, replica.VelocityY, HalfFloatRelativeError);
        Assert.Equal(source.VelocityZ, replica.VelocityZ, HalfFloatRelativeError);
        Assert.Equal(source.Amount, replica.Amount, source.Amount * HalfFloatRelativeError);
        Assert.Equal(source.CarbonContent, replica.CarbonContent, HalfShareStep);
        Assert.Equal(source.MoistureContent, replica.MoistureContent, HalfShareStep);
        Assert.Equal(source.UnburntContent, replica.UnburntContent, HalfShareStep);
        Assert.Equal(source.EnvironmentTemperature, replica.EnvironmentTemperature, source.EnvironmentTemperature * HalfFloatRelativeError);
        Assert.Equal(source.SourceBlockHeight, replica.SourceBlockHeight);
        Assert.Equal(source.HighestBlockHeightReached, replica.HighestBlockHeightReached);
        Assert.Equal(source.IsOutside, replica.IsOutside);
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

    [Theory]
    [InlineData(0)]
    [InlineData(0.5 / 256)]
    [InlineData(1.5 / 256)]
    [InlineData(-3.0 / 512)]
    [InlineData(118.62)]
    [InlineData(512000.123)]
    [InlineData(-512000.77)]
    [InlineData(1_023_999.999)]
    [InlineData(8_000_000.5)]
    [InlineData(-8_000_000.5)]
    public void Position_decodes_within_half_a_resolution_step_on_every_axis(double coordinate)
    {
        SmokeParcelReplica replica = RoundTrip(default, AtPosition(coordinate, coordinate, coordinate));

        Assert.Equal(coordinate, replica.PositionX, HalfPositionStep);
        Assert.Equal(coordinate, replica.PositionY, HalfPositionStep);
        Assert.Equal(coordinate, replica.PositionZ, HalfPositionStep);
    }

    [Theory]
    [InlineData(512000.001, 512000.002)]
    [InlineData(-0.001, 0.001)]
    [InlineData(-512000.004, -512000.003)]
    public void Position_encoding_never_reverses_the_order_of_two_parcels(double lower, double higher)
    {
        SmokeParcelReplica first = RoundTrip(default, AtPosition(lower, lower, lower));
        SmokeParcelReplica second = RoundTrip(default, AtPosition(higher, higher, higher));

        Assert.True(first.PositionX <= second.PositionX);
        Assert.True(first.PositionY <= second.PositionY);
        Assert.True(first.PositionZ <= second.PositionZ);
    }

    [Theory]
    [InlineData(1e12)]
    [InlineData(-1e12)]
    public void Position_beyond_the_encodable_range_saturates_instead_of_wrapping(double coordinate)
    {
        SmokeParcelReplica replica = RoundTrip(default, AtPosition(coordinate, coordinate, coordinate));

        Assert.Equal(Math.Sign(coordinate), Math.Sign(replica.PositionX));
        Assert.Equal(Math.Sign(coordinate), Math.Sign(replica.PositionY));
        Assert.True(Math.Abs(replica.PositionZ) > 8_000_000);
    }

    [Fact]
    public void Position_survives_the_full_packet_path_to_the_client_store()
    {
        SmokeParcelHandle handle = new SmokeParcelHandle(7, 3);
        SmokeParcelPacketWriter writer = new SmokeParcelPacketWriter();
        List<byte[]> packets = new List<byte[]>();
        writer.Write(1, 200, new List<SmokeParcelHandle> { handle },
            new List<SmokeParcelReplicationSource> { AtPosition(512003.4567, 131.0078, -498765.4321) }, packets);
        SmokeParcelReplicaStore store = new SmokeParcelReplicaStore();

        Assert.True(store.TryApply(Serializer.Deserialize<SmokeParcelReplicationBatch>(new MemoryStream(Assert.Single(packets)))));
        Assert.True(store.TryGet(handle, out SmokeParcelReplica replica));
        Assert.Equal(512003.4567, replica.PositionX, HalfPositionStep);
        Assert.Equal(131.0078, replica.PositionY, HalfPositionStep);
        Assert.Equal(-498765.4321, replica.PositionZ, HalfPositionStep);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_values_decode_finite(double value)
    {
        float single = (float)value;
        SmokeParcelReplica replica = RoundTrip(default, new SmokeParcelReplicationSource(
            value, value, value, value, value, value, single, single, single, single, single, false, single, single));

        Assert.All(new[] { replica.PositionX, replica.PositionY, replica.PositionZ, replica.VelocityX, replica.VelocityY,
                replica.VelocityZ, replica.Amount, replica.Energy, replica.CarbonContent, replica.MoistureContent,
                replica.UnburntContent, replica.EnvironmentTemperature, replica.SourceBlockHeight },
            decoded => Assert.True(double.IsFinite(decoded)));
    }

    [Theory]
    [InlineData(-5f, 0f)]
    [InlineData(1000f, SmokeParcelLimits.MaximumAmount)]
    public void Amount_outside_its_range_is_clamped(float amount, float expected)
    {
        Assert.Equal(expected, RoundTrip(default, WithHeat(amount, 100, 10)).Amount);
    }

    [Fact]
    public void Smallest_simulated_amount_does_not_round_away()
    {
        Assert.True(RoundTrip(default, WithHeat(SmokeThermodynamics.MinimumAmount, 100, 10)).Amount > 0);
    }

    [Theory]
    [InlineData(1e9)]
    [InlineData(-1e9)]
    public void Extreme_velocity_saturates_to_a_finite_value_with_its_sign(double velocity)
    {
        SmokeParcelReplica replica = RoundTrip(default, new SmokeParcelReplicationSource(
            0, 0, 0, velocity, velocity, velocity, 1, 1, 0, 0, 0, false));

        Assert.True(double.IsFinite(replica.VelocityX));
        Assert.Equal(Math.Sign(velocity), Math.Sign(replica.VelocityY));
    }

    [Theory]
    [InlineData(0.0002f, 300f, 14f)]
    [InlineData(0.01f, 900f, -20f)]
    [InlineData(23.5f, 120f, 14f)]
    [InlineData(64f, 1200f, 30f)]
    [InlineData(5f, 14f, 14f)]
    public void Buoyancy_after_the_wire_matches_the_server(float amount, float temperature, float environment)
    {
        SmokeParcelReplica replica = RoundTrip(default, WithHeat(amount, temperature, environment));

        float serverBuoyancy = SmokeThermodynamics.Buoyancy(amount, SmokeThermodynamics.Energy(temperature, amount), environment);
        float clientBuoyancy = SmokeThermodynamics.Buoyancy(replica.Amount, replica.Energy, replica.EnvironmentTemperature);
        float tolerance = (Math.Abs(temperature) + Math.Abs(environment)) * (float)HalfFloatRelativeError + 1e-3f;
        Assert.Equal(serverBuoyancy, clientBuoyancy, tolerance);
    }

    [Theory]
    [InlineData(5000.3, 4990.5f, 5012)]
    [InlineData(-40.2, -60f, -38)]
    [InlineData(118.62, 110f, 121)]
    public void Plume_climb_survives_at_any_world_height(double positionY, float sourceHeight, int highestReached)
    {
        SmokeParcelReplica replica = RoundTrip(default, new SmokeParcelReplicationSource(
            0, positionY, 0, 0, 0, 0, 1, 1, 0, 0, 0, false, 0, sourceHeight, highestReached));

        Assert.Equal(sourceHeight, replica.SourceBlockHeight);
        Assert.Equal(highestReached, replica.HighestBlockHeightReached);
    }

    [Fact]
    public void Unknown_source_height_decodes_as_no_climb()
    {
        SmokeParcelReplica replica = RoundTrip(default, new SmokeParcelReplicationSource(
            0, 100, 0, 0, 0, 0, 1, 1, 0, 0, 0, false, 0, float.NaN, 130));

        Assert.Equal(replica.HighestBlockHeightReached, replica.SourceBlockHeight);
    }

    private static SmokeParcelReplicationSource AtPosition(double x, double y, double z)
    {
        return new SmokeParcelReplicationSource(x, y, z, 0, 0, 0, 1, 1, 0, 0, 0, false);
    }

    private static SmokeParcelReplicationSource WithHeat(float amount, float temperature, float environment)
    {
        return new SmokeParcelReplicationSource(
            0, 0, 0, 0, 0, 0, amount, SmokeThermodynamics.Energy(temperature, amount), 0, 0, 0, false, environment);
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
        Assert.Equal(recordCount, replicas.Count);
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
