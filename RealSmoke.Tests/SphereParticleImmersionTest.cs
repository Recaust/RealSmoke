using System;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SphereParticleImmersionTest
{
    private const float Tolerance = 0.001f;
    private const float Diameter = 2f;
    private const float Radius = Diameter / 2f;

    [Fact]
    public void Reusing_camera_storage_allocates_nothing_and_invalid_views_clear_it()
    {
        Vec3f eye = new Vec3f(3.5f, -1.25f, 7f);
        float[] view = ViewMatrixFrom(eye, MathF.PI / 3f);
        Vec3f output = new Vec3f();
        for (int index = 0; index < 100; index++) SphereParticleImmersion.CameraPosition(view, output);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 100; index++) SphereParticleImmersion.CameraPosition(view, output);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(eye.X, output.X, Tolerance);
        Assert.Equal(eye.Y, output.Y, Tolerance);
        Assert.Equal(eye.Z, output.Z, Tolerance);
        Assert.Same(output, SphereParticleImmersion.CameraPosition(null, output));
        Assert.Equal(0f, output.Length());
    }

    [Fact]
    public void The_eye_a_view_matrix_was_built_around_is_the_eye_read_back_out_of_it()
    {
        Vec3f eye = new Vec3f(3.5f, -1.25f, 7f);

        Vec3f recovered = SphereParticleImmersion.CameraPosition(ViewMatrixFrom(eye, MathF.PI / 3f));

        Assert.Equal(eye.X, recovered.X, Tolerance);
        Assert.Equal(eye.Y, recovered.Y, Tolerance);
        Assert.Equal(eye.Z, recovered.Z, Tolerance);
    }

    [Fact]
    public void A_matrix_too_short_to_hold_a_view_leaves_the_eye_at_the_render_origin()
    {
        Vec3f recovered = SphereParticleImmersion.CameraPosition(new float[4]);

        Assert.Equal(0f, recovered.X, Tolerance);
        Assert.Equal(0f, recovered.Y, Tolerance);
        Assert.Equal(0f, recovered.Z, Tolerance);
    }

    [Fact]
    public void An_eye_outside_every_particle_is_in_no_smoke()
    {
        float[] instances = Instances((5f, 0f, 0f), (0f, -4f, 0f));

        Assert.Equal(0f, Measure(instances, 2));
    }

    [Fact]
    public void A_particle_beside_the_eye_is_drawn_where_it_is_rather_than_as_smoke_around_the_eye()
    {
        float besideTheEye = (SphereParticleImmersion.InvisibleWithinRadii + SphereParticleImmersion.FullyVisibleBeyondRadii) / 2f;
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        float thickness = Measure(Instances((besideTheEye * Radius, 0f, 0f)), 1, faded);

        Assert.Equal(0f, thickness);
        Assert.Equal(1, faded.Count);
    }

    [Fact]
    public void The_deeper_the_eye_sits_in_a_particle_the_thicker_the_smoke()
    {
        float nearCenter = Measure(Instances((0.1f, 0f, 0f)), 1);
        float nearEdge = Measure(Instances((0.7f, 0f, 0f)), 1);

        Assert.True(nearCenter > nearEdge, $"center {nearCenter} is not thicker than edge {nearEdge}");
    }

    [Fact]
    public void Overlapping_particles_are_thicker_than_one()
    {
        float[] instances = Instances((0.1f, 0f, 0f), (-0.1f, 0f, 0f));

        Assert.True(Measure(instances, 2) > Measure(instances, 1));
    }

    [Fact]
    public void A_faded_particle_carries_its_center_size_and_color_to_the_immersion_pass()
    {
        float besideTheEye = SphereParticleImmersion.InvisibleWithinRadii * Radius;
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        SphereParticleImmersion.Measure(Instances((besideTheEye, 1f, 0f)), Colors((40, 80, 200, 255)), 1, new Vec3f(), faded);

        Assert.Equal(besideTheEye, faded.Spheres[0], Tolerance);
        Assert.Equal(1f, faded.Spheres[1], Tolerance);
        Assert.Equal(Radius, faded.Spheres[3], Tolerance);
        Assert.Equal(40 / 255f, faded.Tints[0], Tolerance);
        Assert.Equal(200 / 255f, faded.Tints[2], Tolerance);
    }

    [Fact]
    public void A_faded_particle_tints_the_immersion_pass_with_its_body_and_highlight_blended_by_share()
    {
        float besideTheEye = SphereParticleImmersion.InvisibleWithinRadii * Radius;
        byte[] bytes = Colors((0, 0, 0, 255));
        int highlight = SphereParticleImmersion.HighlightByteOffset;
        bytes[highlight] = bytes[highlight + 1] = bytes[highlight + 2] = 255;
        bytes[highlight + 3] = 128;
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        SphereParticleImmersion.Measure(Instances((besideTheEye, 1f, 0f)), bytes, 1, new Vec3f(), faded);

        Assert.Equal(128 / 255f, faded.Tints[0], 0.01f);
        Assert.Equal(128 / 255f, faded.Tints[2], 0.01f);
    }

    [Fact]
    public void The_further_a_particles_silhouette_has_faded_the_more_of_it_the_immersion_pass_draws()
    {
        float fadeStart = SphereParticleImmersion.FullyVisibleBeyondRadii * Radius;
        float fadeEnd = SphereParticleImmersion.InvisibleWithinRadii * Radius;
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        Measure(Instances((fadeStart * 0.95f, 0f, 0f), (fadeEnd * 1.05f, 0f, 0f)), 2, faded);

        Assert.True(faded.Tints[3] < faded.Tints[7], $"barely faded {faded.Tints[3]}, nearly gone {faded.Tints[7]}");
    }

    [Fact]
    public void A_particle_still_fully_drawn_is_not_drawn_again_by_the_immersion_pass()
    {
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        Measure(Instances((SphereParticleImmersion.FullyVisibleBeyondRadii * Radius * 1.01f, 0f, 0f)), 1, faded);

        Assert.Equal(0, faded.Count);
    }

    // The immersion pass loops over every gathered particle for every pixel, so a plume cannot be
    // allowed to hand it all of them, and the ones it loses should be the ones it would draw faintest.
    [Fact]
    public void A_crowd_of_faded_particles_keeps_only_the_most_hidden_up_to_capacity()
    {
        int crowdSize = SphereParticleImmersion.FadedParticleCapacity + 10;
        float fadeStart = SphereParticleImmersion.FullyVisibleBeyondRadii * Radius;
        float fadeEnd = SphereParticleImmersion.InvisibleWithinRadii * Radius;
        (float, float, float)[] crowd = new (float, float, float)[crowdSize];
        for (int particle = 0; particle < crowdSize; particle++) crowd[particle] = (fadeEnd + (fadeStart - fadeEnd) * (particle + 0.5f) / crowdSize, 0f, 0f);
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        Measure(Instances(crowd), crowdSize, faded);

        float furthestKept = 0f;
        for (int kept = 0; kept < faded.Count; kept++) furthestKept = Math.Max(furthestKept, faded.Spheres[kept * 4]);
        Assert.Equal(SphereParticleImmersion.FadedParticleCapacity, faded.Count);
        Assert.True(furthestKept < crowd[SphereParticleImmersion.FadedParticleCapacity].Item1, $"kept a particle as far as {furthestKept}");
    }

    [Fact]
    public void Each_frame_gathers_afresh_rather_than_adding_to_the_last()
    {
        float besideTheEye = SphereParticleImmersion.InvisibleWithinRadii * Radius;
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        Measure(Instances((besideTheEye, 0f, 0f)), 1, faded);
        Measure(Instances((50f, 0f, 0f)), 1, faded);

        Assert.Equal(0, faded.Count);
    }

    [Fact]
    public void A_fully_transparent_particle_adds_no_smoke_and_is_not_gathered()
    {
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        float thickness = SphereParticleImmersion.Measure(Instances((0f, 0f, 0f)), Colors((90, 90, 90, 0)), 1, new Vec3f(), faded);

        Assert.Equal(0f, thickness);
        Assert.Equal(0, faded.Count);
    }

    [Fact]
    public void A_particle_that_has_shrunk_to_nothing_is_measured_rather_than_divided_by()
    {
        float[] instances = Instances((0f, 0f, 0f));
        instances[3] = 0f;

        Assert.True(float.IsFinite(Measure(instances, 1)), "a particle with no radius divided its distance by zero");
    }

    [Fact]
    public void A_particle_that_has_gone_nonsensical_cannot_carry_a_NaN_into_the_smoke()
    {
        float[] instances = Instances((0f, 0f, 0f), (0.1f, 0f, 0f), (SphereParticleImmersion.InvisibleWithinRadii * Radius, 0f, 0f));
        instances[SphereParticle.FloatsPerInstance] = float.NaN;
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        float thickness = Measure(instances, 3, faded);

        Assert.True(float.IsFinite(thickness) && thickness > 0f, $"thickness {thickness}");
        for (int value = 0; value < faded.Count * 4; value++) Assert.True(float.IsFinite(faded.Spheres[value]));
    }

    [Fact]
    public void A_count_beyond_what_the_buffers_hold_is_measured_from_what_is_there()
    {
        Assert.True(Measure(Instances((0f, 0f, 0f)), 64) > 0f);
    }

    [Fact]
    public void Missing_buffers_are_no_smoke_rather_than_a_crash()
    {
        SphereParticleImmersion.FadedParticles faded = new SphereParticleImmersion.FadedParticles();

        Assert.Equal(0f, SphereParticleImmersion.Measure(null, null, 5, new Vec3f(), faded));
        Assert.Equal(0, faded.Count);
    }

    private static float Measure(float[] instances, int instanceCount, SphereParticleImmersion.FadedParticles faded = null)
    {
        int stored = instances.Length / SphereParticle.FloatsPerInstance;
        (byte, byte, byte, byte)[] gray = new (byte, byte, byte, byte)[stored];
        Array.Fill(gray, ((byte)128, (byte)128, (byte)128, (byte)255));

        return SphereParticleImmersion.Measure(instances, Colors(gray), instanceCount, new Vec3f(),
            faded ?? new SphereParticleImmersion.FadedParticles());
    }

    private static byte[] Colors(params (byte Red, byte Green, byte Blue, byte Alpha)[] colors)
    {
        byte[] bytes = new byte[colors.Length * SphereParticle.BytesPerInstance];

        for (int color = 0; color < colors.Length; color++)
        {
            int slot = color * SphereParticle.BytesPerInstance + SphereParticleImmersion.ColorByteOffset;
            bytes[slot] = colors[color].Blue;
            bytes[slot + 1] = colors[color].Green;
            bytes[slot + 2] = colors[color].Red;
            bytes[slot + 3] = colors[color].Alpha;
        }

        return bytes;
    }

    private static float[] Instances(params (float X, float Y, float Z)[] centers)
    {
        float[] instances = new float[centers.Length * SphereParticle.FloatsPerInstance];

        for (int center = 0; center < centers.Length; center++)
        {
            int slot = center * SphereParticle.FloatsPerInstance;
            instances[slot] = centers[center].X;
            instances[slot + 1] = centers[center].Y;
            instances[slot + 2] = centers[center].Z;
            instances[slot + 3] = Diameter;
        }

        return instances;
    }

    // The engine hands the shader a view matrix, not an eye, so the fixture builds one the way a
    // camera would: rotate the world about the origin, then bring the eye to it.
    private static float[] ViewMatrixFrom(Vec3f eye, float headingRadians)
    {
        float sin = MathF.Sin(headingRadians);
        float cos = MathF.Cos(headingRadians);

        float[] view = new float[16];
        view[0] = cos;
        view[2] = -sin;
        view[5] = 1f;
        view[8] = sin;
        view[10] = cos;
        view[15] = 1f;

        view[12] = -(cos * eye.X + sin * eye.Z);
        view[13] = -eye.Y;
        view[14] = -(-sin * eye.X + cos * eye.Z);

        return view;
    }
}
