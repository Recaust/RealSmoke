using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using ProtoBuf;

namespace RealSmoke.Smoke.Simulation;

[ProtoContract]
public sealed class SmokeConfigUpdate
{
    [ProtoMember(1)] public bool Enabled { get; set; }
}

[ProtoContract]
public sealed class SmokeParcelCountReport
{
    [ProtoMember(1)] public int ServerParcelCount { get; set; }
}

[ProtoContract]
public sealed class SmokeParcelReplicationBatch
{
    [ProtoMember(SmokeParcelRecordCodec.RevisionFieldNumber)] public uint Revision { get; set; }
    [ProtoMember(SmokeParcelRecordCodec.PartIndexFieldNumber)] public int PartIndex { get; set; }
    [ProtoMember(SmokeParcelRecordCodec.PartCountFieldNumber)] public int PartCount { get; set; }
    [ProtoMember(SmokeParcelRecordCodec.EffectiveDistanceFieldNumber)] public float EffectiveDistance { get; set; }
    [ProtoMember(SmokeParcelRecordCodec.PackedRecordsFieldNumber)] public byte[] PackedRecords { get; set; }
}

[ProtoContract]
public sealed class SmokeParcelDebugBatch
{
    [ProtoMember(1)] public bool Enabled { get; set; }
    [ProtoMember(2)] public List<SmokeParcelDebugRecord> Records { get; set; } = new List<SmokeParcelDebugRecord>();
}

[ProtoContract]
public sealed class SmokeParcelDebugRecord
{
    [ProtoMember(1)] public double PositionX { get; set; }
    [ProtoMember(2)] public double PositionY { get; set; }
    [ProtoMember(3)] public double PositionZ { get; set; }
    [ProtoMember(4)] public double VelocityX { get; set; }
    [ProtoMember(5)] public double VelocityY { get; set; }
    [ProtoMember(6)] public double VelocityZ { get; set; }
    [ProtoMember(7)] public float Amount { get; set; }
}

public sealed class SmokeParcelDebugState
{
    private readonly List<SmokeParcelDebugRecord> records = new List<SmokeParcelDebugRecord>();

    public bool Enabled { get; private set; }
    public IReadOnlyList<SmokeParcelDebugRecord> Records => records;

    public void Apply(SmokeParcelDebugBatch batch)
    {
        Enabled = batch?.Enabled == true;
        records.Clear();
        if (Enabled && batch.Records != null) records.AddRange(batch.Records);
    }
}

/// <summary>
/// Fixed-layout little-endian parcel records, carried as one protobuf bytes field so that neither
/// side builds an object per record. Each field is quantized to what the particles can show, and
/// every conversion saturates rather than wraps, so no input decodes to a non-finite value.
/// </summary>
public static class SmokeParcelRecordCodec
{
    public const int RevisionFieldNumber = 1;
    public const int PartIndexFieldNumber = 4;
    public const int PartCountFieldNumber = 5;
    public const int EffectiveDistanceFieldNumber = 7;
    public const int PackedRecordsFieldNumber = 8;
    public const double PositionResolution = 1.0 / PositionStepsPerBlock;
    public const int RecordLength =
        2 * sizeof(uint) + PositionAxisCount * sizeof(int) + (VelocityComponentCount + HeatHalfCount) * HalfLength
        + ContentShareCount * sizeof(byte) + PlumeHeightCount * sizeof(short) + sizeof(byte);

    private const int PositionStepsPerBlock = 256;
    private const int PositionAxisCount = 3;
    private const int VelocityComponentCount = 3;
    private const int HeatHalfCount = 3;
    private const int HalfLength = 2;
    private const int ContentShareCount = 3;
    private const int PlumeHeightCount = 2;
    private const float SourceHeightStepsPerBlock = 8;
    private const float UnknownEnvironmentTemperature = 0;
    private const byte IsOutsideFlag = 1;
    private const byte IsSemiporousFlag = 2;

    public static bool IsWholeRecords(byte[] packed) => packed == null || packed.Length % RecordLength == 0;

