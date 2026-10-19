using System;
using System.Collections.Generic;
using RealSmoke.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelSimulator : IDisposable
{
    public const double BuoyancyToFlowConversion = 0.16;

    private readonly SmokeChunkReads chunkReads;
    private readonly EnvironmentSampler environmentSampler;
    private readonly SmokeFlowField flowField;
    private readonly Random random;
    private readonly Func<double> nextRandom;
    private readonly List<Action>[] upkeepPassesBySlice;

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

        List<Action> passes = new List<Action> { chunkReads.BeginStep };
        flowField.AddUpkeepPasses(passes);
        environmentSampler.AddUpkeepPasses(passes);
        upkeepPassesBySlice = new List<Action>[SmokeStepSlices.SliceCount];
        for (int slice = 0; slice < upkeepPassesBySlice.Length; slice++) upkeepPassesBySlice[slice] = new List<Action>();
        for (int pass = 0; pass < passes.Count; pass++)
        {
            upkeepPassesBySlice[SmokeCacheUpkeepSlices.SliceOfPass(passes.Count, pass, SmokeStepSlices.SliceCount)]
                .Add(passes[pass]);
        }
    }

    public void BeginSlice(int slice)
    {
        List<Action> duePasses = upkeepPassesBySlice[slice];
        for (int pass = 0; pass < duePasses.Count; pass++) duePasses[pass]();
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

        int cellX = (int)Math.Floor(positionX), cellY = (int)Math.Floor(positionY), cellZ = (int)Math.Floor(positionZ);
        SmokeBlockField field = flowField.FieldAt(cellX, cellY, cellZ);
        bool isSettling = HasNoWayOut(field, positionX, positionY, positionZ, store.Amounts[denseIndex],
            store.Energies[denseIndex], store.EnvironmentTemperatures[denseIndex]);
        SmokeParcelStep.Prepare(
            store,
            denseIndex,
            deltaTime,
            environment,
            random.NextDouble(),
            random.NextDouble(),
            random.NextDouble(),
            isSettling);
        bool isEscaping = Move(store, denseIndex, field, deltaTime, spatialIndex);
        store.UpdateAnchor(denseIndex, physicsStepIndex);
        store.WindImmuneSteps[denseIndex] = SmokeWindShelter.NextImmuneSteps(
            store.WindImmuneSteps[denseIndex], store.StepsSincePinned[denseIndex], isEscaping, SmokeController.StepSeconds);
        SmokeParcelStep.Complete(store, denseIndex, deltaTime, environment);
        if (!slowWorkDue) return;

        bool removed = SmokeParcelStep.ApplyDissipation(
            store,
            denseIndex,
            store.Count,
            store.CapacityLimit,
            environment.RainfallDistance,
            hasRecentInteraction,
            isSettling,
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
        SmokeBlockField field = flowField.FieldAt(
            (int)Math.Floor(position.X), (int)Math.Floor(position.Y), (int)Math.Floor(position.Z));
        return HasNoWayOut(field, position.X, position.Y, position.Z, state.Amount, state.Energy,
            state.EnvironmentTemperature);
    }

    // Unlike trapped, this excludes smoke that is merely stagnant: a slow queue toward an exit damped
    // to rest would stay stagnant, and so stay damped, clogging the exit.
    private bool HasNoWayOut(SmokeBlockField field, double positionX, double positionY, double positionZ,
        float amount, float energy, float environmentTemperature)
    {
        int buoyancySign = SmokeMotion.BuoyancySign(SmokeThermodynamics.Buoyancy(amount, energy, environmentTemperature));
        if (buoyancySign == 0) return false;

        int region = field.RegionAt(positionX - Math.Floor(positionX), positionY - Math.Floor(positionY),
            positionZ - Math.Floor(positionZ));
        return SmokeParcelInteraction.IsTrapped(buoyancySign, flowField.FlowOf(field, buoyancySign, region).Face,
            isStagnant: false);
    }

    private bool Move(SmokeParcelStore store, int denseIndex, SmokeBlockField field, float deltaTime,
        SmokeSpatialIndex spatialIndex)
    {
        store.GetPosition(denseIndex, out double positionX, out double positionY, out double positionZ);
        int cellX = (int)Math.Floor(positionX), cellY = (int)Math.Floor(positionY), cellZ = (int)Math.Floor(positionZ);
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
        return SmokeDisplacement.Advance(store, denseIndex, deltaTime, buoyancySign,
            flowField.FlowOf(field, buoyancySign, region), field, flowField.FieldAtLookup,
            SmokeCeilingLayer.RestingDepth(ownCellAmount, buoyancy), BuoyancyToFlowConversion);
    }
}
