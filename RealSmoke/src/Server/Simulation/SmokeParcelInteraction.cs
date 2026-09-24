using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeParcelInteraction
{
    private const float MinimumDistanceSquared = 0.1f;
    private const float AxisSeparationThreshold = 0.1f;
    private const float VerticalSeparationScale = 5f;
    private const float RepulsionScale = 0.001f;
    private const double MaximumVelocity = 0.5;
    private const double FirstMinimumVerticalModifier = -0.15;
    private const double FirstMaximumVerticalModifier = 0.3;
    private const double SecondMinimumVerticalModifier = -0.3;
    private const double SecondMaximumVerticalModifier = 0.15;
    private const double MaximumHorizontalModifier = 0.25;
    private const float MinimumTimeSinceSpread = 3;

    public static bool CanMerge(SmokeParcelState state, float maximumMergeAmount)
    {
        return state.Amount < maximumMergeAmount
            && state.TimeSinceSpread > MinimumTimeSinceSpread
            && !state.IsOutside;
    }

    public static bool ShouldMerge(
        SmokeParcelState first,
        SmokeParcelState second,
        float maximumParcelAmount,
        bool obstructed)
    {
        return !obstructed
            && CanMerge(first, maximumParcelAmount / 2)
            && CanMerge(second, maximumParcelAmount / 2)
            && first.Amount + second.Amount <= maximumParcelAmount;
    }

    internal static bool TryRepelVelocities(SmokeParcelState first, SmokeParcelState second,
        out (double X, double Y, double Z) firstVelocity,
        out (double X, double Y, double Z) secondVelocity)
    {
        firstVelocity = default;
        secondVelocity = default;
        return IsFinite(first.Position) && IsFinite(first.Velocity)
            && IsFinite(second.Position) && IsFinite(second.Velocity)
            && TryRepelVelocities(SmokeRepelBody.From(first), SmokeRepelBody.From(second),
                out firstVelocity, out secondVelocity);
    }

    internal static bool TryRepelVelocities(in SmokeRepelBody first, in SmokeRepelBody second,
        out (double X, double Y, double Z) firstVelocity,
        out (double X, double Y, double Z) secondVelocity)
    {
        firstVelocity = default;
        secondVelocity = default;
        if (!first.CanRepel || !second.CanRepel) return false;

        double deltaX = second.X - first.X;
        double deltaY = second.Y - first.Y;
        double deltaZ = second.Z - first.Z;
        double distanceSquared = Math.Max(MinimumDistanceSquared,
            deltaX * deltaX + deltaY * deltaY + deltaZ * deltaZ);
        double distance = Math.Sqrt(distanceSquared);
        double horizontalSeparation;
        double verticalSeparation;
        if (first.Amount < second.Amount || first.Amount == second.Amount && first.Y < second.Y)
        {
            horizontalSeparation = AxisSeparationThreshold;
            verticalSeparation = VerticalSeparation(first);
        }
        else
        {
            horizontalSeparation = -AxisSeparationThreshold;
            verticalSeparation = -VerticalSeparation(first);
        }

        if (Math.Abs(deltaX) < AxisSeparationThreshold) deltaX = horizontalSeparation;
        deltaY = verticalSeparation;
        if (Math.Abs(deltaZ) < AxisSeparationThreshold) deltaZ = horizontalSeparation;
        double impulseScale = first.Amount * second.Amount * RepulsionScale / distanceSquared;
        double impulseX = deltaX / distance * impulseScale;
        double impulseY = deltaY / distance * impulseScale;
        double impulseZ = deltaZ / distance * impulseScale;
        firstVelocity = (
            ApplyMotionIfValid(first.VelocityX, -Math.Clamp(impulseX / first.Amount, -MaximumHorizontalModifier, MaximumHorizontalModifier)),
            ApplyMotionIfValid(first.VelocityY, -Math.Clamp(impulseY / first.Amount, FirstMinimumVerticalModifier, FirstMaximumVerticalModifier)),
            ApplyMotionIfValid(first.VelocityZ, -Math.Clamp(impulseZ / first.Amount, -MaximumHorizontalModifier, MaximumHorizontalModifier)));
        secondVelocity = (
            ApplyMotionIfValid(second.VelocityX, Math.Clamp(impulseX / second.Amount, -MaximumHorizontalModifier, MaximumHorizontalModifier)),
            ApplyMotionIfValid(second.VelocityY, Math.Clamp(impulseY / second.Amount, SecondMinimumVerticalModifier, SecondMaximumVerticalModifier)),
            ApplyMotionIfValid(second.VelocityZ, Math.Clamp(impulseZ / second.Amount, -MaximumHorizontalModifier, MaximumHorizontalModifier)));
        return true;
    }

    private static double VerticalSeparation(in SmokeRepelBody body)
    {
        float warmth = SmokeThermodynamics.UnguardedTemperature(body.Amount, body.Energy) - body.EnvironmentTemperature;
        return float.IsNaN(warmth) ? 0 : Math.Sign(warmth) * VerticalSeparationScale;
    }

    private static double ApplyMotionIfValid(double velocity, double modifier)
    {
        if (velocity < -MaximumVelocity)
        {
            return modifier > 0 ? velocity + modifier : velocity;
        }

        if (velocity > MaximumVelocity)
        {
            return modifier < 0 ? velocity + modifier : velocity;
        }

        return Math.Clamp(velocity + modifier, -MaximumVelocity, MaximumVelocity);
    }

    private static bool IsFinite(Vec3d vector)
    {
        return vector != null && double.IsFinite(vector.X) && double.IsFinite(vector.Y) && double.IsFinite(vector.Z);
    }
}

internal readonly struct SmokeRepelBody
{
    public SmokeRepelBody(double x, double y, double z, double velocityX, double velocityY, double velocityZ,
        float amount, float energy, float environmentTemperature)
    {
        X = x; Y = y; Z = z;
        VelocityX = velocityX; VelocityY = velocityY; VelocityZ = velocityZ;
        Amount = amount;
        Energy = energy;
        EnvironmentTemperature = environmentTemperature;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double VelocityX { get; }
    public double VelocityY { get; }
    public double VelocityZ { get; }
    public float Amount { get; }
    public float Energy { get; }
    public float EnvironmentTemperature { get; }

    public bool CanRepel =>
        float.IsFinite(Amount) && Amount > 0 && float.IsFinite(Energy)
        && double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z)
        && double.IsFinite(VelocityX) && double.IsFinite(VelocityY) && double.IsFinite(VelocityZ);

    public static SmokeRepelBody From(SmokeParcelState state)
    {
        return new SmokeRepelBody(
            state.Position.X, state.Position.Y, state.Position.Z,
            state.Velocity.X, state.Velocity.Y, state.Velocity.Z,
            state.Amount, state.Energy, state.EnvironmentTemperature);
    }
}
