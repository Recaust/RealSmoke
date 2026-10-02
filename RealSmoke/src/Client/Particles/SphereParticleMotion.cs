using System;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class SphereParticleMotion
{
    public const float FullByte = byte.MaxValue;
    public const float MaximumOpacity = FullByte;
    public const float MaximumRadius = 1.6f;
    public const float SmallestVisibleRadius = 0.02f;

    // Cuboidd's push-out refuses to act on a box already overlapping a block, so a puff whose box
    // ever reaches into terrain passes through it unimpeded for the rest of its life. This stands in
    // for the center alone; the puff's volume is clipped against neighboring blocks in the shader.
    public const float CollisionSize = 0.02f;

    private const float IdleRollSpeed = 0.05f;
    private const float FadeInShare = 0.2f;
    private const float FadeOutShare = 0.2f;
    private const float MaximumOpticalDepth = 1e6f;
    internal const float RoundingOffset = 0.5f;
    private static readonly Vec3f UpAxis = new Vec3f(0, 1, 0);
    private static readonly Vec3f SideAxis = new Vec3f(1, 0, 0);

    // The golden ratio's fractional part is the classic low-discrepancy step: successive spawns
    // land as far from each other in the noise field as a sequence can put them, so a puff of
    // spheres released together never wears one repeated pattern.
    private const double NoiseSeedStep = 0.6180339887498949;

    public static float AgeFraction(float secondsAlive, float lifeLength)
    {
        if (!float.IsFinite(lifeLength) || lifeLength <= 0) return 1f;
        if (!float.IsFinite(secondsAlive)) return 1f;

        return Math.Clamp(secondsAlive / lifeLength, 0f, 1f);
    }

    // Beer's law, 1 - exp(-depth), with exp truncated to its first three Taylor terms: within a few
    // percent of it, and cheap enough to run for every live puff on every tick.
    public static float OpacityAt(float opticalDepth, float ageFraction)
    {
        float depth = NonNegativeFinite(opticalDepth);
        float saturation = float.IsPositiveInfinity(opticalDepth)
            ? 1f
            : 1f - 1f / (1f + depth + depth * depth / 2f);

        return Math.Clamp(MaximumOpacity * saturation * Envelope(ageFraction), 0f, MaximumOpacity);
    }

    public static float RadiusAt(float startRadius, float growthRate, float secondsAlive)
    {
        if (!float.IsFinite(startRadius)) startRadius = SmallestVisibleRadius;

        float grown = Math.Max(startRadius, SmallestVisibleRadius)
                      + NonNegativeFinite(growthRate) * NonNegativeFinite(secondsAlive);

        return Math.Clamp(grown, SmallestVisibleRadius, MaximumRadius);
    }

    // The matter in a puff is fixed, so the depth through it scales with the inverse of its
    // cross-section: spread over twice the width, it is a quarter as dense to look through.
    public static float ConservedDepth(float depth, float fromRadius, float toRadius)
    {
        float radiusRatio = UsableRadius(fromRadius) / UsableRadius(toRadius);
        return Math.Min(NonNegativeFinite(depth) * radiusRatio * radiusRatio, MaximumOpticalDepth);
    }

    public static float OpticalDepth(float persistentDepth, float remainingSteamDepth, float startRadius, float radius)
    {
        return ConservedDepth(NonNegativeFinite(persistentDepth) + NonNegativeFinite(remainingSteamDepth),
            startRadius, radius);
    }

    // A rational decay rather than an exponential, because it runs per puff per tick; over a puff's
    // few seconds the two are indistinguishable on screen.
    public static float SteamRemaining(float secondsAlive, float evaporationSeconds)
    {
        if (float.IsPositiveInfinity(evaporationSeconds)) return 1f;
        if (!(evaporationSeconds > 0f)) return 0f;

        return 1f / (1f + NonNegativeFinite(secondsAlive) / evaporationSeconds);
    }

    // Soot absorbs and reads dark; tar and steam scatter and read pale. This is how much of the
    // puff's depth is the pale kind, which the shader lays into its wispy regions.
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

    private static float Envelope(float ageFraction)
    {
        if (!float.IsFinite(ageFraction)) return 0f;

        float age = Math.Clamp(ageFraction, 0f, 1f);
        return Math.Min(Math.Min(age / FadeInShare, (1f - age) / FadeOutShare), 1f);
    }

    private static float UsableRadius(float radius)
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

        return AdvanceSpin(angle, rollMultiplier * (travelDistance / radius + IdleRollSpeed * dt), 1f);
    }

    public static Vec3f RollAxis(Vec3f travel, Vec3f reference, Vec3f output)
    {
        float x = reference.Y * travel.Z - reference.Z * travel.Y;
        float y = reference.Z * travel.X - reference.X * travel.Z;
        float z = reference.X * travel.Y - reference.Y * travel.X;
        float length = MathF.Sqrt(x * x + y * y + z * z);

        if (!float.IsFinite(length) || length <= float.Epsilon)
        {
            Vec3f fallback = float.IsFinite(travel.X) && float.IsFinite(travel.Y) && float.IsFinite(travel.Z)
                && MathF.Abs(travel.Y) > MathF.Abs(travel.X) + MathF.Abs(travel.Z)
                ? SideAxis : UpAxis;
            x = fallback.Y * travel.Z - fallback.Z * travel.Y;
            y = fallback.Z * travel.X - fallback.X * travel.Z;
            z = fallback.X * travel.Y - fallback.Y * travel.X;
            length = MathF.Sqrt(x * x + y * y + z * z);
        }

        if (!float.IsFinite(length) || length <= float.Epsilon)
        {
            output.Set(UpAxis);
            return output;
        }

        output.Set(x / length, y / length, z / length);
        return output;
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
