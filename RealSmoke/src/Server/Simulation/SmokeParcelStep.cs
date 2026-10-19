using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeParcelStep
{
    private const double SpreadSeparationSpeed = 0.1;

    public static bool ApplyDissipation(
        SmokeParcelStore store,
        int denseIndex,
        int smokeCount,
        int maximumSmokeCount,
        int rainfallDistance,
        bool hasRecentInteraction,
        bool isSettling,
        float dissipationRate,
        Func<double> nextRandom,
        SmokeParcelCommandBuffer commandBuffer)
    {
        store.GetVelocity(denseIndex, out double velocityX, out double velocityY, out double velocityZ);
        SmokeParcelDissipationDecision decision = SmokeParcelDissipation.Decide(
            store.Amounts[denseIndex],
            velocityX,
            velocityY,
            velocityZ,
            store.DissipationTimes[denseIndex],
            smokeCount,
            maximumSmokeCount,
            rainfallDistance,
            hasRecentInteraction,
            isSettling,
            dissipationRate,
            nextRandom);

        if (decision.ShouldDeactivate)
        {
            commandBuffer.QueueRemove(store.GetHandleAtDenseIndex(denseIndex));
            return true;
        }

        if (decision.ResetDissipationTimer)
        {
            store.DissipationTimes[denseIndex] = 0;
        }

        if (decision.AmountToRemove <= 0
            || !SmokeParcelOperations.TryReduceAmount(
                store.Amounts[denseIndex], store.Energies[denseIndex], decision.AmountToRemove,
                out float remainingAmount, out float remainingEnergy))
        {
            return false;
        }

        if (remainingAmount <= 0)
        {
            commandBuffer.QueueRemove(store.GetHandleAtDenseIndex(denseIndex));
            return true;
        }

        store.Amounts[denseIndex] = remainingAmount;
        store.Energies[denseIndex] = remainingEnergy;
        return false;
    }

    public static bool RemoveIfUnloaded(
        SmokeParcelStore store,
        int denseIndex,
        SmokeEnvironmentSample environment,
        SmokeParcelCommandBuffer commandBuffer)
    {
        if (environment.IsInLoadedChunk) return false;

        commandBuffer.QueueRemove(store.GetHandleAtDenseIndex(denseIndex));
        return true;
    }

    public static void ApplySpread(
        SmokeParcelStore store,
        int denseIndex,
        bool hasRecentInteraction,
        Func<double> nextRandom,
        SmokeParcelCommandBuffer commandBuffer)
    {
        // Crowded smoke does not spread, but its spread time is also what lets it merge, so it is
        // held at settled rather than restarted; a restart every interval kept crowds from ever merging.
        if (hasRecentInteraction)
        {
            store.SpreadTimes[denseIndex] = Math.Min(store.SpreadTimes[denseIndex], SmokeParcelSpread.SettleSeconds);
            return;
        }

        bool hasSpread = false;
        while (TrySpreadOnce(store, denseIndex, nextRandom(), nextRandom, commandBuffer))
        {
            hasSpread = true;
        }

        if (hasSpread) store.SpreadTimes[denseIndex] = 0;
    }

    private static bool TrySpreadOnce(
        SmokeParcelStore store,
        int denseIndex,
        double randomValue,
        Func<double> nextRandom,
        SmokeParcelCommandBuffer commandBuffer)
    {
        if (!SmokeParcelSpread.TryGetSplitAmount(
                store.Amounts[denseIndex], store.SpreadTimes[denseIndex], store.SemiporousStates[denseIndex],
                store.OutsideStates[denseIndex], randomValue, out int splitAmount)
            || !SmokeParcelOperations.TryReduceAmount(
                store.Amounts[denseIndex], store.Energies[denseIndex], splitAmount,
                out float remainingAmount, out float remainingEnergy))
        {
            return false;
        }

        float createdAmount = store.Amounts[denseIndex] - remainingAmount;
        float createdEnergy = store.Energies[denseIndex] - remainingEnergy;
        store.Amounts[denseIndex] = remainingAmount;
        store.Energies[denseIndex] = remainingEnergy;
        store.GetPosition(denseIndex, out double positionX, out double positionY, out double positionZ);
        store.GetVelocity(denseIndex, out double velocityX, out double velocityY, out double velocityZ);
        double separationAngle = nextRandom() * 2 * Math.PI;
        double createdVelocityX = velocityX - Math.Cos(separationAngle) * SpreadSeparationSpeed;
        double createdVelocityZ = velocityZ - Math.Sin(separationAngle) * SpreadSeparationSpeed;

        SmokeParcelState createdState = store.ReadDense(
            denseIndex,
            new FastVec3d(positionX, positionY, positionZ),
            new FastVec3d(createdVelocityX, velocityY, createdVelocityZ),
            new FastVec3d(positionX, positionY, positionZ));
        commandBuffer.QueueCreate(createdState with { Amount = createdAmount, Energy = createdEnergy, HasCollided = false });
        return true;
    }

    public static void Prepare(
        SmokeParcelStore store,
        int denseIndex,
        float deltaTime,
        SmokeEnvironmentSample environment,
        double randomX,
        double randomY,
        double randomZ,
        bool isSettling)
    {
        store.OutsideStates[denseIndex] = environment.IsOutside;
        if (environment.HasTemperature) store.EnvironmentTemperatures[denseIndex] = environment.Temperature;

        store.GetVelocity(denseIndex, out double velocityX, out double velocityY, out double velocityZ);
        SmokeMotion.ApplyNonWindForces(
            deltaTime,
            store.EnvironmentTemperatures[denseIndex],
            store.Amounts[denseIndex],
            store.Energies[denseIndex],
            randomX,
            randomY,
            randomZ,
            isSettling,
            ref velocityX,
            ref velocityY,
            ref velocityZ);
        store.SetVelocity(denseIndex, velocityX, velocityY, velocityZ);
    }

    public static void Complete(SmokeParcelStore store, int denseIndex, float deltaTime, SmokeEnvironmentSample environment)
    {
        if (!SmokeWindShelter.IsImmune(store.WindImmuneSteps[denseIndex]))
        {
            store.GetVelocity(denseIndex, out double velocityX, out double velocityY, out double velocityZ);
            SmokeMotion.ApplyWind(deltaTime, environment.WindSpeedX, environment.WindSpeedZ, ref velocityX, ref velocityZ);
            store.SetVelocity(denseIndex, velocityX, velocityY, velocityZ);
        }

        SmokeParcelLifecycle.Advance(store, denseIndex, deltaTime);
        SmokeParcelOperations.ApplyEnvironmentalHeatOrCold(store, denseIndex, deltaTime);
        float carbonDeltaTime = store.SemiporousStates[denseIndex] ? deltaTime * 2 : deltaTime;
        SmokeParcelOperations.LoseCarbon(store, denseIndex, carbonDeltaTime);
    }
}
