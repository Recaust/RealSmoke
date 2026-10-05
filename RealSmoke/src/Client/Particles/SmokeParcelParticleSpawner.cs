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

    private readonly ICoreClientAPI clientApi;
    private readonly float cycleSeconds;
    private readonly SmokeParcelReplicaStore replicas = new SmokeParcelReplicaStore();
    private readonly List<SmokeParcelReplica> cycleReplicas = new List<SmokeParcelReplica>();
    private readonly List<SmokeParcelReplica> snapshotReplicas = new List<SmokeParcelReplica>();
    private readonly Dictionary<SmokeParcelHandle, float> spawnElapsedByParcel = new Dictionary<SmokeParcelHandle, float>();
    private readonly List<SmokeParcelHandle> expiredSpawnHandles = new List<SmokeParcelHandle>();
    private readonly Vec3d parcelPositionScratch = new Vec3d();
    private readonly SphereParticleSpawn[] batchRequests = new SphereParticleSpawn[SphereSmokeParticles.MaximumSpheresPerTick];
    private int nextUnsortedReplicaIndex;
    private int cycleStartIndex;
    private int cycleVisited;
    private float cycleElapsedSeconds;
    private float cycleStepSeconds;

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
        if (replicas.TryApply(batch))
        {
            RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer = (int)replicas.EffectiveDistance;
            replicas.Copy(snapshotReplicas);
            clientApi.ModLoader.GetModSystem<SphereParticleSystem>()?.PublishParcels(snapshotReplicas);
        }
    }

    public void OnTick(float deltaTime)
    {
        if (clientApi.IsGamePaused) return;

        SphereParticleSystem spheres = clientApi.ModLoader.GetModSystem<SphereParticleSystem>();
        if (!RealSmokeConfig.Instance.Enabled || spheres == null || spheres.LivePoolLimit == 0)
        {
            cycleElapsedSeconds = cycleSeconds;
            return;
        }

        if (cycleElapsedSeconds >= cycleSeconds && !TryBeginCycle(spheres)) return;

        if (float.IsFinite(deltaTime) && deltaTime > 0) cycleElapsedSeconds += deltaTime;
        SpawnDueSlice(spheres);
    }

    private bool TryBeginCycle(SphereParticleSystem spheres)
    {
        cycleStepSeconds = cycleElapsedSeconds;
        cycleElapsedSeconds = 0;
        cycleVisited = 0;
        replicas.Copy(cycleReplicas);
        ForgetDepartedParcels();
        Vec3d cameraPosition = clientApi.World.Player?.Entity?.CameraPos;
        if (cameraPosition == null)
        {
            cycleElapsedSeconds = cycleSeconds;
            return false;
        }

        int culledParcels = SmokeParcelReplicaSelection.CullAndSort(
            cycleReplicas,
            cameraPosition.X,
            cameraPosition.Y,
            cameraPosition.Z,
            spheres.RenderRange, SortParcelsByDistance);
        spheres.RecordDistanceCulls(culledParcels);
        cycleStartIndex = SortParcelsByDistance || cycleReplicas.Count == 0
            ? 0
            : nextUnsortedReplicaIndex % cycleReplicas.Count;
        return true;
    }

    private void ForgetDepartedParcels()
    {
        expiredSpawnHandles.Clear();
        foreach (SmokeParcelHandle handle in spawnElapsedByParcel.Keys)
        {
            if (!replicas.TryGet(handle, out _)) expiredSpawnHandles.Add(handle);
        }

        foreach (SmokeParcelHandle handle in expiredSpawnHandles) spawnElapsedByParcel.Remove(handle);
    }

    private void SpawnDueSlice(SphereParticleSystem spheres)
    {
        Random random = clientApi.World.Rand;
        int smokeThickness = RealSmokeClientConfig.Instance.ClientSmokeThickness;
        float spawnRate = smokeThickness / ThicknessAtDefaultSetting;
        int replicaCount = cycleReplicas.Count;
        int targetVisited = IntervalSlicing.TargetCompleted(replicaCount, cycleElapsedSeconds, cycleSeconds);
        int sliceCount = targetVisited - cycleVisited;
        for (int visited = 0; visited < sliceCount; visited++)
        {
            int replicaIndex = (cycleStartIndex + cycleVisited++) % replicaCount;
            SmokeParcelReplica replica = cycleReplicas[replicaIndex];
            if (!spawnElapsedByParcel.TryGetValue(replica.Handle, out float elapsed))
                elapsed = SphereSmokeParticles.InitialSpawnElapsed;
            bool shouldSpawn = SphereSmokeParticles.ShouldSpawn(ref elapsed, cycleStepSeconds, spawnRate);
            spawnElapsedByParcel[replica.Handle] = elapsed;
            if (!shouldSpawn) continue;

            if (!TrySpawnSpheres(spheres, replica, random))
            {
                if (!SortParcelsByDistance)
                    nextUnsortedReplicaIndex = SmokeParcelReplicaSelection.NextStartIndex(replicaIndex, replicaCount);
                cycleVisited = replicaCount;
                return;
            }

            if (SphereSmokeParticles.ShouldSpawnEmbers(replica.IsSemiporous)) SpawnEmbers(replica, random);
        }
    }

    private bool TrySpawnSpheres(SphereParticleSystem spheres, SmokeParcelReplica replica, Random random)
    {
        SpherePuffPlan plan = SphereSmokeParticles.PlanSpheres(replica);
        int sphereCount = plan.Count;

        float largestRadius = 0f;
        for (int sphereIndex = 0; sphereIndex < sphereCount; sphereIndex++)
        {
            batchRequests[sphereIndex] = SphereSmokeParticles.CreateSpawn(plan, random);
            largestRadius = Math.Max(largestRadius, batchRequests[sphereIndex].Radius);
        }

        parcelPositionScratch.Set(replica.PositionX, replica.PositionY, replica.PositionZ);
        SphereSpawnSites sites = spheres.MeasureSpawnSites(parcelPositionScratch, largestRadius);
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
