using System;
using System.Collections.Generic;
using RealSmoke.Config;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace RealSmoke;

public class EntityBehaviorRealSmokeCarried : EntityBehavior
{
    public const string Code = "realsmokecarried";
    private const string RightHandAttachmentCode = "RightHand";
    private const string LeftHandAttachmentCode = "LeftHand";
    private const int RightHandSourceIndex = 0;
    private const int LeftHandSourceIndex = 1;
    private const int FirstGearSourceIndex = 2;
    private const int GroundSourceIndex = 0;
    private const float DefaultEntitySize = 1;
    private const int MatrixSize = 16;

    // Ticks run only on the server main thread, so every carrier can share one set of scratch matrices.
    private static readonly float[] BodyMatrix = new float[MatrixSize];
    private static readonly float[] ItemMatrix = new float[MatrixSize];
    private static readonly Vec3d EmitPoint = new Vec3d();
    private static readonly BlockPos CarrierBlock = new BlockPos(0);
    private static readonly Dictionary<string, string> WornParentElementByCode = new();

    private ICoreServerAPI sapi;
    private EmitterTickSchedule tickSchedule;
    private SmokeController smokeController;
    private Action<float> scheduledTick;
    private int[] storedSmokeBySource = new int[FirstGearSourceIndex];
    private CollectibleObject[] collectibleBySource = new CollectibleObject[FirstGearSourceIndex];

    public EntityBehaviorRealSmokeCarried(Entity entity) : base(entity) { }

    public override string PropertyName() => Code;

    public static void AttachIfCarryingSmoke(Entity entity, ILogger logger)
    {
        ItemStack groundStack = entity switch
        {
            EntityItem item => item.Itemstack,
            IProjectile projectile => projectile.ProjectileStack,
            _ => null
        };
        CarriedSmokeConfig config = CarriedSmokeConfig.For(groundStack?.Collectible, logger);
        if (config == null || !config.SmokesWhen(CarriedSmokeSituation.Ground)) return;
        if (entity.HasBehavior<EntityBehaviorRealSmokeCarried>()) return;

        EntityBehaviorRealSmokeCarried behavior = new EntityBehaviorRealSmokeCarried(entity);
        behavior.Initialize(entity.Properties, null);
        entity.AddBehavior(behavior);
    }

    public override void Initialize(EntityProperties properties, JsonObject attributes)
    {
        base.Initialize(properties, attributes);

        sapi = entity.Api as ICoreServerAPI;
        if (sapi == null) return;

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
        if (!RealSmokeConfig.Instance.Enabled || !entity.Alive) return;
        if (!sapi.World.IsFullyLoadedChunk(CarrierBlock.Set(entity.Pos.X, entity.Pos.Y, entity.Pos.Z))) return;

        switch (entity)
        {
            case EntityItem item:
                if (entity.OnGround) EmitFromGround(item.Itemstack);
                break;
            case IProjectile projectile:
                if (projectile.Stuck) EmitFromGround(projectile.ProjectileStack);
                break;
            case EntityAgent agent:
                EmitFromCarrier(agent);
                break;
        }
    }

    private void EmitFromGround(ItemStack stack)
    {
        CarriedSmokeConfig config = SourceConfig(GroundSourceIndex, stack, CarriedSmokeSituation.Ground);
        if (config == null || !Accumulate(GroundSourceIndex, config)) return;

        ModelTransform groundTransform = config.GroundTransform;
        if (groundTransform == null)
        {
            SetEyePoint();
        }
        else
        {
            CarriedSmokePlacement.LoadGroundItemMatrix(ItemMatrix, groundTransform);
            SetPointFrom(ItemMatrix, config);
        }

        Release(GroundSourceIndex, config);
    }

