using System;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

using RealSmoke.Config;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke;

public class BlockEntityBehaviorRealSmokeEmitter : BlockEntityBehavior
{
    private const int MultiVentShareCount = 3;

    private Func<bool> _isSmoking;
    private Action _extinguish;
    private Func<int> _getSmokeTemperature;

    private int _baseSmokeProduction;
    private bool IsSmallEmitter => SmokeUtils.IsSmallEmitter(_baseSmokeProduction);
    private int _smokeProduction;
    private SmokeContent _content;
    private int _ventAboveHeight;
    private double? _cachedSolidTop;
    private bool _multiVent;
    private bool _canVentSideways;
    private bool _canVentFront;
    private BlockPos _chimneyDirection;
    private const float CHIMNEY_CHECK_INTERVAL = 10;
    private float _chimneyRecheckTimer = 10; // initialize to same as interval so it checks for chimneys at start
    private const float _settingsCheckInterval = 5;
    private float _settingsCheckTimer = 0;
    
    private int _storedSmoke = 0;
    private IBlockAccessor _ba;
    private ICoreServerAPI _sapi;
    private EmitterTickSchedule _tickSchedule;
    private SmokeController _smokeController;
    private Action<float> _scheduledTick;
    private BlockPos _ventTarget;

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

        CompiledSmokeConfig config = ConfigCache<CompiledSmokeConfig>.GetOrCreate(
            Blockentity.Block.Code.ToString(),
            () => SmokeEmitterConfigurator.Compile(new SmokeEmitterJsonConfig(properties)));

        _baseSmokeProduction = config.SmokeProduction;
        _smokeProduction = CalculateSmokeProduction();
        _ventAboveHeight = config.VentAbove;
        _multiVent = config.MultiVent;
        _canVentSideways = config.CanVentSideways;
        _canVentFront = config.CanVentFront;

        object targetObject = DetermineTargetObject();
        _isSmoking = config.IsSmokingFactory(targetObject);
        _getSmokeTemperature = config.TemperatureFunctionFactory(targetObject);
        _extinguish = config.ExtinguishActionFactory?.Invoke(targetObject);
        _ventTarget = Pos.Copy();

