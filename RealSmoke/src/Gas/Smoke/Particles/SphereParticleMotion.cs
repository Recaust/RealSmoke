using System;

namespace RealSmoke;

public static class SphereParticleMotion
{
    public const float MaximumOpacity = 255f;
    public const float MaximumRadius = 1.6f;
    public const float SmallestVisibleRadius = 0.02f;

    // Cuboidd's push-out refuses to act on a box already overlapping a block, so a puff whose box
    // ever reaches into terrain passes through it unimpeded for the rest of its life. This stands in
    // for the centre alone; the puff's volume is clipped against neighbouring blocks in the shader.
    public const float CollisionSize = 0.02f;

    // A puff still has to fade in and out so it never pops, but a sine spread over the whole life
    // only touches its peak for an instant and averages 2/pi of it, which reads as a puff far
    // thinner than the opacity it was given. Confining the fades to the ends lets it hold its peak.
    private const float FadeShare = 0.15f;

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

    public static float OpacityAt(float peakOpacity, float ageFraction)
    {
        if (!float.IsFinite(peakOpacity) || !float.IsFinite(ageFraction))
        {
            return 0f;
        }

        double progress = Math.Clamp(ageFraction, 0f, 1f);
        double wave = Math.Pow(Math.Sin(Math.PI * progress - 0.05), 2) * progress;

        if (wave < 0)
        {
            wave = 0;
        }

        return Math.Clamp(
            (float)(wave * peakOpacity),
            0f,
            Math.Min(peakOpacity, MaximumOpacity)
        );
    }

    public static float RadiusAt(float startRadius, float growthRate, float ageFraction)
    {
        if (!float.IsFinite(startRadius)) startRadius = SmallestVisibleRadius;
        if (!float.IsFinite(growthRate)) growthRate = 0f;

        float clampedAge = Math.Clamp(ageFraction, 0f, 1f);
        float grown = Math.Max(startRadius, SmallestVisibleRadius)
                      + Math.Max(growthRate, 0f) * clampedAge * clampedAge;

        return Math.Clamp(grown, SmallestVisibleRadius, MaximumRadius);
    }

    public static float AdvanceSpin(float spinAngle, float spinRate, float dt)
    {
        float advanced = spinAngle + spinRate * dt;

        if (!float.IsFinite(advanced)) return 0f;

        advanced %= MathF.Tau;
        return advanced < 0 ? advanced + MathF.Tau : advanced;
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
