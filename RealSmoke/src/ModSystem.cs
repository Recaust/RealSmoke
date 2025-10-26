using Vintagestory.API.Common;
using Vintagestory.API.Server;
using HarmonyLib;
using System;
using Vintagestory.API.Common.CommandAbbr;
using Vintagestory.API.MathTools;

using RealSmoke.Config;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Util;

namespace RealSmoke;

public class ModSystem : Vintagestory.API.Common.ModSystem
{
    private const string harmonyId = "realsmoke";
    private Harmony harmony;
    private ICoreServerAPI sapi;

    public override void StartPre(ICoreAPI api)
    {
        base.StartPre(api);
        
        ConfigManager.EnsureModConfigLoaded(api);
        
        api.World.Config.SetBool("RealSmokeEnabled", RealSmokeConfig.Instance.Enabled);
        SmokeUtils.Init();
        
        if (!Harmony.HasAnyPatches(harmonyId))
        {
            harmony = new Harmony(harmonyId);
            harmony.PatchAll();
        }
    }
    
    public override void Start(ICoreAPI api)
    {
        base.Start(api);
        
        api.RegisterEntityBehaviorClass("entitygasphysics", typeof(EntityBehaviorGasPhysics));
        api.RegisterEntity("EntitySmoke", typeof(EntitySmoke));
        
        api.RegisterEntityBehaviorClass("entityasphyxiate", typeof(EntityBehaviorAsphyxiate));
        
        api.RegisterBlockEntityBehaviorClass("BlockEntityBehaviorRealSmokeEmitter", typeof(BlockEntityBehaviorRealSmokeEmitter));
        api.RegisterBlockEntityBehaviorClass("BlockEntityBehaviorRealGasPump", typeof(BlockEntityBehaviorRealGasPump));
    }
    
    public override void StartServerSide(ICoreServerAPI api)
    {
        base.StartServerSide(api);

        sapi = api;

        api.ChatCommands.Create("realsmoke")
            .RequiresPrivilege(Privilege.controlserver)
            .WithDescription("Commands for RealSmoke mod.")
            .BeginSub("disable")
            .WithDescription("Disables RealSmoke mod temporarily. Smoke will disappear quickly.")
            .HandleWith((args) =>
            {
                RealSmokeConfig.Instance.Enabled = false;
                return TextCommandResult.Success("RealSmoke temporarily disabled. Persistent changes can be made via the modconfig file.");
            })
            .EndSub()
            .BeginSub("enable")
            .WithDescription("Enables RealSmoke mod.")
            .HandleWith((args) =>
            {
                RealSmokeConfig.Instance.Enabled = true;
                return TextCommandResult.Success("RealSmoke temporarily enabled. Persistent changes can be made via the modconfig file.");
            })
            .EndSub()
            .BeginSub("clear")
            .WithDescription("Clears legacy smoke blocks from versions 0.6.5 and below.\n" +
                             "To remove smoke entities spawned by newer versions, use either the disable or despawn commands.\n" +
                             "Usage: /realsmoke clear [radius] - defaults to 50 blocks around you.")
            .WithArgs(api.ChatCommands.Parsers.OptionalInt("radius", 50))
            .HandleWith((args) =>
            {
                var player = args.Caller.Player;
                if (player?.Entity == null)
                {
                    return TextCommandResult.Error("This command can only be used by players in-game.");
                }

                int radius = args[0] as int? ?? 50;
                if (radius < 1 || radius > 500)
                {
                    return TextCommandResult.Error("Radius must be between 1 and 500 blocks.");
                }

                var playerPos = player.Entity.Pos.AsBlockPos;
                int legacy_ClearedCount = Legacy_ClearSmokeInArea(api, playerPos, radius);
        
                return TextCommandResult.Success($"Cleared {legacy_ClearedCount} smoke blocks within a {radius} block radius.");
            })
            .EndSub()
            .BeginSub("despawn")
            .WithDescription("Despawns smoke entities. Usage: /realsmoke despawn [radius] - defaults to 500 blocks around you")
            .WithArgs(api.ChatCommands.Parsers.OptionalInt("radius", 500))
            .HandleWith((args) =>
            {
                var player = args.Caller.Player;
                if (player?.Entity == null)
                {
                    return TextCommandResult.Error("This command can only be used by players in-game.");
                }

                int radius = args[0] as int? ?? 500;
                if (radius < 1 || radius > 1500)
                {
                    return TextCommandResult.Error("Radius must be between 1 and 1500 blocks.");
                }

                var playerPos = player.Entity.Pos.AsBlockPos;
                int clearedCount = ClearSmoke(api, playerPos, radius);
        
                return TextCommandResult.Success($"Despawned {clearedCount} smoke entities within a {radius} block radius.");
            })
            .EndSub();
    }

    public override void Dispose()
    {
        if (sapi != null)
        {
            sapi.World.LoadedEntities.Foreach(e =>
            {
                if (e.Value is EntityGasBase)
                {
                    sapi.World.DespawnEntity(e.Value, new EntityDespawnData());
                }
            });
        }

        ConfigManager.UnloadModConfig();
        harmony?.UnpatchAll(harmonyId);
        base.Dispose();
    }
    
    private int ClearSmoke(ICoreServerAPI api, BlockPos center, int radius)
    {
        int smokeBlockId = api.World.GetBlock(new AssetLocation("realsmoke:smoke")).BlockId;
        IBulkBlockAccessor bulk = api.World.BulkBlockAccessor;
        int clearedCount = 0;

        BlockPos pos = new BlockPos(0, 0, 0);

        api.World
            .GetEntitiesAround(center.ToVec3d(), radius, radius, e => e is EntitySmoke)
            .Foreach(e =>
        {
            ((EntitySmoke) e).Despawn();
            clearedCount++;
        });

        return clearedCount;
    }
    
    private int Legacy_ClearSmokeInArea(ICoreServerAPI api, BlockPos center, int radius)
    {
        int smokeBlockId = api.World.GetBlock(new AssetLocation("realsmoke:smoke")).BlockId;
        IBulkBlockAccessor bulk = api.World.BulkBlockAccessor;
        int clearedCount = 0;

        int minX = center.X - radius;
        int maxX = center.X + radius;
        int minZ = center.Z - radius;
        int maxZ = center.Z + radius;
        int minY = Math.Max(0, center.Y - radius);
        int maxY = Math.Min(api.World.BlockAccessor.MapSizeY - 1, center.Y + radius);

        BlockPos pos = new BlockPos(0, 0, 0);

        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    pos.Set(x, y, z);

                    if (api.World.BlockAccessor.GetBlockId(pos) == smokeBlockId)
                    {
                        bulk.SetBlock(0, pos);
                        clearedCount++;
                    }
                }
            }
        }

        bulk.Commit();

        return clearedCount;
    }

}