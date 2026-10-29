using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public sealed class SphereParcelSnapshot
{
    private readonly Dictionary<SmokeParcelHandle, SmokeParcelReplica> parcels = new();

    public SphereParcelSnapshot(IReadOnlyList<SmokeParcelReplica> sources) => Replace(sources);

    public bool TryGet(SmokeParcelHandle handle, out SmokeParcelReplica source) => parcels.TryGetValue(handle, out source);

    // One replication producer and one simulation consumer own separate buffers between swaps.
    public sealed class Exchange
    {
        private readonly object swapLock = new();
        private SphereParcelSnapshot writable = new();
        private SphereParcelSnapshot pending = new();
        private bool hasPending;

        public SphereParcelSnapshot Current { get; private set; } = new();

        public void Publish(IReadOnlyList<SmokeParcelReplica> sources)
        {
            BeginPublish(sources.Count);
            for (int index = 0; index < sources.Count; index++) Append(sources[index]);
            CommitPublish();
        }

        public void BeginPublish(int capacity = 0) => writable.Begin(capacity);

        public void Append(in SmokeParcelReplica source) => writable.Append(source);

        public void CommitPublish()
        {
            lock (swapLock)
            {
                (writable, pending) = (pending, writable);
                hasPending = true;
            }
        }

        public bool Consume()
        {
            lock (swapLock)
            {
                if (!hasPending) return false;
                (Current, pending) = (pending, Current);
                hasPending = false;
                return true;
            }
        }
    }

    private SphereParcelSnapshot() { }

    private void Replace(IReadOnlyList<SmokeParcelReplica> sources)
    {
        Begin(sources.Count);
        for (int index = 0; index < sources.Count; index++) Append(sources[index]);
    }

    private void Begin(int capacity)
    {
        parcels.Clear();
        parcels.EnsureCapacity(capacity);
    }

    private void Append(in SmokeParcelReplica source)
    {
        if (IsFinite(source)) parcels[source.Handle] = source;
        else parcels.Remove(source.Handle);
    }

    private static bool IsFinite(in SmokeParcelReplica source) =>
        double.IsFinite(source.PositionX) && double.IsFinite(source.PositionY) && double.IsFinite(source.PositionZ)
        && double.IsFinite(source.VelocityX) && double.IsFinite(source.VelocityY) && double.IsFinite(source.VelocityZ);
}

public readonly struct SphereParticleFollowStep
{
    public const int UpdateGroupCount = 4;

    internal const float TransportResponseSeconds = 3.5f;
    internal const float DriftDecaySeconds = 2f;
    internal const float BrakeSeconds = 0.5f;

    public readonly int UpdateGroup;
    public readonly float Seconds;
    public readonly float TransportBlend;
    public readonly float DriftDecay;
    public readonly float BrakeDecay;

    public SphereParticleFollowStep(float seconds, int updateGroup = 0)
    {
        UpdateGroup = updateGroup;
        Seconds = SphereParticleMotion.NonNegativeFinite(seconds);
        TransportBlend = 1f - MathF.Exp(-Seconds / TransportResponseSeconds);
        DriftDecay = MathF.Exp(-Seconds / DriftDecaySeconds);
        BrakeDecay = MathF.Exp(-Seconds / BrakeSeconds);
    }
}

public struct SphereParticleFollowing
{
    internal const float MinimumSlackBlocks = 2f;
    private const float CorrectionResponseSeconds = 2f;
    internal const float MaximumCorrectionSpeed = 0.3f;
    internal const float MaximumExtrapolationSeconds = 0.2f;
    internal const float MaximumSnapshotAgeSeconds = 1f;
    internal const float MaximumExcessSeparationBlocks = 3.5f;
    internal const float BlockedExcessSeparationBlocks = 1f;
    internal const float BlockedMotionShare = 0.5f;
    internal const float MaximumBlockedSeconds = 0.3f;
    internal const float FadeOutSeconds = 0.4f;

    private SmokeParcelHandle sourceHandle;
    private int updateGroup;
    private float targetVelocityX, targetVelocityY, targetVelocityZ;
    private double correctionX, correctionY, correctionZ;
    private double offsetX, offsetY, offsetZ;
    private float transportX, transportY, transportZ;
    private float driftX, driftY, driftZ;
    private double excessSeparation;
    private float blockedSeconds;
    private float fadeOutElapsed;
    private float fadeOutDuration;
    private float sourceLossFadeOutSeconds;
    private float buoyancy;
    private bool isOutside;

