using System;
using RealSmoke;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeImmersionFogTest
{
    private const float FrameSeconds = 1f / 60f;
    private const float DenseSmoke = 20f;
    private const float NoisePeriod = 16f;

    [Fact]
    public void Reusing_eye_light_storage_allocates_nothing_and_clears_previous_light()
    {
        Vec3f ambient = new Vec3f(1, 0.8f, 0.6f);
        Vec4f light = new Vec4f(0.9f, 0.5f, 0.1f, 0.4f);
        Vec3f output = new Vec3f();
        Vec3f expected = SmokeImmersionFog.LightAtEye(ambient, light);
        for (int index = 0; index < 100; index++) SmokeImmersionFog.LightAtEye(ambient, light, output);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 100; index++) SmokeImmersionFog.LightAtEye(ambient, light, output);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(expected.X, output.X);
        Assert.Equal(expected.Y, output.Y);
        Assert.Equal(expected.Z, output.Z);
        Assert.Same(output, SmokeImmersionFog.LightAtEye(new Vec3f(), new Vec4f(), output));
        Assert.Equal(0f, output.Length());
    }

    [Fact]
    public void Stepping_into_smoke_thickens_the_fog_over_a_moment_rather_than_in_one_frame()
    {
        SmokeImmersionFog fog = new SmokeImmersionFog();

        fog.Advance(DenseSmoke, FrameSeconds);
        float afterOneFrame = fog.Level;

        Hold(fog, DenseSmoke, SmokeImmersionFog.FadeInSeconds);

        Assert.True(afterOneFrame > 0f && afterOneFrame < fog.Level / 2f, $"one frame already reached {afterOneFrame}");
        Assert.Equal(SmokeImmersionFog.TargetLevel(DenseSmoke), fog.Level, 3);
    }

    [Fact]
    public void Leaving_smoke_fades_the_fog_out_over_the_fade_time_rather_than_at_once()
    {
        SmokeImmersionFog fog = Settled(DenseSmoke);

        Hold(fog, 0f, SmokeImmersionFog.FadeOutSeconds / 2f);
        float halfway = fog.Level;
        Hold(fog, 0f, SmokeImmersionFog.FadeOutSeconds / 2f + FrameSeconds);

        Assert.True(halfway > 0.25f, $"halfway through the fade the fog was already down to {halfway}");
        Assert.Equal(0f, fog.Level);
    }

    [Fact]
    public void Particles_drifting_in_and_out_of_the_eye_every_frame_do_not_flash_the_fog()
    {
        SmokeImmersionFog fog = Settled(DenseSmoke);
        float settled = fog.Level;
        float lowest = settled;

        for (int frame = 0; frame < 120; frame++)
        {
            fog.Advance(frame % 2 == 0 ? 0f : DenseSmoke, FrameSeconds);
            lowest = Math.Min(lowest, fog.Level);
        }

        Assert.True(lowest > settled * 0.95f, $"the fog dipped from {settled} to {lowest}");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_nonsensical_frame_time_leaves_the_fog_level_in_range(float frameSeconds)
    {
        SmokeImmersionFog fog = Settled(DenseSmoke);

        fog.Advance(DenseSmoke, frameSeconds);
        fog.Advance(0f, frameSeconds);

        Assert.InRange(fog.Level, 0f, 1f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1e30f)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    [InlineData(-3f)]
    public void Any_thickness_asks_for_a_fog_level_the_ambient_blend_can_weight_by(float thickness)
    {
        Assert.InRange(SmokeImmersionFog.TargetLevel(thickness), 0f, 1f);
    }

    [Fact]
    public void Thicker_smoke_asks_for_thicker_fog()
    {
        Assert.True(SmokeImmersionFog.TargetLevel(2f) > SmokeImmersionFog.TargetLevel(0.5f));
    }

    [Fact]
    public void Smoke_in_total_darkness_is_black_rather_than_undefined()
    {
        Vec3f lit = SmokeImmersionFog.LightAtEye(new Vec3f(0f, 0f, 0f), new Vec4f(0f, 0f, 0f, 0f));

        Assert.True(float.IsFinite(lit.X) && float.IsFinite(lit.Y) && float.IsFinite(lit.Z), $"lit as {lit}");
        Assert.InRange(lit.X + lit.Y + lit.Z, 0f, 0.01f);
    }

    [Fact]
    public void Smoke_in_sunlight_is_brighter_than_smoke_in_a_cave()
    {
        Vec3f daylight = new Vec3f(1f, 1f, 1f);

        Vec3f outdoors = SmokeImmersionFog.LightAtEye(daylight, new Vec4f(0f, 0f, 0f, 1f));
        Vec3f cave = SmokeImmersionFog.LightAtEye(daylight, new Vec4f(0f, 0f, 0f, 0.05f));

        Assert.True(outdoors.X > cave.X, $"outdoors {outdoors} is not brighter than cave {cave}");
    }

    [Fact]
    public void Smoke_beside_a_torch_takes_the_torchlights_color()
    {
        Vec3f lit = SmokeImmersionFog.LightAtEye(new Vec3f(0f, 0f, 0f), new Vec4f(0.9f, 0.5f, 0.1f, 0f));

        Assert.True(lit.X > lit.Y && lit.Y > lit.Z, $"torchlit smoke came out {lit}");
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(-0.3)]
    [InlineData(1_000_000.3)]
    [InlineData(-29_999_999.7)]
    public void The_noise_origin_stays_inside_one_period_wherever_the_eye_is(double coordinate)
    {
        float origin = SmokeImmersionFog.NoiseOrigin(coordinate, NoisePeriod);

        Assert.InRange(origin, 0f, NoisePeriod);
    }

    [Fact]
    public void The_noise_origin_does_not_jump_when_the_eye_crosses_a_period_boundary()
    {
        double boundary = 1_000_000 * (double)NoisePeriod;
        float justBefore = SmokeImmersionFog.NoiseOrigin(boundary - 0.01, NoisePeriod);
        float justAfter = SmokeImmersionFog.NoiseOrigin(boundary + 0.01, NoisePeriod);

        float stepAcrossTheWrap = Math.Abs(justAfter - justBefore);
        Assert.True(Math.Min(stepAcrossTheWrap, NoisePeriod - stepAcrossTheWrap) < 0.05f,
            $"moving 0.02 blocks moved the noise from {justBefore} to {justAfter}");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(float.NaN)]
    [InlineData(-4f)]
    public void A_degenerate_period_yields_a_finite_origin(float period)
    {
        Assert.True(float.IsFinite(SmokeImmersionFog.NoiseOrigin(12.5, period)));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void Without_immersion_no_particle_is_hidden_by_it(float level)
    {
        Assert.Equal(float.PositiveInfinity, SmokeImmersionFog.ParticlesHiddenBeyondBlocks(level));
    }

    [Fact]
    public void Denser_immersion_hides_particles_closer_to_the_eye()
    {
        float dense = SmokeImmersionFog.ParticlesHiddenBeyondBlocks(1f);
        float moderate = SmokeImmersionFog.ParticlesHiddenBeyondBlocks(0.8f);

        Assert.True(dense < moderate, $"fully immersed hides beyond {dense}, less so beyond {moderate}");
    }

    [Fact]
    public void Full_immersion_hides_particles_within_the_smokes_reach()
    {
        Assert.InRange(SmokeImmersionFog.ParticlesHiddenBeyondBlocks(1f), 0f, SmokeImmersionFog.ReachBlocks);
    }

    // Beyond its reach the smoke pass adds no more, so a particle it does not hide at the reach it
    // never hides, however far away.
    [Fact]
    public void Haze_too_thin_to_hide_anything_within_its_reach_hides_nothing_beyond_it()
    {
        Assert.Equal(float.PositiveInfinity, SmokeImmersionFog.ParticlesHiddenBeyondBlocks(0.05f));
    }

    private static SmokeImmersionFog Settled(float thickness)
    {
        SmokeImmersionFog fog = new SmokeImmersionFog();
        Hold(fog, thickness, SmokeImmersionFog.FadeInSeconds * 2f);
        return fog;
    }

    private static void Hold(SmokeImmersionFog fog, float smoke, float seconds)
    {
        for (float elapsed = 0f; elapsed < seconds; elapsed += FrameSeconds) fog.Advance(smoke, FrameSeconds);
    }
}
