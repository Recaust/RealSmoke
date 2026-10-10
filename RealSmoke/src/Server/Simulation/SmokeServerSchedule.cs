using System;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeServerSchedule
{
    public const int SliceMilliseconds = SmokeStepSlices.SliceMilliseconds;
    private const double SliceSeconds = SliceMilliseconds / 1000.0;
    private const double TimingToleranceSeconds = 1e-7;
    private const double MaximumPendingSeconds = 0.5;
    private const int MaximumSlicesPerCallback = 2;
    private const float SliceElapsedSeconds = (float)SliceSeconds;

    private double pendingSeconds;

    public double PendingSeconds => pendingSeconds;
    public double DroppedSeconds { get; private set; }
    public int LastCatchUpSlices { get; private set; }
    public double LastDroppedSeconds { get; private set; }

    public void Advance(float elapsedSeconds, Action physics, Action<float> replication, Action<float> emission)
    {
        LastCatchUpSlices = 0;
        LastDroppedSeconds = 0;
        if (!float.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;

        pendingSeconds += elapsedSeconds;
        if (pendingSeconds > MaximumPendingSeconds)
        {
            LastDroppedSeconds = pendingSeconds - MaximumPendingSeconds;
            DroppedSeconds += LastDroppedSeconds;
            pendingSeconds = MaximumPendingSeconds;
        }

        int completed = 0;
        while (pendingSeconds + TimingToleranceSeconds >= SliceSeconds && completed++ < MaximumSlicesPerCallback)
        {
            physics();
            emission(SliceElapsedSeconds);
            replication(SliceElapsedSeconds);
            pendingSeconds = Math.Max(0, pendingSeconds - SliceSeconds);
        }

        LastCatchUpSlices = Math.Max(0, Math.Min(completed, MaximumSlicesPerCallback) - 1);
    }
}