    public bool IsAttached { get; private set; }
    public bool IsFadingOut { get; private set; }
    public bool IsExtrapolating { get; private set; }
    public bool IsStopped => IsFadingOut && !IsExtrapolating;
    public bool IsDrifting => IsFadingOut && IsExtrapolating;
    public float OpacityMultiplier => IsFadingOut ? Math.Max(0, 1f - fadeOutElapsed / fadeOutDuration) : 1f;

    public SphereParticleFollowing(in SphereParticleSpawn spawn, long spawnOrdinal = 0) : this()
    {
        IsAttached = spawn.HasSource;
        sourceHandle = spawn.SourceHandle;
        updateGroup = (int)((spawnOrdinal % SphereParticleFollowStep.UpdateGroupCount
            + SphereParticleFollowStep.UpdateGroupCount) % SphereParticleFollowStep.UpdateGroupCount);
        offsetX = spawn.PositionX - spawn.SourcePositionX;
        offsetY = spawn.PositionY - spawn.SourcePositionY;
        offsetZ = spawn.PositionZ - spawn.SourcePositionZ;
        driftX = FiniteVelocity(spawn.LocalDriftX);
        driftY = FiniteVelocity(spawn.LocalDriftY);
        driftZ = FiniteVelocity(spawn.LocalDriftZ);
        transportX = FiniteVelocity((double)spawn.VelocityX - driftX);
        transportY = FiniteVelocity((double)spawn.VelocityY - driftY);
        transportZ = FiniteVelocity((double)spawn.VelocityZ - driftZ);
        targetVelocityX = transportX;
        targetVelocityY = transportY;
        targetVelocityZ = transportZ;
        sourceLossFadeOutSeconds = spawn.SourceLossFadeOutSeconds;
        buoyancy = FiniteVelocity(spawn.Buoyancy);
    }

