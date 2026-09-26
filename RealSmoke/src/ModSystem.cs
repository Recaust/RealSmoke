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
    private const int ConfigPollCadenceMilliseconds = 1000;
    private const int MinimumCommandRadius = 1;
    private const int MaximumCommandRadius = RealSmokeConfig.MaximumSmokeDistance;
    private const int DefaultDespawnRadius = RealSmokeConfig.DefaultSmokeDistance;
    private const int DefaultDebugRadius = 32;

    private Harmony harmony;
    private ICoreServerAPI sapi;
    private ICoreClientAPI capi;
    private SmokeController smokeController;
    private IServerNetworkChannel parcelReplicationChannel;
    private SmokeParcelReplicationService replicationService;
    private SmokePerformanceCaptureService performanceCapture;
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

        api.RegisterEntityBehaviorClass("entityasphyxiate", typeof(EntityBehaviorAsphyxiate));

        api.RegisterBlockEntityBehaviorClass("BlockEntityBehaviorRealSmokeEmitter", typeof(BlockEntityBehaviorRealSmokeEmitter));
        api.RegisterBlockEntityBehaviorClass(BlockEntityBehaviorRealGasPump.ClassName, typeof(BlockEntityBehaviorRealGasPump));
        api.RegisterBlockEntityBehaviorClass("BlockEntityBehaviorSmokeWisps", typeof(BlockEntityBehaviorSmokeWisps));
        api.RegisterBlockBehaviorClass("SmokeWisps", typeof(BlockBehaviorSmokeWisps));
        api.Network.RegisterChannel(ParcelReplicationChannelName)
            .RegisterMessageType<SmokeParcelReplicationBatch>()
            .RegisterMessageType<SmokeParcelDebugBatch>()
            .RegisterMessageType<SmokeConfigUpdate>();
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
            .SetMessageHandler<SmokeConfigUpdate>(update => RealSmokeConfig.Instance.Enabled = update.Enabled);
        debugRenderer = new SmokeParcelDebugRenderer(api, debugState);
        api.Event.RegisterRenderer(debugRenderer, EnumRenderStage.Opaque, "realsmoke-parcel-debug");
        api.Event.RegisterGameTickListener(particleSpawner.OnTick, SmokeParcelParticleSpawner.SliceMilliseconds);
        api.Event.RegisterGameTickListener(_ => ClientConfigManager.PollClientConfig(api), ConfigPollCadenceMilliseconds);
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        base.StartServerSide(api);

        sapi = api;
        smokeController = new SmokeController(api);
        performanceCapture = new SmokePerformanceCaptureService(api, smokeController);
        parcelReplicationChannel = api.Network.GetChannel(ParcelReplicationChannelName);
        replicationService = new SmokeParcelReplicationService(api, smokeController, parcelReplicationChannel);
        api.Event.RegisterGameTickListener(EmitterTickSchedule.Advance, EmitterTickSchedule.SliceMilliseconds);
        api.Event.RegisterGameTickListener(_ =>
        {
            if (!ConfigManager.PollModConfig(api)) return;
            smokeController.SetCapacityLimit(RealSmokeConfig.Instance.MaxSmokeEntities);
            BroadcastEnabled();
        }, ConfigPollCadenceMilliseconds);

        RegisterCommands(api);
    }

    public override void Dispose()
    {
        ClientConfigManager.UnloadModClientConfig();
        ConfigManager.UnloadModConfig();
        SmokePerformanceInstrumentation.Clear();
        if (debugRenderer != null) capi?.Event.UnregisterRenderer(debugRenderer, EnumRenderStage.Opaque);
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
            .WithDescription($"Despawns smoke. Usage: /realsmoke despawn [radius] - defaults to {DefaultDespawnRadius} blocks around you.")
            .WithArgs(api.ChatCommands.Parsers.OptionalInt("radius", DefaultDespawnRadius))
            .RequiresPlayer()
            .HandleWith(args => DespawnSmoke(args.Caller.Player, args[0] as int? ?? DefaultDespawnRadius))
            .EndSub()
            .BeginSub("debug")
            .WithDescription("Toggles authoritative parcel markers. Usage: /realsmoke debug [radius]")
            .WithArgs(api.ChatCommands.Parsers.OptionalInt("radius", DefaultDebugRadius))
            .RequiresPlayer()
            .HandleWith(args => ToggleParcelDebug((IServerPlayer)args.Caller.Player, args[0] as int? ?? DefaultDebugRadius))
            .EndSub()
            .BeginSub("perf")
            .WithDescription("Captures RealSmoke performance samples.")
            .BeginSub("start")
            .WithDescription("Starts a bounded performance capture. Usage: /realsmoke perf start <name>")
            .WithArgs(api.ChatCommands.Parsers.Word("name"))
            .HandleWith(args => performanceCapture.Start(args[0] as string))
            .EndSub()
            .BeginSub("mark")
            .WithDescription("Marks the current capture. Usage: /realsmoke perf mark <name>")
            .WithArgs(api.ChatCommands.Parsers.Word("name"))
            .HandleWith(args => performanceCapture.Mark(args[0] as string))
            .EndSub()
            .BeginSub("stop")
            .WithDescription("Stops the capture and writes its result files.")
            .HandleWith(_ => performanceCapture.Stop())
            .EndSub()
            .EndSub();
    }

    private static bool IsValidCommandRadius(int radius) => radius >= MinimumCommandRadius && radius <= MaximumCommandRadius;

    private static TextCommandResult InvalidRadius() =>
        TextCommandResult.Error($"Radius must be between {MinimumCommandRadius} and {MaximumCommandRadius} blocks.");

    private TextCommandResult DespawnSmoke(IPlayer player, int radius)
    {
        if (!IsValidCommandRadius(radius)) return InvalidRadius();

        smokeController.DespawnSmoke(player.Entity.Pos.AsBlockPos.ToVec3d(), radius, radius);
        return TextCommandResult.Success($"Despawned smoke within a {radius} block radius.");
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
        ConfigManager.SetEnabled(sapi, enabled);
        BroadcastEnabled();
    }

    private void BroadcastEnabled()
    {
        parcelReplicationChannel.BroadcastPacket(new SmokeConfigUpdate { Enabled = RealSmokeConfig.Instance.Enabled });
    }
}
