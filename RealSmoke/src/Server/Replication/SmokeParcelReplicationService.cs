using System.Collections.Generic;
using RealSmoke.Config;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace RealSmoke;

public sealed class SmokeParcelReplicationService
{
    public const int CadenceMilliseconds = 200;
    public const float IntervalSeconds = CadenceMilliseconds / 1000f;
    private const int SliceMilliseconds = 20;

    private readonly ICoreServerAPI serverApi;
    private readonly SmokeController smokeController;
    private readonly IServerNetworkChannel channel;
    private readonly Dictionary<string, SmokeParcelServerSession> sessionsByPlayer = new Dictionary<string, SmokeParcelServerSession>();
    private readonly Dictionary<string, int> debugRadiusByPlayer = new Dictionary<string, int>();
    private readonly List<SmokeParcelHandle> parcels = new List<SmokeParcelHandle>();
    private readonly List<SmokeParcelState> debugStates = new List<SmokeParcelState>();
    private readonly List<SmokeParcelReplicationSource> sources = new List<SmokeParcelReplicationSource>();
    private readonly SmokeParcelNearestSelector nearestSelector = new SmokeParcelNearestSelector();
    private readonly SmokeParcelPacketWriter packetWriter = new SmokeParcelPacketWriter();
    private readonly List<byte[]> packets = new List<byte[]>();
    private readonly SmokeParcelReplicationBatch packetType = new SmokeParcelReplicationBatch();
    private readonly IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
    private readonly List<IServerPlayer> scheduledPlayers = new List<IServerPlayer>();
    private readonly List<int> interestCounts = new List<int>();
    private int parcelCapThisInterval = SmokeParcelBandwidthBudget.Uncapped;

    public SmokeParcelReplicationService(ICoreServerAPI serverApi, SmokeController smokeController, IServerNetworkChannel channel)
    {
        this.serverApi = serverApi;
        this.smokeController = smokeController;
        this.channel = channel;
        serverApi.Event.RegisterGameTickListener(OnDebugTick, CadenceMilliseconds);
        serverApi.Event.RegisterGameTickListener(OnReplicationSliceTick, SliceMilliseconds);
        serverApi.Event.PlayerDisconnect += player => sessionsByPlayer.Remove(player.PlayerUID);
    }

    public bool ToggleDebug(IServerPlayer player, int radius)
    {
        if (debugRadiusByPlayer.Remove(player.PlayerUID))
        {
            channel.SendPacket(new SmokeParcelDebugBatch { Enabled = false }, player);
            return false;
        }

        debugRadiusByPlayer.Add(player.PlayerUID, radius);
        SendDebug(player, radius);
        return true;
    }

    private void OnDebugTick(float elapsedSeconds)
    {
        foreach (IPlayer onlinePlayer in serverApi.World.AllOnlinePlayers)
        {
            if (onlinePlayer is IServerPlayer debugPlayer
                && debugPlayer.Entity != null
                && debugRadiusByPlayer.TryGetValue(debugPlayer.PlayerUID, out int debugRadius))
            {
                SendDebug(debugPlayer, debugRadius);
            }
        }
    }

    private void OnReplicationSliceTick(float elapsedSeconds)
    {
        if (schedule.IsIntervalDue)
        {
            scheduledPlayers.Clear();
            if (RealSmokeConfig.Instance.Enabled)
            {
                foreach (IPlayer onlinePlayer in serverApi.World.AllOnlinePlayers)
                {
                    if (onlinePlayer is IServerPlayer player) scheduledPlayers.Add(player);
                }
            }
            schedule.BeginInterval(scheduledPlayers.Count);
            parcelCapThisInterval = ShareBandwidthAmongScheduledPlayers();
        }

        int firstDuePlayer = schedule.ServedCount;
        int duePlayerCount = schedule.Advance(elapsedSeconds);
        if (duePlayerCount == 0) return;

        long replicationStartedTimestamp = SmokePerformanceInstrumentation.BeginMeasurement();
        long recordCount = 0;
        long byteCount = 0;
        long packetCount = 0;
        for (int playerIndex = firstDuePlayer; playerIndex < firstDuePlayer + duePlayerCount; playerIndex++)
        {
            IServerPlayer player = scheduledPlayers[playerIndex];
            if (player.Entity == null || player.ConnectionState != EnumClientState.Playing) continue;

            (int records, long bytes, int sentPackets) = SendReplication(player);
            recordCount += records;
            byteCount += bytes;
            packetCount += sentPackets;
        }
        SmokePerformanceInstrumentation.CompleteReplication(
            replicationStartedTimestamp, recordCount, byteCount, packetCount);
    }

    private int ShareBandwidthAmongScheduledPlayers()
    {
        interestCounts.Clear();
        foreach (IServerPlayer player in scheduledPlayers)
        {
            interestCounts.Add(sessionsByPlayer.TryGetValue(player.PlayerUID, out SmokeParcelServerSession session)
                ? session.InterestCount
                : int.MaxValue);
        }

        int recordBudget = SmokeParcelBandwidthBudget.RecordsPerInterval(
            RealSmokeConfig.Instance.MaxBandwidthMegabitsPerSecond, IntervalSeconds, SmokeParcelRecordCodec.RecordLength);
        return SmokeParcelBandwidthBudget.FairShareCap(interestCounts, recordBudget);
    }

    private void SendDebug(IServerPlayer player, int radius)
    {
        smokeController.CopyParcelsInRange(player.Entity.Pos.XYZ, radius, radius, parcels, debugStates);
        List<SmokeParcelDebugRecord> records = new List<SmokeParcelDebugRecord>(debugStates.Count);
        foreach (SmokeParcelState state in debugStates)
        {
            records.Add(new SmokeParcelDebugRecord
            {
                PositionX = state.Position.X,
                PositionY = state.Position.Y,
                PositionZ = state.Position.Z,
                VelocityX = state.Velocity.X,
                VelocityY = state.Velocity.Y,
                VelocityZ = state.Velocity.Z,
                Amount = state.Amount
            });
        }

        channel.SendPacket(new SmokeParcelDebugBatch { Enabled = true, Records = records }, player);
    }

    private (int Records, long Bytes, int Packets) SendReplication(IServerPlayer player)
    {
        if (!sessionsByPlayer.TryGetValue(player.PlayerUID, out SmokeParcelServerSession session))
        {
            session = new SmokeParcelServerSession();
            sessionsByPlayer.Add(player.PlayerUID, session);
        }

        int interestRadius = RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer;
        float queryRadius = (float)SmokeParcelInterest.QueryDistance(interestRadius);
        EntityPos playerPosition = player.Entity.Pos;
        smokeController.CopyReplicationSourcesInRange(playerPosition.XYZ, queryRadius, queryRadius, parcels, sources);
        session.RetainInterest(playerPosition.X, playerPosition.Y, playerPosition.Z, interestRadius, parcels, sources);
        session.InterestCount = parcels.Count;
        nearestSelector.KeepNearest(parcels, sources, playerPosition.X, playerPosition.Y, playerPosition.Z,
            parcelCapThisInterval);
        if (!session.BeginRevision(parcels, interestRadius))
        {
            return (0, 0, 0);
        }

        packetWriter.SyncToPhysicsStep(smokeController.PhysicsStepCount);
        packetWriter.Write(session.Revision, interestRadius, parcels, sources, packets);
        long byteCount = 0;
        foreach (byte[] packet in packets)
        {
            channel.SendPacket(packetType, packet, player);
            byteCount += packet.Length;
        }

        return (parcels.Count, byteCount, packets.Count);
    }
}
