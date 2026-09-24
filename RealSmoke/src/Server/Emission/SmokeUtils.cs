using System;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke;

public static class SmokeUtils
{
    public const int MinimumVentAmount = 3;
    public const float NearbyParcelRange = 0.615f;
    private const float UnburntShareOfRemainingFuel = 0.75f;
    private const int SmallEmitterMaximumProduction = 2;
    private const float SmallEmitterCatchUpChance = 0.33f;
    private const int ReleaseAfterProductionTicks = 2;
    private const int MultiVentHoldBackProductionTicks = 6;
    private const int MultiVentHoldBackMinimumVents = 4;
    private const int SingleVentBacklogTicks = 6;
    private const int MultiVentBacklogTicks = 24;
    private const int ContentTemperatureWeight = 3;
    private const float FullCarbonWeightedTemperature = 1750;
    private const float MoisturePerWeightedDegreeBelowFullCarbon = 0.0002f;
    private const double MultiVentScatter = 0.9;
    private const double HalfBlock = 0.5;
    private const double VentHeightBelowTarget = 0.35;
    private const double VentHorizontalSpeed = 0.5;
    private const double VentVerticalSpeed = 0.35;

    public static float CalculateUnburntContent(float carbonContent, float moistureContent)
    {
        return GameMath.Clamp(UnburntShareOfRemainingFuel * (1 - carbonContent - moistureContent), 0, 1);
    }

    public static SmokeContent ContentAtTemperature(int smokeTemperature)
    {
        long weightedTemperature = (long)smokeTemperature * ContentTemperatureWeight;
        float carbon = GameMath.Clamp(weightedTemperature / FullCarbonWeightedTemperature, 0, 1);
        float moisture = GameMath.Clamp(
            (FullCarbonWeightedTemperature - weightedTemperature) * MoisturePerWeightedDegreeBelowFullCarbon, 0, 1);
        return new SmokeContent(carbon, moisture, CalculateUnburntContent(carbon, moisture));
    }

    public static bool IsSmallEmitter(int baseSmokeProduction) => baseSmokeProduction <= SmallEmitterMaximumProduction;

    public static int SmokeProduction(int baseSmokeProduction, float smokeMultiplier)
    {
        return IsSmallEmitter(baseSmokeProduction)
            ? baseSmokeProduction
            : (int)Math.Ceiling(baseSmokeProduction * smokeMultiplier);
    }

    public static int SmallEmitterProduction(int storedSmoke, Func<float> nextRandom)
    {
        const int regularUnit = 1;
        bool catchesUp = storedSmoke + regularUnit < MinimumVentAmount && nextRandom() < SmallEmitterCatchUpChance;
        return catchesUp ? regularUnit * 2 : regularUnit;
    }

    public static bool HasEnoughToRelease(int storedSmoke, int smokeProduction)
    {
        return storedSmoke >= GameMath.Clamp(
            smokeProduction * ReleaseAfterProductionTicks, MinimumVentAmount, SmokeParcelLimits.MaximumAmount / 2);
    }

    public static bool MultiVentMayHoldBack(int storedSmoke, int smokeProduction)
    {
        return storedSmoke < GameMath.Clamp(
            smokeProduction * MultiVentHoldBackProductionTicks,
            MinimumVentAmount * MultiVentHoldBackMinimumVents,
            SmokeParcelLimits.MaximumAmount);
    }

    public static bool ShouldExtinguish(int storedSmoke, int smokeProduction, bool isMultiVent)
    {
        int backlogTicks = isMultiVent ? MultiVentBacklogTicks : SingleVentBacklogTicks;
        return storedSmoke > Math.Max(MinimumVentAmount * backlogTicks, smokeProduction * backlogTicks);
    }

    public static bool TryMultiVentSmoke(IBlockAccessor blockAccessor, ICoreServerAPI serverApi,
        BlockPos sourcePosition, BlockPos targetPosition, int temperature,
        int eachVentAmount, SmokeContent content, ref int releasableSmoke)
    {
        return TryVent(blockAccessor, serverApi, sourcePosition, targetPosition, temperature,
            Math.Max(eachVentAmount, MinimumVentAmount), content, true, ref releasableSmoke);
    }

    public static bool TryVentSmoke(IBlockAccessor blockAccessor, ICoreServerAPI serverApi,
        BlockPos sourcePosition, BlockPos targetPosition, int temperature,
        SmokeContent content, ref int releasableSmoke)
    {
        return TryVent(blockAccessor, serverApi, sourcePosition, targetPosition, temperature,
            SmokeParcelLimits.MaximumAmount, content, false, ref releasableSmoke);
    }

