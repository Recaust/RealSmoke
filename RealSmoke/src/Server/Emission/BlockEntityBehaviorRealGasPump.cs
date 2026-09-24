using System;
using System.Collections.Generic;
using RealSmoke.Config;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke;

public class BlockEntityBehaviorRealGasPump : BlockEntityBehavior
{
    private const int TickMilliseconds = 1000;
    private const float OutputCheckIntervalSeconds = 5;
    private const float FirstOutputCheckDelaySeconds = 0.1f;
    private const float InputSearchRange = 0.5f;
    private const double OutputHorizontalScatter = 0.25;
    private const double OutputVerticalScatter = 0.5;
    private const double OutputSpeed = 0.5;
    private static int globalTickOffset = 0;

    private Func<bool> isWorking;
    private string inputLocation;
    private string[] outputLocations;
    private int outputDistanceFromInput;
    private int amountLimit;
    private float timeSinceOutputCheck = OutputCheckIntervalSeconds - FirstOutputCheckDelaySeconds;

    private readonly List<BlockPos> validOutputLocations = new List<BlockPos>();
    private readonly List<SmokeParcelHandle> nearbyParcels = new List<SmokeParcelHandle>();

    private static readonly Vec3d BlockCenter = new Vec3d(0.5, 0.5, 0.5);

    private IBlockAccessor _ba;
    private ICoreServerAPI _sapi;
    private SmokeController smokeController;
    
    public BlockEntityBehaviorRealGasPump(BlockEntity blockentity) : base(blockentity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        _sapi = api as ICoreServerAPI;
        if (_sapi == null) return;
        
        _ba = _sapi.World.BlockAccessor;
        smokeController = _sapi.ModLoader.GetModSystem<ModSystem>().SmokeController;
        
        CompiledGasPumpConfig config = ConfigCache<CompiledGasPumpConfig>.GetOrCreate(
            Blockentity.Block.Code.ToString(),
            () => CompiledGasPumpConfig.Compile(new GasPumpJsonConfig(properties)));

        inputLocation = config.InputLocation;
        outputLocations = config.OutputLocations;
        outputDistanceFromInput = config.OutputDistanceFromInput;
        amountLimit = config.AmountLimit;
        isWorking = config.IsWorkingFactory?.Invoke(Blockentity);

        Blockentity.RegisterGameTickListener(OnGameTick, TickMilliseconds, globalTickOffset++ % TickMilliseconds);
    }

    public void OnGameTick(float deltaTime)
    {
        if (!RealSmokeConfig.Instance.Enabled) return;

        if (!_sapi.World.IsFullyLoadedChunk(Pos)) return;

        timeSinceOutputCheck += deltaTime;
        if (timeSinceOutputCheck > OutputCheckIntervalSeconds)
        {
            DetermineValidOutputLocations();
            timeSinceOutputCheck = 0;
        }

        if (isWorking())
        {
            PumpGas();
        }
    }

    private void DetermineValidOutputLocations()
    {
        validOutputLocations.Clear();
        BlockPos endPos = Pos.UpCopy(outputDistanceFromInput - 1);
        foreach (string outputLocation in outputLocations)
        {
            BlockPos candidate = GetOffsetPos(endPos, outputLocation, 1);
            if (GasUtils.IsAdjacentSidePorous(_ba, endPos, candidate)
                && !smokeController.SmokeAmountExceeds(candidate.ToVec3d(), SmokeUtils.NearbyParcelRange,
                    SmokeUtils.NearbyParcelRange, SmokeParcelLimits.MaximumAmount))
            {
                validOutputLocations.Add(candidate);
            }
        }
    }
    
    public BlockPos NextOutputLocation()
    {
        return SelectOutput(validOutputLocations,
            validOutputLocations.Count == 0 ? 0 : _sapi.World.Rand.Next(validOutputLocations.Count));
    }

    public static BlockPos SelectOutput(IReadOnlyList<BlockPos> outputs, int outputIndex)
    {
        return outputs == null || outputs.Count == 0 ? null : outputs[outputIndex];
    }

    public void PumpGas()
    {
        if (amountLimit <= 0 || validOutputLocations.Count <= 0) return;

        Vec3d inputCenter = GetOffsetPos(Pos, inputLocation, 1).ToVec3d() + BlockCenter;
        BlockPos endPos = Pos.UpCopy(outputDistanceFromInput - 1);
        PumpParcels(inputCenter, endPos);
    }

    private void PumpParcels(Vec3d inputCenter, BlockPos endPos)
    {
        smokeController.QueryParcels(inputCenter, InputSearchRange, InputSearchRange, nearbyParcels);
        int remainingAmount = amountLimit;
        for (int parcelIndex = 0; parcelIndex < nearbyParcels.Count && remainingAmount > 0; parcelIndex++)
        {
            SmokeParcelHandle parcel = nearbyParcels[parcelIndex];
            if (!smokeController.TryGetParcel(parcel, out SmokeParcelState state))
            {
                continue;
            }

            BlockPos target = NextOutputLocation();
            if (target == null)
            {
                return;
            }

            Vec3d position = target.ToVec3d();
            position.X += (_sapi.World.Rand.NextDouble() - 0.5) * OutputHorizontalScatter + BlockCenter.X;
            position.Y += (_sapi.World.Rand.NextDouble() - 0.5) * OutputVerticalScatter;
            position.Z += (_sapi.World.Rand.NextDouble() - 0.5) * OutputHorizontalScatter + BlockCenter.Z;
            Vec3d motion = (target.ToVec3d() - endPos.ToVec3d()) * OutputSpeed;
            int amount = Math.Min((int)state.Amount, remainingAmount);
            if (smokeController.TryMoveParcel(parcel, amount, position, motion))
            {
                remainingAmount -= amount;
            }
        }
    }

    private BlockPos GetOffsetPos(BlockPos pos, string direction, int distance)
    {
        switch (direction.ToLowerInvariant())
        {
            case "below": return pos.DownCopy(distance);
            case "above": return pos.UpCopy(distance);
            case "within": return pos;
        }

        BlockFacing facing = GasUtils.HorizontalFacing(Block);
        switch (direction.ToLowerInvariant())
        {
            case "front": return pos.AddCopy(facing.Opposite.Normali * distance);
            case "back":  return pos.AddCopy(facing.Normali * distance);
            case "left":  return pos.AddCopy(facing.GetCCW().Normali * distance);
            case "right": return pos.AddCopy(facing.GetCW().Normali * distance);
            default:      return pos;
        }
    }
}
