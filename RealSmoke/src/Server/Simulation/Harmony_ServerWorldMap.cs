using System;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.MathTools;
using Vintagestory.Server;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// A door swinging or a block being chiseled changes only its block entity, which raises no public
/// server event; every such change passes through here. If a game update removes the method the
/// patch is skipped rather than failing the whole mod, and <see cref="IsTargetPresent"/> says so.
/// </summary>
[HarmonyPatch]
public static class Harmony_ServerWorldMap
{
    private const string TargetMethodName = "MarkBlockEntityDirty";

    public static event Action<int, int, int> BlockEntityMarkedDirty;

    public static bool IsTargetPresent => TargetMethod() != null;

    public static bool Prepare() => IsTargetPresent;

    public static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(ServerWorldMap), TargetMethodName, new[] { typeof(BlockPos) });

    public static void Postfix(BlockPos pos) => BlockEntityMarkedDirty?.Invoke(pos.X, pos.Y, pos.Z);
}