    public static void Write(Span<byte> record, SmokeParcelHandle handle, in SmokeParcelReplicationSource source)
    {
        int positionY = ToFixedPoint(source.PositionY);
        int plumeReferenceHeight = PlumeReferenceHeight(positionY);
        float environmentTemperature = float.IsFinite(source.EnvironmentTemperature)
            ? source.EnvironmentTemperature
            : UnknownEnvironmentTemperature;
        float sourceHeight = float.IsFinite(source.SourceBlockHeight)
            ? source.SourceBlockHeight
            : source.HighestBlockHeightReached;

        int offset = 0;
        WriteUInt32(record, ref offset, handle.SlotId);
        WriteUInt32(record, ref offset, handle.Generation);
        WriteInt32(record, ref offset, ToFixedPoint(source.PositionX));
        WriteInt32(record, ref offset, positionY);
        WriteInt32(record, ref offset, ToFixedPoint(source.PositionZ));
        WriteHalf(record, ref offset, source.VelocityX);
        WriteHalf(record, ref offset, source.VelocityY);
        WriteHalf(record, ref offset, source.VelocityZ);
        WriteHalf(record, ref offset, Math.Clamp(ZeroIfNaN(source.Amount), 0, SmokeParcelLimits.MaximumAmount));
        WriteHalf(record, ref offset, SmokeThermodynamics.Temperature(source.Amount, source.Energy, environmentTemperature));
        WriteHalf(record, ref offset, environmentTemperature);
        record[offset++] = ToShareByte(source.CarbonContent);
        record[offset++] = ToShareByte(source.MoistureContent);
        record[offset++] = ToShareByte(source.UnburntContent);
        WriteInt16(record, ref offset, (sourceHeight - plumeReferenceHeight) * SourceHeightStepsPerBlock);
        WriteInt16(record, ref offset, (double)source.HighestBlockHeightReached - plumeReferenceHeight);
        record[offset] = (byte)((source.IsOutside ? IsOutsideFlag : 0) | (source.IsSemiporous ? IsSemiporousFlag : 0));
    }

    // Energy is rebuilt from the transmitted temperature: quantizing energy and amount separately
    // would compound both errors in the ratio the client takes to recover temperature.
    public static SmokeParcelReplica Read(ReadOnlySpan<byte> record)
    {
        int offset = 0;
        SmokeParcelHandle handle = new SmokeParcelHandle(ReadUInt32(record, ref offset), ReadUInt32(record, ref offset));
        int positionX = ReadInt32(record, ref offset);
        int positionY = ReadInt32(record, ref offset);
        int positionZ = ReadInt32(record, ref offset);
        float velocityX = ReadHalf(record, ref offset);
        float velocityY = ReadHalf(record, ref offset);
        float velocityZ = ReadHalf(record, ref offset);
        float amount = ReadHalf(record, ref offset);
        float temperature = ReadHalf(record, ref offset);
        float environmentTemperature = ReadHalf(record, ref offset);
        float carbonContent = FromShareByte(record[offset++]);
        float moistureContent = FromShareByte(record[offset++]);
        float unburntContent = FromShareByte(record[offset++]);
        int plumeReferenceHeight = PlumeReferenceHeight(positionY);
        float sourceHeight = plumeReferenceHeight + ReadInt16(record, ref offset) / SourceHeightStepsPerBlock;
        int highestHeightReached = plumeReferenceHeight + ReadInt16(record, ref offset);
        byte flags = record[offset];
        return new SmokeParcelReplica(FromFixedPoint(positionX), FromFixedPoint(positionY), FromFixedPoint(positionZ),
            velocityX, velocityY, velocityZ, amount, SmokeThermodynamics.Energy(temperature, amount),
            carbonContent, moistureContent, unburntContent, (flags & IsOutsideFlag) != 0,
            environmentTemperature, sourceHeight, highestHeightReached, (flags & IsSemiporousFlag) != 0, handle);
    }

