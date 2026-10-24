using System;

namespace RealSmoke;

public static class SphereParticleMotion
{
    public const float FullByte = byte.MaxValue;
    public const float MaximumOpacity = FullByte;
    public const float MaximumRadius = 2f;
    public const float SmallestVisibleRadius = 0.02f;
    public const byte TurnOnAlpha = 6;
    public const byte TurnOffAlpha = 3;
    public const byte MinimumDrawnAlpha = TurnOnAlpha;

    // Cuboidd's push-out refuses to act on a box already overlapping a block, so a particle whose box
    // ever reaches into terrain passes through it unimpeded for the rest of its life. This stands in
    // for the center alone; the particle's volume is clipped against neighboring blocks in the shader.
    public const float CollisionSize = 0.02f;

    private const float IdleRollSpeed = 0.05f;
    private const float MaximumRollRadiansPerSecond = 1f;
    private const float FadeInShare = 0.2f;
    private const float FadeOutShare = 0.2f;
    private const float MaximumOpticalDepth = 1e6f;
    internal const float RoundingOffset = 0.5f;

    // The golden ratio's fractional part is the classic low-discrepancy step: successive spawns
    // land as far from each other in the noise field as a sequence can put them, so a particle of
    // spheres released together never wears one repeated pattern.
    private const double NoiseSeedStep = 0.6180339887498949;

    public static float AgeFraction(float secondsAlive, float lifeLength)
    {
        if (!float.IsFinite(lifeLength) || lifeLength <= 0) return 1f;
        if (!float.IsFinite(secondsAlive)) return 1f;

        return Math.Clamp(secondsAlive / lifeLength, 0f, 1f);
    }

    // Beer's law, 1 - exp(-depth), with exp truncated to its first three Taylor terms: within a few
    // percent of it, and cheap enough to run for every live particle on every tick.
    public static float OpacityAt(float opticalDepth, float ageFraction)
    {
        float depth = NonNegativeFinite(opticalDepth);
        float saturation = float.IsPositiveInfinity(opticalDepth)
            ? 1f
            : 1f - 1f / (1f + depth + depth * depth / 2f);

        return Math.Clamp(MaximumOpacity * saturation * LifetimeFade(ageFraction), 0f, MaximumOpacity);
    }

    // A particle appears at the turn-on alpha and stays drawn until it falls below the lower threshold.
    // The band, rather than a single cutoff, keeps alpha hovering at the edge from toggling on and off.
    public static bool ShouldDraw(bool wasDrawn, float opacity)
    {
        if (!float.IsFinite(opacity)) return false;
        return wasDrawn ? opacity >= TurnOffAlpha : opacity >= TurnOnAlpha;
    }

    public static byte DrawnAlpha(bool drawn, float opacity)
    {
        if (!drawn) return 0;
        float usable = float.IsFinite(opacity) ? opacity : 0f;
        return (byte)Math.Clamp(Math.Max(usable, (float)MinimumDrawnAlpha), MinimumDrawnAlpha, MaximumOpacity);
    }

    public static float RadiusAt(float startRadius, float growthRate, float secondsAlive)
    {
        if (!float.IsFinite(startRadius)) startRadius = SmallestVisibleRadius;

        float grown = Math.Max(startRadius, SmallestVisibleRadius)
                      + NonNegativeFinite(growthRate) * NonNegativeFinite(secondsAlive);

        return Math.Clamp(grown, SmallestVisibleRadius, MaximumRadius);
    }

    // The matter in a particle is fixed, so the depth through it scales with the inverse of its
    // cross-section: spread over twice the width, it is a quarter as dense to look through.
    public static float ConservedDepth(float depth, float fromRadius, float toRadius)
    {
        float radiusRatio = ClampedRadius(fromRadius) / ClampedRadius(toRadius);
        return Math.Min(NonNegativeFinite(depth) * radiusRatio * radiusRatio, MaximumOpticalDepth);
    }

    public static float OpticalDepth(float persistentDepth, float remainingSteamDepth, float startRadius, float radius)
    {
        return ConservedDepth(NonNegativeFinite(persistentDepth) + NonNegativeFinite(remainingSteamDepth),
            startRadius, radius);
    }

