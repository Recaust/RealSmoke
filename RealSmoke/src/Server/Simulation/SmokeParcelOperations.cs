using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokeParcelTransferResult
{
    public SmokeParcelTransferResult(SmokeParcelState state, int transferredAmount, int remainingAmount)
    {
        State = state;
        TransferredAmount = transferredAmount;
        RemainingAmount = remainingAmount;
    }

    public SmokeParcelState State { get; }
    public int TransferredAmount { get; }
    public int RemainingAmount { get; }
}

public static class SmokeParcelOperations
{
    private const float EnvironmentalTemperatureRate = 0.07f;
    private const float CarbonLossRate = 0.15f;
    private const float MinimumCarbonLossTemperature = 70;
    private const float MaximumCarbonLossTemperature = 350;
    private const float UnburntRetention = 0.95f;
    private const float MaximumUnburntConversion = 0.7f;
    private const float UnburntTemperatureDivisor = 600;

    public static SmokeParcelState Create(
        FastVec3d position,
        FastVec3d velocity,
        int amount,
        float temperature,
        SmokeContent content,
        float sourceBlockHeight,
        int highestBlockHeight)
    {
        return new SmokeParcelState(
            position,
            velocity,
            position,
            amount,
            SmokeThermodynamics.Energy(temperature, amount),
            content.Carbon,
            content.Moisture,
            content.Unburnt,
            0,
            sourceBlockHeight,
            highestBlockHeight,
            false,
            false);
    }

    public static void ApplyEnvironmentalHeatOrCold(SmokeParcelStore store, int denseIndex, float deltaTime)
    {
        store.Energies[denseIndex] = CooledEnergy(
            store.Amounts[denseIndex],
            store.Energies[denseIndex],
            store.EnvironmentTemperatures[denseIndex],
            deltaTime);
    }

    public static void LoseCarbon(SmokeParcelStore store, int denseIndex, float deltaTime)
    {
        (float carbon, float unburnt) = CarbonLoss(
            store.Amounts[denseIndex],
            store.Energies[denseIndex],
            store.EnvironmentTemperatures[denseIndex],
            store.CarbonContents[denseIndex],
            store.UnburntContents[denseIndex],
            deltaTime);
        store.CarbonContents[denseIndex] = carbon;
        store.UnburntContents[denseIndex] = unburnt;
    }

    private static float CooledEnergy(float rawAmount, float rawEnergy, float rawEnvironmentTemperature, float deltaTime)
    {
        float amount = SafeAmount(rawAmount);
        float environmentTemperature = SafeEnvironmentTemperature(rawEnvironmentTemperature);
        if (amount == 0)
        {
            return 0;
        }

        float temperature = SmokeThermodynamics.Temperature(amount, rawEnergy, environmentTemperature);
        float safeDeltaTime = float.IsFinite(deltaTime) && deltaTime > 0 ? deltaTime : 0;
        float factor = MathF.Exp(-EnvironmentalTemperatureRate * safeDeltaTime);
        float cooledTemperature = environmentTemperature + (temperature - environmentTemperature) * factor;
        float energy = SmokeThermodynamics.Energy(cooledTemperature, amount);
        return float.IsFinite(energy) ? energy : 0;
    }

    private static (float Carbon, float Unburnt) CarbonLoss(
        float rawAmount,
        float rawEnergy,
        float rawEnvironmentTemperature,
        float rawCarbon,
        float rawUnburnt,
        float deltaTime)
    {
        float carbon = UnitInterval(rawCarbon);
        float unburnt = UnitInterval(rawUnburnt);
        float amount = SafeAmount(rawAmount);
        float environmentTemperature = SafeEnvironmentTemperature(rawEnvironmentTemperature);
        float temperature = SmokeThermodynamics.Temperature(amount, rawEnergy, environmentTemperature);
        float safeDeltaTime = float.IsFinite(deltaTime) && deltaTime > 0 ? deltaTime : 0;
        float lossTemperature = Math.Clamp(temperature, MinimumCarbonLossTemperature, MaximumCarbonLossTemperature);
        float divisor = MathF.Pow(1 + CarbonLossRate * lossTemperature / MaximumCarbonLossTemperature, safeDeltaTime);
        float remainingCarbon = divisor > 0 && float.IsFinite(divisor) ? carbon / divisor : carbon;
        remainingCarbon = UnitInterval(remainingCarbon);
        float conversion = Math.Min(
            MaximumUnburntConversion,
            MaximumUnburntConversion - temperature / UnburntTemperatureDivisor);
        float resultingUnburnt = UnburntRetention * unburnt + (carbon - remainingCarbon) * conversion;
        return (remainingCarbon, UnitInterval(resultingUnburnt));
    }

