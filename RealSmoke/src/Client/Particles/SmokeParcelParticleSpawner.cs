using System;
using System.Collections.Generic;
using RealSmoke.Config;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public sealed class SmokeParcelParticleSpawner
{
    public const int SliceMilliseconds = 10;
    private const int MaximumDecodeRecordsPerTick = 1024;
    private const int MaximumCyclePreparationItemsPerTick = 1024;
    private const int MaximumSpawnVisitsPerTick = 2048;
    private const float ThicknessAtDefaultSetting = 5f;
    private const float EmberTemperatureVariance = 0.3f;
    private const int MaximumEmberTemperature = 350;
    private const int HighEmberTemperature = 250;
    private const float EmberHueRange = 27f;
    private const float EmberHueVariance = 12f;
    private const float EmberQuantityBase = -0.2f;
    private const float EmberQuantityPerDegree = 0.003f;
    private const float EmberQuantityVariance = 0.19f;
    private const bool SortParcelsByDistance = false;
    private const float EstimatePassSeconds = 1f;
    private const int MaximumEstimatePlansPerTick = 512;

    private readonly ICoreClientAPI clientApi;
    private readonly float cycleSeconds;
    private readonly SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
    private readonly List<SmokeParcelReplica> cycleReplicas = new List<SmokeParcelReplica>();
    private List<SmokeParcelReplica> snapshotReplicas = new List<SmokeParcelReplica>();
    private List<SmokeParcelReplica> nextSnapshotReplicas = new List<SmokeParcelReplica>();
    private readonly Dictionary<SmokeParcelHandle, int> nextSnapshotIndexByHandle = new Dictionary<SmokeParcelHandle, int>();
    private readonly Dictionary<SmokeParcelHandle, float> spawnElapsedByParcel = new Dictionary<SmokeParcelHandle, float>();
    private readonly List<SmokeParcelHandle> expiredSpawnHandles = new List<SmokeParcelHandle>();
    private readonly Vec3d parcelPositionScratch = new Vec3d();
    private readonly SphereParticleSpawn[] batchRequests = new SphereParticleSpawn[SphereSmokeParticles.MaximumSpheresPerTick];
    private int nextUnsortedReplicaIndex;
    private int cycleStartIndex;
    private int cycleVisited;
    private float cycleElapsedSeconds;
    private float cycleStepSeconds;
    private float secondsSinceRoundStart;
    private bool isGatheringDone;
    private SphereParticleEstimate estimatePass;
    private int estimatePassIndex;
    private float estimatePassElapsedSeconds;
    private float spawnShare = 1f;
    private uint stagingRevision;
    private bool isStagingRevision;
    private SmokeParcelSpawnerPass lastPass;
    private SphereParticleSystem publishingSpheres;
    private Dictionary<SmokeParcelHandle, float>.Enumerator expiredSpawnCursor;
    private uint preparingRevision;
    private bool isPreparingCycle;
    private int preparationIndex;
    private double preparationCameraX;
    private double preparationCameraY;
    private double preparationCameraZ;
    private float preparationRenderRange;

    public int ReplicaCount => replicas.Count;

    public SmokeParcelParticleSpawner(ICoreClientAPI clientApi, float cycleSeconds)
    {
        this.clientApi = clientApi;
        this.cycleSeconds = cycleSeconds;
        cycleElapsedSeconds = cycleSeconds;
        cycleStepSeconds = cycleSeconds;
    }

    public void OnReplicationReceived(SmokeParcelReplicationBatch batch)
    {
        replicas.Queue(batch);
    }

    public void OnTick(float deltaTime)
    {
        if (clientApi.IsGamePaused) return;
        if (float.IsFinite(deltaTime) && deltaTime > 0) secondsSinceRoundStart += deltaTime;

        SphereParticleSystem spheres = clientApi.ModLoader.GetModSystem<SphereParticleSystem>();
        publishingSpheres = spheres;
        bool isPreparationDue = isPreparingCycle || cycleElapsedSeconds >= cycleSeconds;
        SmokeParcelSpawnerPass pass = SmokeParcelSpawnerSchedule.ChoosePass(
            replicas.HasCompleteRevision, isPreparationDue, lastPass);
        if (pass != SmokeParcelSpawnerPass.None) lastPass = pass;
        if (pass == SmokeParcelSpawnerPass.Decode) AdvanceRevisionDecode(spheres);

        if (!RealSmokeConfig.Instance.Enabled || spheres == null || spheres.LivePoolLimit == 0)
        {
            cycleElapsedSeconds = cycleSeconds;
            isPreparingCycle = false;
            return;
        }

        AdvanceEstimatePass(spheres, deltaTime);
        if (isPreparationDue && pass != SmokeParcelSpawnerPass.Preparation) return;
        if (cycleElapsedSeconds >= cycleSeconds && !isPreparingCycle && !TryBeginCycle(spheres)) return;
        if (isPreparingCycle && !ContinueCyclePreparation()) return;

        if (float.IsFinite(deltaTime) && deltaTime > 0) cycleElapsedSeconds += deltaTime;
        SpawnDueSlice(spheres);
    }

    private void AdvanceEstimatePass(SphereParticleSystem spheres, float deltaTime)
    {
        Vec3d cameraPosition = clientApi.World.Player?.Entity?.CameraPos;
        if (cameraPosition == null) return;

        estimatePass ??= new SphereParticleEstimate(SpawnRate(), cycleSeconds);
        if (float.IsFinite(deltaTime) && deltaTime > 0) estimatePassElapsedSeconds += deltaTime;
        int replicaCount = snapshotReplicas.Count;
        int targetPlanned = IntervalSlicing.TargetCompleted(replicaCount, estimatePassElapsedSeconds, EstimatePassSeconds);
        int dueCount = IntervalSlicing.BoundedDueCount(targetPlanned, estimatePassIndex, MaximumEstimatePlansPerTick);
        for (int planned = 0; planned < dueCount && estimatePassIndex < replicaCount; planned++)
        {
            SmokeParcelReplica replica = snapshotReplicas[estimatePassIndex++];
            if (SmokeParcelReplicaSelection.IsWithin(replica, cameraPosition.X, cameraPosition.Y, cameraPosition.Z,
                    spheres.RenderRange))
                estimatePass.Add(SphereSmokeParticles.PlanSpheres(replica));
        }

        if (estimatePassIndex < replicaCount || estimatePassElapsedSeconds < EstimatePassSeconds) return;
        spawnShare = SphereParticleBudget.ShareOfDemand(spheres.LivePoolLimit, estimatePass.LimitedAlive);
        estimatePass = null;
        estimatePassIndex = 0;
        estimatePassElapsedSeconds = 0;
    }

    private void AdvanceRevisionDecode(SphereParticleSystem spheres)
    {
        if (!isStagingRevision || stagingRevision != replicas.PendingRevision)
        {
            stagingRevision = replicas.PendingRevision;
            isStagingRevision = true;
            nextSnapshotReplicas.Clear();
            nextSnapshotIndexByHandle.Clear();
            spheres?.BeginParcelRevision();
        }

        if (!replicas.AdvancePending(MaximumDecodeRecordsPerTick, StageReplica)) return;

        RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer = (int)replicas.EffectiveDistance;
        (snapshotReplicas, nextSnapshotReplicas) = (nextSnapshotReplicas, snapshotReplicas);
        spheres?.CommitParcelRevision();
        isStagingRevision = false;
    }

    private void StageReplica(SmokeParcelReplica replica)
    {
        if (nextSnapshotIndexByHandle.TryGetValue(replica.Handle, out int index))
            nextSnapshotReplicas[index] = replica;
        else
        {
            nextSnapshotIndexByHandle.Add(replica.Handle, nextSnapshotReplicas.Count);
            nextSnapshotReplicas.Add(replica);
        }

        publishingSpheres?.AppendParcel(replica);
    }

    private bool TryBeginCycle(SphereParticleSystem spheres)
    {
        Vec3d cameraPosition = clientApi.World.Player?.Entity?.CameraPos;
        if (cameraPosition == null) return false;

        preparationCameraX = cameraPosition.X;
        preparationCameraY = cameraPosition.Y;
        preparationCameraZ = cameraPosition.Z;
        preparationRenderRange = spheres.RenderRange;
        preparingRevision = replicas.Revision;
        preparationIndex = 0;
        isGatheringDone = false;
        cycleReplicas.Clear();
        expiredSpawnHandles.Clear();
        expiredSpawnCursor = spawnElapsedByParcel.GetEnumerator();
        isPreparingCycle = true;
        return true;
    }

    private bool ContinueCyclePreparation()
    {
        // A newer revision ends gathering rather than restarting it, which would never finish while
        // revisions arrive quickly; the snapshot is nearest first, so the nearest smoke is kept.
        if (preparingRevision != replicas.Revision) isGatheringDone = true;
        int remaining = MaximumCyclePreparationItemsPerTick;
        while (!isGatheringDone && preparationIndex < snapshotReplicas.Count && remaining-- > 0)
        {
            SmokeParcelReplica replica = snapshotReplicas[preparationIndex++];
            if (SmokeParcelReplicaSelection.IsWithin(replica, preparationCameraX, preparationCameraY,
                    preparationCameraZ, preparationRenderRange))
                cycleReplicas.Add(replica);
        }

        if (preparationIndex >= snapshotReplicas.Count) isGatheringDone = true;
        if (!isGatheringDone) return false;
        while (remaining-- > 0 && expiredSpawnCursor.MoveNext())
        {
            SmokeParcelHandle handle = expiredSpawnCursor.Current.Key;
            if (!replicas.TryGet(handle, out _)) expiredSpawnHandles.Add(handle);
        }

        if (remaining < 0) return false;
        foreach (SmokeParcelHandle handle in expiredSpawnHandles) spawnElapsedByParcel.Remove(handle);
        isPreparingCycle = false;
        cycleStepSeconds = SmokeParcelSpawnerSchedule.CreditedRoundSeconds(secondsSinceRoundStart);
        secondsSinceRoundStart = 0;
        cycleElapsedSeconds = 0;
        cycleVisited = 0;
        cycleStartIndex = SortParcelsByDistance || cycleReplicas.Count == 0
            ? 0
            : nextUnsortedReplicaIndex % cycleReplicas.Count;
        return true;
    }

    private void SpawnDueSlice(SphereParticleSystem spheres)
    {
        Random random = clientApi.World.Rand;
        float spawnRate = SpawnRate() * spawnShare;
        int replicaCount = cycleReplicas.Count;
        int targetVisited = IntervalSlicing.TargetCompleted(replicaCount, cycleElapsedSeconds, cycleSeconds);
        int sliceCount = IntervalSlicing.BoundedDueCount(targetVisited, cycleVisited, MaximumSpawnVisitsPerTick);
        for (int visited = 0; visited < sliceCount; visited++)
        {
            if (!spheres.HasQueueRoomFor(SphereSmokeParticles.MaximumSpheresPerTick)) return;

            int replicaIndex = (cycleStartIndex + cycleVisited++) % replicaCount;
            nextUnsortedReplicaIndex = SmokeParcelReplicaSelection.NextStartIndex(replicaIndex, replicaCount);
            SmokeParcelReplica replica = cycleReplicas[replicaIndex];
            if (!spawnElapsedByParcel.TryGetValue(replica.Handle, out float elapsed))
                elapsed = SphereSmokeParticles.InitialSpawnElapsed;
            bool shouldSpawn = SphereSmokeParticles.ShouldSpawn(ref elapsed, cycleStepSeconds, spawnRate);
            spawnElapsedByParcel[replica.Handle] = elapsed;
            if (!shouldSpawn) continue;

            if (!TrySpawnSpheres(spheres, replica, random))
            {
                cycleVisited = replicaCount;
                return;
            }

            if (SphereSmokeParticles.ShouldSpawnEmbers(replica.IsSemiporous)) SpawnEmbers(replica, random);
        }
    }

    private static float SpawnRate() => RealSmokeClientConfig.Instance.ClientSmokeThickness / ThicknessAtDefaultSetting;

    private bool TrySpawnSpheres(SphereParticleSystem spheres, SmokeParcelReplica replica, Random random)
    {
        SphereParticlePlan plan = SphereSmokeParticles.PlanSpheres(replica);
        int sphereCount = plan.Count;

        float largestRadius = 0f;
        for (int sphereIndex = 0; sphereIndex < sphereCount; sphereIndex++)
        {
            batchRequests[sphereIndex] = SphereSmokeParticles.CreateSpawn(plan, random);
            largestRadius = Math.Max(largestRadius, batchRequests[sphereIndex].Radius);
        }

        parcelPositionScratch.Set(replica.PositionX, replica.PositionY, replica.PositionZ);
        SphereSpawnSites sites = spheres.MeasureSpawnSites(parcelPositionScratch, largestRadius, plan.SpawnSiteSpacing);
        for (int sphereIndex = 0; sphereIndex < sphereCount; sphereIndex++)
        {
            ref SphereParticleSpawn request = ref batchRequests[sphereIndex];
            if (!sites.TryPlace(ref request, random)) continue;
            SphereParticleFollowing.AttachSource(ref request, plan, replica);
            if (!spheres.Spawn(request)) return false;
        }

        return true;
    }

    private void SpawnEmbers(SmokeParcelReplica replica, Random random)
    {
        float temperature = SmokeThermodynamics.Temperature(
            replica.Amount, replica.Energy, replica.EnvironmentTemperature);
        float buoyancy = SmokeThermodynamics.Buoyancy(
            replica.Amount, replica.Energy, replica.EnvironmentTemperature);
        int randomizedTemperature = Math.Clamp(
            (int)(temperature * (1 + (random.NextDouble() - 0.5) * EmberTemperatureVariance)),
            0, MaximumEmberTemperature);
        NatFloat hue = NatFloat.createUniform(
            EmberHueRange * randomizedTemperature / MaximumEmberTemperature, EmberHueVariance);
        NatFloat quantity = NatFloat.createUniform(
            EmberQuantityBase + EmberQuantityPerDegree * (randomizedTemperature - HighEmberTemperature),
            EmberQuantityVariance);
        AdvancedParticleProperties embers = EmberParticles.Create(
            new Vec3d(replica.VelocityX, replica.VelocityY, replica.VelocityZ), buoyancy, hue, quantity)[0];
        embers.basePos.Set(replica.PositionX, replica.PositionY, replica.PositionZ);
        clientApi.World.SpawnParticles(embers, null);
    }
}

