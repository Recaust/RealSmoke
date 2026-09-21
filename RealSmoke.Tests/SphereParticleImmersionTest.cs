using System;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class SphereParticleImmersionTest
{
    private const float Tolerance = 0.001f;
    private const float Diameter = 2f;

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
    public void A_camera_inside_fewer_puffs_than_the_budget_leaves_every_one_of_them_drawing()
    {
        float[] instances = Instances((0f, 0f, 0f), (0.2f, 0f, 0f));

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, 2, new Vec3f());

        Assert.Equal(SphereParticleImmersion.InvisibleWithinRadii, crowd.CutoffRatio, Tolerance);
        Assert.Equal(1f, crowd.Crowding, Tolerance);
    }

    [Fact]
    public void A_crowd_of_puffs_is_cut_down_to_the_budget_so_the_screen_is_filled_a_bounded_number_of_times()
    {
        int crowdSize = SphereParticleImmersion.MaximumFogLayers * 3;
        float[] instances = Instances(Row(crowdSize, 0.05f));

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, crowdSize, new Vec3f());

        Assert.Equal(SphereParticleImmersion.MaximumFogLayers, DrawnUnder(instances, crowdSize, crowd.CutoffRatio));
    }

    // The layers that are cut still stood between the eye and the world, so the ones that remain
    // carry their extinction: Beer's law over n times the depth is exactly n layers stacked.
    [Fact]
    public void Cutting_layers_thickens_the_ones_that_remain_rather_than_thinning_the_smoke()
    {
        int crowdSize = SphereParticleImmersion.MaximumFogLayers * 3;
        float[] instances = Instances(Row(crowdSize, 0.05f));

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, crowdSize, new Vec3f());

        Assert.True(crowd.Crowding > 1f,
            $"{crowdSize} puffs drawn as {SphereParticleImmersion.MaximumFogLayers} layers would leave "
            + "the smoke thinner than it is");
    }

    [Fact]
    public void An_absurd_crowd_cannot_drive_the_extinction_past_what_stays_finite()
    {
        int crowdSize = 400;
        float[] instances = Instances(Row(crowdSize, 0.001f));

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, crowdSize, new Vec3f());

        Assert.InRange(crowd.Crowding, 1f, SphereParticleImmersion.WidestCrowding);
    }

    [Fact]
    public void A_puff_the_camera_is_outside_of_neither_draws_fog_nor_counts_towards_the_crowd()
    {
        float[] instances = Instances((0f, 0f, 0f), (40f, 0f, 0f), (41f, 0f, 0f), (42f, 0f, 0f), (43f, 0f, 0f));

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, 5, new Vec3f());

        Assert.Equal(1f, crowd.Crowding, Tolerance);
        Assert.Equal(SphereParticleImmersion.InvisibleWithinRadii, crowd.CutoffRatio, Tolerance);
    }

    [Fact]
    public void A_puff_that_has_shrunk_to_nothing_is_measured_rather_than_divided_by()
    {
        float[] instances = Instances((0f, 0f, 0f));
        instances[3] = 0f;

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, 1, new Vec3f());

        Assert.True(float.IsFinite(crowd.CutoffRatio) && float.IsFinite(crowd.Crowding),
            "a puff with no radius divided its distance by zero");
    }

    [Fact]
    public void A_puff_that_has_gone_nonsensical_cannot_carry_a_NaN_into_the_shader()
    {
        float[] instances = Instances((0f, 0f, 0f), (0.1f, 0f, 0f));
        instances[SphereParticle.FloatsPerInstance] = float.NaN;

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, 2, new Vec3f());

        Assert.False(float.IsNaN(crowd.CutoffRatio), "a NaN position reached the cutoff the shader compares against");
        Assert.False(float.IsNaN(crowd.Crowding), "a NaN position reached the extinction the shader multiplies by");
    }

    [Fact]
    public void A_count_beyond_what_the_buffer_holds_is_measured_from_what_is_there()
    {
        float[] instances = Instances((0f, 0f, 0f));

        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(instances, 64, new Vec3f());

        Assert.Equal(1f, crowd.Crowding, Tolerance);
    }

    [Fact]
    public void An_empty_frame_leaves_the_fog_drawing_as_it_would_with_no_budget_at_all()
    {
        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(new float[0], 0, new Vec3f());

        Assert.Equal(SphereParticleImmersion.InvisibleWithinRadii, crowd.CutoffRatio, Tolerance);
        Assert.Equal(1f, crowd.Crowding, Tolerance);
    }

    private static int DrawnUnder(float[] instances, int instanceCount, float cutoffRatio)
    {
        int drawn = 0;

        for (int instance = 0; instance < instanceCount; instance++)
        {
            int slot = instance * SphereParticle.FloatsPerInstance;
            float distance = MathF.Sqrt(
                instances[slot] * instances[slot]
                + instances[slot + 1] * instances[slot + 1]
                + instances[slot + 2] * instances[slot + 2]);

            if (distance / (instances[slot + 3] * 0.5f) < cutoffRatio) drawn++;
        }

        return drawn;
    }

    private static (float, float, float)[] Row(int quantity, float spacing)
    {
        (float, float, float)[] positions = new (float, float, float)[quantity];

        for (int position = 0; position < quantity; position++)
        {
            positions[position] = (position * spacing, 0f, 0f);
        }

        return positions;
    }

    private static float[] Instances(params (float X, float Y, float Z)[] centres)
    {
        float[] instances = new float[centres.Length * SphereParticle.FloatsPerInstance];

        for (int centre = 0; centre < centres.Length; centre++)
        {
            int slot = centre * SphereParticle.FloatsPerInstance;
            instances[slot] = centres[centre].X;
            instances[slot + 1] = centres[centre].Y;
            instances[slot + 2] = centres[centre].Z;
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
