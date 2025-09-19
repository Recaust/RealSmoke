using System;
using RealSmoke.Config;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace RealSmoke;

public class EntityBehaviorAsphyxiate : EntityBehavior
{
    private const float _tickTime = 3;
    private const float _inGasTickTime = 0.5f;
    private float _accumulatedTickTime = 0;
    private float _timeOutOfGas = 0;
    private bool _isInGas = false;
    private const float _coughDelay = 7f;
    private float _sinceLastCough = 0;
    private bool _tookAir = false;
    private bool _secondCheck = false;
    private new EntityPlayer entity;

    public EntityBehaviorAsphyxiate(EntityPlayer entity) : base(entity)
    {
        this.entity = entity;
    }

    public virtual void Initialize(EntityProperties properties, JsonObject attributes)
    {
        base.Initialize(properties, attributes);

        Reset();
    }

    public override void OnGameTick(float deltaTime)
    {
        base.OnGameTick(deltaTime);
        
        EntityBehaviorBreathe breath = entity.GetBehavior<EntityBehaviorBreathe>();

        if ( ! RealSmokeConfig.Instance.Enabled
            || ! RealSmokeConfig.Instance.Asphyxiation
            || ! entity.Alive
            || breath == null
            || entity.World.PlayerByUid(entity.PlayerUID).WorldData.CurrentGameMode != EnumGameMode.Survival
           )
        {
            if (_tookAir && breath != null)
            {
                ReturnBreath(breath);
            }
            return;
        }

        if (_isInGas)
        {
            TakeBreath(breath);
        }

        _accumulatedTickTime += deltaTime;
        if ((_isInGas || _secondCheck)
                ? _accumulatedTickTime < _inGasTickTime
                : _accumulatedTickTime < _tickTime) return;
        _accumulatedTickTime = 0;
        
        // check for gas entities around the player
        Vec3d eyePos = entity.SidedPos.XYZ + entity.LocalEyePos;
        Vec3d eyeBlock = new Vec3d(
            Math.Ceiling(eyePos.X) - 0.5f,
            Math.Ceiling(eyePos.Y) - 0.5f,
            Math.Ceiling(eyePos.Z) - 0.5f);
        
        Entity[] gasEntities = entity.World.GetEntitiesAround(
            eyeBlock,
            _isInGas ? 1 : 0.5f,
            _isInGas ? 1 : 0.5f,
            e => e is EntityGasBase);
        
        int totalGas = 0;
        foreach (var gas in gasEntities)
        {
            EntityGasBase gasEntity = (EntityGasBase)gas;
            totalGas += gasEntity.Amount;
        }
        
        // not much gas nearby
        if (totalGas <= 4)
        {
            if (_isInGas)
            {
                _timeOutOfGas += _inGasTickTime;
            
                // if out of gas for more than tick time, reset
                if (_timeOutOfGas > _tickTime)
                {
                    Reset();
                }
            }
            
            return;
        }

        if (!_isInGas)
        {
            if (!_secondCheck)
            {
                _secondCheck = true;
                return;
            }
        }
        
        _timeOutOfGas = 0;
        _isInGas = true;

        _sinceLastCough += _inGasTickTime;
        if (_sinceLastCough > _coughDelay)
        {
            entity.talkUtil.Talk(EnumTalkType.Hurt2);
            // PlayCoughSound(entity);
            
            _sinceLastCough = 0;
        }
    }
    
    public void PlayCoughSound(EntityPlayer entity)
    {
        var coughPattern = new (float pitch, float volume, int delay)[]
        {
            (2.6f, 0.5f, 0),
            (1.7f, 0.6f, 500)
        };
    
        foreach (var (pitch, volume, delay) in coughPattern)
        {
            entity.World.RegisterCallback((dt) => {
                entity.World.PlaySoundAt(
                    entity.talkUtil.soundName,
                    entity,
                    dualCallByPlayer: null,
                    pitch: pitch,
                    range: 8f,
                    volume: volume
                );
            }, delay);
        }
    }

    private void TakeBreath(EntityBehaviorBreathe breath)
    {
        breath.HasAir = false;
        _tookAir = true;
    }

    private void ReturnBreath(EntityBehaviorBreathe breath)
    {
        breath.HasAir = true;
        _tookAir = false;
    }

    private void Reset()
    {
        EntityBehaviorBreathe breath = entity.GetBehavior<EntityBehaviorBreathe>();
        if (_tookAir && breath != null)
        {
            ReturnBreath(breath);
        }
        _secondCheck = false;
        _isInGas = false;
        _timeOutOfGas = 0;
        _sinceLastCough = 0;
        _accumulatedTickTime = 0;
    }

    public override void OnEntityLoaded()
    {
        Reset();
        
        base.OnEntityLoaded();
    }

    public override void OnEntityDeath(DamageSource damageSourceForDeath)
    {
        Reset();
        
        base.OnEntityDeath(damageSourceForDeath);
    }

    public override string PropertyName() => "entityasphyxiate";
}