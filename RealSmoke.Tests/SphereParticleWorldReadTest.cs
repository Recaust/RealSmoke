using System;
using System.Reflection;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using RealSmoke;

namespace RealSmoke.Tests;

public class SphereParticleWorldReadTest
{
    private const float StepSeconds = 0.01f;
    private const float LifeSeconds = 10f;
    private const float ParticleRadius = 0.1f;

    public class FailingBlockAccessor : DispatchProxy
    {
        protected override object Invoke(MethodInfo targetMethod, object[] args) =>
            throw new NullReferenceException("block entity read raced the main thread");
    }

    [Fact]
    public void A_world_read_that_fails_while_spawning_kills_the_particle_instead_of_the_client()
    {
        SphereParticle particle = LiveParticle();

        particle.OnSpawned(FailingPhysics(), spawnOrdinal: 0);

        Assert.False(particle.Alive);
    }

    [Fact]
    public void A_world_read_that_fails_while_moving_kills_the_particle_instead_of_the_client()
    {
        SphereParticle particle = LiveParticle();

        particle.TickNow(StepSeconds, StepSeconds, api: null, FailingPhysics());

        Assert.False(particle.Alive);
    }

    private static SphereParticle LiveParticle()
    {
        SphereParticle particle = new SphereParticle();
        particle.Reset(0.5, 0.5, 0.5, 0, 0.1f, 0, ParticleRadius, LifeSeconds);
        return particle;
    }

    private static ParticlePhysics FailingPhysics() =>
        new ParticlePhysics(DispatchProxy.Create<IBlockAccessor, FailingBlockAccessor>());
}
