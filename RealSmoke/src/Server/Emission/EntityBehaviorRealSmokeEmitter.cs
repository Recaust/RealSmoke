using System;
using System.Collections.Generic;
using RealSmoke.Config;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke;

public class EntityBehaviorRealSmokeEmitter : EntityBehavior
{
    public const string Code = "realsmokeemitter";
    private const float DefaultEntitySize = 1;
    private const float PivotShareOfSelectionHeight = 0.5f;
    private const int MatrixSize = 16;

    // Ticks run only on the server main thread, so every emitter can share one scratch matrix and point.
    private static readonly float[] ModelMatrix = new float[MatrixSize];
    private static readonly Vec3d EmitPoint = new Vec3d();
    private static readonly BlockPos EmitterBlock = new BlockPos(0);
    private static readonly HashSet<string> WarnedMissingMembers = new();

    private ICoreServerAPI sapi;
    private EmitterTickSchedule tickSchedule;
    private SmokeController smokeController;
    private Action<float> scheduledTick;
    private EntitySmokeEmitterConfig config;
    private Func<bool> isSmoking;
    private Func<float> smokeProduction;
    private Func<int> smokeTemperature;
    private int storedSmoke;

    public EntityBehaviorRealSmokeEmitter(Entity entity) : base(entity) { }

    public override string PropertyName() => Code;

    public override void Initialize(EntityProperties properties, JsonObject attributes)
    {
        base.Initialize(properties, attributes);

        sapi = entity.Api as ICoreServerAPI;
        if (sapi == null) return;

        string entityCode = entity.Code.ToString();
        config = ConfigCache<EntitySmokeEmitterConfig>.GetOrCreate(entityCode, () =>
            EntitySmokeEmitterConfig.TryParse(attributes, entityCode, sapi.Logger.Warning,
                out EntitySmokeEmitterConfig parsed) ? parsed : null);
    }

    // Members named by the config may live on behaviors added after this one, so they are bound only once all exist.
    public override void AfterInitialized(bool onFirstSpawn)
    {
        base.AfterInitialized(onFirstSpawn);
        if (config == null || !TryBindMembers()) return;

        ModSystem modSystem = sapi.ModLoader.GetModSystem<ModSystem>();
        tickSchedule = modSystem.EmitterTickSchedule;
        smokeController = modSystem.SmokeController;
        scheduledTick = OnScheduledTick;
        tickSchedule.Add(scheduledTick);
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        tickSchedule?.Remove(scheduledTick);
        base.OnEntityDespawn(despawn);
    }

    private void OnScheduledTick(float deltaTime)
    {
        if (!RealSmokeConfig.Instance.Enabled || !entity.Alive || !isSmoking()) return;
        if (!sapi.World.IsFullyLoadedChunk(EmitterBlock.Set(entity.Pos.X, entity.Pos.Y, entity.Pos.Z))) return;

        int production = SmokeUtils.WholeSmokeProduction(smokeProduction());
        if (RealSmokeConfig.Instance.DisableSmallEmitters && SmokeUtils.IsSmallEmitter(production)) return;
        if (!SmokeUtils.AccumulateCappedAtOneParcel(ref storedSmoke, production,
                RealSmokeConfig.Instance.SmokeMultiplier, sapi.World.Rand.NextSingle)) return;

        SetEmitPoint();
        SmokeUtils.TryVentFromMovingSource(sapi.World.BlockAccessor, smokeController, sapi.World.Rand, EmitPoint,
            entity.Pos.Motion, smokeTemperature(), ref storedSmoke);
    }

    private bool TryBindMembers()
    {
        List<object> targets = new List<object> { entity };
        targets.AddRange(entity.SidedProperties.Behaviors);

        isSmoking = config.IsSmoking == null
            ? static () => true
            : ReflectionHelper.FirstGetter(targets, target => ReflectionHelper.CreateGetter<bool>(target, config.IsSmoking));
        smokeProduction = config.SmokeProduction is int constantProduction
            ? () => constantProduction
            : ReflectionHelper.FirstGetter(targets,
                target => ReflectionHelper.CreateNumberGetter(target, config.SmokeProductionFunction));
        smokeTemperature = SmokeTemperatureGetter(targets);

        return IsBound(isSmoking, "isSmoking", config.IsSmoking)
            & IsBound(smokeProduction, "smokeProductionFunction", config.SmokeProductionFunction)
            & IsBound(smokeTemperature, "temperatureFunction", config.TemperatureFunction);
    }

    private Func<int> SmokeTemperatureGetter(List<object> targets)
    {
        if (config.SmokeTemperature is int constantTemperature) return () => constantTemperature;

        Func<float> fireTemperature = ReflectionHelper.FirstGetter(targets,
            target => ReflectionHelper.CreateNumberGetter(target, config.TemperatureFunction));
        return fireTemperature == null ? null : () => SmokeEmitterConfigurator.SmokeTemperature(fireTemperature());
    }

    private bool IsBound(Delegate getter, string field, string memberName)
    {
        if (getter != null) return true;

        string entityCode = entity.Code.ToString();
        if (WarnedMissingMembers.Add($"{entityCode} {field}"))
        {
            sapi.Logger.Warning($"RealSmoke: {Code}.{field} on {entityCode} names '{memberName}', which neither the "
                + "entity nor any of its behaviors has as a member of the right type; the entity gives no smoke.");
        }

        return false;
    }

    private void SetEmitPoint()
    {
        if (config.EmitFrom == null || !TrySetModelEmitPoint()) SetSelectionTopEmitPoint();
    }

    private bool TrySetModelEmitPoint()
    {
        EntityPos pos = entity.Pos;
        EntityClientProperties appearance = entity.Properties.Client;
        CompositeShape shape = appearance?.Shape;
        CarriedSmokePlacement.LoadEntityModelMatrix(ModelMatrix, pos.Yaw, pos.Pitch, pos.Roll,
            shape?.rotateX ?? 0, shape?.rotateY ?? 0, shape?.rotateZ ?? 0, appearance?.Size ?? DefaultEntitySize,
            entity.SelectionBox.Y2 * PivotShareOfSelectionHeight);
        if (!CarriedSmokePlacement.TryTransformModelPoint(ModelMatrix, config.EmitFrom,
                out double offsetX, out double offsetY, out double offsetZ))
        {
            return false;
        }

        EmitPoint.Set(pos.X + offsetX, pos.Y + offsetY, pos.Z + offsetZ);
        return true;
    }

    private void SetSelectionTopEmitPoint() =>
        EmitPoint.Set(entity.Pos.X, entity.Pos.Y + entity.SelectionBox.Y2, entity.Pos.Z);
}
