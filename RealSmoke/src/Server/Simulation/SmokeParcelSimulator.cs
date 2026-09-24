using System;
using RealSmoke.Config;
using Vintagestory.API.Server;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelSimulator
{
    private readonly EnvironmentSampler environmentSampler;
    private readonly SmokeCollisionResolver collisionResolver;
    private readonly Random random;
    private readonly Func<double> nextRandom;

    public SmokeParcelSimulator(ICoreServerAPI serverApi)
    {
        if (serverApi == null)
        {
            throw new ArgumentNullException(nameof(serverApi));
        }

        environmentSampler = new EnvironmentSampler(serverApi.World.BlockAccessor);
        collisionResolver = new SmokeCollisionResolver(serverApi);
        random = serverApi.World.Rand;
        nextRandom = random.NextDouble;
    }

    // Engine-bound (EnvironmentSampler, SmokeCollisionResolver): no unit test, validated in game.
    public void BeginStep(float deltaTime)
    {
        environmentSampler.BeginStep(deltaTime);
    }

    public void Advance(
        SmokeParcelStore store,
        int denseIndex,
        float deltaTime,
        bool slowWorkDue,
        bool hasRecentInteraction,
        SmokeParcelCommandBuffer commandBuffer)
    {
        store.GetPosition(denseIndex, out double positionX, out double positionY, out double positionZ);
        SmokeEnvironmentSample environment = environmentSampler.Sample(positionX, positionY, positionZ);
        if (SmokeParcelStep.RemoveIfUnloaded(store, denseIndex, environment, commandBuffer)) return;

        SmokeParcelStep.Prepare(
            store,
            denseIndex,
            deltaTime,
            environment,
            random.NextDouble(),
            random.NextDouble(),
            random.NextDouble());
        collisionResolver.Resolve(store, denseIndex, deltaTime);
        SmokeParcelStep.Complete(store, denseIndex, deltaTime, environment);
        if (!slowWorkDue) return;

        bool removed = SmokeParcelStep.ApplyDissipation(
            store,
            denseIndex,
            store.Count,
            RealSmokeConfig.Instance.MaxSmokeEntities,
            environment.RainfallDistance,
            hasRecentInteraction,
            RealSmokeConfig.Instance.DissipationRate,
            nextRandom,
            commandBuffer);

        if (!removed)
        {
            SmokeParcelStep.ApplySpread(store, denseIndex, hasRecentInteraction, nextRandom, commandBuffer);
        }
    }

    public bool IsObstructed(SmokeParcelState first, SmokeParcelState second)
    {
        return collisionResolver.IsObstructed(first.Position, second.Position);
    }

    public void RecordEnvironmentMetrics()
    {
        SmokePerformanceInstrumentation.RecordEnvironmentSamples(
            environmentSampler.CacheHits,
            environmentSampler.CacheMisses);
    }
}
