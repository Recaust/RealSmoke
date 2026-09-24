using System;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// A puff the camera is inside fills the whole screen with fog in particlessphere.fsh, and a plume
// puts the camera inside a dozen at once. Only the nearest few are allowed to draw, and the
// extinction of those is raised to carry the ones that were cut: under Beer's law one layer at n
// times the optical depth is exactly n identical layers stacked, so the smoke keeps its thickness
// while the screen is filled a bounded number of times.
public static class SphereParticleImmersion
{
    public const int MaximumFogLayers = 3;
    public const float WidestCrowding = 8f;

    // Mirrors InvisibleWithinRadii in particlessphere.vsh.
    public const float InvisibleWithinRadii = 0.85f;

    private const float SmallestDivisibleRadius = 0.0001f;
    private const int ViewMatrixLength = 16;
    private const int RightColumn = 0;
    private const int UpColumn = 4;
    private const int ForwardColumn = 8;
    private const int TranslationColumn = 12;

    public readonly struct Crowd
    {
        public Crowd(float cutoffRatio, float crowding)
        {
            CutoffRatio = cutoffRatio;
            Crowding = crowding;
        }

        public float CutoffRatio { get; }
        public float Crowding { get; }
    }

    // Instance positions are measured from the player, whose displacement from the camera lives
    // inside the view matrix, so the eye is read back out of it as cameraPosition() in
    // particlessphere.vsh does. No scale is involved, so the rotation's transpose inverts it.
    public static Vec3f CameraPosition(float[] viewMatrix)
    {
        if (viewMatrix == null || viewMatrix.Length < ViewMatrixLength) return new Vec3f();

        float alongRight = viewMatrix[TranslationColumn];
        float alongUp = viewMatrix[TranslationColumn + 1];
        float alongForward = viewMatrix[TranslationColumn + 2];

        return new Vec3f(
            -ProjectedOnColumn(viewMatrix, RightColumn, alongRight, alongUp, alongForward),
            -ProjectedOnColumn(viewMatrix, UpColumn, alongRight, alongUp, alongForward),
            -ProjectedOnColumn(viewMatrix, ForwardColumn, alongRight, alongUp, alongForward));
    }

    public static Crowd Measure(float[] instanceFloats, int instanceCount, Vec3f camera)
    {
        Span<float> nearestRatios = stackalloc float[MaximumFogLayers + 1];
        nearestRatios.Fill(float.MaxValue);

        int immersedCount = 0;
        int measurable = MeasurableInstances(instanceFloats, instanceCount);

        for (int instance = 0; instance < measurable; instance++)
        {
            float ratio = DistanceInRadii(instanceFloats, instance * SphereParticle.FloatsPerInstance, camera);

            if (!(ratio < InvisibleWithinRadii)) continue;

            immersedCount++;
            KeepIfNearer(nearestRatios, ratio);
        }

        return new Crowd(
            CutoffAbove(nearestRatios, immersedCount),
            Math.Clamp(immersedCount / (float)MaximumFogLayers, 1f, WidestCrowding));
    }

    private static float ProjectedOnColumn(float[] viewMatrix, int column, float x, float y, float z)
    {
        return viewMatrix[column] * x + viewMatrix[column + 1] * y + viewMatrix[column + 2] * z;
    }

    private static int MeasurableInstances(float[] instanceFloats, int instanceCount)
    {
        if (instanceFloats == null) return 0;

        return Math.Min(instanceCount, instanceFloats.Length / SphereParticle.FloatsPerInstance);
    }

    // A nonsensical centre yields a NaN ratio, which every comparison here rejects.
    private static float DistanceInRadii(float[] instanceFloats, int slot, Vec3f camera)
    {
        float fromCameraX = instanceFloats[slot] - camera.X;
        float fromCameraY = instanceFloats[slot + 1] - camera.Y;
        float fromCameraZ = instanceFloats[slot + 2] - camera.Z;

        float radius = Math.Max(instanceFloats[slot + 3] * 0.5f, SmallestDivisibleRadius);

        return MathF.Sqrt(
            fromCameraX * fromCameraX + fromCameraY * fromCameraY + fromCameraZ * fromCameraZ) / radius;
    }

    private static void KeepIfNearer(Span<float> nearestRatios, float ratio)
    {
        for (int place = 0; place < nearestRatios.Length; place++)
        {
            if (ratio >= nearestRatios[place]) continue;

            for (int shifted = nearestRatios.Length - 1; shifted > place; shifted--)
            {
                nearestRatios[shifted] = nearestRatios[shifted - 1];
            }

            nearestRatios[place] = ratio;
            return;
        }
    }

    // The puff one place past the budget must not draw, so its ratio admits every nearer puff only.
    private static float CutoffAbove(Span<float> nearestRatios, int immersedCount)
    {
        return immersedCount > MaximumFogLayers ? nearestRatios[MaximumFogLayers] : InvisibleWithinRadii;
    }
}