    public static void AttachSource(ref SphereParticleSpawn spawn, in SphereParticlePlan plan, in SmokeParcelReplica source)
    {
        spawn.HasSource = true;
        spawn.SourceHandle = source.Handle;
        spawn.SourcePositionX = source.PositionX;
        spawn.SourcePositionY = source.PositionY;
        spawn.SourcePositionZ = source.PositionZ;
        double offsetX = spawn.PositionX - source.PositionX;
        double offsetZ = spawn.PositionZ - source.PositionZ;
        double horizontalDistance = Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ);
        bool hasSpawnSide = double.IsFinite(horizontalDistance) && horizontalDistance > 0;
        spawn.RollAxisX = hasSpawnSide ? (float)(offsetZ / horizontalDistance) : 0;
        spawn.RollAxisY = hasSpawnSide ? 0 : 1;
        spawn.RollAxisZ = hasSpawnSide ? (float)(-offsetX / horizontalDistance) : 0;
        spawn.LocalDriftX = FiniteVelocity((double)spawn.VelocityX - plan.VelocityX);
        spawn.LocalDriftY = FiniteVelocity((double)spawn.VelocityY - plan.VelocityY);
        spawn.LocalDriftZ = FiniteVelocity((double)spawn.VelocityZ - plan.VelocityZ);
        spawn.VelocityX = FiniteVelocity(source.VelocityX + spawn.LocalDriftX);
        spawn.VelocityY = FiniteVelocity(source.VelocityY + spawn.LocalDriftY);
        spawn.VelocityZ = FiniteVelocity(source.VelocityZ + spawn.LocalDriftZ);
    }

    public void Advance(SphereParcelSnapshot snapshot, float snapshotAge, Vec3d position, float radius,
        in SphereParticleFollowStep step, Vec3f velocity)
    {
        if (!IsAttached) return;
        velocity.Set(0, 0, 0);
        if (step.Seconds <= 0) return;

        if (!IsFadingOut && !IsExtrapolating)
        {
            if (!float.IsFinite(snapshotAge) || snapshotAge > MaximumSnapshotAgeSeconds)
            {
                StartExtrapolating();
            }
            else if (step.UpdateGroup == updateGroup)
            {
                if (snapshot == null || !snapshot.TryGet(sourceHandle, out SmokeParcelReplica source))
                    StartDrifting();
                else
                    RefreshTarget(source, Math.Clamp(snapshotAge, 0, MaximumExtrapolationSeconds), position, radius);
            }
        }

        if (IsFadingOut) fadeOutElapsed = Math.Min(fadeOutDuration, fadeOutElapsed + step.Seconds);
        if (IsStopped) return;
        if (IsDrifting)
        {
            Drift(step, velocity);
            return;
        }

        transportX = Blend(transportX, targetVelocityX, step.TransportBlend);
        transportY = Blend(transportY, targetVelocityY, step.TransportBlend);
        transportZ = Blend(transportZ, targetVelocityZ, step.TransportBlend);
        driftX *= step.DriftDecay;
        driftY *= step.DriftDecay;
        driftZ *= step.DriftDecay;
        velocity.Set(FiniteVelocity(transportX + (double)driftX + correctionX),
            FiniteVelocity(transportY + (double)driftY + correctionY),
            FiniteVelocity(transportZ + (double)driftZ + correctionZ));
    }

    public void RecordCollisionSquared(double requestedLengthSquared, double removedLengthSquared, bool collided, float seconds)
    {
        if (!IsAttached || IsFadingOut || IsExtrapolating) return;
        bool stranded = collided && excessSeparation > BlockedExcessSeparationBlocks
            && requestedLengthSquared > 0
            && removedLengthSquared > requestedLengthSquared * (BlockedMotionShare * BlockedMotionShare);
        blockedSeconds = stranded ? blockedSeconds + SphereParticleMotion.NonNegativeFinite(seconds) : 0;
        if (blockedSeconds >= MaximumBlockedSeconds) StartFadingOut(FadeOutSeconds);
    }

    private void StartFadingOut(float seconds)
    {
        IsFadingOut = true;
        fadeOutDuration = float.IsFinite(seconds) && seconds > 0 ? seconds : FadeOutSeconds;
    }

    private void StartDrifting()
    {
        transportX = FiniteVelocity(transportX + (double)driftX);
        transportY = FiniteVelocity(transportY + (double)driftY);
        transportZ = FiniteVelocity(transportZ + (double)driftZ);
        driftX = driftY = driftZ = 0;
        StartExtrapolating();
        StartFadingOut(sourceLossFadeOutSeconds);
    }

    // Outdoors a parcel's sideways speed is mostly wind, which keeps blowing after the parcel is gone.
    private void Drift(in SphereParticleFollowStep step, Vec3f velocity)
    {
        if (!isOutside)
        {
            transportX *= step.BrakeDecay;
            transportZ *= step.BrakeDecay;
        }

        transportY = FiniteVelocity(transportY + (double)buoyancy * step.Seconds);
        velocity.Set(transportX, transportY, transportZ);
    }

    private void StartExtrapolating()
    {
        IsExtrapolating = true;
        targetVelocityX = transportX = FiniteVelocity(transportX + correctionX);
        targetVelocityY = transportY = FiniteVelocity(transportY + correctionY);
        targetVelocityZ = transportZ = FiniteVelocity(transportZ + correctionZ);
        correctionX = correctionY = correctionZ = 0;
        excessSeparation = 0;
        blockedSeconds = 0;
    }

    private void RefreshTarget(in SmokeParcelReplica source, float extrapolationSeconds, Vec3d position, float radius)
    {
        double errorX = source.PositionX + offsetX + source.VelocityX * extrapolationSeconds - position.X;
        double errorY = source.PositionY + offsetY + source.VelocityY * extrapolationSeconds - position.Y;
        double errorZ = source.PositionZ + offsetZ + source.VelocityZ * extrapolationSeconds - position.Z;
        double distanceSquared = errorX * errorX + errorY * errorY + errorZ * errorZ;
        double slack = Math.Max(MinimumSlackBlocks, SphereParticleMotion.NonNegativeFinite(radius));
        double fadeOutDistance = slack + MaximumExcessSeparationBlocks;
        excessSeparation = 0;
        if (!double.IsFinite(distanceSquared) || distanceSquared > fadeOutDistance * fadeOutDistance)
        {
            StartFadingOut(FadeOutSeconds);
            return;
        }

        double correction = 0;
        if (distanceSquared > slack * slack)
        {
            double distance = Math.Sqrt(distanceSquared);
            excessSeparation = distance - slack;
            correction = Math.Min(MaximumCorrectionSpeed, excessSeparation / CorrectionResponseSeconds) / distance;
        }

        isOutside = source.IsOutside;
        targetVelocityX = FiniteVelocity(source.VelocityX);
        targetVelocityY = FiniteVelocity(source.VelocityY);
        targetVelocityZ = FiniteVelocity(source.VelocityZ);
        correctionX = errorX * correction;
        correctionY = errorY * correction;
        correctionZ = errorZ * correction;
    }

    private static float Blend(float current, float target, float share) =>
        (float)(current * (1.0 - share) + target * (double)share);

    private static float FiniteVelocity(double value) =>
        double.IsFinite(value) && Math.Abs(value) <= float.MaxValue ? (float)value : 0;
}
