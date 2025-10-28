using System;
using System.Linq;
using System.Collections.Generic;
using RealSmoke.Config;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke;

public class BlockEntityBehaviorRealGasPump : BlockEntityBehavior
{
    private static int globalTickOffset = 0;
    private const int TICK_FREQ = 1;
    
    private Func<bool> IsWorking;
    private string InputLocation;
    private string[] OutputLocations;
    private int OutputDistanceFromInput;
    private int AmountLimit;
    private float TimeSinceOutputCheck = 4.9f;
    private float OutputCheckFrequency = 5;

    private List<BlockPos> ValidOutputLocations;
        
    private static readonly Vec3d BlockCenter = new Vec3d(0.5, 0.5, 0.5);
    
    private IBlockAccessor _ba;
    private ICoreServerAPI _sapi;
    
    public BlockEntityBehaviorRealGasPump(BlockEntity blockentity) : base(blockentity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        _sapi = api as ICoreServerAPI;
        if (_sapi == null) return;
        
        _ba = _sapi.World.BlockAccessor;
        
        string configKey = Blockentity.Block.Code.ToString();
        CompiledGasPumpConfig config = ConfigCache.GetOrCreate(
            configKey,
            new GasPumpJsonConfig(properties),
            Blockentity,
            new GasPumpConfiguratorFactory()
        );

        InputLocation = config.InputLocation;
        OutputLocations = config.OutputLocations;
        OutputDistanceFromInput = config.OutputDistanceFromInput;
        AmountLimit = config.AmountLimit;
        IsWorking = config.IsWorkingFactory?.Invoke(Blockentity); 
        
        Blockentity.RegisterGameTickListener(
            OnGameTick,TICK_FREQ * 1000, (globalTickOffset++) % (TICK_FREQ * 1000));
    }

    public void OnGameTick(float deltaTime)
    {
        if (!RealSmokeConfig.Instance.Enabled) return;

        if (!_sapi.World.IsFullyLoadedChunk(Pos)) return;

        TimeSinceOutputCheck += deltaTime;
        if (TimeSinceOutputCheck > OutputCheckFrequency)
        {
            DetermineValidOutputLocations();
            TimeSinceOutputCheck = 0;
        }

        if (IsWorking())
        {
            PumpGas();
        }
    }

    private void DetermineValidOutputLocations()
    {
        ValidOutputLocations = new List<BlockPos>();
        BlockPos endPos = Pos.UpCopy(OutputDistanceFromInput - 1);
        foreach (var outputLoc in OutputLocations)
        {
            BlockPos candidateLoc = GetOffsetPos(endPos, outputLoc, 1);
            
            if ( GasUtils.IsAdjacentSidePorous(_ba, endPos, candidateLoc) )
            {
                if ( ! GasUtils.NearbyGasExceeds(_sapi.World, candidateLoc.ToVec3d(), 0.615f,0.615f, 64))
                {
                    ValidOutputLocations.Add(candidateLoc);
                }
            }
        }
    }
    
    public BlockPos NextOutputLocation()
    {
        return ValidOutputLocations.OrderBy(x => _sapi.World.Rand.Next()).FirstOrDefault();
    }

    public void PumpGas()
    {
        if (AmountLimit <= 0 || ValidOutputLocations.Count <= 0) return;

        BlockPos inputPos = GetOffsetPos(Pos, InputLocation, 1);
        Vec3d inputCenter = inputPos.ToVec3d() + BlockCenter;
        BlockPos endPos = Pos.UpCopy(OutputDistanceFromInput - 1);
        
        var gasEntities = _sapi.World
            .GetEntitiesAround(inputCenter, 0.5f, 0.5f, e => e is EntityGasBase)
            .Cast<EntityGasBase>()
            .ToList();

        if (gasEntities.Count == 0) return;

        int remainingAmount = AmountLimit;
        
        foreach (var gas in gasEntities)
        {
            if (remainingAmount <= 0) break;

            int moveAmount = Math.Min(gas.Amount, remainingAmount);

            BlockPos target = NextOutputLocation();

            Vec3d newPosition = target.ToVec3d();
            newPosition.X += (_sapi.World.Rand.NextDouble() - 0.5) * 0.25 + 0.5;
            newPosition.Y += (_sapi.World.Rand.NextDouble() - 0.5) * 0.5;
            newPosition.Z += (_sapi.World.Rand.NextDouble() - 0.5) * 0.25 + 0.5;

            gas.ServerPos = new EntityPos().SetFrom(newPosition);
            gas.ServerPos.Motion = (target.ToVec3d() - endPos.ToVec3d()) * 0.5;
            
            remainingAmount -= moveAmount;
        }
    }

    private BlockPos GetOffsetPos(BlockPos pos, string direction, int distance)
    {
        // Absolute verticals
        switch (direction.ToLowerInvariant())
        {
            case "below": return pos.DownCopy(distance);
            case "above": return pos.UpCopy(distance);
            case "within": return pos;
        }

        // Relative facings depend on block’s facing variant
        BlockFacing facing = BlockFacing.FromCode(Block.Variant["side"]) ?? BlockFacing.FromFirstLetter(Block.Variant["orientation"]);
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