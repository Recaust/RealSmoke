using System;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

using RealSmoke.Config;
using Vintagestory.API.Common.Entities;

namespace RealSmoke;

public class BlockEntityBehaviorRealSmokeEmitter : BlockEntityBehavior
{
    private static readonly int SMALL_EMITTER_THRESHOLD = 2; // smoke production at or below this is considered "small emitter"
    private static int globalTickOffset = 0;
    
    
    private const int TICK_FREQ = 1;

    // Instance-specific functions created from cached factories
    private Func<bool> _isSmoking;
    private Action _extinguish;
    private Func<int> _getSmokeTemperature;
    
    // Configuration - copied from cache
    private int _baseSmokeProduction;
    private bool IsSmallEmitter => _baseSmokeProduction <= SMALL_EMITTER_THRESHOLD;
    private bool _smallEmitterSkip = false; // alternates between true and false to reduce amount of smoke from small emitters
    private int _smokeProduction;
    private float _carbonContent;
    private float _moistureContent;
    private int _ventAboveHeight;
    private bool _multiVent;
    private bool _canVentSideways;
    private bool _canVentFront;
    private BlockPos _chimneyDirection;
    private const float CHIMNEY_CHECK_INTERVAL = 10;
    private float _chimneyRecheckTimer = 10; // initialize to same as interval so it checks for chimneys at start
    private const float _settingsCheckInterval = 5;
    private float _settingsCheckTimer = 0;
    
    // State
    private int _storedSmoke = 0;
    private IBlockAccessor _ba;
    private ICoreServerAPI _sapi;

    public int StoredSmoke
    {
        get => _storedSmoke;
        set => _storedSmoke = Math.Max(value, 0);
    }

    public BlockEntityBehaviorRealSmokeEmitter(BlockEntity blockentity) : base(blockentity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        _sapi = api as ICoreServerAPI;
        if (_sapi == null) return;

        _ba = _sapi.World.BlockAccessor;

        // Get cached configuration using block code as key
        string configKey = Blockentity.Block.Code.ToString();
        var config = ConfigCache.GetOrCreate(
            configKey,
            new SmokeEmitterJsonConfig(properties),
            Blockentity,
            new SmokeEmitterConfiguratorFactory()
            );

        _baseSmokeProduction = config.SmokeProduction;
        _smokeProduction = CalculateSmokeProduction();
        _ventAboveHeight = config.VentAbove;
        _multiVent = config.MultiVent;
        _canVentSideways = config.CanVentSideways;
        _canVentFront = config.CanVentFront;
        
        // Create instance-specific functions from cached factories
        object targetObject = DetermineTargetObject();
        _isSmoking = config.IsSmokingFactory(targetObject);
        _getSmokeTemperature = config.TemperatureFunctionFactory(targetObject);
        _extinguish = config.ExtinguishActionFactory?.Invoke(targetObject);

        globalTickOffset += 157;
        
        Blockentity.RegisterGameTickListener(
            OnGameTick, TICK_FREQ * 1000, globalTickOffset % (TICK_FREQ * 1000));
    }

    private object DetermineTargetObject()
    {
        if (Blockentity is BlockEntityGeneric || Blockentity is BlockEntityPitKiln)
        {
            var burning = Blockentity.GetBehavior<BEBehaviorBurning>();
            if (burning != null) return burning;
        }
        return Blockentity;
    }
    
    private bool IsNearPlayer()
    {
        IPlayer[] allOnlinePlayers = _sapi.World.AllOnlinePlayers;
        for (int i = 0; i < allOnlinePlayers.Length; i++)
        {
            EntityPlayer entity = allOnlinePlayers[i].Entity;
            if (   entity != null
                && entity.Pos != null
                && Pos.DistanceTo(entity.Pos.AsBlockPos) < Math.Max(RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer - 16, 100))
            {
                return true;
            }
        }

        return false;
    }
    
    public void OnGameTick(float deltaTime)
    {
        if ( ! RealSmokeConfig.Instance.Enabled) return;
        
        if ( ! _sapi.World.IsFullyLoadedChunk(Pos) || ! IsNearPlayer()) return;

        if (RealSmokeConfig.Instance.DisableSmallEmitters && _baseSmokeProduction <= 2) return;
        
        _settingsCheckTimer += deltaTime;
        if (_settingsCheckTimer > _settingsCheckInterval)
        {
            _smokeProduction = CalculateSmokeProduction();
            _settingsCheckTimer = 0;
        }
        
        if (_canVentSideways) _chimneyRecheckTimer += deltaTime;

        if (_isSmoking())
            if (IsSmallEmitter)
            {
                StoredSmoke += 1;
                // variation prevents smoke being emitted from all sources at the same time
                if (StoredSmoke < SmokeUtils.MIN_VENT_AMOUNT && _sapi.World.Rand.NextSingle() < 0.33f)
                {
                    StoredSmoke += 1;
                }
            }
            else
            {
                StoredSmoke += _smokeProduction * TICK_FREQ;
            }

        ReleaseSmoke();

        // at least 8 vent attempts failed
        if (_isSmoking())
        {
            if (_multiVent)
            {
                if (StoredSmoke > Math.Max(SmokeUtils.MIN_VENT_AMOUNT * 24, _smokeProduction * 24))
                {
                    _extinguish?.Invoke();
                }
            }
            else if (StoredSmoke > Math.Max(SmokeUtils.MIN_VENT_AMOUNT * 6, _smokeProduction * 6))
            {
                _extinguish?.Invoke();
            }
        }
    }

    private int CalculateSmokeProduction()
    {
        return IsSmallEmitter ? _baseSmokeProduction : (int) Math.Ceiling(_baseSmokeProduction * RealSmokeConfig.Instance.SmokeMultiplier);
    }

