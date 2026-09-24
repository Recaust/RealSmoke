using System;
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
    [ProtoMember(6)] public List<SmokeParcelReplicationRecord> Records { get; set; } = new List<SmokeParcelReplicationRecord>();
    [ProtoMember(7)] public float EffectiveDistance { get; set; }
}

[ProtoContract]
public sealed class SmokeParcelReplicationRecord
{
    [ProtoMember(1)] public uint SlotId { get; set; }
    [ProtoMember(2)] public uint Generation { get; set; }
    [ProtoMember(4)] public SmokeParcelReplicationState State { get; set; }

    public static SmokeParcelReplicationRecord Create(SmokeParcelHandle handle, SmokeParcelReplicationState state)
    {
        return new SmokeParcelReplicationRecord { SlotId = handle.SlotId, Generation = handle.Generation, State = state };
    }

    public SmokeParcelHandle Handle => new SmokeParcelHandle(SlotId, Generation);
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

[ProtoContract]
public sealed class SmokeParcelReplicationState
{
    [ProtoMember(1)] public double PositionX { get; set; }
    [ProtoMember(2)] public double PositionY { get; set; }
    [ProtoMember(3)] public double PositionZ { get; set; }
    [ProtoMember(18)] public float VelocityX { get; set; }
    [ProtoMember(19)] public float VelocityY { get; set; }
    [ProtoMember(20)] public float VelocityZ { get; set; }
    [ProtoMember(7)] public float Amount { get; set; }
    [ProtoMember(8)] public float Energy { get; set; }
    [ProtoMember(9)] public float CarbonContent { get; set; }
    [ProtoMember(10)] public float MoistureContent { get; set; }
    [ProtoMember(11)] public float UnburntContent { get; set; }
    [ProtoMember(13)] public bool IsOutside { get; set; }
    [ProtoMember(14)] public float EnvironmentTemperature { get; set; }
    [ProtoMember(15)] public float SourceBlockHeight { get; set; }
    [ProtoMember(16)] public int HighestBlockHeightReached { get; set; }
    [ProtoMember(17)] public bool IsSemiporous { get; set; }

    public static SmokeParcelReplicationState From(in SmokeParcelReplicationSource source)
    {
        return new SmokeParcelReplicationState
        {
            PositionX = source.PositionX, PositionY = source.PositionY, PositionZ = source.PositionZ,
            VelocityX = (float)source.VelocityX, VelocityY = (float)source.VelocityY, VelocityZ = (float)source.VelocityZ,
            Amount = source.Amount, Energy = source.Energy, CarbonContent = source.CarbonContent,
            MoistureContent = source.MoistureContent, UnburntContent = source.UnburntContent,
            IsOutside = source.IsOutside, EnvironmentTemperature = source.EnvironmentTemperature,
            SourceBlockHeight = source.SourceBlockHeight, HighestBlockHeightReached = source.HighestBlockHeightReached,
            IsSemiporous = source.IsSemiporous
        };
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
            ApplyRecords(pendingParts[partIndex].Records);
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
        return batch != null && batch.PartCount > 0 && batch.PartIndex >= 0 && batch.PartIndex < batch.PartCount;
    }

    private void ApplyRecords(List<SmokeParcelReplicationRecord> records)
    {
        if (records == null) return;
        foreach (SmokeParcelReplicationRecord record in records)
        {
            if (record.State != null) replicas[record.Handle] = ToReplica(record.Handle, record.State);
        }
    }

    private static SmokeParcelReplica ToReplica(SmokeParcelHandle handle, SmokeParcelReplicationState state)
    {
        return new SmokeParcelReplica(state.PositionX, state.PositionY, state.PositionZ, state.VelocityX, state.VelocityY,
            state.VelocityZ, state.Amount, state.Energy, state.CarbonContent, state.MoistureContent, state.UnburntContent,
            state.IsOutside, state.EnvironmentTemperature,
            state.SourceBlockHeight, state.HighestBlockHeightReached, state.IsSemiporous, handle);
    }
}
