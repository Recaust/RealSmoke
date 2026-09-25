using System;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeCollisionRules
{
    private const double SemiporousHorizontalSpeed = 0.2;
    private const double SemiporousDownwardSpeed = -0.03;
    private const double SemiporousUpwardSpeed = 0.06;

    public static void ClampSemiporousVelocity(ref double velocityX, ref double velocityY, ref double velocityZ)
    {
        velocityX = Clamp(FiniteComponent(velocityX), -SemiporousHorizontalSpeed, SemiporousHorizontalSpeed);
        velocityY = Clamp(FiniteComponent(velocityY), SemiporousDownwardSpeed, SemiporousUpwardSpeed);
        velocityZ = Clamp(FiniteComponent(velocityZ), -SemiporousHorizontalSpeed, SemiporousHorizontalSpeed);
    }

    private static double Clamp(double value, double minimum, double maximum)
    {
        return Math.Max(minimum, Math.Min(maximum, value));
    }

    private static double FiniteComponent(double value)
    {
        return double.IsFinite(value) ? value : 0;
    }
}
