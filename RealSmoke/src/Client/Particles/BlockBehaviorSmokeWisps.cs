using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// For always-lit blocks with no block entity, such as candles and chandeliers. Such a block has no
// lifecycle to register from, so it is reported from the engine's client particle ticks instead.
public class BlockBehaviorSmokeWisps : BlockBehavior
{
    private const float VoxelsPerBlock = BlockVoxels.PerBlock;
    private const float DefaultHeight = 0.45f;
    private const int WispsPerWick = 1;
    private const float WickSpread = 0f;
    private const int WickRotationCount = 4;
    private static readonly Func<bool> AlwaysLit = static () => true;

    private float[][] wicksInVoxels = [];
    private string wickCountVariant;
    private bool turnsWithPosition;
    private float height;
    private ICoreClientAPI capi;
    private SmokeWispSourceTracker sourceTracker;

    public BlockBehaviorSmokeWisps(Block block) : base(block) { }

    public override void Initialize(JsonObject properties)
    {
        base.Initialize(properties);
        wicksInVoxels = properties["wicks"].AsObject<float[][]>([]);
        wickCountVariant = properties["wickCountVariant"].AsString(null);
        turnsWithPosition = properties["turnsWithPosition"].AsBool(false);
        height = properties["height"].AsFloat(DefaultHeight);
    }

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        capi = api as ICoreClientAPI;
    }

    public override bool ShouldReceiveClientParticleTicks(IWorldAccessor world, IPlayer byPlayer, BlockPos pos, ref EnumHandling handling)
    {
        handling = EnumHandling.Handled;
        return true;
    }

    public override void OnAsyncClientParticleTick(IAsyncParticleManager manager, BlockPos pos, float windAffectednessAtPos, float secondsTicking)
    {
        sourceTracker ??= capi?.ModLoader.GetModSystem<SphereParticleSystem>()?.Wisps?.SourceTracker;
        if (sourceTracker == null) return;

        long key = SmokeWispSourceTracker.KeyFor(pos.X, pos.InternalY, pos.Z);
        long now = Environment.TickCount64;
        if (sourceTracker.Refresh(key, block.BlockId, now)) return;

        sourceTracker.Add(key, block.BlockId, now, new SmokeWispSource(pos.Copy(), AlwaysLit, WickShapesAt(pos)));
    }

    // Candle bunches turn their model by a hash of the block position; this is the same hash, so
    // the wisps land on the wicks the player sees.
    private SmokeWispShape[] WickShapesAt(BlockPos pos)
    {
        int litWicks = wickCountVariant == null ? wicksInVoxels.Length : SmokeWisps.TrailingNumber(block.Variant[wickCountVariant]);
        int quarterTurns = turnsWithPosition ? GameMath.MurmurHash3Mod(pos.X, pos.Y, pos.Z, WickRotationCount) : 0;
        SmokeWispShape[] shapes = new SmokeWispShape[Math.Clamp(litWicks, 0, wicksInVoxels.Length)];

        for (int wick = 0; wick < shapes.Length; wick++)
        {
            float[] voxel = wicksInVoxels[wick];
            (float x, float z) = BlockVariantPoints.RotateQuarterTurns(voxel[0] / VoxelsPerBlock, voxel[2] / VoxelsPerBlock, quarterTurns);
            shapes[wick] = SmokeWispShape.Create(WispsPerWick, height, WickSpread, x, voxel[1] / VoxelsPerBlock, z);
        }

        return shapes;
    }
}
