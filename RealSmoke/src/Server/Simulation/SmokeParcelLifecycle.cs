using System;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeParcelLifecycle
{
    public static void Advance(SmokeParcelStore store, int denseIndex, float deltaTime)
    {
        float safeDeltaTime = SafeDeltaTime(deltaTime);
        store.GetPosition(denseIndex, out _, out double positionY, out _);
        store.HighestBlockHeightsReached[denseIndex] = HighestBlockHeight(store.HighestBlockHeightsReached[denseIndex], positionY);
        store.Lifetimes[denseIndex] += safeDeltaTime;
        store.DissipationTimes[denseIndex] += safeDeltaTime;
        store.SpreadTimes[denseIndex] += safeDeltaTime;
    }

    private static float SafeDeltaTime(float deltaTime)
    {
        return float.IsFinite(deltaTime) && deltaTime > 0 ? deltaTime : 0;
    }

    private static int HighestBlockHeight(int existingHeight, double positionY)
    {
        return double.IsFinite(positionY) ? (int)Math.Max(existingHeight, positionY) : existingHeight;
    }
}
