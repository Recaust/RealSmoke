using System.Collections.Generic;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Keeps a per-block reading for up to one lifetime. Blocks are split into cohorts by a coordinate
/// hash and one cohort expires per step, which spreads the engine reads evenly instead of in one
/// spike, and evicts blocks no longer read.
/// </summary>
public sealed class BlockCohortCache<T>
{
    private const int LifetimeMilliseconds = 1000;
    internal const int LifetimeSteps = LifetimeMilliseconds / SmokeController.PhysicsStepMilliseconds;
    private const int CohortHashPrimeX = 73856093;
    private const int CohortHashPrimeY = 19349663;
    private const int CohortHashPrimeZ = 83492791;

    private readonly Dictionary<(int X, int Y, int Z), T> valuesByBlock = new Dictionary<(int X, int Y, int Z), T>();
    private readonly List<(int X, int Y, int Z)>[] blocksByCohort = new List<(int X, int Y, int Z)>[LifetimeSteps];
    private long stepIndex = -1;

    public BlockCohortCache()
    {
        for (int cohort = 0; cohort < LifetimeSteps; cohort++) blocksByCohort[cohort] = new List<(int X, int Y, int Z)>();
    }

    public int Count => valuesByBlock.Count;

    public void BeginStep()
    {
        stepIndex++;
        List<(int X, int Y, int Z)> expiringBlocks = blocksByCohort[stepIndex % LifetimeSteps];
        foreach ((int X, int Y, int Z) block in expiringBlocks) valuesByBlock.Remove(block);
        expiringBlocks.Clear();
    }

    public bool TryGet(int x, int y, int z, out T value) => valuesByBlock.TryGetValue((x, y, z), out value);

    public void Add(int x, int y, int z, T value)
    {
        if (!valuesByBlock.TryAdd((x, y, z), value)) return;
        blocksByCohort[CohortOf(x, y, z)].Add((x, y, z));
    }

    private static int CohortOf(int x, int y, int z)
    {
        uint hash = unchecked((uint)(x * CohortHashPrimeX ^ y * CohortHashPrimeY ^ z * CohortHashPrimeZ));
        return (int)(hash % LifetimeSteps);
    }
}
