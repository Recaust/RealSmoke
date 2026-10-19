using System;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeParcelInteraction
{
    public static bool CanMerge(SmokeParcelState state, float maximumMergeAmount)
    {
        return state.Amount < maximumMergeAmount
            && SmokeParcelSpread.HasSettled(state.TimeSinceSpread)
            && !state.IsOutside
            && !state.IsSemiporous;
    }

    // Free smoke keeps parcels at half size so it stays fine enough to spread; smoke with nowhere to
    // go gains nothing from that, so a trapped pair merges up to the largest parcel.
    public static bool ShouldMerge(
        SmokeParcelState first,
        SmokeParcelState second,
        float maximumParcelAmount,
        Func<SmokeParcelState, SmokeParcelState, bool> isObstructed,
        Func<SmokeParcelState, bool> isTrapped)
    {
        if (!(first.Amount + second.Amount <= maximumParcelAmount)) return false;

        bool isFreePair = CanMerge(first, maximumParcelAmount / 2) && CanMerge(second, maximumParcelAmount / 2);
        bool isTrappedPair = !isFreePair
            && CanMerge(first, maximumParcelAmount)
            && CanMerge(second, maximumParcelAmount)
            && isTrapped(first)
            && isTrapped(second);
        return (isFreePair || isTrappedPair) && !isObstructed(first, second);
    }

    public static bool IsTrapped(int buoyancySign, int flowFace, bool isStagnant) =>
        isStagnant || buoyancySign != 0 && flowFace == SmokeEscapeSearch.NoFlow;
}
