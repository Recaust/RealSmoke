using System;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeParcelSpread
{
    public const float SettleSeconds = 3;
    private const int SplitAmountDivisor = 3;
    private const double SpreadThreshold = 0.6;

    public static bool TryGetSplitAmount(
        float amount, float timeSinceSpread, bool isSemiporous, bool isOutside, double randomValue, out int splitAmount)
    {
        splitAmount = 0;
        if (!CanSpread(amount, timeSinceSpread, isSemiporous, isOutside) || !double.IsFinite(randomValue))
        {
            return false;
        }

        double chance = Math.Clamp(randomValue, 0, 1) * timeSinceSpread * amount / SmokeParcelLimits.MaximumAmount;
        if (chance <= SpreadThreshold)
        {
            return false;
        }

        splitAmount = (int)amount / SplitAmountDivisor;
        return splitAmount > 0;
    }

    public static bool HasSettled(float timeSinceSpread) => timeSinceSpread >= SettleSeconds;

    private static bool CanSpread(float amount, float timeSinceSpread, bool isSemiporous, bool isOutside)
    {
        return float.IsFinite(amount)
            && amount > SmokeParcelDissipation.DissipationThreshold * SplitAmountDivisor
            && float.IsFinite(timeSinceSpread)
            && (isSemiporous || HasSettled(timeSinceSpread) && isOutside);
    }
}
