using System;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// How deep in smoke the eye is, remembered across frames because puffs drift across the eye, and so
// how many distant puffs the smoke around it hides.
public sealed class SmokeImmersionFog
{
    public const float FadeInSeconds = 0.25f;
    public const float FadeOutSeconds = 1f;

    private const float FogPerThickness = 0.6f;

    // Deep in a plume the eye is taken to look through smoke this dense in every direction, as far as
    // the reach; past the reach the smoke is only the puffs, which this cannot vouch for.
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

    // Ports applyLightWithoutPointLight in fogandlight.vsh, which lights the puffs; light is
    // IBlockAccessor.GetLightRGBs' block rgb with sunlight in W.
    public static Vec3f LightAtEye(Vec3f ambient, Vec4f light)
    {
        Vec3f sun = ambient * Math.Max(SmallestSunlight, light.W);
        Vec3f block = new Vec3f(light.X, light.Y, light.Z);
        float sunBrightness = Brightness(sun);
        float blockBrightness = Brightness(block);
        float mixWeight = SunlightInfluence * sunBrightness + blockBrightness;
        if (!(mixWeight > 0f)) return new Vec3f();

        Vec3f mixed = (sun * (SunlightInfluence * sunBrightness) + block * blockBrightness) * (1f / mixWeight);
        float mixedBrightness = Brightness(mixed);
        if (!(mixedBrightness > 0f)) return new Vec3f();

        return mixed * (Math.Max(sunBrightness, blockBrightness) / mixedBrightness);
    }

    public static float PuffsHiddenBeyondBlocks(float level)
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

    private static float Brightness(Vec3f colour) => (colour.X + colour.Y + colour.Z) / 3f;
}
