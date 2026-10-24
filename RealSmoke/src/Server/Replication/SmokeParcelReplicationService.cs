using System;
using System.Collections.Generic;
using RealSmoke.Config;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace RealSmoke;

public sealed class SmokeParcelReplicationService
{
    public const int IntervalMilliseconds = 200;
    public const float IntervalSeconds = IntervalMilliseconds / 1000f;
    private const int MaximumSelectionCandidatesPerSlice = 1024;
    private const int MaximumPartsPerSlice = 2;

    private sealed class PendingSend
    {
        public readonly List<SmokeParcelHandle> Parcels = new List<SmokeParcelHandle>();
        public readonly List<SmokeParcelHandle> Candidates = new List<SmokeParcelHandle>();
        public readonly List<SmokeParcelReplicationSource> Sources = new List<SmokeParcelReplicationSource>();
        public IServerPlayer Player;
        public SmokeParcelServerSession Session;
        public double CenterX, CenterY, CenterZ;
        public uint Revision;
        public int InterestRadius;
        public int ParcelCap;
        public int NextCandidate;
        public int PartCount;
        public int NextPart;
        public bool IsPreparing;
        public bool IsQueued;
    }

    private readonly ICoreServerAPI serverApi;
    private readonly SmokeController smokeController;
    private readonly IServerNetworkChannel channel;
    private readonly Dictionary<string, SmokeParcelServerSession> sessionsByPlayer = new Dictionary<string, SmokeParcelServerSession>();
    private readonly Dictionary<string, int> debugRadiusByPlayer = new Dictionary<string, int>();
    private readonly List<SmokeParcelHandle> parcels = new List<SmokeParcelHandle>();
    private readonly List<SmokeParcelState> debugStates = new List<SmokeParcelState>();
    private readonly SmokeParcelNearestSelector nearestSelector = new SmokeParcelNearestSelector();
    private readonly SmokeParcelPacketWriter packetWriter = new SmokeParcelPacketWriter();
    private readonly SmokeParcelReplicationBatch packetType = new SmokeParcelReplicationBatch();
    private readonly Dictionary<string, PendingSend> pendingByPlayer = new Dictionary<string, PendingSend>();
    private readonly Queue<PendingSend> preparingSends = new Queue<PendingSend>();
    private readonly Queue<PendingSend> pendingSends = new Queue<PendingSend>();
    private readonly IntervalRoundRobin schedule = new IntervalRoundRobin(IntervalSeconds);
    private readonly List<IServerPlayer> scheduledPlayers = new List<IServerPlayer>();
    private readonly List<int> interestCounts = new List<int>();
    private int parcelCapThisInterval = SmokeParcelBandwidthBudget.Uncapped;