    private static float SafeAmount(float amount)
    {
        return float.IsFinite(amount) && amount >= SmokeThermodynamics.MinimumAmount ? amount : 0;
    }

    private static float SafeEnvironmentTemperature(float environmentTemperature)
    {
        return float.IsFinite(environmentTemperature) ? environmentTemperature : 0;
    }

    public static bool TryReduceAmount(float amount, float energy, float amountToRemove, out float remainingAmount, out float remainingEnergy)
    {
        remainingAmount = amount;
        remainingEnergy = energy;
        if (!float.IsFinite(amount) || amount <= 0 || amountToRemove <= 0)
        {
            return false;
        }

        float removed = Math.Min(amountToRemove, amount);
        if (removed >= amount)
        {
            remainingAmount = 0;
            remainingEnergy = 0;
            return true;
        }

        remainingAmount = amount - removed;
        remainingEnergy = float.IsFinite(energy) ? energy * remainingAmount / amount : 0;
        return true;
    }

    public static bool TryMerge(SmokeParcelState target, SmokeParcelState incoming, out SmokeParcelState result)
    {
        result = target;
        if (!CanMerge(target, incoming, out float totalAmount))
        {
            return false;
        }

        SmokeContent targetContent = new SmokeContent(
            target.CarbonContent,
            target.MoistureContent,
            target.UnburntContent);
        SmokeContent incomingContent = new SmokeContent(
            incoming.CarbonContent,
            incoming.MoistureContent,
            incoming.UnburntContent);
        SmokeContent mergedContent = MergeContent(targetContent, incomingContent, target.Amount, incoming.Amount, totalAmount);

        result = target with
        {
            Position = WeightedVector(target.Position, incoming.Position, target.Amount, incoming.Amount, totalAmount),
            Velocity = WeightedVector(target.Velocity, incoming.Velocity, target.Amount, incoming.Amount, totalAmount),
            PreviousPosition = WeightedVector(
                target.PreviousPosition, incoming.PreviousPosition, target.Amount, incoming.Amount, totalAmount),
            Amount = totalAmount,
            Energy = target.Energy + incoming.Energy,
            CarbonContent = mergedContent.Carbon,
            MoistureContent = mergedContent.Moisture,
            UnburntContent = mergedContent.Unburnt,
            SourceBlockHeight = Math.Min(target.SourceBlockHeight, incoming.SourceBlockHeight),
            HighestBlockHeightReached = Math.Max(target.HighestBlockHeightReached, incoming.HighestBlockHeightReached),
            WindShelteredSteps = Math.Max(target.WindShelteredSteps, incoming.WindShelteredSteps)
        };
        return true;
    }

    public static bool TrySplit(
        SmokeParcelState source,
        int requestedAmount,
        FastVec3d destination,
        FastVec3d destinationVelocity,
        out SmokeParcelState remaining,
        out SmokeParcelState created)
    {
        remaining = source;
        created = default;
        if (!CanSplit(source, requestedAmount, destination, destinationVelocity))
        {
            return false;
        }

        float createdAmount = requestedAmount;
        float createdEnergy = source.Energy * createdAmount / source.Amount;
        remaining = source with { Amount = source.Amount - createdAmount, Energy = source.Energy - createdEnergy };
        created = source with
        {
            Position = destination,
            Velocity = destinationVelocity,
            PreviousPosition = destination,
            Amount = createdAmount,
            Energy = createdEnergy,
            HasCollided = false
        };
        return true;
    }

