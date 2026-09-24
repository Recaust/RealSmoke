using RealSmoke.Config;

namespace RealSmoke.Tests;

[Collection(GlobalConfigCollection.Name)]
public class SphereParticleQueueTest
{
    private const int QueueProbeLimit = 100_000;

    [Fact]
    public void Render_range_follows_current_smoke_distance()
    {
        RealSmokeConfig previous = RealSmokeConfig.Instance;
        try
        {
            RealSmokeConfig.Instance = new RealSmokeConfig { MaxSmokeDistanceToPlayer = 240 };
            SphereParticleSystem particles = new SphereParticleSystem();

            Assert.Equal(240, particles.RenderRange);

            RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer = 360;
            Assert.Equal(360, particles.RenderRange);
        }
        finally
        {
            RealSmokeConfig.Instance = previous;
        }
    }

    [Fact]
    public void Full_spawn_queue_rejects_and_counts_discarded_requests()
    {
        SphereParticleSystem particles = new SphereParticleSystem();
        Assert.True(particles.Spawn(default));

        bool admitted = true;
        for (int request = 0; request < QueueProbeLimit && admitted; request++)
        {
            admitted = particles.Spawn(default);
        }

        Assert.False(admitted);
        Assert.Equal(1, particles.DroppedSpawnCount);
    }

    [Fact]
    public void Distance_culls_are_counted_separately_from_queue_drops()
    {
        SphereParticleSystem particles = new SphereParticleSystem();

        particles.RecordDistanceCulls(3);

        Assert.Equal(3, particles.DistanceCulledParcelCount);
        Assert.Equal(0, particles.DroppedSpawnCount);
    }
}
