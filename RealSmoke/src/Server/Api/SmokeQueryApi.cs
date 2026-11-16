using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke;

// Published into ICoreAPI.ObjectCache as plain Func delegates so another mod reads smoke without
// referencing this assembly, and so a missing or older RealSmoke fails a type check instead of a load.
// A key's delegate type never changes; a different signature gets a new key.
public sealed class SmokeQueryApi
{
    public const string SmokeAmountNearKey = ModSystem.ModId + ":smokeAmountNear";
    public const string IsSmokeNearKey = ModSystem.ModId + ":isSmokeNear";
    public const double MaximumRadius = 16;
    private const int LeastAmountThatIsSmoke = 1;

    private readonly Func<SmokeQuerySphere, int> amountInSphere;
    private readonly int simulationThreadId;

    public SmokeQueryApi(Func<SmokeQuerySphere, int> amountInSphere, int simulationThreadId)
    {
        this.amountInSphere = amountInSphere;
        this.simulationThreadId = simulationThreadId;
    }

    public void Publish(IDictionary<string, object> objectCache)
    {
        objectCache[SmokeAmountNearKey] = (Func<double, double, double, double, int>)SmokeAmountNear;
        objectCache[IsSmokeNearKey] = (Func<double, double, double, double, int, bool>)IsSmokeNear;
    }

    public static void Withdraw(IDictionary<string, object> objectCache)
    {
        objectCache.Remove(SmokeAmountNearKey);
        objectCache.Remove(IsSmokeNearKey);
    }

    public int SmokeAmountNear(double x, double y, double z, double radius)
    {
        if (Environment.CurrentManagedThreadId != simulationThreadId)
        {
            throw new InvalidOperationException(
                $"{SmokeAmountNearKey} and {IsSmokeNearKey} must be called on the server main thread, where smoke is simulated.");
        }

        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z)
            || !double.IsFinite(radius) || radius < 0)
        {
            return 0;
        }

        return amountInSphere(new SmokeQuerySphere(x, y, z, Math.Min(radius, MaximumRadius)));
    }

    public bool IsSmokeNear(double x, double y, double z, double radius, int minimumAmount) =>
        SmokeAmountNear(x, y, z, radius) >= Math.Max(minimumAmount, LeastAmountThatIsSmoke);
}
