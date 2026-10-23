using System;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokeParcelDissipationDecision
{
    public SmokeParcelDissipationDecision(bool shouldDeactivate, int amountToRemove, bool resetDissipationTimer)
    {
        ShouldDeactivate = shouldDeactivate;
        AmountToRemove = amountToRemove;
        ResetDissipationTimer = resetDissipationTimer;
    }

    public bool ShouldDeactivate { get; }
    public int AmountToRemove { get; }
    public bool ResetDissipationTimer { get; }
}

public static class SmokeParcelDissipation
{
    internal const int DissipationThreshold = 3;
    private const float PopulationSoftLimit = 0.8f;
    private const double InteractionRetentionChance = 0.7;
    private const double DissipationDecisionThreshold = 0.25;
    private const double BaseDissipationRate = 1.1;
    private const double OpenSkyDissipationRate = 0.75;

    public static SmokeParcelDissipationDecision Decide(
        float amount,
        float timeSinceDissipation,
        int smokeCount,
        int maximumSmokeCount,
        int rainfallDistance,
        bool hasRecentInteraction,
        float dissipationRate,
        Func<double> nextRandom)
    {
        if (!float.IsFinite(amount) || amount < DissipationThreshold)
        {
            return new SmokeParcelDissipationDecision(true, 0, false);
        }

        int safeMaximumSmokeCount = Math.Max(maximumSmokeCount, 1);
        if (smokeCount < PopulationSoftLimit * safeMaximumSmokeCount)
        {
            if (hasRecentInteraction && NextRandom(nextRandom) < InteractionRetentionChance)
            {
                return default;
            }

            double decisionValue = ParcelDissipationRate(rainfallDistance, dissipationRate) * NextRandom(nextRandom)
                * Math.Max(timeSinceDissipation, 0);
            if (decisionValue < DissipationDecisionThreshold)
            {
                return default;
            }
        }

        float populationRatio = Math.Max(smokeCount, 0) / (float)safeMaximumSmokeCount;
        int amountToRemove = 1 + (int)Math.Ceiling(Math.Exp(populationRatio) - 1);
        return new SmokeParcelDissipationDecision(false, amountToRemove, true);
    }

    private static double ParcelDissipationRate(int rainfallDistance, float dissipationRate)
    {
        if (!float.IsFinite(dissipationRate)) return 0;

        bool isUnderOpenSky = rainfallDistance == 0;
        double rate = BaseDissipationRate + (isUnderOpenSky ? OpenSkyDissipationRate : 0);
        return rate * Math.Max(dissipationRate, 0);
    }

    private static double NextRandom(Func<double> nextRandom)
    {
        double value = nextRandom?.Invoke() ?? 1;
        return double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 1;
    }
}
