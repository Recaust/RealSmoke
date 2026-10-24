using System;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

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
    // Smoldering fuel gives off mostly water; a flaming fire is sootiest; a fierce one burns clean.
    private const float MaximumMoisture = 0.8f;
    private const float FuelDriedTemperature = 700;
    private const float SootOnsetTemperature = 250;
    private const float MaximumCarbonTemperature = 800;
    private const float MaximumCarbon = 0.9f;
    private const float CleanBurnTemperature = 1400;
    private const float CleanBurnCarbon = 0.25f;
    private const float MaximumCombustion = 0.8f;
    private const double MultiVentScatter = 0.9;
    private const double VentHeightBelowTarget = 0.35;
    // A fresh particle is up to half a block across, and the client shrinks one that does not fit beside
    // the block it spawns against and never lets it grow, so smoke leaving the top of a tall source
    // starts far enough above it for every particle to spawn whole.
    private const double VentClearanceAboveSource = 0.25;
    private const double VentHorizontalSpeed = 0.5;
    private const double VentVerticalSpeed = 0.35;

    // Emitters and pumps tick only on the server main thread, so one set of scratch vectors is safe.
    private static readonly Vec3d ScratchCheckPosition = new Vec3d();

    public static float CalculateUnburntContent(float carbonContent, float moistureContent)
    {
        return GameMath.Clamp(UnburntShareOfRemainingFuel * (1 - carbonContent - moistureContent), 0, 1);
    }

    public static SmokeContent ContentAtTemperature(int smokeTemperature)
    {
        float moisture = MaximumMoisture * (1 - Progress(smokeTemperature, 0, FuelDriedTemperature));
        float carbon = smokeTemperature <= MaximumCarbonTemperature
            ? MaximumCarbon * Progress(smokeTemperature, SootOnsetTemperature, MaximumCarbonTemperature)
            : GameMath.Lerp(MaximumCarbon, CleanBurnCarbon,
                Progress(smokeTemperature, MaximumCarbonTemperature, CleanBurnTemperature));
        float combustion = MaximumCombustion * Progress(smokeTemperature, MaximumCarbonTemperature, CleanBurnTemperature);
        return new SmokeContent(carbon, moisture, CalculateUnburntContent(carbon, moisture) * (1 - combustion));
    }

    private static float Progress(float value, float from, float to) => GameMath.Clamp((value - from) / (to - from), 0, 1);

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

    public static bool TryMultiVentSmoke(IBlockAccessor blockAccessor, SmokeController controller,
        Random random, BlockPos sourcePosition, double sourceSolidTop, BlockPos targetPosition, int temperature,
        int eachVentAmount, SmokeContent content, ref int releasableSmoke)
    {
        return TryVent(blockAccessor, controller, random, sourcePosition, sourceSolidTop, targetPosition, temperature,
            Math.Max(eachVentAmount, MinimumVentAmount), content, true, ref releasableSmoke);
    }

    public static bool TryVentSmoke(IBlockAccessor blockAccessor, SmokeController controller,
        Random random, BlockPos sourcePosition, double sourceSolidTop, BlockPos targetPosition, int temperature,
        SmokeContent content, ref int releasableSmoke)
    {
        return TryVent(blockAccessor, controller, random, sourcePosition, sourceSolidTop, targetPosition, temperature,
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
        SmokeController controller,
        Random random,
        BlockPos sourcePosition,
        double sourceSolidTop,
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

        if (controller.CapacityLimit == 0)
        {
            releasableSmoke = 0;
            return true;
        }

        Vec3d checkPosition = ScratchCheckPosition.Set(
            targetPosition.X + BlockVoxels.BlockCenter, targetPosition.Y + BlockVoxels.BlockCenter,
            targetPosition.Z + BlockVoxels.BlockCenter);
        // Every parcel in the space counts, not just the nearest, or smoke moving about would leave gaps
        // in a full room for a fire to keep filling.
        int nearbySmokeAmount = controller.GetSmokeAmount(checkPosition, NearbyParcelRange, NearbyParcelRange);
        if (nearbySmokeAmount > SmokeEmissionPlan.CrowdedVentAmount) return false;

        int? nearbyAmount = nearbySmokeAmount > 0 ? nearbySmokeAmount : null;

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

        VentPosition(sourcePosition, targetPosition, sourceSolidTop, out double ventX, out double ventY, out double ventZ);
        VentVelocity(sourcePosition, targetPosition, out double velocityX, out double velocityY, out double velocityZ);
        FastVec3d velocity = new FastVec3d(velocityX, velocityY, velocityZ);
        for (int parcelIndex = 0; parcelIndex < plan.CreatedParcelCount; parcelIndex++)
        {
            int amount = plan.GetCreatedAmount(parcelIndex);
            FastVec3d parcelPosition = new FastVec3d(ventX, ventY, ventZ);
            if (isMultiVent)
            {
                parcelPosition.X += (random.NextDouble() - 0.5) * MultiVentScatter;
                parcelPosition.Z += (random.NextDouble() - 0.5) * MultiVentScatter;
            }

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

    public static double SolidTop(Cuboidf[] collisionBoxes)
    {
        double top = 0;
        if (collisionBoxes == null) return top;

        foreach (Cuboidf box in collisionBoxes)
        {
            if (box != null) top = Math.Max(top, box.Y2);
        }

        return Math.Min(top, 1);
    }

    public static void VentPosition(BlockPos sourcePosition, BlockPos targetPosition, double sourceSolidTop,
        out double x, out double y, out double z)
    {
        x = CenterBetween(sourcePosition.X, targetPosition.X);
        y = targetPosition.Y - VentHeightBelowTarget;
        if (targetPosition.Y == sourcePosition.Y) y += 1;
        else if (targetPosition.Y > sourcePosition.Y && double.IsFinite(sourceSolidTop))
            y = Math.Max(y, sourcePosition.Y + sourceSolidTop + VentClearanceAboveSource);
        z = CenterBetween(sourcePosition.Z, targetPosition.Z);
    }

    public static void VentVelocity(BlockPos sourcePosition, BlockPos targetPosition,
        out double x, out double y, out double z)
    {
        x = (targetPosition.X - sourcePosition.X) * VentHorizontalSpeed;
        y = (targetPosition.Y - sourcePosition.Y) * VentVerticalSpeed;
        z = (targetPosition.Z - sourcePosition.Z) * VentHorizontalSpeed;
    }

    private static double CenterBetween(int sourceBlock, int targetBlock) =>
        (sourceBlock + targetBlock) / 2.0 + BlockVoxels.BlockCenter;
}
