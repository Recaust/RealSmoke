using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace RealSmoke;

// BlockBunchOCandles, and BlockCandle through it, override the particle tick without passing it on
// to their block behaviors, so BlockBehaviorSmokeWisps would never be told the candles are there.
[HarmonyPatch(typeof(BlockBunchOCandles), nameof(BlockBunchOCandles.OnAsyncClientParticleTick))]
public static class BlockBunchOCandles_Patch
{
    public static void Postfix(BlockBunchOCandles __instance, IAsyncParticleManager manager, BlockPos pos,
        float windAffectednessAtPos, float secondsTicking)
    {
        __instance.GetBehavior<BlockBehaviorSmokeWisps>()?.OnAsyncClientParticleTick(manager, pos, windAffectednessAtPos, secondsTicking);
    }
}
