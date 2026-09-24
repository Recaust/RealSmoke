using System;

namespace RealSmoke.Smoke.Simulation;

public sealed class FixedStepAccumulator
{
    public FixedStepAccumulator(double stepSeconds, int maximumCatchUpSteps)
    {
        if (double.IsNaN(stepSeconds) || double.IsInfinity(stepSeconds) || stepSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stepSeconds));
        }

        if (maximumCatchUpSteps <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCatchUpSteps));
        }

        StepSeconds = stepSeconds;
        MaximumCatchUpSteps = maximumCatchUpSteps;
    }

    public double StepSeconds { get; }
    public int MaximumCatchUpSteps { get; }
    public double PendingSeconds { get; private set; }
    public double DroppedSeconds { get; private set; }

    public int Advance(double elapsedSeconds, Action<double> step)
    {
        if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds <= 0)
        {
            return 0;
        }

        if (step == null)
        {
            throw new ArgumentNullException(nameof(step));
        }

        PendingSeconds += elapsedSeconds;
        int completedSteps = 0;
        while (PendingSeconds >= StepSeconds && completedSteps < MaximumCatchUpSteps)
        {
            step(StepSeconds);
            PendingSeconds -= StepSeconds;
            completedSteps++;
        }

        if (completedSteps == MaximumCatchUpSteps && PendingSeconds >= StepSeconds)
        {
            DroppedSeconds += PendingSeconds;
            PendingSeconds = 0;
        }

        return completedSteps;
    }
}