        ModSystem modSystem = _sapi.ModLoader.GetModSystem<ModSystem>();
        _tickSchedule = modSystem.EmitterTickSchedule;
        _smokeController = modSystem.SmokeController;
        _scheduledTick = OnGameTick;
        _tickSchedule.Add(_scheduledTick);
    }

    public override void OnBlockRemoved()
    {
        _tickSchedule?.Remove(_scheduledTick);
        base.OnBlockRemoved();
    }

    public override void OnBlockUnloaded()
    {
        _tickSchedule?.Remove(_scheduledTick);
        base.OnBlockUnloaded();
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
    
    public void OnGameTick(float deltaTime)
    {
        if ( ! RealSmokeConfig.Instance.Enabled) return;
        
        if ( ! _sapi.World.IsFullyLoadedChunk(Pos)) return;

        if (RealSmokeConfig.Instance.DisableSmallEmitters && IsSmallEmitter) return;
        
        _settingsCheckTimer += deltaTime;
        if (_settingsCheckTimer > _settingsCheckInterval)
        {
            _smokeProduction = CalculateSmokeProduction();
            _cachedSolidTop = null;
            _settingsCheckTimer = 0;
        }
        
        if (_canVentSideways) _chimneyRecheckTimer += deltaTime;

        if (!_isSmoking()) _cachedSolidTop = null;
        else
        {
            StoredSmoke += IsSmallEmitter
                ? SmokeUtils.SmallEmitterProduction(StoredSmoke, _sapi.World.Rand.NextSingle)
                : _smokeProduction;
        }

        ReleaseSmoke();

        if (_isSmoking() && SmokeUtils.ShouldExtinguish(StoredSmoke, _smokeProduction, _multiVent))
        {
            _extinguish?.Invoke();
        }
    }

    // A pit kiln's box grows from a blade of grass to a full block after the emitter is initialized,
    // and a burning coal pile loses layers, so the cache lapses with the settings check. A coal pile
    // reports a flat particle box whatever its height, hence the collision boxes too.
    private double SolidTop => _cachedSolidTop ??= Math.Max(
        SmokeUtils.SolidTop(Blockentity.Block.GetCollisionBoxes(_ba, Pos)),
        SmokeUtils.SolidTop(Blockentity.Block.GetParticleCollisionBoxes(_ba, Pos)));

    private int CalculateSmokeProduction()
    {
        return SmokeUtils.SmokeProduction(_baseSmokeProduction, RealSmokeConfig.Instance.SmokeMultiplier);
    }

    private void ReleaseSmoke()
    {
        if (!SmokeUtils.HasEnoughToRelease(StoredSmoke, _smokeProduction)) return;

        // Each tick held back is a coin flip, so a multi-vent releases 2x production half the time, 3x a quarter...
        if (_multiVent
            && SmokeUtils.MultiVentMayHoldBack(StoredSmoke, _smokeProduction)
            && _sapi.World.Rand.NextDouble() < 0.5)
        {
            return;
        }

        int amountToVent = Math.Min(StoredSmoke, SmokeParcelLimits.MaximumAmount);
        StoredSmoke -= amountToVent;

        int smokeTemp = _getSmokeTemperature();
        _content = SmokeUtils.ContentAtTemperature(smokeTemp);

        if (_canVentSideways)
        {
            if (_chimneyRecheckTimer >= CHIMNEY_CHECK_INTERVAL)
            {
                _chimneyRecheckTimer = 0;
                ChimneySearch();
            }

            TryVentTowardChimney(smokeTemp, ref amountToVent);
        }
        
        BlockPos targetPos = _ventTarget.Set(Pos).Up(_ventAboveHeight);
        if (_multiVent)
        {
            SmokeUtils.TryMultiVentSmoke(
                _ba, _smokeController, _sapi.World.Rand, Pos, SolidTop, targetPos, smokeTemp, MultiVentShare(amountToVent), _content, ref amountToVent);
        }
        else
        {
            SmokeUtils.TryVentSmoke(_ba, _smokeController, _sapi.World.Rand, Pos, SolidTop, targetPos, smokeTemp, _content, ref amountToVent);
        }
        
        if (amountToVent >= SmokeUtils.MinimumVentAmount)
        {
            if (_canVentSideways)
            {
                TryVentSideways(smokeTemp, ref amountToVent);
            }
            else if (_canVentFront)
            {
                TryVentFront(smokeTemp, ref amountToVent);
            }
        }

        StoredSmoke += amountToVent;
    }

    private void TryVentTowardChimney(int smokeTemp, ref int releasable)
    {
        if (_chimneyDirection == null) return;

        var successful = _multiVent
            ? SmokeUtils.TryMultiVentSmoke(
                _ba, _smokeController, _sapi.World.Rand, Pos, SolidTop, _chimneyDirection, smokeTemp, MultiVentShare(releasable), _content, ref releasable)
            : SmokeUtils.TryVentSmoke(_ba, _smokeController, _sapi.World.Rand, Pos, SolidTop, _chimneyDirection, smokeTemp, _content, ref releasable);
        
        if ( ! successful )
        {
            _chimneyDirection = null;
        }
    }

    private static int MultiVentShare(int releasable) => (int)Math.Ceiling(releasable / (float)MultiVentShareCount);

    private void TryVentFront(int smokeTemp, ref int releasable)
    {
        BlockPos inFront = _ventTarget.Set(Pos).Add(GasUtils.HorizontalFacing(Block).Opposite);
        SmokeUtils.TryVentSmoke(_ba, _smokeController, _sapi.World.Rand, Pos, SolidTop, inFront, smokeTemp, _content, ref releasable);
    }
    
    private static readonly BlockFacing[] directions = { BlockFacing.EAST, BlockFacing.WEST, BlockFacing.NORTH, BlockFacing.SOUTH };
    private void TryVentSideways(int smokeTemp, ref int releasable)
    {
        if (releasable <= SmokeUtils.MinimumVentAmount) return;
        
        // Fisher-Yates shuffle in-place on a copy of indices
        Span<int> indices = stackalloc int[4] { 0, 1, 2, 3 };
        for (int i = 3; i > 0; i--)
        {
            int j = _sapi.World.Rand.Next(i + 1);
            (indices[i], indices[j]) = (indices[j], indices[i]);
        }
        
        foreach (int idx in indices)
        {
            BlockPos sideways = _ventTarget.Set(Pos).Add(directions[idx]);
            SmokeUtils.TryVentSmoke(_ba, _smokeController, _sapi.World.Rand, Pos, SolidTop, sideways, smokeTemp, _content, ref releasable);
            if (releasable < SmokeUtils.MinimumVentAmount) return;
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
}