    private void EmitFromCarrier(EntityAgent agent)
    {
        EmitFromHand(agent.RightHandItemSlot, RightHandSourceIndex, RightHandAttachmentCode);
        EmitFromHand(agent.LeftHandItemSlot, LeftHandSourceIndex, LeftHandAttachmentCode);

        IInventory gear = GearInventory(agent);
        if (gear == null) return;

        EnsureSourceCapacity(FirstGearSourceIndex + gear.Count);
        for (int slotIndex = 0; slotIndex < gear.Count; slotIndex++)
        {
            EmitFromGear(gear[slotIndex]?.Itemstack, FirstGearSourceIndex + slotIndex);
        }
    }

    private void EmitFromHand(ItemSlot slot, int sourceIndex, string attachmentCode)
    {
        ItemStack stack = slot is ItemSlotSkill ? null : slot?.Itemstack;
        CarriedSmokeConfig config = SourceConfig(sourceIndex, stack, CarriedSmokeSituation.Held);
        if (config == null || !Accumulate(sourceIndex, config)) return;

        ModelTransform handTransform = sourceIndex == LeftHandSourceIndex ? config.OffHandTransform : config.HandTransform;
        AttachmentPointAndPose hand = PosedAnimator()?.GetAttachmentPointPose(attachmentCode);
        if (hand?.AttachPoint == null || handTransform == null)
        {
            SetEyePoint();
        }
        else
        {
            LoadCarrierBodyMatrix();
            CarriedSmokePlacement.LoadHeldItemMatrix(ItemMatrix, BodyMatrix, hand.AnimModelMatrix, hand.AttachPoint, handTransform);
            SetPointFrom(ItemMatrix, config);
        }

        Release(sourceIndex, config);
    }

    private void EmitFromGear(ItemStack stack, int sourceIndex)
    {
        CarriedSmokeConfig config = SourceConfig(sourceIndex, stack, CarriedSmokeSituation.Worn);
        if (config == null || !Accumulate(sourceIndex, config)) return;

        string elementName = config.Element ?? WornParentElement(stack);
        ElementPose elementPose = elementName == null ? null : PosedAnimator()?.GetPosebyName(elementName);
        if (elementPose == null)
        {
            SetEyePoint();
        }
        else
        {
            LoadCarrierBodyMatrix();
            CarriedSmokePlacement.LoadWornItemMatrix(ItemMatrix, BodyMatrix, elementPose.AnimModelMatrix);
            SetPointFrom(ItemMatrix, config);
        }

        Release(sourceIndex, config);
    }

    private CarriedSmokeConfig SourceConfig(int sourceIndex, ItemStack stack, CarriedSmokeSituation situation)
    {
        CollectibleObject collectible = stack?.Collectible;
        if (collectibleBySource[sourceIndex] != collectible)
        {
            collectibleBySource[sourceIndex] = collectible;
            storedSmokeBySource[sourceIndex] = 0;
        }

        CarriedSmokeConfig config = CarriedSmokeConfig.For(collectible, sapi.Logger);
        if (config == null || !config.SmokesWhen(situation)) return null;
        if (CarriedSmokeConfig.IsSituationDisabled(situation, RealSmokeConfig.Instance.DisableEquippedEmitters)) return null;
        if (RealSmokeConfig.Instance.DisableSmallEmitters && SmokeUtils.IsSmallEmitter(config.SmokeProduction)) return null;
        return config;
    }

    private bool Accumulate(int sourceIndex, CarriedSmokeConfig config)
    {
        int storedSmoke = storedSmokeBySource[sourceIndex];
        int smokeProduction = SmokeUtils.SmokeProduction(config.SmokeProduction, RealSmokeConfig.Instance.SmokeMultiplier);
        int producedSmoke = SmokeUtils.IsSmallEmitter(config.SmokeProduction)
            ? SmokeUtils.SmallEmitterProduction(storedSmoke, sapi.World.Rand.NextSingle)
            : smokeProduction;
        // A carried source never goes out, so a vent that stays crowded must not build an endless backlog.
        storedSmoke = Math.Min(storedSmoke + producedSmoke, SmokeParcelLimits.MaximumAmount);
        storedSmokeBySource[sourceIndex] = storedSmoke;
        return SmokeUtils.HasEnoughToRelease(storedSmoke, smokeProduction);
    }

