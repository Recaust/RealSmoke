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
public sealed class SmokeParcelReplicationBatch
{
    [ProtoMember(1)] public uint Revision { get; set; }
    [ProtoMember(4)] public int PartIndex { get; set; }
    [ProtoMember(5)] public int PartCount { get; set; }
    [ProtoMember(7)] public float EffectiveDistance { get; set; }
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
/// side builds an object per record. Velocity travels as float, as it did under protobuf.
/// </summary>
public static class SmokeParcelRecordCodec
{
    public const int PackedRecordsFieldNumber = 8;
    public const int RecordLength =
        2 * sizeof(uint) + 3 * sizeof(double) + VelocityComponentCount * sizeof(float)
        + ScalarFloatCount * sizeof(float) + sizeof(int) + sizeof(byte);

    private const int VelocityComponentCount = 3;
    private const int ScalarFloatCount = 7;
    private const byte IsOutsideFlag = 1;
    private const byte IsSemiporousFlag = 2;

    public static bool IsWholeRecords(byte[] packed) => packed == null || packed.Length % RecordLength == 0;

    public static void Write(Span<byte> record, SmokeParcelHandle handle, in SmokeParcelReplicationSource source)
    {
        int offset = 0;
        WriteUInt32(record, ref offset, handle.SlotId);
        WriteUInt32(record, ref offset, handle.Generation);
        WriteDouble(record, ref offset, source.PositionX);
        WriteDouble(record, ref offset, source.PositionY);
        WriteDouble(record, ref offset, source.PositionZ);
        WriteSingle(record, ref offset, (float)source.VelocityX);
        WriteSingle(record, ref offset, (float)source.VelocityY);
        WriteSingle(record, ref offset, (float)source.VelocityZ);
        WriteSingle(record, ref offset, source.Amount);
        WriteSingle(record, ref offset, source.Energy);
        WriteSingle(record, ref offset, source.CarbonContent);
        WriteSingle(record, ref offset, source.MoistureContent);
        WriteSingle(record, ref offset, source.UnburntContent);
        WriteSingle(record, ref offset, source.EnvironmentTemperature);
        WriteSingle(record, ref offset, source.SourceBlockHeight);
        BinaryPrimitives.WriteInt32LittleEndian(record.Slice(offset), source.HighestBlockHeightReached);
        offset += sizeof(int);
        record[offset] = (byte)((source.IsOutside ? IsOutsideFlag : 0) | (source.IsSemiporous ? IsSemiporousFlag : 0));
    }

    public static SmokeParcelReplica Read(ReadOnlySpan<byte> record)
    {
        int offset = 0;
        SmokeParcelHandle handle = new SmokeParcelHandle(ReadUInt32(record, ref offset), ReadUInt32(record, ref offset));
        double positionX = ReadDouble(record, ref offset);
        double positionY = ReadDouble(record, ref offset);
        double positionZ = ReadDouble(record, ref offset);
        float velocityX = ReadSingle(record, ref offset);
        float velocityY = ReadSingle(record, ref offset);
        float velocityZ = ReadSingle(record, ref offset);
        float amount = ReadSingle(record, ref offset);
        float energy = ReadSingle(record, ref offset);
        float carbonContent = ReadSingle(record, ref offset);
        float moistureContent = ReadSingle(record, ref offset);
        float unburntContent = ReadSingle(record, ref offset);
        float environmentTemperature = ReadSingle(record, ref offset);
        float sourceBlockHeight = ReadSingle(record, ref offset);
        int highestBlockHeightReached = BinaryPrimitives.ReadInt32LittleEndian(record.Slice(offset));
        byte flags = record[offset + sizeof(int)];
        return new SmokeParcelReplica(positionX, positionY, positionZ, velocityX, velocityY, velocityZ,
            amount, energy, carbonContent, moistureContent, unburntContent, (flags & IsOutsideFlag) != 0,
            environmentTemperature, sourceBlockHeight, highestBlockHeightReached, (flags & IsSemiporousFlag) != 0, handle);
    }

    private static void WriteUInt32(Span<byte> record, ref int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(record.Slice(offset), value);
        offset += sizeof(uint);
    }

    private static void WriteDouble(Span<byte> record, ref int offset, double value)
    {
        BinaryPrimitives.WriteDoubleLittleEndian(record.Slice(offset), value);
        offset += sizeof(double);
    }

    private static void WriteSingle(Span<byte> record, ref int offset, float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(record.Slice(offset), value);
        offset += sizeof(float);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> record, ref int offset)
    {
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(record.Slice(offset));
        offset += sizeof(uint);
        return value;
    }

    private static double ReadDouble(ReadOnlySpan<byte> record, ref int offset)
    {
        double value = BinaryPrimitives.ReadDoubleLittleEndian(record.Slice(offset));
        offset += sizeof(double);
        return value;
    }

    private static float ReadSingle(ReadOnlySpan<byte> record, ref int offset)
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(record.Slice(offset));
        offset += sizeof(float);
        return value;
    }
}

public readonly struct SmokeParcelReplicationSource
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
