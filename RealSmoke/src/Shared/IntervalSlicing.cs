using System;

namespace RealSmoke;

public static class IntervalSlicing
{
    public static int TargetCompleted(int itemCount, float elapsedSeconds, float intervalSeconds)
    {
        if (itemCount <= 0 || !float.IsFinite(elapsedSeconds) || !float.IsFinite(intervalSeconds) || intervalSeconds <= 0)
            return 0;
        return (int)Math.Clamp(itemCount * elapsedSeconds / intervalSeconds, 0, itemCount);
    }

    public static int BoundedDueCount(int targetCompleted, int alreadyCompleted, int maximumPerCallback) =>
        Math.Clamp(targetCompleted - alreadyCompleted, 0, Math.Max(0, maximumPerCallback));
}

public sealed class IntervalRoundRobin
{
    private readonly float intervalSeconds;
    private float elapsedSeconds;
    private int itemCount;

    public IntervalRoundRobin(float intervalSeconds)
    {
        if (!float.IsFinite(intervalSeconds) || intervalSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(intervalSeconds));
        this.intervalSeconds = intervalSeconds;
        elapsedSeconds = intervalSeconds;
    }

    public bool IsIntervalDue => elapsedSeconds >= intervalSeconds;
    public int ServedCount { get; private set; }

    public void BeginInterval(int itemCount)
    {
        this.itemCount = Math.Max(0, itemCount);
        ServedCount = 0;
        float overshootSeconds = elapsedSeconds - intervalSeconds;
        bool overshotByAWholeInterval = overshootSeconds >= intervalSeconds;
        elapsedSeconds = overshootSeconds < 0 || overshotByAWholeInterval ? 0 : overshootSeconds;
    }

    public int Advance(float deltaSeconds)
    {
        if (float.IsFinite(deltaSeconds) && deltaSeconds > 0) elapsedSeconds += deltaSeconds;
        int target = IntervalSlicing.TargetCompleted(itemCount, elapsedSeconds, intervalSeconds);
        int dueCount = Math.Max(0, target - ServedCount);
        ServedCount += dueCount;
        return dueCount;
    }
}
