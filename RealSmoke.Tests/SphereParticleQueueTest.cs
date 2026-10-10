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
    public void Full_spawn_queue_rejects_further_requests()
    {
        SphereParticleSystem particles = new SphereParticleSystem();
        Assert.True(particles.Spawn(default));

        bool admitted = true;
        for (int request = 0; request < QueueProbeLimit && admitted; request++)
        {
            admitted = particles.Spawn(default);
        }

        Assert.False(admitted);
    }
}