    private void Release(int sourceIndex, CarriedSmokeConfig config)
    {
        Vec3d motion = entity.Pos.Motion;
        EmitPoint.Y += CarriedSmokePlacement.ReleaseHeightAboveModel;
        SmokeUtils.TryVentAtPoint(sapi.World.BlockAccessor, smokeController, sapi.World.Rand, EmitPoint,
            CarriedSmokePlacement.ReleaseVelocity(motion.X, motion.Y, motion.Z), config.SmokeTemperature,
            SmokeUtils.ContentAtTemperature(config.SmokeTemperature), ref storedSmokeBySource[sourceIndex]);
    }

    private IAnimator PosedAnimator() => entity.requirePosesOnServer ? entity.AnimManager?.Animator : null;

    private void LoadCarrierBodyMatrix()
    {
        float yaw = CarriedSmokePlacement.CarrierBodyYaw(entity is EntityPlayer,
            (entity as EntityAgent)?.BodyYawServer ?? 0, entity.Pos.Yaw);
        EntityClientProperties appearance = entity.Properties.Client;
        CarriedSmokePlacement.LoadBodyMatrix(BodyMatrix, yaw, appearance?.Shape?.rotateY ?? 0,
            appearance?.Size ?? DefaultEntitySize);
    }

    private void SetPointFrom(float[] itemMatrix, CarriedSmokeConfig config)
    {
        if (!CarriedSmokePlacement.TryTransformModelPoint(itemMatrix, config.EmitFrom,
                out double offsetX, out double offsetY, out double offsetZ))
        {
            SetEyePoint();
            return;
        }

        EmitPoint.Set(entity.Pos.X + offsetX, entity.Pos.Y + offsetY, entity.Pos.Z + offsetZ);
    }

    private void SetEyePoint() => EmitPoint.Set(entity.Pos.X, entity.Pos.Y + entity.LocalEyePos.Y, entity.Pos.Z);

    private void EnsureSourceCapacity(int sourceCount)
    {
        if (storedSmokeBySource.Length >= sourceCount) return;

        Array.Resize(ref storedSmokeBySource, sourceCount);
        Array.Resize(ref collectibleBySource, sourceCount);
    }

    private static IInventory GearInventory(EntityAgent agent)
    {
        if (agent is EntityPlayer player)
        {
            return player.Player?.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName);
        }

        return agent.GetBehavior<EntityBehaviorContainer>()?.Inventory;
    }

    private string WornParentElement(ItemStack stack)
    {
        string itemCode = stack.Collectible.Code.ToString();
        if (WornParentElementByCode.TryGetValue(itemCode, out string elementName)) return elementName;

        elementName = FirstStepParentName(WearableShape(stack));
        WornParentElementByCode[itemCode] = elementName;
        return elementName;
    }

    private Shape WearableShape(ItemStack stack)
    {
        CollectibleObject collectible = stack.Collectible;
        CompositeShape compositeShape = IAttachableToEntity.FromCollectible(collectible)?.GetAttachedShape(stack, "")
            ?? (collectible as Item)?.Shape
            ?? (collectible as Block)?.Shape;
        return compositeShape?.Base == null
            ? null
            : Shape.TryGet(sapi, compositeShape.Base.CopyWithPathPrefixAndAppendixOnce("shapes/", ".json"));
    }

    private static string FirstStepParentName(Shape shape)
    {
        if (shape?.Elements == null) return null;

        foreach (ShapeElement element in shape.Elements)
        {
            if (!string.IsNullOrEmpty(element.StepParentName)) return element.StepParentName;
        }

        return null;
    }
}
