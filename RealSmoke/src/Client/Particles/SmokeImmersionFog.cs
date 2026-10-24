using System;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// How deep in smoke the eye is, remembered across frames because particles drift across the eye, and so
// how many distant particles the smoke around it hides.
public sealed class SmokeImmersionFog
{
    public const float FadeInSeconds = 0.25f;
    public const float FadeOutSeconds = 1f;

    private const float FogPerThickness = 0.6f;

    // Deep in a plume the eye is taken to look through smoke this dense in every direction, as far as
    // the reach; past the reach the smoke is only the particles, which this cannot vouch for.
    public const float ReachBlocks = 10f;
    public const float ExtinctionPerBlock = 0.9f;
    private const float TypicalDensityShare = 0.6f;
    private const float HiddenBelowTransmittance = 0.05f;

    private const float SunlightInfluence = 2f;
    private const float SmallestSunlight = 0.001f;

    public float Level { get; private set; }

    public static float TargetLevel(float thickness)
    {
        return thickness > 0f ? 1f - MathF.Exp(-thickness * FogPerThickness) : 0f;
    }

    // Ports applyLightWithoutPointLight in fogandlight.vsh, which lights the particles; light is
    // IBlockAccessor.GetLightRGBs' block rgb with sunlight in W.
    public static Vec3f LightAtEye(Vec3f ambient, Vec4f light, Vec3f output = null)
    {
        output ??= new Vec3f();
        float sunlight = Math.Max(SmallestSunlight, light.W);
        float sunX = ambient.X * sunlight, sunY = ambient.Y * sunlight, sunZ = ambient.Z * sunlight;
        float sunBrightness = (sunX + sunY + sunZ) / 3f;
        float blockBrightness = (light.X + light.Y + light.Z) / 3f;
        float sunWeight = SunlightInfluence * sunBrightness;
        float mixWeight = sunWeight + blockBrightness;
        if (!(mixWeight > 0f)) return output.Set(0, 0, 0);

        float inverseWeight = 1f / mixWeight;
        float mixedX = (sunX * sunWeight + light.X * blockBrightness) * inverseWeight;
        float mixedY = (sunY * sunWeight + light.Y * blockBrightness) * inverseWeight;
        float mixedZ = (sunZ * sunWeight + light.Z * blockBrightness) * inverseWeight;
        float mixedBrightness = (mixedX + mixedY + mixedZ) / 3f;
        if (!(mixedBrightness > 0f)) return output.Set(0, 0, 0);

        float brightnessScale = Math.Max(sunBrightness, blockBrightness) / mixedBrightness;
        return output.Set(mixedX * brightnessScale, mixedY * brightnessScale, mixedZ * brightnessScale);
    }

    public static float ParticlesHiddenBeyondBlocks(float level)
    {
        float extinction = ExtinctionPerBlock * TypicalDensityShare * level;
        if (!(extinction > 0f)) return float.PositiveInfinity;

        float hiddenBeyond = -MathF.Log(HiddenBelowTransmittance) / extinction;
        return hiddenBeyond <= ReachBlocks ? hiddenBeyond : float.PositiveInfinity;
    }

    // A world coordinate is too large for a float, so only its place within one tiling period is sent.
    public static float NoiseOrigin(double coordinate, float period)
    {
        if (!(period > 0f) || !double.IsFinite(coordinate)) return 0f;

        double withinPeriod = coordinate % period;
        return (float)(withinPeriod < 0 ? withinPeriod + period : withinPeriod);
    }

    public void Advance(float thicknessAtEye, float frameSeconds)
    {
        if (!(frameSeconds > 0f)) return;

        float target = TargetLevel(thicknessAtEye);

        Level = target > Level
            ? Math.Min(target, Level + frameSeconds / FadeInSeconds)
            : Math.Max(target, Level - frameSeconds / FadeOutSeconds);
    }
}
