using System;
using HarmonyLib;
using RealSmoke.Config;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.CommandAbbr;
using Vintagestory.API.Server;

namespace RealSmoke;

public class ModSystem : Vintagestory.API.Common.ModSystem
{
    public const string ModId = "realsmoke";
    private const string HarmonyId = ModId;
    private const string ParcelReplicationChannelName = "realsmokeparcels";
    private const int ConfigPollIntervalMilliseconds = 1000;
    private const int MinimumCommandRadius = 1;
    private const int MaximumCommandRadius = RealSmokeConfig.MaximumSmokeDistance;
    private const int DefaultDebugRadius = 32;

    private Harmony harmony;
    private ICoreServerAPI sapi;
    private ICoreClientAPI capi;
    private SmokeController smokeController;
    private IServerNetworkChannel parcelReplicationChannel;
    private SmokeParcelReplicationService replicationService;
    private readonly SmokeServerSchedule serverSchedule = new SmokeServerSchedule();
    private SmokeParcelDebugRenderer debugRenderer;

    public SmokeController SmokeController => smokeController;
    public EmitterTickSchedule EmitterTickSchedule { get; } = new EmitterTickSchedule();

    public override void StartPre(ICoreAPI api)
    {
        base.StartPre(api);

        ConfigManager.EnsureModConfigLoaded(api);
        ConfigManager.PublishEnabled(api);

        if (!Harmony.HasAnyPatches(HarmonyId))
        {
            harmony = new Harmony(HarmonyId);
            harmony.PatchAll();
        }
    }

    public override void Start(ICoreAPI api)
    {
        base.Start(api);

        api.RegisterEntity(EntitySmokeLegacy.ClassName, typeof(EntitySmokeLegacy));
        api.RegisterEntityBehaviorClass("entityasphyxiate", typeof(EntityBehaviorAsphyxiate));
        api.RegisterEntityBehaviorClass(EntityBehaviorRealSmokeCarried.Code, typeof(EntityBehaviorRealSmokeCarried));
        api.RegisterEntityBehaviorClass(EntityBehaviorRealSmokeEmitter.Code, typeof(EntityBehaviorRealSmokeEmitter));

        api.RegisterBlockEntityBehaviorClass("BlockEntityBehaviorRealSmokeEmitter", typeof(BlockEntityBehaviorRealSmokeEmitter));
        api.RegisterBlockEntityBehaviorClass(BlockEntityBehaviorRealGasPump.ClassName, typeof(BlockEntityBehaviorRealGasPump));
        api.RegisterBlockEntityBehaviorClass("BlockEntityBehaviorSmokeWisps", typeof(BlockEntityBehaviorSmokeWisps));
        api.RegisterBlockBehaviorClass("SmokeWisps", typeof(BlockBehaviorSmokeWisps));
        api.Network.RegisterChannel(ParcelReplicationChannelName)
            .RegisterMessageType<SmokeParcelReplicationBatch>()
            .RegisterMessageType<SmokeParcelDebugBatch>()
            .RegisterMessageType<SmokeConfigUpdate>()
            .RegisterMessageType<SmokeParcelCountReport>();
    }

    public override void AssetsFinalize(ICoreAPI api)
    {
        base.AssetsFinalize(api);
        if (api.Side != EnumAppSide.Server) return;

        foreach (CollectibleObject collectible in api.World.Collectibles)
        {
            CarriedSmokeConfig.For(collectible, api.Logger);
        }
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        base.StartClientSide(api);
        capi = api;
        ClientConfigManager.TryToLoadClientConfig(api);
        SmokeParcelDebugState debugState = new SmokeParcelDebugState();
        SmokeParcelParticleSpawner particleSpawner = new SmokeParcelParticleSpawner(
            api, SmokeParcelReplicationService.IntervalSeconds);
        api.Network.GetChannel(ParcelReplicationChannelName)
            .SetMessageHandler<SmokeParcelReplicationBatch>(particleSpawner.OnReplicationReceived)
            .SetMessageHandler<SmokeParcelDebugBatch>(debugState.Apply)
            .SetMessageHandler<SmokeConfigUpdate>(update => RealSmokeConfig.Instance.Enabled = update.Enabled)
            .SetMessageHandler<SmokeParcelCountReport>(report => api.ShowChatMessage(
                $"Alive smoke parcels: {report.ServerParcelCount} on the server, {particleSpawner.ReplicaCount} on this client."));
        debugRenderer = new SmokeParcelDebugRenderer(api, debugState);
        api.Event.RegisterRenderer(debugRenderer, EnumRenderStage.Opaque, "realsmoke-parcel-debug");
        api.Event.RegisterGameTickListener(particleSpawner.OnTick, SmokeParcelParticleSpawner.SliceMilliseconds);
        api.Event.RegisterGameTickListener(_ => ClientConfigManager.PollClientConfig(api), ConfigPollIntervalMilliseconds);
        RegisterClientCommands(api);
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        base.StartServerSide(api);

        sapi = api;
        smokeController = new SmokeController(api);
        parcelReplicationChannel = api.Network.GetChannel(ParcelReplicationChannelName);
        replicationService = new SmokeParcelReplicationService(api, smokeController, parcelReplicationChannel);
        new SmokeQueryApi(sphere => smokeController.GetSmokeAmount(sphere), Environment.CurrentManagedThreadId)
            .Publish(api.ObjectCache);
        api.Event.RegisterGameTickListener(elapsedSeconds => serverSchedule.Advance(elapsedSeconds,
            smokeController.AdvanceServerSlice, replicationService.OnReplicationSliceTick,
            EmitterTickSchedule.Advance), SmokeServerSchedule.SliceMilliseconds);
        api.Event.OnEntitySpawn += entity => EntityBehaviorRealSmokeCarried.AttachIfCarryingSmoke(entity, api.Logger);
        api.Event.OnEntityLoaded += entity => EntityBehaviorRealSmokeCarried.AttachIfCarryingSmoke(entity, api.Logger);
        api.Event.RegisterGameTickListener(_ =>
        {
            ConfigManager.PollModConfig(api);
            PublishConfigIfChanged();
        }, ConfigPollIntervalMilliseconds);

        RegisterCommands(api);
    }

