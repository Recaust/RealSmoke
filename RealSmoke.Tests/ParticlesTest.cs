using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class CustomEvolvingNatFloatTest
{
    private const float Tolerance = 0.01f;
    private const float Peak = 150f;

    [Fact]
    public void The_engine_internals_the_custom_curve_reaches_into_are_still_there()
    {
        System.Exception thrown = Record.Exception(() => CustomEvolvingNatFloat.CreateSinusoidal(Peak, 1));

        Assert.True(thrown == null,
            "the custom particle curve could no longer be registered with the engine: " + thrown?.Message);
    }

    [Fact]
    public void The_custom_curve_rises_from_nothing_to_its_peak_and_back()
    {
        EvolvingNatFloat curve = CustomEvolvingNatFloat.CreateSinusoidal(Peak, 1);

        Assert.Equal(0, curve.nextFloat(0, 0), Tolerance);
        Assert.Equal(Peak, curve.nextFloat(0, 0.5f), Tolerance);
        Assert.Equal(0, curve.nextFloat(0, 1), Tolerance);
    }

    [Fact]
    public void The_custom_curve_never_goes_negative_past_the_end_of_a_particle_life()
    {
        EvolvingNatFloat curve = CustomEvolvingNatFloat.CreateSinusoidal(Peak, 1);

        Assert.True(curve.nextFloat(0, 1.5f) >= 0, "a negative opacity would be nonsense");
        Assert.True(curve.nextFloat(0, 10f) >= 0, "a negative opacity would be nonsense");
    }
}

public class SmokeParticlesTest
{
    private const int Steam = 0;
    private const int Carbon = 1;
    private const int Unburnt = 2;

    private static AdvancedParticleProperties[] Create(
        float moistureContent = 0.2f,
        float carbonContent = 0.2f,
        float unburntContent = 0.2f,
        Vec3d motion = null,
        bool isOutside = true,
        bool inSemiporousBlock = false,
        float temperature = 200,
        float buoyancy = 100)
    {
        return Particles.CreateSmokeParticles(
            moistureContent,
            carbonContent,
            unburntContent,
            quantity: 1f,
            motion ?? new Vec3d(0, 0.1, 0),
            sizeModifier: 0.35f,
            sizeEvolveModifier: 0.5f,
            isOutside,
            inSemiporousBlock,
            temperature,
            buoyancy,
            emberParticles: null);
    }

    [Fact]
    public void Smoke_is_drawn_as_steam_soot_and_unburnt_fuel()
    {
        Assert.Equal(3, Create().Length);
    }

    [Fact]
    public void Dry_fuel_produces_no_steam()
    {
        AdvancedParticleProperties[] particles = Create(moistureContent: 0);

        Assert.Equal(0, particles[Steam].Quantity.avg);
    }

    [Fact]
    public void Wetter_fuel_produces_more_steam()
    {
        float damp = Create(moistureContent: 0.3f)[Steam].Quantity.avg;
        float soaked = Create(moistureContent: 0.9f)[Steam].Quantity.avg;

        Assert.True(soaked > damp, "wetter fuel should steam more");
    }

    [Fact]
    public void Clean_smoke_produces_no_soot()
    {
        AdvancedParticleProperties[] particles = Create(carbonContent: 0);

        Assert.Equal(0, particles[Carbon].Quantity.avg);
    }

    [Fact]
    public void Sootier_smoke_is_drawn_darker()
    {
        float light = Create(carbonContent: 0.1f)[Carbon].HsvaColor[2].avg;
        float heavy = Create(carbonContent: 0.9f)[Carbon].HsvaColor[2].avg;

        Assert.True(heavy < light, "more carbon should mean less brightness");
    }

    [Fact]
    public void Smoke_indoors_is_not_blown_as_far_sideways_as_smoke_outdoors()
    {
        Vec3d gale = new Vec3d(5, 0, 5);

        float indoors = Create(motion: gale, isOutside: false)[Unburnt].Velocity[0].avg;
        float outdoors = Create(motion: gale, isOutside: true)[Unburnt].Velocity[0].avg;

        Assert.True(indoors < outdoors, "indoor smoke should be held closer to its source");
    }

    [Fact]
    public void Runaway_motion_is_held_to_a_speed_the_renderer_can_draw()
    {
        AdvancedParticleProperties[] particles = Create(motion: new Vec3d(1000, 1000, 1000));

        foreach (NatFloat velocity in particles[Unburnt].Velocity)
        {
            Assert.InRange(velocity.avg, -1f, 1f);
        }
    }

    [Fact]
    public void Soot_inside_a_porous_block_is_not_pulled_down_the_way_it_is_in_open_air()
    {
        float openAir = Create(inSemiporousBlock: false)[Carbon].GravityEffect.avg;
        float inBlock = Create(inSemiporousBlock: true)[Carbon].GravityEffect.avg;

        Assert.True(inBlock < openAir, "soot in a block should not sink as it does in open air");
    }

    [Fact]
    public void No_particle_is_described_with_a_value_the_renderer_cannot_use()
    {
        AdvancedParticleProperties[] particles = Create(
            motion: new Vec3d(-3, 8, 0.5), temperature: 1200, buoyancy: -900);

        foreach (AdvancedParticleProperties particle in particles)
        {
            AssertUsable(particle.Size);
            AssertUsable(particle.Quantity);
            AssertUsable(particle.GravityEffect);
            foreach (NatFloat velocity in particle.Velocity) AssertUsable(velocity);
            foreach (NatFloat channel in particle.HsvaColor) AssertUsable(channel);
        }
    }

    private static void AssertUsable(NatFloat value)
    {
        Assert.False(float.IsNaN(value.avg), "a particle value was not-a-number");
        Assert.False(float.IsInfinity(value.avg), "a particle value was infinite");
        Assert.False(float.IsNaN(value.var), "a particle variance was not-a-number");
        Assert.False(float.IsInfinity(value.var), "a particle variance was infinite");
    }
}
