using RealSmoke;

namespace RealSmoke.Tests;

public class SphereParticleDepthTest
{
    // Recovering the far plane divides by a difference of two nearly equal floats, so the wide
    // plane ratios the game actually uses cost a few parts in ten thousand. A fade measured in
    // blocks does not notice that; a tolerance tight enough to notice it would only fail here.
    private const float ToleranceShare = 0.001f;

    [Fact]
    public void The_planes_a_projection_was_built_from_are_the_planes_read_back_out_of_it()
    {
        float[] projection = Perspective(0.3f, 1500f);

        Assert.Equal(0.3f, SphereParticleDepth.NearPlane(projection), 0.3f * ToleranceShare);
        Assert.Equal(1500f, SphereParticleDepth.FarPlane(projection), 1500f * ToleranceShare);
    }

    [Fact]
    public void A_view_distance_change_moves_the_far_plane_the_shader_would_otherwise_assume()
    {
        float[] nearView = Perspective(0.3f, 512f);
        float[] farView = Perspective(0.3f, 2048f);

        Assert.True(SphereParticleDepth.FarPlane(farView) > SphereParticleDepth.FarPlane(nearView),
            "a fixed far plane is what makes a depth fade tuned at one view distance wrong at another");
    }

    [Fact]
    public void An_infinite_far_plane_yields_a_finite_fallback_rather_than_a_division_by_zero()
    {
        float[] infiniteFar = new float[16];
        infiniteFar[10] = -1f;
        infiniteFar[14] = -2f;

        float far = SphereParticleDepth.FarPlane(infiniteFar);

        Assert.True(float.IsFinite(far) && far > 0, "an infinite far plane would divide by zero");
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_corrupt_projection_never_hands_the_shader_a_non_finite_plane(float corruption)
    {
        float[] projection = Perspective(0.3f, 1500f);
        projection[14] = corruption;

        Assert.True(float.IsFinite(SphereParticleDepth.NearPlane(projection)));
        Assert.True(float.IsFinite(SphereParticleDepth.FarPlane(projection)));
    }

    [Fact]
    public void A_matrix_too_short_to_hold_a_projection_is_refused_rather_than_read_past_its_end()
    {
        float[] tooShort = new float[4];

        Assert.True(float.IsFinite(SphereParticleDepth.NearPlane(tooShort)));
        Assert.True(float.IsFinite(SphereParticleDepth.FarPlane(tooShort)));
    }

    private static float[] Perspective(float near, float far)
    {
        float[] projection = new float[16];
        projection[0] = 1f;
        projection[5] = 1f;
        projection[10] = -(far + near) / (far - near);
        projection[11] = -1f;
        projection[14] = -2f * far * near / (far - near);
        return projection;
    }
}