    private static double ZeroIfNaN(double value) => double.IsNaN(value) ? 0 : value;

    private static int ToFixedPoint(double coordinate) =>
        (int)Math.Clamp(Math.Round(ZeroIfNaN(coordinate) * PositionStepsPerBlock), int.MinValue, int.MaxValue);

    private static double FromFixedPoint(int fixedPoint) => fixedPoint * PositionResolution;

    private static int PlumeReferenceHeight(int fixedPointY) => (int)Math.Floor(FromFixedPoint(fixedPointY));

    private static byte ToShareByte(float share) => (byte)Math.Round(Math.Clamp(ZeroIfNaN(share), 0, 1) * byte.MaxValue);

    private static float FromShareByte(byte share) => share / (float)byte.MaxValue;

    private static void WriteUInt32(Span<byte> record, ref int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(record.Slice(offset), value);
        offset += sizeof(uint);
    }

    private static void WriteInt32(Span<byte> record, ref int offset, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(record.Slice(offset), value);
        offset += sizeof(int);
    }

    private static void WriteInt16(Span<byte> record, ref int offset, double value)
    {
        short saturated = (short)Math.Clamp(Math.Round(ZeroIfNaN(value)), short.MinValue, short.MaxValue);
        BinaryPrimitives.WriteInt16LittleEndian(record.Slice(offset), saturated);
        offset += sizeof(short);
    }

    private static void WriteHalf(Span<byte> record, ref int offset, double value)
    {
        double saturated = Math.Clamp(ZeroIfNaN(value), -(double)Half.MaxValue, (double)Half.MaxValue);
        BinaryPrimitives.WriteHalfLittleEndian(record.Slice(offset), (Half)saturated);
        offset += HalfLength;
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> record, ref int offset)
    {
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(record.Slice(offset));
        offset += sizeof(uint);
        return value;
    }

    private static int ReadInt32(ReadOnlySpan<byte> record, ref int offset)
    {
        int value = BinaryPrimitives.ReadInt32LittleEndian(record.Slice(offset));
        offset += sizeof(int);
        return value;
    }

    private static short ReadInt16(ReadOnlySpan<byte> record, ref int offset)
    {
        short value = BinaryPrimitives.ReadInt16LittleEndian(record.Slice(offset));
        offset += sizeof(short);
        return value;
    }

    private static float ReadHalf(ReadOnlySpan<byte> record, ref int offset)
    {
        float value = (float)BinaryPrimitives.ReadHalfLittleEndian(record.Slice(offset));
        offset += HalfLength;
        return value;
    }
}

public readonly struct SmokeParcelReplicationSource : IEquatable<SmokeParcelReplicationSource>
{
    public SmokeParcelReplicationSource(
        double positionX, double positionY, double positionZ,
        double velocityX, double velocityY, double velocityZ,
        float amount, float energy, float carbonContent, float moistureContent,
        float unburntContent, bool isOutside, float environmentTemperature = 0,
        float sourceBlockHeight = 0, int highestBlockHeightReached = 0, bool isSemiporous = false)
    {
        PositionX = positionX; PositionY = positionY; PositionZ = positionZ;
        VelocityX = velocityX; VelocityY = velocityY; VelocityZ = velocityZ;
        Amount = amount; Energy = energy; CarbonContent = carbonContent; MoistureContent = moistureContent;
        UnburntContent = unburntContent; IsOutside = isOutside;
        EnvironmentTemperature = environmentTemperature;
        SourceBlockHeight = sourceBlockHeight;
        HighestBlockHeightReached = highestBlockHeightReached;
        IsSemiporous = isSemiporous;
    }

    public double PositionX { get; }
    public double PositionY { get; }
    public double PositionZ { get; }
    public double VelocityX { get; }
    public double VelocityY { get; }
    public double VelocityZ { get; }
    public float Amount { get; }
    public float Energy { get; }
    public float CarbonContent { get; }
    public float MoistureContent { get; }
    public float UnburntContent { get; }
    public bool IsOutside { get; }
    public float EnvironmentTemperature { get; }
    public float SourceBlockHeight { get; }
    public int HighestBlockHeightReached { get; }
    public bool IsSemiporous { get; }

    public bool Equals(SmokeParcelReplicationSource other) =>
        PositionX.Equals(other.PositionX) && PositionY.Equals(other.PositionY) && PositionZ.Equals(other.PositionZ)
        && VelocityX.Equals(other.VelocityX) && VelocityY.Equals(other.VelocityY) && VelocityZ.Equals(other.VelocityZ)
        && Amount.Equals(other.Amount) && Energy.Equals(other.Energy)
        && CarbonContent.Equals(other.CarbonContent) && MoistureContent.Equals(other.MoistureContent)
        && UnburntContent.Equals(other.UnburntContent) && IsOutside == other.IsOutside
        && EnvironmentTemperature.Equals(other.EnvironmentTemperature)
        && SourceBlockHeight.Equals(other.SourceBlockHeight)
        && HighestBlockHeightReached == other.HighestBlockHeightReached && IsSemiporous == other.IsSemiporous;

    public override bool Equals(object obj) => obj is SmokeParcelReplicationSource other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(PositionX, PositionY, PositionZ, Amount, Energy);
}