    public static SmokeParcelTransferResult TransferInto(
        SmokeParcelState target,
        int offeredAmount,
        float temperature,
        SmokeContent arrivingContent)
    {
        int existingAmount = Math.Clamp((int)target.Amount, 0, SmokeParcelLimits.MaximumAmount);
        int availableCapacity = SmokeParcelLimits.MaximumAmount - existingAmount;
        int transferredAmount = Math.Min(Math.Max(offeredAmount, 0), availableCapacity);
        int resultingAmount = existingAmount + transferredAmount;
        SmokeContent resultingContent = new SmokeContent(
            target.CarbonContent,
            target.MoistureContent,
            target.UnburntContent).Merge(arrivingContent, transferredAmount, resultingAmount);
        float arrivingEnergy = float.IsFinite(temperature)
            ? SmokeThermodynamics.Energy(temperature, transferredAmount)
            : 0;

        SmokeParcelState result = target with
        {
            Amount = resultingAmount,
            Energy = target.Energy + arrivingEnergy,
            CarbonContent = resultingContent.Carbon,
            MoistureContent = resultingContent.Moisture,
            UnburntContent = resultingContent.Unburnt
        };
        return new SmokeParcelTransferResult(result, transferredAmount, offeredAmount - transferredAmount);
    }

    private static bool CanMerge(SmokeParcelState target, SmokeParcelState incoming, out float totalAmount)
    {
        totalAmount = target.Amount + incoming.Amount;
        return float.IsFinite(target.Amount)
            && float.IsFinite(incoming.Amount)
            && target.Amount > 0
            && incoming.Amount > 0
            && float.IsFinite(totalAmount)
            && totalAmount <= SmokeParcelLimits.MaximumAmount
            && float.IsFinite(target.Energy)
            && float.IsFinite(incoming.Energy)
            && IsFinite(target.Position)
            && IsFinite(incoming.Position)
            && IsFinite(target.Velocity)
            && IsFinite(incoming.Velocity)
            && IsFinite(target.PreviousPosition)
            && IsFinite(incoming.PreviousPosition);
    }

    private static bool CanSplit(SmokeParcelState source, int requestedAmount, FastVec3d destination, FastVec3d destinationVelocity)
    {
        return requestedAmount > 0
            && float.IsFinite(source.Amount)
            && source.Amount >= requestedAmount
            && float.IsFinite(source.Energy)
            && IsFinite(destination)
            && IsFinite(destinationVelocity);
    }

    private static SmokeContent MergeContent(
        SmokeContent target,
        SmokeContent incoming,
        float targetAmount,
        float incomingAmount,
        float totalAmount)
    {
        return new SmokeContent(
            WeightedValue(target.Carbon, incoming.Carbon, targetAmount, incomingAmount, totalAmount),
            WeightedValue(target.Moisture, incoming.Moisture, targetAmount, incomingAmount, totalAmount),
            WeightedValue(target.Unburnt, incoming.Unburnt, targetAmount, incomingAmount, totalAmount));
    }

    private static FastVec3d WeightedVector(FastVec3d target, FastVec3d incoming, float targetAmount, float incomingAmount, float totalAmount)
    {
        return new FastVec3d(
            WeightedValue((float)target.X, (float)incoming.X, targetAmount, incomingAmount, totalAmount),
            WeightedValue((float)target.Y, (float)incoming.Y, targetAmount, incomingAmount, totalAmount),
            WeightedValue((float)target.Z, (float)incoming.Z, targetAmount, incomingAmount, totalAmount));
    }

    private static float WeightedValue(float target, float incoming, float targetAmount, float incomingAmount, float totalAmount)
    {
        return (target * targetAmount + incoming * incomingAmount) / totalAmount;
    }

    private static bool IsFinite(FastVec3d vector)
    {
        return double.IsFinite(vector.X) && double.IsFinite(vector.Y) && double.IsFinite(vector.Z);
    }

    private static float UnitInterval(float value)
    {
        return float.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
    }
}
