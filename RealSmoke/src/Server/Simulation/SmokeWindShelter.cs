using System;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Wind overpowers the weak sideways steering that carries smoke out from under a lip or hood, so a
/// parcel pinned while escaping is taken out of the wind for a fixed time. The time is fixed rather
/// than lasting until it escapes, so smoke a strong wind keeps pushing back under a hood gets out in bursts.
/// </summary>
public static class SmokeWindShelter
{
    private const float ImmunitySeconds = 3;

    public static byte NextImmuneSteps(byte immuneSteps, byte stepsSincePinned, bool isEscaping, float stepSeconds)
    {
        if (immuneSteps > 1) return (byte)(immuneSteps - 1);
        if (!isEscaping || !SmokeParcelStagnation.IsPinned(stepsSincePinned, stepSeconds)) return 0;

        return (byte)Math.Min(byte.MaxValue, Math.Ceiling(ImmunitySeconds / stepSeconds));
    }

    public static bool IsImmune(byte immuneSteps) => immuneSteps > 0;
}