public readonly struct SmokeParcelReplica
{
    public SmokeParcelReplica(double positionX, double positionY, double positionZ, double velocityX, double velocityY,
        double velocityZ, float amount, float energy, float carbonContent, float moistureContent, float unburntContent,
        bool isOutside, float environmentTemperature = 0,
        float sourceBlockHeight = 0, int highestBlockHeightReached = 0, bool isSemiporous = false,
        SmokeParcelHandle handle = default)
    {
        PositionX = positionX; PositionY = positionY; PositionZ = positionZ;
        VelocityX = velocityX; VelocityY = velocityY; VelocityZ = velocityZ;
        Amount = amount; Energy = energy; CarbonContent = carbonContent; MoistureContent = moistureContent;
        UnburntContent = unburntContent; IsOutside = isOutside;
        EnvironmentTemperature = environmentTemperature;
        SourceBlockHeight = sourceBlockHeight;
        HighestBlockHeightReached = highestBlockHeightReached;
        IsSemiporous = isSemiporous;
        Handle = handle;
    }

    public double PositionX { get; }
    public double PositionY { get; }
    public double PositionZ { get; }
    public double VelocityX { get; }
    public double VelocityY { get; }
    public double VelocityZ { get; }
    public float Amount { get; }
    public float Energy { get; }
    public float CarbonContent { get; }
    public float MoistureContent { get; }
    public float UnburntContent { get; }
    public bool IsOutside { get; }
    public float EnvironmentTemperature { get; }
    public float SourceBlockHeight { get; }
    public int HighestBlockHeightReached { get; }
    public bool IsSemiporous { get; }
    public SmokeParcelHandle Handle { get; }
}

public static class SmokeParcelInterest
{
    private const double ExitDistanceMultiplier = 1.1;

    public static double QueryDistance(double effectiveDistance) => Math.Max(0, effectiveDistance) * ExitDistanceMultiplier;

    public static bool Contains(double distanceSquared, double effectiveDistance, bool wasInterested)
    {
        double distance = wasInterested ? QueryDistance(effectiveDistance) : Math.Max(0, effectiveDistance);
        return distanceSquared <= distance * distance;
    }
}

public static class SmokeParcelReplicaSelection
{
    private static double cameraX;
    private static double cameraY;
    private static double cameraZ;

    public static int CullAndSort(List<SmokeParcelReplica> replicas, double x, double y, double z, double effectiveDistance,
        bool sortByDistance = true)
    {
        if (replicas == null) throw new ArgumentNullException(nameof(replicas));

        double maximumDistanceSquared = Math.Max(0, effectiveDistance) * Math.Max(0, effectiveDistance);
        int originalCount = replicas.Count;
        replicas.RemoveAll(replica => DistanceSquared(replica, x, y, z) > maximumDistanceSquared);
        if (sortByDistance)
        {
            cameraX = x;
            cameraY = y;
            cameraZ = z;
            replicas.Sort(Compare);
        }
        return originalCount - replicas.Count;
    }

