using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace RealSmoke;

public class BlockEntityBehaviorSmokeWisps : BlockEntityBehavior
{
    private const int DefaultWispCount = 3;
    private const float DefaultHeight = 1.2f;
    private const float DefaultSpread = 0.15f;
    private const int OriginComponents = 3;
    private static readonly float[] DefaultOrigin = [BlockVoxels.BlockCenter, BlockVoxels.BlockCenter, BlockVoxels.BlockCenter];

    private SmokeWispRenderer renderer;
    private SmokeWispSource source;

    public BlockEntityBehaviorSmokeWisps(BlockEntity blockentity) : base(blockentity) { }

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);
        if (api is not ICoreClientAPI capi) return;

        string litMember = properties["isLit"].AsString(null);
        Func<bool> isLit = BlockStatePredicate.Create(Blockentity, litMember);
        if (isLit == null)
        {
            api.Logger.Warning("[RealSmoke] {0} has no isLit member '{1}'; it draws no wisps", Blockentity.GetType().Name, litMember);
            return;
        }

        renderer = capi.ModLoader.GetModSystem<SphereParticleSystem>()?.Wisps;
        if (renderer == null) return;

        source = new SmokeWispSource(Pos.Copy(), isLit, [ReadShape(properties)]);
        renderer.Add(source);
    }

    public override void OnBlockRemoved()
    {
        renderer?.Remove(source);
        base.OnBlockRemoved();
    }

    public override void OnBlockUnloaded()
    {
        renderer?.Remove(source);
        base.OnBlockUnloaded();
    }

    private SmokeWispShape ReadShape(JsonObject properties)
    {
        float[] origin = BlockVariantPoints.FirstMatch(OriginsByType(properties["originByType"]), Blockentity.Block.Code.Path,
            properties["origin"].AsArray<float>(null));
        if (origin?.Length != OriginComponents) origin = DefaultOrigin;
        string facingVariant = properties["facingVariant"].AsString(null);
        string facing = facingVariant == null ? null : Blockentity.Block.Variant[facingVariant];
        (float originX, float originZ) = BlockVariantPoints.RotateToFacing(origin[0], origin[2], facing);

        return SmokeWispShape.Create(
            properties["wispCount"].AsInt(DefaultWispCount),
            properties["height"].AsFloat(DefaultHeight),
            properties["spread"].AsFloat(DefaultSpread),
            originX, origin[1], originZ);
    }

    // Kept in the order the patch lists them, so a specific pattern written first wins.
    private static (string Pattern, float[] Origin)[] OriginsByType(JsonObject originByType)
    {
        if (originByType.Token is not JObject patterns) return [];
        List<(string, float[])> candidates = new List<(string, float[])>();
        foreach (JProperty pattern in patterns.Properties())
        {
            if (pattern.Value is JArray origin) candidates.Add((pattern.Name, origin.ToObject<float[]>()));
        }
        return candidates.ToArray();
    }
}