    private void ReleaseSmoke()
    {
        if (StoredSmoke < GameMath.Clamp(
                _smokeProduction * 2, SmokeUtils.MIN_VENT_AMOUNT, SmokeUtils.MAX_SMOKE / 2)) return;

        if (_multiVent && StoredSmoke < GameMath.Clamp(
                _smokeProduction * 6, SmokeUtils.MIN_VENT_AMOUNT * 4, SmokeUtils.MAX_SMOKE))
        {
            // 1/2 chance to vent 2 * smoke production, 1/4 for 3, 1/8 for 4, 1/16 for 5, 1/32 for 6 
            if (_sapi.World.Rand.NextDouble() < 0.5)
            {
                return;
            }
        }
        
        int amountToVent = Math.Min(StoredSmoke, SmokeUtils.MAX_SMOKE);
        StoredSmoke -= amountToVent;

        int smokeTemp = _getSmokeTemperature();
        
        EstimateSmokeContent(smokeTemp);
        
        BlockPos targetPos = Pos.UpCopy(_ventAboveHeight);

        // Prefer to vent toward chimney
        if (_canVentSideways)
        {
            if (_chimneyRecheckTimer >= CHIMNEY_CHECK_INTERVAL)
            {
                _chimneyRecheckTimer = 0;
                ChimneySearch();
            }

            TryVentTowardChimney(smokeTemp, ref amountToVent);
        }
        
        // vent above
        if (_multiVent)
        {
            SmokeUtils.TryMultiVentSmoke(
                _ba, _sapi, Pos, targetPos, smokeTemp,
                (int) Math.Ceiling(amountToVent / 3f),
                _carbonContent, _moistureContent,ref amountToVent);
        }
        else
        {
            SmokeUtils.TryVentSmoke(
                     _ba, _sapi, Pos, targetPos, smokeTemp,
                     _carbonContent, _moistureContent,ref amountToVent);
        }
        
        // random sideways venting
        if (amountToVent >= SmokeUtils.MIN_VENT_AMOUNT)
        {
            if (_canVentSideways)
            {
                TryVentSideways(smokeTemp, ref amountToVent);
            }
            else if (_canVentFront)
            {
                TryVentFront(Pos, smokeTemp, ref amountToVent);
            }
        }

        StoredSmoke += amountToVent;
    }

    private void TryVentTowardChimney(int smokeTemp, ref int releasable)
    {
        if (_chimneyDirection == null) return;

        var successful = _multiVent
            ? SmokeUtils.TryMultiVentSmoke(
                _ba, _sapi, Pos, _chimneyDirection, smokeTemp,
                (int) Math.Ceiling(releasable / 3f),
                _carbonContent, _moistureContent, ref releasable)
            : SmokeUtils.TryVentSmoke(
                _ba, _sapi, Pos, _chimneyDirection, smokeTemp,
                _carbonContent, _moistureContent, ref releasable);
        
        if ( ! successful )
        {
            _chimneyDirection = null;
        }
    }

    private void TryVentFront(BlockPos pos, int smokeTemp, ref int releasable)
    {
        BlockFacing facing = BlockFacing.FromCode(Block.Variant["side"]) ??
                             BlockFacing.FromFirstLetter(Block.Variant["orientation"]);
        BlockPos inFront = pos.AddCopy(facing.Opposite.Normali);
        SmokeUtils.TryVentSmoke(_ba, _sapi, Pos, inFront, smokeTemp,
            _carbonContent, _moistureContent, ref releasable);
    }
    
    private static readonly BlockFacing[] directions = { BlockFacing.EAST, BlockFacing.WEST, BlockFacing.NORTH, BlockFacing.SOUTH };
    private void TryVentSideways(int smokeTemp, ref int releasable)
    {
        if (releasable <= SmokeUtils.MIN_VENT_AMOUNT) return;
        
        // Fisher-Yates shuffle in-place on a copy of indices
        Span<int> indices = stackalloc int[4] { 0, 1, 2, 3 };
        for (int i = 3; i > 0; i--)
        {
            int j = _sapi.World.Rand.Next(i + 1);
            (indices[i], indices[j]) = (indices[j], indices[i]);
        }
        
        foreach (int idx in indices)
        {
            SmokeUtils.TryVentSmoke(_ba, _sapi, Pos, Pos.AddCopy(directions[idx]), smokeTemp,
                _carbonContent, _moistureContent, ref releasable);
            if (releasable < SmokeUtils.MIN_VENT_AMOUNT) return;
        }
    }

    private void ChimneySearch()
    {
        _chimneyDirection = null;

        BlockPos abovePosition = Pos.AddCopy(BlockFacing.UP);
        if (SmokeUtils.ChimneyOutputPosition(_ba, abovePosition, RealSmokeConfig.Instance.MaxChimneyHeight) != null)
        {
            _chimneyDirection = abovePosition;
            return;
        }

        foreach (BlockFacing direction in directions)
        {
            BlockPos checkPosition = Pos.AddCopy(direction);
            BlockPos output = SmokeUtils.ChimneyOutputPosition(_ba, checkPosition.UpCopy(), RealSmokeConfig.Instance.MaxChimneyHeight);
            if (output != null) _chimneyDirection = checkPosition;
        }
    }

    private void EstimateSmokeContent(int smokeTemp)
    {
        _carbonContent = GameMath.Clamp((smokeTemp * 3) / 1750f, 0, 1);
        _moistureContent = GameMath.Clamp((1750 - (smokeTemp * 3)) * 0.0002f, 0, 1);
    }
}