    // A rational decay rather than an exponential, because it runs per particle per tick; over a particle's
    // few seconds the two are indistinguishable on screen.
    public static float SteamRemaining(float secondsAlive, float evaporationSeconds)
    {
        if (float.IsPositiveInfinity(evaporationSeconds)) return 1f;
        if (!(evaporationSeconds > 0f)) return 0f;

        return 1f / (1f + NonNegativeFinite(secondsAlive) / evaporationSeconds);
    }

    // Soot absorbs and reads dark; tar and steam scatter and read pale. This is how much of the
    // particle's depth is the pale kind, which the shader lays into its wispy regions.
    public static float PaleShare(float persistentDepth, float tarShare, float remainingSteamDepth)
    {
        float persistent = NonNegativeFinite(persistentDepth);
        float steam = NonNegativeFinite(remainingSteamDepth);
        float total = persistent + steam;

        return total > 0f && float.IsFinite(total) ? Math.Clamp((persistent * UnitShare(tarShare) + steam) / total, 0f, 1f) : 0f;
    }

    public static float SteamShareOfPale(float persistentDepth, float tarShare, float remainingSteamDepth)
    {
        float steam = NonNegativeFinite(remainingSteamDepth);
        float pale = NonNegativeFinite(persistentDepth) * UnitShare(tarShare) + steam;

        return pale > 0f && float.IsFinite(pale) ? steam / pale : 0f;
    }

    public static byte MixChannel(byte persistent, byte steam, float steamShare)
    {
        float share = float.IsFinite(steamShare) ? Math.Clamp(steamShare, 0f, 1f) : 0f;
        return (byte)(persistent + (steam - persistent) * share + RoundingOffset);
    }

    public static float UnitShare(float share) => float.IsFinite(share) ? Math.Clamp(share, 0f, 1f) : 0f;

    public static float NonNegativeFinite(float value)
    {
        return float.IsFinite(value) && value > 0f ? value : 0f;
    }

    public static float FadeOutRemaining(float ageFraction)
    {
        if (!float.IsFinite(ageFraction)) return 0f;

        return Math.Min((1f - Math.Clamp(ageFraction, 0f, 1f)) / FadeOutShare, 1f);
    }

    private static float LifetimeFade(float ageFraction)
    {
        if (!float.IsFinite(ageFraction)) return 0f;

        float age = Math.Clamp(ageFraction, 0f, 1f);
        return Math.Min(age / FadeInShare, FadeOutRemaining(age));
    }

    private static float ClampedRadius(float radius)
    {
        return float.IsFinite(radius) ? Math.Clamp(radius, SmallestVisibleRadius, MaximumRadius) : SmallestVisibleRadius;
    }

    public static float AdvanceSpin(float spinAngle, float spinRate, float dt)
    {
        float advanced = spinAngle + spinRate * dt;

        if (!float.IsFinite(advanced)) return 0f;

        advanced %= MathF.Tau;
        return advanced < 0 ? advanced + MathF.Tau : advanced;
    }

    public static float AdvanceRoll(float angle, float travelDistance, float radius, float rollMultiplier, float dt)
    {
        if (!float.IsFinite(travelDistance) || travelDistance < 0) travelDistance = 0;
        if (!float.IsFinite(rollMultiplier)) rollMultiplier = 0;
        if (!float.IsFinite(dt) || dt < 0) dt = 0;
        if (!float.IsFinite(radius) || radius <= 0) radius = SmallestVisibleRadius;

        double wantedAngle = rollMultiplier * (travelDistance / (double)radius + IdleRollSpeed * dt);
        double maximumAngle = MaximumRollRadiansPerSecond * (double)dt;
        return AdvanceSpin(angle, (float)Math.Clamp(wantedAngle, -maximumAngle, maximumAngle), 1f);
    }

    public static float NoiseSeedFor(long spawnOrdinal)
    {
        double seed = (spawnOrdinal % 1024 + 1024) % 1024 * NoiseSeedStep;
        return (float)(seed - Math.Floor(seed));
    }

    public static float RenderDiameter(float radius)
    {
        if (!float.IsFinite(radius)) return SmallestVisibleRadius * 2f;

        return Math.Clamp(radius, SmallestVisibleRadius, MaximumRadius) * 2f;
    }
}
