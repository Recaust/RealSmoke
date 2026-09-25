using System;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeParcelInteraction
{
    private const float MinimumTimeSinceSpread = 3;

    public static bool CanMerge(SmokeParcelState state, float maximumMergeAmount)
    {
        return state.Amount < maximumMergeAmount
            && state.TimeSinceSpread > MinimumTimeSinceSpread
            && !state.IsOutside;
    }

    public static bool ShouldMerge(
        SmokeParcelState first,
        SmokeParcelState second,
        float maximumParcelAmount,
        Func<SmokeParcelState, SmokeParcelState, bool> isObstructed)
    {
        return CanMerge(first, maximumParcelAmount / 2)
            && CanMerge(second, maximumParcelAmount / 2)
            && first.Amount + second.Amount <= maximumParcelAmount
            && !isObstructed(first, second);
    }
}
