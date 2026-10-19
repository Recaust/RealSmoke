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
    private const double RainfallRetentionChance = 0.7;
    private const double InteractionRetentionChance = 0.7;
    private const double MotionOffset = 0.05;
    private const double DissipationDecisionThreshold = 0.25;
    // Settling smoke is damped nearly still, which alone would stop it dissipating; it dissipates as
    // if still milling about at roughly the speed trapped smoke had before it was damped.
    private const double SettlingMixingSpeed = 0.3;

    public static SmokeParcelDissipationDecision Decide(
        float amount,
        double velocityX,
        double velocityY,
        double velocityZ,
        float timeSinceDissipation,
        int smokeCount,
        int maximumSmokeCount,
        int rainfallDistance,
        bool hasRecentInteraction,
        bool isSettling,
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
            if (rainfallDistance > 0 && NextRandom(nextRandom) < RainfallRetentionChance)
            {
                return default;
            }

            if (hasRecentInteraction && NextRandom(nextRandom) < InteractionRetentionChance)
            {
                return default;
            }

            bool velocityIsFinite = double.IsFinite(velocityX) && double.IsFinite(velocityY) && double.IsFinite(velocityZ);
            double velocityLength = velocityIsFinite
                ? Math.Sqrt(velocityX * velocityX + velocityY * velocityY + velocityZ * velocityZ)
                : 0;
            if (isSettling) velocityLength = Math.Max(velocityLength, SettlingMixingSpeed);
            double decisionValue = (velocityLength - MotionOffset) * NextRandom(nextRandom)
                * Math.Max(timeSinceDissipation, 0) * Math.Max(dissipationRate, 0);
            if (decisionValue < DissipationDecisionThreshold)
            {
                return default;
            }
        }

        float populationRatio = Math.Max(smokeCount, 0) / (float)safeMaximumSmokeCount;
        int amountToRemove = 1 + (int)Math.Ceiling(Math.Exp(populationRatio) - 1);
        return new SmokeParcelDissipationDecision(false, amountToRemove, true);
    }

    private static double NextRandom(Func<double> nextRandom)
    {
        double value = nextRandom?.Invoke() ?? 1;
        return double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 1;
    }
}
