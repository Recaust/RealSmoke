using System;
using Vintagestory.API.MathTools;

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

    private const float IdleRollSpeed = 0.05f;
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
