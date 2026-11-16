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
    // Less than a fresh particle's radius: the client shrinks the lowest particles to fit above the block,
    // which keeps the smoke visibly resting on it.
    private const double VentClearanceAboveSolid = 0.125;
    private const double VentHorizontalSpeed = 0.35;
    // The shared face rounds down into the emitter's cell when the target lies west or north.
    private const double VentInsetIntoTarget = 1.0 / BlockVoxels.PerBlock;
    public const double VentVerticalSpeed = 0.35;

    // Emitters and pumps tick only on the server main thread, so one scratch position is safe.
    private static readonly BlockPos ScratchPointBlock = new BlockPos(0);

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

    public static int WholeSmokeProduction(float smokeProduction)
    {
        if (!float.IsFinite(smokeProduction) || smokeProduction <= 0) return 0;
        return (int)MathF.Round(Math.Min(smokeProduction, SmokeParcelLimits.MaximumAmount));
    }

    public static bool AccumulateCappedAtOneParcel(ref int storedSmoke, int baseSmokeProduction, float smokeMultiplier,
        Func<float> nextRandom)
    {
        if (baseSmokeProduction <= 0) return false;

        int smokeProduction = SmokeProduction(baseSmokeProduction, smokeMultiplier);
        int producedSmoke = IsSmallEmitter(baseSmokeProduction)
            ? SmallEmitterProduction(storedSmoke, nextRandom)
            : smokeProduction;
        storedSmoke = Math.Min(storedSmoke + producedSmoke, SmokeParcelLimits.MaximumAmount);
        return HasEnoughToRelease(storedSmoke, smokeProduction);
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
        Random random, BlockPos sourcePosition, double solidTopBelowTarget, Vec3d emitFrom, BlockPos targetPosition, int temperature,
        int eachVentAmount, SmokeContent content, ref int releasableSmoke)
    {
        return TryVent(blockAccessor, controller, random, sourcePosition, solidTopBelowTarget, emitFrom, targetPosition, temperature,
            Math.Max(eachVentAmount, MinimumVentAmount), content, true, ref releasableSmoke);
    }

    public static bool TryVentSmoke(IBlockAccessor blockAccessor, SmokeController controller,
        Random random, BlockPos sourcePosition, double solidTopBelowTarget, Vec3d emitFrom, BlockPos targetPosition, int temperature,
        SmokeContent content, ref int releasableSmoke)
    {
        return TryVent(blockAccessor, controller, random, sourcePosition, solidTopBelowTarget, emitFrom, targetPosition, temperature,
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

    public static SmokeQueryBox EmitterSideHalf(BlockPos sourcePosition, BlockPos targetPosition)
    {
        Vec3i towardSource = GasUtils.FacingTowardSource(sourcePosition, targetPosition).Normali;
        return new SmokeQueryBox(
            HalfStart(targetPosition.X, towardSource.X),
            HalfStart(targetPosition.Y, towardSource.Y),
            HalfStart(targetPosition.Z, towardSource.Z),
            HalfEnd(targetPosition.X, towardSource.X),
            HalfEnd(targetPosition.Y, towardSource.Y),
            HalfEnd(targetPosition.Z, towardSource.Z));
    }

    private static double HalfStart(int blockCoordinate, int towardSource) =>
        blockCoordinate + (towardSource > 0 ? BlockVoxels.BlockCenter : 0);

    private static double HalfEnd(int blockCoordinate, int towardSource) =>
        blockCoordinate + (towardSource < 0 ? BlockVoxels.BlockCenter : 1);

    private static bool TryVent(
        IBlockAccessor blockAccessor,
        SmokeController controller,
        Random random,
        BlockPos sourcePosition,
        double solidTopBelowTarget,
        Vec3d emitFrom,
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

        SmokeQueryBox ventRegion = EmitterSideHalf(sourcePosition, targetPosition);
        VentPosition(sourcePosition, targetPosition, solidTopBelowTarget, emitFrom, out double ventX, out double ventY, out double ventZ);
        VentVelocity(sourcePosition, targetPosition, out double velocityX, out double velocityY, out double velocityZ);
        return Release(controller, random, ventRegion, new FastVec3d(ventX, ventY, ventZ),
            new FastVec3d(velocityX, velocityY, velocityZ), temperature, eachVentAmount, content, isMultiVent,
            ref releasableSmoke);
    }

    public static bool TryVentAtPoint(IBlockAccessor blockAccessor, SmokeController controller, Random random,
        Vec3d point, FastVec3d velocity, int temperature, SmokeContent content, ref int releasableSmoke)
    {
        if (releasableSmoke < MinimumVentAmount) return true;

        BlockPos pointBlock = ScratchPointBlock.Set(point);
        if (blockAccessor.GetChunkAtBlockPos(pointBlock) == null
            || blockAccessor.GetBlock(pointBlock).SideSolid.All)
        {
            return false;
        }

        return Release(controller, random, new SmokeQueryCylinder(point, NearbyParcelRange, NearbyParcelRange),
            new FastVec3d(point.X, point.Y, point.Z), velocity, temperature, SmokeParcelLimits.MaximumAmount, content,
            false, ref releasableSmoke);
    }

    public static bool TryVentFromMovingSource(IBlockAccessor blockAccessor, SmokeController controller, Random random,
        Vec3d modelTop, Vec3d sourceMotion, int temperature, ref int releasableSmoke)
    {
        modelTop.Y += CarriedSmokePlacement.ReleaseHeightAboveModel;
        return TryVentAtPoint(blockAccessor, controller, random, modelTop,
            CarriedSmokePlacement.ReleaseVelocity(sourceMotion.X, sourceMotion.Y, sourceMotion.Z), temperature,
            ContentAtTemperature(temperature), ref releasableSmoke);
    }

    private static bool Release<TRegion>(SmokeController controller, Random random, in TRegion ventRegion,
        FastVec3d ventPosition, FastVec3d velocity, int temperature, int eachVentAmount, SmokeContent content,
        bool isMultiVent, ref int releasableSmoke)
        where TRegion : struct, ISmokeQueryRegion
    {
        if (controller.CapacityLimit == 0)
        {
            releasableSmoke = 0;
            return true;
        }

        // Every parcel in the space counts, not just the nearest, or smoke moving about would leave gaps
        // in a full room for a fire to keep filling.
        int nearbySmokeAmount = controller.GetSmokeAmount(ventRegion);
        if (nearbySmokeAmount > SmokeEmissionPlan.CrowdedVentAmount) return false;

        int? nearbyAmount = nearbySmokeAmount > 0 ? nearbySmokeAmount : null;

        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(
            releasableSmoke, nearbyAmount, isMultiVent, eachVentAmount, controller.CapacityLimit);
        int acceptedAmount = 0;
        if (plan.TransferAmount > 0)
        {
            if (!controller.TryTransferIntoNearestParcel(ventRegion, plan.TransferAmount, temperature, content,
                out int transferredAmount, out _))
            {
                return false;
            }

            acceptedAmount += transferredAmount;
        }

        for (int parcelIndex = 0; parcelIndex < plan.CreatedParcelCount; parcelIndex++)
        {
            int amount = plan.GetCreatedAmount(parcelIndex);
            FastVec3d parcelPosition = ventPosition;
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

    public static double SolidTop(IBlockAccessor blockAccessor, BlockPos position)
    {
        Block block = blockAccessor.GetBlock(position);
        return SolidTop(block.GetCollisionBoxes(blockAccessor, position), block.GetSelectionBoxes(blockAccessor, position),
            block.GetParticleCollisionBoxes(blockAccessor, position));
    }

    // Torches and firepits have no collision box at all, so their model is read from what the player can select.
    public static double SolidTop(Cuboidf[] collisionBoxes, Cuboidf[] selectionBoxes, Cuboidf[] particleBoxes)
    {
        Cuboidf[] modelBoxes = collisionBoxes == null || collisionBoxes.Length == 0 ? selectionBoxes : collisionBoxes;
        return Math.Max(SolidTop(modelBoxes), SolidTop(particleBoxes));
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

    public static void VentPosition(BlockPos sourcePosition, BlockPos targetPosition, double solidTopBelowTarget,
        Vec3d emitFrom, out double x, out double y, out double z)
    {
        x = CenterBetween(sourcePosition.X, targetPosition.X);
        y = targetPosition.Y - VentHeightBelowTarget;
        z = CenterBetween(sourcePosition.Z, targetPosition.Z);
        if (targetPosition.Y == sourcePosition.Y)
        {
            x += (targetPosition.X - sourcePosition.X) * VentInsetIntoTarget;
            y += 1;
            z += (targetPosition.Z - sourcePosition.Z) * VentInsetIntoTarget;
            return;
        }

        if (targetPosition.Y < sourcePosition.Y) return;

        if (double.IsFinite(solidTopBelowTarget))
            y = Math.Max(y, targetPosition.Y - 1 + solidTopBelowTarget + VentClearanceAboveSolid);
        if (emitFrom == null) return;

        x = sourcePosition.X + emitFrom.X;
        y = sourcePosition.Y + emitFrom.Y;
        z = sourcePosition.Z + emitFrom.Z;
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
