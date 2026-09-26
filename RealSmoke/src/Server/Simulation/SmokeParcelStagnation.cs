namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// A parcel is stagnant once it has stayed within a block of an anchor point for a while. The anchor
/// is a point rather than a block, so smoke jittering across a block boundary does not reset it.
/// </summary>
public static class SmokeParcelStagnation
{
    public const long Unanchored = long.MinValue;
    private const float StagnantSeconds = 5;
    private const double AnchorRadius = 1;

    public static bool HasLeftAnchor(double offsetX, double offsetY, double offsetZ) =>
        !(offsetX * offsetX + offsetY * offsetY + offsetZ * offsetZ <= AnchorRadius * AnchorRadius);

    public static bool IsStagnant(long anchoredAtStep, long currentStep, float stepSeconds)
    {
        if (anchoredAtStep == Unanchored || currentStep < anchoredAtStep) return false;
        if (!float.IsFinite(stepSeconds) || stepSeconds <= 0) return false;

        return (double)(currentStep - anchoredAtStep) * stepSeconds >= StagnantSeconds;
    }
}
