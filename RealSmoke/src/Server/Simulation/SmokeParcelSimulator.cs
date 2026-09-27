using System;
using RealSmoke.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelSimulator : IDisposable
{
    private readonly SmokeChunkReads chunkReads;
    private readonly EnvironmentSampler environmentSampler;
    private readonly SmokeFlowField flowField;
    private readonly Random random;
    private readonly Func<double> nextRandom;

    public SmokeParcelSimulator(ICoreServerAPI serverApi)
    {
        if (serverApi == null)
        {
            throw new ArgumentNullException(nameof(serverApi));
        }

        chunkReads = new SmokeChunkReads(serverApi.World);
        environmentSampler = new EnvironmentSampler(serverApi.World.BlockAccessor, chunkReads);
        flowField = new SmokeFlowField(serverApi, chunkReads);
        random = new Random();
        nextRandom = random.NextDouble;
    }

    public void BeginStep()
    {
        chunkReads.BeginStep();
        environmentSampler.BeginStep();
        flowField.BeginStep();
    }

    public void Advance(
        SmokeParcelStore store,
        int denseIndex,
        float deltaTime,
        long physicsStepIndex,
        bool slowWorkDue,
        bool hasRecentInteraction,
        SmokeSpatialIndex spatialIndex,
        SmokeParcelCommandBuffer commandBuffer)
    {
        store.GetPosition(denseIndex, out double positionX, out double positionY, out double positionZ);
        SmokeEnvironmentSample environment = environmentSampler.Sample(positionX, positionY, positionZ);
        if (SmokeParcelStep.RemoveIfUnloaded(store, denseIndex, environment, commandBuffer)) return;

        SmokeParcelStep.Prepare(
            store,
            denseIndex,
            deltaTime,
            environment,
            random.NextDouble(),
            random.NextDouble(),
            random.NextDouble());
        Move(store, denseIndex, deltaTime, spatialIndex);
        store.UpdateAnchor(denseIndex, physicsStepIndex);
        SmokeParcelStep.Complete(store, denseIndex, deltaTime, environment);
        if (!slowWorkDue) return;

        bool removed = SmokeParcelStep.ApplyDissipation(
            store,
            denseIndex,
            store.Count,
            store.CapacityLimit,
            environment.RainfallDistance,
            hasRecentInteraction,
            RealSmokeConfig.Instance.DissipationRate,
            nextRandom,
            commandBuffer);

        if (!removed)
        {
            SmokeParcelStep.ApplySpread(store, denseIndex, hasRecentInteraction, nextRandom, commandBuffer);
        }
    }

    public void Dispose() => flowField.Dispose();

    public bool IsObstructed(SmokeParcelState first, SmokeParcelState second)
    {
        return SmokeDisplacement.IsTravelBlocked(
            first.Position.X, first.Position.Y, first.Position.Z,
            second.Position.X - first.Position.X, second.Position.Y - first.Position.Y, second.Position.Z - first.Position.Z,
            flowField.FieldAtLookup);
    }

    public bool IsTrapped(SmokeParcelState state, long physicsStepIndex)
    {
        if (SmokeParcelStagnation.IsStagnant(state.AnchoredAtStep, physicsStepIndex, SmokeController.StepSeconds))
        {
            return true;
        }

        FastVec3d position = state.Position;
        int cellX = (int)Math.Floor(position.X), cellY = (int)Math.Floor(position.Y), cellZ = (int)Math.Floor(position.Z);
        SmokeBlockField field = flowField.FieldAt(cellX, cellY, cellZ);
        int buoyancySign = SmokeMotion.BuoyancySign(
            SmokeThermodynamics.Buoyancy(state.Amount, state.Energy, state.EnvironmentTemperature));
        if (buoyancySign == 0) return false;

        int region = field.RegionAt(position.X - cellX, position.Y - cellY, position.Z - cellZ);
        return SmokeParcelInteraction.IsTrapped(buoyancySign, flowField.FlowOf(field, buoyancySign, region).Face,
            isStagnant: false);
    }

    private void Move(SmokeParcelStore store, int denseIndex, float deltaTime, SmokeSpatialIndex spatialIndex)
    {
        store.GetPosition(denseIndex, out double positionX, out double positionY, out double positionZ);
        int cellX = (int)Math.Floor(positionX), cellY = (int)Math.Floor(positionY), cellZ = (int)Math.Floor(positionZ);
        SmokeBlockField field = flowField.FieldAt(cellX, cellY, cellZ);
        store.SemiporousStates[denseIndex] = field.Cell.IsSemiporous;

        store.GetVelocity(denseIndex, out double velocityX, out double velocityY, out double velocityZ);
        Span<float> neighborAmounts = stackalloc float[SmokeCellFaces.FaceCount];
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            neighborAmounts[face] = spatialIndex.AmountInCell(cellX + normal.X, cellY + normal.Y, cellZ + normal.Z);
        }

        float ownCellAmount = spatialIndex.AmountInCell(cellX, cellY, cellZ);
        SmokeMotion.ApplyDensityPush(deltaTime, neighborAmounts, field.OpenFaces, ownCellAmount,
            ref velocityX, ref velocityY, ref velocityZ);
        if (field.Cell.IsSemiporous) SmokeCollisionRules.ClampSemiporousVelocity(ref velocityX, ref velocityY, ref velocityZ);
        store.SetVelocity(denseIndex, velocityX, velocityY, velocityZ);

        float buoyancy = SmokeThermodynamics.Buoyancy(
            store.Amounts[denseIndex], store.Energies[denseIndex], store.EnvironmentTemperatures[denseIndex]);
        int buoyancySign = SmokeMotion.BuoyancySign(buoyancy);
        int region = field.RegionAt(positionX - cellX, positionY - cellY, positionZ - cellZ);
        SmokeDisplacement.Advance(store, denseIndex, deltaTime, buoyancySign,
            flowField.FlowOf(field, buoyancySign, region), field, flowField.FieldAtLookup,
            SmokeCeilingLayer.RestingDepth(ownCellAmount, buoyancy), RealSmokeConfig.Instance.BuoyancyToFlowConversion);
    }

    public void RecordEnvironmentMetrics()
    {
        SmokePerformanceInstrumentation.RecordEnvironmentSamples(
            environmentSampler.CacheHits,
            environmentSampler.CacheMisses);
    }
}