    public SmokeParcelReplicationService(ICoreServerAPI serverApi, SmokeController smokeController, IServerNetworkChannel channel)
    {
        this.serverApi = serverApi;
        this.smokeController = smokeController;
        this.channel = channel;
        serverApi.Event.RegisterGameTickListener(OnDebugTick, IntervalMilliseconds);
        serverApi.Event.PlayerDisconnect += player =>
        {
            sessionsByPlayer.Remove(player.PlayerUID);
            pendingByPlayer.Remove(player.PlayerUID);
        };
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

    public void OnReplicationSliceTick(float elapsedSeconds)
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

        for (int playerIndex = firstDuePlayer; playerIndex < firstDuePlayer + duePlayerCount; playerIndex++)
        {
            IServerPlayer player = scheduledPlayers[playerIndex];
            if (player.Entity == null || player.ConnectionState != EnumClientState.Playing) continue;

            PrepareReplication(player);
        }
        SendPendingParts();
        AdvancePreparation();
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

    private void PrepareReplication(IServerPlayer player)
    {
        if (!pendingByPlayer.TryGetValue(player.PlayerUID, out PendingSend pending))
        {
            pending = new PendingSend();
            pendingByPlayer.Add(player.PlayerUID, pending);
        }

        if (pending.IsPreparing || pending.IsQueued) return;
        if (!sessionsByPlayer.TryGetValue(player.PlayerUID, out SmokeParcelServerSession session))
        {
            session = new SmokeParcelServerSession();
            sessionsByPlayer.Add(player.PlayerUID, session);
        }

        int interestRadius = RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer;
        float queryRadius = (float)SmokeParcelInterest.QueryDistance(interestRadius);
        EntityPos playerPosition = player.Entity.Pos;
        smokeController.QueryParcels(playerPosition.XYZ, queryRadius, queryRadius, pending.Candidates);
        pending.Parcels.Clear();
        pending.Sources.Clear();
        pending.Player = player;
        pending.Session = session;
        pending.CenterX = playerPosition.X;
        pending.CenterY = playerPosition.Y;
        pending.CenterZ = playerPosition.Z;
        pending.InterestRadius = interestRadius;
        pending.ParcelCap = parcelCapThisInterval;
        pending.NextCandidate = 0;
        pending.IsPreparing = true;
        preparingSends.Enqueue(pending);
    }

    private void AdvancePreparation()
    {
        if (preparingSends.Count == 0) return;

        PendingSend pending = preparingSends.Dequeue();
        if (!pendingByPlayer.TryGetValue(pending.Player.PlayerUID, out PendingSend current)
            || !ReferenceEquals(current, pending)
            || pending.Player.Entity == null || pending.Player.ConnectionState != EnumClientState.Playing)
        {
            pending.IsPreparing = false;
            return;
        }

        int untilCandidate = Math.Min(pending.Candidates.Count,
            pending.NextCandidate + MaximumSelectionCandidatesPerSlice);
        for (; pending.NextCandidate < untilCandidate; pending.NextCandidate++)
        {
            SmokeParcelHandle parcel = pending.Candidates[pending.NextCandidate];
            if (!smokeController.TryGetReplicationSource(parcel, out SmokeParcelReplicationSource source)
                || !pending.Session.IsInterested(parcel, source,
                    pending.CenterX, pending.CenterY, pending.CenterZ, pending.InterestRadius)) continue;

            pending.Parcels.Add(parcel);
            pending.Sources.Add(source);
        }

        if (pending.NextCandidate < pending.Candidates.Count)
        {
            preparingSends.Enqueue(pending);
            return;
        }

        pending.IsPreparing = false;
        pending.Session.InterestCount = pending.Parcels.Count;
        nearestSelector.SortNearestFirst(pending.Parcels, pending.Sources,
            pending.CenterX, pending.CenterY, pending.CenterZ, pending.ParcelCap);
        if (!pending.Session.BeginRevision(pending.Parcels, pending.InterestRadius)) return;

        pending.Revision = pending.Session.Revision;
        pending.PartCount = packetWriter.PartCount(pending.Parcels, pending.Sources);
        pending.NextPart = 0;
        pending.IsQueued = true;
        pendingSends.Enqueue(pending);
    }

    private void SendPendingParts()
    {
        for (int sent = 0; sent < MaximumPartsPerSlice && pendingSends.Count > 0; sent++)
        {
            PendingSend pending = pendingSends.Dequeue();
            if (!pendingByPlayer.TryGetValue(pending.Player.PlayerUID, out PendingSend current)
                || !ReferenceEquals(current, pending)
                || pending.Player.Entity == null || pending.Player.ConnectionState != EnumClientState.Playing)
            {
                pending.IsQueued = false;
                continue;
            }

            byte[] packet = packetWriter.WritePart(pending.Revision, pending.InterestRadius,
                pending.Parcels, pending.Sources, pending.NextPart);
            channel.SendPacket(packetType, packet, pending.Player);
            pending.NextPart++;
            if (pending.NextPart == pending.PartCount) pending.IsQueued = false;
            else pendingSends.Enqueue(pending);
        }
    }
}
