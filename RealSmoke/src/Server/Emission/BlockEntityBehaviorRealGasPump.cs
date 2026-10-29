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
    public const string ClassName = "BlockEntityBehaviorRealGasPump";
    private const float OutputCheckIntervalSeconds = 5;
    private const float FirstOutputCheckDelaySeconds = 0.1f;
    private const float InputSearchRange = 0.5f;
    private const double OutputHorizontalScatter = 0.25;
    private const double OutputVerticalScatter = 0.5;
    private const double OutputSpeed = 0.5;

    private Func<bool> isWorking;
    private string inputLocation;
    private string[] outputLocations;
    private int outputDistanceFromInput;
    private int amountLimit;
    private int intakeFaces;
    private float timeSinceOutputCheck = OutputCheckIntervalSeconds - FirstOutputCheckDelaySeconds;

    private readonly List<BlockPos> validOutputLocations = new List<BlockPos>();
    private readonly List<SmokeParcelHandle> nearbyParcels = new List<SmokeParcelHandle>();
    private readonly Vec3d outputPosition = new Vec3d();
    private readonly Vec3d outputMotion = new Vec3d();
    private Vec3d inputCenter;
    private BlockPos endPos;

    private static readonly Vec3d BlockCenter = new Vec3d(BlockVoxels.BlockCenter, BlockVoxels.BlockCenter, BlockVoxels.BlockCenter);

    private IBlockAccessor _ba;
    private ICoreServerAPI _sapi;
    private SmokeController smokeController;
    private EmitterTickSchedule tickSchedule;
    private Action<float> scheduledTick;
    
    public BlockEntityBehaviorRealGasPump(BlockEntity blockentity) : base(blockentity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        _sapi = api as ICoreServerAPI;
        if (_sapi == null) return;
        
        _ba = _sapi.World.BlockAccessor;
        ModSystem modSystem = _sapi.ModLoader.GetModSystem<ModSystem>();
        smokeController = modSystem.SmokeController;
        
        CompiledGasPumpConfig config = ConfigCache<CompiledGasPumpConfig>.GetOrCreate(
            Blockentity.Block.Code.ToString(),
            () => CompiledGasPumpConfig.Compile(new GasPumpJsonConfig(properties)));

        inputLocation = config.InputLocation;
        outputLocations = config.OutputLocations;
        outputDistanceFromInput = config.OutputDistanceFromInput;
        amountLimit = config.AmountLimit;
        isWorking = config.IsWorkingFactory?.Invoke(Blockentity);
        inputCenter = GetOffsetPos(Pos, inputLocation, 1).ToVec3d() + BlockCenter;
        intakeFaces = IntakeFaces(inputLocation, GasUtils.HorizontalFacing(Block));
        endPos = Pos.UpCopy(outputDistanceFromInput - 1);

        tickSchedule = modSystem.EmitterTickSchedule;
        scheduledTick = OnGameTick;
        tickSchedule.Add(scheduledTick);
    }

    public override void OnBlockRemoved()
    {
        tickSchedule?.Remove(scheduledTick);
        base.OnBlockRemoved();
    }

    public override void OnBlockUnloaded()
    {
        tickSchedule?.Remove(scheduledTick);
        base.OnBlockUnloaded();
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
        foreach (string outputLocation in outputLocations)
        {
            BlockPos candidate = GetOffsetPos(endPos, outputLocation, 1);
            if (GasUtils.IsAdjacentSidePorous(_ba, endPos, candidate)
                && !smokeController.SmokeAmountExceeds(new SmokeQueryCylinder(candidate.ToVec3d() + BlockCenter,
                    SmokeUtils.NearbyParcelRange, SmokeUtils.NearbyParcelRange), SmokeParcelLimits.MaximumAmount))
            {
                validOutputLocations.Add(candidate);
            }
        }
    }
    
    // Smoke routes toward an intake only while the pump can move what arrives there.
    public int PumpIntakeFaces => CanPump ? intakeFaces : 0;

    private bool CanPump => amountLimit > 0 && validOutputLocations.Count > 0 && isWorking != null && isWorking();

    public static int IntakeFaces(string inputLocation, BlockFacing horizontalFacing)
    {
        BlockFacing towardInput = FacingToward(inputLocation, horizontalFacing);
        return towardInput == null ? SmokeCellFaces.AllFaces : SmokeCellFaces.FaceBit(towardInput.Index);
    }

    public static bool IsPumpBlock(BlockEntityBehaviorType[] behaviorTypes)
    {
        if (behaviorTypes == null) return false;

        foreach (BlockEntityBehaviorType behaviorType in behaviorTypes)
        {
            if (behaviorType.Name == ClassName) return true;
        }

        return false;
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

        smokeController.QueryParcels(inputCenter, InputSearchRange, InputSearchRange, nearbyParcels);
        int remainingAmount = amountLimit;
        for (int parcelIndex = 0; parcelIndex < nearbyParcels.Count && remainingAmount > 0; parcelIndex++)
        {
            SmokeParcelHandle parcel = nearbyParcels[parcelIndex];
            if (!smokeController.TryGetParcelAmount(parcel, out float parcelAmount))
            {
                continue;
            }

            BlockPos target = NextOutputLocation();
            if (target == null)
            {
                return;
            }

            outputPosition.Set(
                target.X + (_sapi.World.Rand.NextDouble() - 0.5) * OutputHorizontalScatter + BlockCenter.X,
                target.Y + (_sapi.World.Rand.NextDouble() - 0.5) * OutputVerticalScatter,
                target.Z + (_sapi.World.Rand.NextDouble() - 0.5) * OutputHorizontalScatter + BlockCenter.Z);
            outputMotion.Set(
                (target.X - endPos.X) * OutputSpeed,
                (target.Y - endPos.Y) * OutputSpeed,
                (target.Z - endPos.Z) * OutputSpeed);
            int amount = Math.Min((int)parcelAmount, remainingAmount);
            if (smokeController.TryMoveParcel(parcel, amount, outputPosition, outputMotion))
            {
                remainingAmount -= amount;
            }
        }
    }

    private BlockPos GetOffsetPos(BlockPos pos, string direction, int distance)
    {
        BlockFacing toward = FacingToward(direction, GasUtils.HorizontalFacing(Block));
        return toward == null ? pos : pos.AddCopy(toward.Normali * distance);
    }

    // Null means the pump's own position: "within", an unknown name, or a side on a block with no facing.
    private static BlockFacing FacingToward(string location, BlockFacing horizontalFacing)
    {
        switch (location?.ToLowerInvariant())
        {
            case "below": return BlockFacing.DOWN;
            case "above": return BlockFacing.UP;
            case "front": return horizontalFacing?.Opposite;
            case "back": return horizontalFacing;
            case "left": return horizontalFacing?.GetCCW();
            case "right": return horizontalFacing?.GetCW();
            default: return null;
        }
    }
}