    public static BlockPos ChimneyOutputPosition(IBlockAccessor blockAccessor, BlockPos targetPosition, int maxChimneyHeight)
    {
        if (targetPosition == null || blockAccessor.GetChunkAtBlockPos(targetPosition) == null) return null;

        BlockPos fluePosition = targetPosition.Copy();
        for (int height = 0; height < maxChimneyHeight; height++)
        {
            fluePosition.Y = targetPosition.Y + height;
            if (blockAccessor.GetChunkAtBlockPos(fluePosition) == null) return null;

            Block flueBlock = blockAccessor.GetBlock(fluePosition);
            BlockEntityBehaviorRealGasPump pump = flueBlock.GetBEBehavior<BlockEntityBehaviorRealGasPump>(fluePosition);
            if (pump != null) return pump.NextOutputLocation();
            if (flueBlock.SideSolid.All) return null;
        }

        return null;
    }

    private static bool TryVent(
        IBlockAccessor blockAccessor,
        ICoreServerAPI serverApi,
        BlockPos sourcePosition,
        BlockPos targetPosition,
        int temperature,
        int eachVentAmount,
        SmokeContent content,
        bool isMultiVent,
        ref int releasableSmoke)
    {
        if (releasableSmoke < MinimumVentAmount) return true;
        if (targetPosition == null
            || blockAccessor.GetChunkAtBlockPos(targetPosition) == null
            || !GasUtils.IsAdjacentSidePorous(blockAccessor, sourcePosition, targetPosition))
        {
            return false;
        }

        SmokeController controller = serverApi.ModLoader.GetModSystem<ModSystem>().SmokeController;
        if (controller.CapacityLimit == 0)
        {
            releasableSmoke = 0;
            return true;
        }

        Vec3d checkPosition = targetPosition.ToVec3d().Add(HalfBlock, HalfBlock, HalfBlock);
        int? nearbyAmount = null;
        if (controller.TryFindNearestParcel(checkPosition, NearbyParcelRange, NearbyParcelRange,
            SmokeParcelHandle.Invalid, out SmokeParcelHandle nearest)
            && controller.TryGetParcel(nearest, out SmokeParcelState nearestState))
        {
            nearbyAmount = (int)nearestState.Amount;
            if (!isMultiVent && nearestState.Amount > SmokeEmissionPlan.SingleVentTransferLimit) return false;
        }

        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(
            releasableSmoke, nearbyAmount, isMultiVent, eachVentAmount, controller.CapacityLimit);
        int acceptedAmount = 0;
        if (plan.TransferAmount > 0)
        {
            if (!controller.TryTransferIntoNearestParcel(checkPosition, NearbyParcelRange, NearbyParcelRange,
                plan.TransferAmount, temperature, content, out int transferredAmount, out _))
            {
                return false;
            }

            acceptedAmount += transferredAmount;
        }

        Vec3d position = VentPosition(sourcePosition, targetPosition);
        Vec3d velocity = VentVelocity(sourcePosition, targetPosition);
        for (int parcelIndex = 0; parcelIndex < plan.CreatedParcelCount; parcelIndex++)
        {
            int amount = plan.GetCreatedAmount(parcelIndex);
            Vec3d parcelPosition = isMultiVent
                ? position.AddCopy(
                    (serverApi.World.Rand.NextDouble() - 0.5) * MultiVentScatter,
                    0,
                    (serverApi.World.Rand.NextDouble() - 0.5) * MultiVentScatter)
                : position;
            if (!controller.TryEmitParcel(SmokeParcelOperations.Create(
                parcelPosition, velocity, amount, temperature, content,
                (float)parcelPosition.Y, (int)parcelPosition.Y), out _))
            {
                break;
            }

            acceptedAmount += amount;
        }

        releasableSmoke -= acceptedAmount;
        return releasableSmoke < MinimumVentAmount;
    }

    private static Vec3d VentPosition(BlockPos sourcePosition, BlockPos targetPosition)
    {
        Vec3d position = targetPosition.ToVec3d();
        position.X -= (targetPosition.X - sourcePosition.X) * HalfBlock - HalfBlock;
        position.Y = targetPosition.Y - VentHeightBelowTarget;
        if (targetPosition.Y == sourcePosition.Y) position.Y += 1;
        position.Z -= (targetPosition.Z - sourcePosition.Z) * HalfBlock - HalfBlock;
        return position;
    }

    private static Vec3d VentVelocity(BlockPos sourcePosition, BlockPos targetPosition)
    {
        Vec3d velocity = (targetPosition.ToVec3d() - sourcePosition.ToVec3d()) * VentHorizontalSpeed;
        velocity.Y = (targetPosition.Y - sourcePosition.Y) * VentVerticalSpeed;
        return velocity;
    }
}
