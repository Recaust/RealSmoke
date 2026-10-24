using System;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// A particle near the eye fades out and draws nothing. Inside it the silhouette no longer describes it,
// and just outside it covers the whole screen: a particle 1.25 radii away fills it, one 3 radii away
// about a tenth of it, and a plume stacks dozens of them, each a full-screen pass of blended
// writes. The smoke the fade removes is measured here instead, and SmokeImmersionRenderer draws it
// as one pass. particlessphere.vsh receives both radii as uniforms.
public static class SphereParticleImmersion
{
    public const float InvisibleWithinRadii = 1.25f;
    public const float FullyVisibleBeyondRadii = 2f;

    // SphereParticle.UpdateBuffers writes four bytes of light, then blue, green, red and alpha, then
    // the pale highlight's blue, green and red with its share of the particle in place of alpha.
    public const int ColorByteOffset = 4;
    public const int HighlightByteOffset = 8;

    private const float SmallestDivisibleRadius = 0.0001f;
    private const float EyeInsideWithinRadii = 1f;
    private const int ViewMatrixLength = SphereParticleDepth.Matrix4Length;
    private const int RightColumn = 0;
    private const int UpColumn = 4;
    private const int ForwardColumn = 8;
    private const int TranslationColumn = 12;

    public const int FadedParticleCapacity = 32;
    public const int FloatsPerFadedParticle = 4;

    // Spheres hold center and radius; tints hold red, green, blue and how much of the particle the
    // immersion pass draws in place of its faded silhouette.
    public sealed class FadedParticles
    {
        public readonly float[] Spheres = new float[FadedParticleCapacity * FloatsPerFadedParticle];
        public readonly float[] Tints = new float[FadedParticleCapacity * FloatsPerFadedParticle];
        public int Count { get; internal set; }

        internal void Offer(float[] instanceFloats, int slot, byte[] instanceBytes, int color, float hiddenShare)
        {
            if (!(hiddenShare > 0f)) return;

            int target = Count < FadedParticleCapacity ? Count : FaintestParticle();
            int offset = target * FloatsPerFadedParticle;
            if (target == Count) Count++;
            else if (!(hiddenShare > Tints[offset + 3])) return;

            Spheres[offset] = instanceFloats[slot];
            Spheres[offset + 1] = instanceFloats[slot + 1];
            Spheres[offset + 2] = instanceFloats[slot + 2];
            Spheres[offset + 3] = Math.Max(instanceFloats[slot + 3] * 0.5f, SmallestDivisibleRadius);
            int highlight = color + HighlightByteOffset - ColorByteOffset;
            float highlightShare = instanceBytes[highlight + 3] / SphereParticleMotion.FullByte;
            Tints[offset] = BlendedChannel(instanceBytes[color + 2], instanceBytes[highlight + 2], highlightShare);
            Tints[offset + 1] = BlendedChannel(instanceBytes[color + 1], instanceBytes[highlight + 1], highlightShare);
            Tints[offset + 2] = BlendedChannel(instanceBytes[color], instanceBytes[highlight], highlightShare);
            Tints[offset + 3] = hiddenShare;
        }

        private static float BlendedChannel(byte body, byte highlight, float highlightShare)
        {
            return (body + (highlight - body) * highlightShare) / SphereParticleMotion.FullByte;
        }

        private int FaintestParticle()
        {
            int faintest = 0;
            for (int particle = 1; particle < Count; particle++)
            {
                if (Tints[particle * FloatsPerFadedParticle + 3] < Tints[faintest * FloatsPerFadedParticle + 3]) faintest = particle;
            }
            return faintest;
        }
    }

    // Instance positions are measured from the player, whose displacement from the camera lives
    // inside the view matrix, so the eye is read back out of it as cameraPosition() in
    // particlessphere.vsh does. No scale is involved, so the rotation's transpose inverts it.
    public static Vec3f CameraPosition(float[] viewMatrix, Vec3f output = null)
    {
        output ??= new Vec3f();
        if (viewMatrix == null || viewMatrix.Length < ViewMatrixLength) return output.Set(0, 0, 0);

        float alongRight = viewMatrix[TranslationColumn];
        float alongUp = viewMatrix[TranslationColumn + 1];
        float alongForward = viewMatrix[TranslationColumn + 2];

        return output.Set(
            -ProjectedOnColumn(viewMatrix, RightColumn, alongRight, alongUp, alongForward),
            -ProjectedOnColumn(viewMatrix, UpColumn, alongRight, alongUp, alongForward),
            -ProjectedOnColumn(viewMatrix, ForwardColumn, alongRight, alongUp, alongForward));
    }

    // Returns how deep the eye sits inside particles, and gathers every particle the fade has removed any of
    // so that the immersion pass can draw it where it is.
    public static float Measure(float[] instanceFloats, byte[] instanceBytes, int instanceCount, Vec3f camera,
        FadedParticles faded)
    {
        faded.Count = 0;
        float thicknessAtEye = 0f;
        int measurable = MeasurableInstances(instanceFloats, instanceBytes, instanceCount);

        for (int instance = 0; instance < measurable; instance++)
        {
            int slot = instance * SphereParticle.FloatsPerInstance;
            float ratio = DistanceInRadii(instanceFloats, slot, camera);
            if (!(ratio < FullyVisibleBeyondRadii)) continue;

            int color = instance * SphereParticle.BytesPerInstance + ColorByteOffset;
            float opacity = instanceBytes[color + 3] / SphereParticleMotion.FullByte;
            if (!(opacity > 0f)) continue;

            if (ratio < EyeInsideWithinRadii) thicknessAtEye += (EyeInsideWithinRadii - ratio) * opacity;
            faded.Offer(instanceFloats, slot, instanceBytes, color, SilhouetteHidden(ratio) * opacity);
        }

        return thicknessAtEye;
    }

    private static float SilhouetteHidden(float ratio)
    {
        float fade = Math.Clamp(
            (ratio - InvisibleWithinRadii) / (FullyVisibleBeyondRadii - InvisibleWithinRadii), 0f, 1f);

        return 1f - fade * fade * (3f - 2f * fade);
    }

    private static float ProjectedOnColumn(float[] viewMatrix, int column, float x, float y, float z)
    {
        return viewMatrix[column] * x + viewMatrix[column + 1] * y + viewMatrix[column + 2] * z;
    }

    private static int MeasurableInstances(float[] instanceFloats, byte[] instanceBytes, int instanceCount)
    {
        if (instanceFloats == null || instanceBytes == null) return 0;

        return Math.Min(instanceCount, Math.Min(
            instanceFloats.Length / SphereParticle.FloatsPerInstance,
            instanceBytes.Length / SphereParticle.BytesPerInstance));
    }

    // A nonsensical center yields a NaN ratio, which every comparison here rejects.
    private static float DistanceInRadii(float[] instanceFloats, int slot, Vec3f camera)
    {
        float fromCameraX = instanceFloats[slot] - camera.X;
        float fromCameraY = instanceFloats[slot + 1] - camera.Y;
        float fromCameraZ = instanceFloats[slot + 2] - camera.Z;

        float radius = Math.Max(instanceFloats[slot + 3] * 0.5f, SmallestDivisibleRadius);

        return MathF.Sqrt(
            fromCameraX * fromCameraX + fromCameraY * fromCameraY + fromCameraZ * fromCameraZ) / radius;
    }
}