    public override void Dispose()
    {
        ClientConfigManager.UnloadModClientConfig();
        ConfigManager.UnloadModConfig();
        if (debugRenderer != null) capi?.Event.UnregisterRenderer(debugRenderer, EnumRenderStage.Opaque);
        if (sapi != null) SmokeQueryApi.Withdraw(sapi.ObjectCache);
        smokeController?.Dispose();
        harmony?.UnpatchAll(HarmonyId);
        base.Dispose();
    }

    private void RegisterCommands(ICoreServerAPI api)
    {
        api.ChatCommands.Create("realsmoke")
            .RequiresPrivilege(Privilege.controlserver)
            .WithDescription("Commands for RealSmoke mod.")
            .BeginSub("disable")
            .WithDescription("Disables RealSmoke temporarily, removing all smoke and pausing smoke emission.")
            .HandleWith(_ =>
            {
                SetEnabled(false);
                return TextCommandResult.Success("RealSmoke temporarily disabled. Persistent changes can be made via the modconfig file.");
            })
            .EndSub()
            .BeginSub("enable")
            .WithDescription("Enables RealSmoke mod.")
            .HandleWith(_ =>
            {
                SetEnabled(true);
                return TextCommandResult.Success("RealSmoke temporarily enabled. Persistent changes can be made via the modconfig file.");
            })
            .EndSub()
            .BeginSub("despawn")
            .WithDescription("Despawns every smoke parcel in the world.")
            .HandleWith(_ => DespawnAllSmoke())
            .EndSub()
            .BeginSub("count")
            .WithDescription("Reports how many smoke parcels are alive on the server and on your client.")
            .RequiresPlayer()
            .HandleWith(args => ReportParcelCount((IServerPlayer)args.Caller.Player))
            .EndSub()
            .BeginSub("debug")
            .WithDescription("Toggles authoritative parcel markers. Usage: /realsmoke debug [radius]")
            .WithArgs(api.ChatCommands.Parsers.OptionalInt("radius", DefaultDebugRadius))
            .RequiresPlayer()
            .HandleWith(args => ToggleParcelDebug((IServerPlayer)args.Caller.Player, args[0] as int? ?? DefaultDebugRadius))
            .EndSub();
    }

    private static void RegisterClientCommands(ICoreClientAPI api)
    {
        api.ChatCommands.Create("realsmoke")
            .RequiresPrivilege(Privilege.chat)
            .WithDescription("Client-side RealSmoke preferences.")
            .BeginSub("square")
            .WithDescription("Draws smoke particles as flat squares.")
            .HandleWith(_ => SetParticleShape(api, square: true))
            .EndSub()
            .BeginSub("round")
            .WithDescription("Draws smoke particles as spheres.")
            .HandleWith(_ => SetParticleShape(api, square: false))
            .EndSub();
    }

    private static TextCommandResult SetParticleShape(ICoreClientAPI api, bool square)
    {
        ClientConfigManager.SetSquareSmokeParticles(api, square);
        return TextCommandResult.Success(square ? "Smoke particles are now square." : "Smoke particles are now round.");
    }

    private static bool IsValidCommandRadius(int radius) => radius >= MinimumCommandRadius && radius <= MaximumCommandRadius;

    private static TextCommandResult InvalidRadius() =>
        TextCommandResult.Error($"Radius must be between {MinimumCommandRadius} and {MaximumCommandRadius} blocks.");

    private TextCommandResult DespawnAllSmoke()
    {
        int despawnedCount = smokeController.DespawnAllSmoke();
        return TextCommandResult.Success($"Despawned {despawnedCount} smoke parcels.");
    }

    private TextCommandResult ReportParcelCount(IServerPlayer player)
    {
        parcelReplicationChannel.SendPacket(
            new SmokeParcelCountReport { ServerParcelCount = smokeController.ParcelCount }, player);
        return TextCommandResult.Success();
    }

    private TextCommandResult ToggleParcelDebug(IServerPlayer player, int radius)
    {
        if (!IsValidCommandRadius(radius)) return InvalidRadius();

        return replicationService.ToggleDebug(player, radius)
            ? TextCommandResult.Success($"Authoritative parcel markers enabled within {radius} blocks.")
            : TextCommandResult.Success("Authoritative parcel markers disabled.");
    }

    private void SetEnabled(bool enabled)
    {
        RealSmokeConfig.Instance.Enabled = enabled;
        PublishConfigIfChanged();
    }

    private void PublishConfigIfChanged()
    {
        if (!ConfigManager.PublishIfChanged(sapi)) return;
        parcelReplicationChannel.BroadcastPacket(new SmokeConfigUpdate { Enabled = RealSmokeConfig.Instance.Enabled });
    }
}