public enum SmokeParcelSpawnerPass
{
    None,
    Decode,
    Preparation
}

/// <summary>
/// A client tick listener runs once per rendered frame however short its interval, so decoding an
/// incoming revision and preparing a spawn cycle — both driven by the replication interval, and the
/// two costliest passes on the main thread — would otherwise fall on the same frame. One runs per
/// frame, and the one that did not run last frame wins contention so that neither starves at a frame
/// rate low enough for a revision's decode to outlast a cycle.
/// </summary>
public static class SmokeParcelSpawnerSchedule
{
    private const float LongestCreditedRoundSeconds = 2f;

    public static float CreditedRoundSeconds(float secondsSinceLastRound) =>
        float.IsNaN(secondsSinceLastRound) ? 0f : Math.Clamp(secondsSinceLastRound, 0f, LongestCreditedRoundSeconds);

    public static SmokeParcelSpawnerPass ChoosePass(bool decodeDue, bool preparationDue, SmokeParcelSpawnerPass lastPass)
    {
        if (!decodeDue) return preparationDue ? SmokeParcelSpawnerPass.Preparation : SmokeParcelSpawnerPass.None;
        if (!preparationDue) return SmokeParcelSpawnerPass.Decode;
        return lastPass == SmokeParcelSpawnerPass.Decode
            ? SmokeParcelSpawnerPass.Preparation
            : SmokeParcelSpawnerPass.Decode;
    }
}
