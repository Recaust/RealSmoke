using System;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// A parcel is stagnant once it has stayed within a block of an anchor point for a while, and pinned
/// once it has stayed within a fraction of a block of a second, tighter point for a moment. The
/// anchors are points rather than blocks, so smoke jittering across a block boundary does not reset them.
/// </summary>
public static class SmokeParcelStagnation
{
    public const long Unanchored = long.MinValue;
    private const float StagnantSeconds = 5;
    private const double AnchorRadius = 1;
    private const float PinnedSeconds = 1;
    private const double PinRadius = 0.25;
    // A pin is stored as 16-bit fixed point that wraps every 256 blocks. Only the difference from it
    // is ever read, and a parcel moves far less than the 128 blocks that would alias in one step.
    private const double PinUnitsPerBlock = 256;

    public static bool HasLeftAnchor(double offsetX, double offsetY, double offsetZ) =>
        HasLeft(AnchorRadius, offsetX, offsetY, offsetZ);

    public static bool IsStagnant(long anchoredAtStep, long currentStep, float stepSeconds)
    {
        if (anchoredAtStep == Unanchored || currentStep < anchoredAtStep) return false;

        return HasLasted(StagnantSeconds, currentStep - anchoredAtStep, stepSeconds);
    }

    public static short PinCoordinate(double coordinate) =>
        double.IsFinite(coordinate) ? unchecked((short)(long)Math.Floor(coordinate * PinUnitsPerBlock)) : (short)0;

    public static bool HasLeftPin(short pinX, short pinY, short pinZ, double x, double y, double z)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z)) return true;

        return HasLeft(PinRadius, PinOffset(pinX, x), PinOffset(pinY, y), PinOffset(pinZ, z));
    }

    public static byte CountPinnedStep(byte stepsSincePinned) =>
        stepsSincePinned == byte.MaxValue ? byte.MaxValue : (byte)(stepsSincePinned + 1);

    public static bool IsPinned(byte stepsSincePinned, float stepSeconds) =>
        HasLasted(PinnedSeconds, stepsSincePinned, stepSeconds);

    private static double PinOffset(short pin, double coordinate) =>
        unchecked((short)(PinCoordinate(coordinate) - pin)) / PinUnitsPerBlock;

    private static bool HasLeft(double radius, double offsetX, double offsetY, double offsetZ) =>
        !(offsetX * offsetX + offsetY * offsetY + offsetZ * offsetZ <= radius * radius);

    private static bool HasLasted(float seconds, long steps, float stepSeconds) =>
        float.IsFinite(stepSeconds) && stepSeconds > 0 && steps * (double)stepSeconds >= seconds;
}