    public static int NextStartIndex(int attemptedIndex, int replicaCount)
    {
        return replicaCount > 0 ? (attemptedIndex + 1) % replicaCount : 0;
    }

    private static int Compare(SmokeParcelReplica first, SmokeParcelReplica second)
    {
        int distanceOrder = DistanceSquared(first, cameraX, cameraY, cameraZ)
            .CompareTo(DistanceSquared(second, cameraX, cameraY, cameraZ));
        if (distanceOrder != 0) return distanceOrder;
        int xOrder = first.PositionX.CompareTo(second.PositionX);
        if (xOrder != 0) return xOrder;
        int yOrder = first.PositionY.CompareTo(second.PositionY);
        return yOrder != 0 ? yOrder : first.PositionZ.CompareTo(second.PositionZ);
    }

    private static double DistanceSquared(SmokeParcelReplica replica, double x, double y, double z)
    {
        double dx = replica.PositionX - x;
        double dy = replica.PositionY - y;
        double dz = replica.PositionZ - z;
        return dx * dx + dy * dy + dz * dz;
    }
}

public sealed class SmokeParcelReplicaStore
{
    private readonly Dictionary<SmokeParcelHandle, SmokeParcelReplica> replicas = new Dictionary<SmokeParcelHandle, SmokeParcelReplica>();
    private readonly Dictionary<int, SmokeParcelReplicationBatch> pendingParts = new Dictionary<int, SmokeParcelReplicationBatch>();
    private uint pendingRevision;
    private int pendingPartCount;

    public uint Revision { get; private set; }
    public float EffectiveDistance { get; private set; }
    public int Count => replicas.Count;

    public bool TryApply(SmokeParcelReplicationBatch batch)
    {
        if (!IsWellFormed(batch) || batch.Revision <= Revision) return false;
        if (pendingParts.Count > 0 && batch.Revision != pendingRevision)
        {
            if (batch.Revision < pendingRevision) return false;
            pendingParts.Clear();
        }

        if (pendingParts.Count == 0)
        {
            pendingRevision = batch.Revision;
            pendingPartCount = batch.PartCount;
        }
        else if (batch.PartCount != pendingPartCount)
        {
            return false;
        }

        pendingParts[batch.PartIndex] = batch;
        if (pendingParts.Count != pendingPartCount) return false;

        replicas.Clear();
        for (int partIndex = 0; partIndex < pendingPartCount; partIndex++)
        {
            ApplyRecords(pendingParts[partIndex].PackedRecords);
        }

        Revision = pendingRevision;
        EffectiveDistance = batch.EffectiveDistance;
        pendingParts.Clear();
        return true;
    }

    public bool TryGet(SmokeParcelHandle handle, out SmokeParcelReplica replica)
    {
        return replicas.TryGetValue(handle, out replica);
    }

    public void Copy(List<SmokeParcelReplica> output)
    {
        if (output == null) throw new ArgumentNullException(nameof(output));

        output.Clear();
        output.AddRange(replicas.Values);
    }

    private static bool IsWellFormed(SmokeParcelReplicationBatch batch)
    {
        return batch != null && batch.PartCount > 0 && batch.PartIndex >= 0 && batch.PartIndex < batch.PartCount
            && SmokeParcelRecordCodec.IsWholeRecords(batch.PackedRecords);
    }

    private void ApplyRecords(byte[] packedRecords)
    {
        if (packedRecords == null) return;
        for (int offset = 0; offset < packedRecords.Length; offset += SmokeParcelRecordCodec.RecordLength)
        {
            SmokeParcelReplica replica = SmokeParcelRecordCodec.Read(packedRecords.AsSpan(offset, SmokeParcelRecordCodec.RecordLength));
            replicas[replica.Handle] = replica;
        }
    }
}
