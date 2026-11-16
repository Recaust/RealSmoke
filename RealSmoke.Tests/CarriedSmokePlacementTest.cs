using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class CarriedSmokePlacementTest
{
    private const double Tolerance = 1e-4;
    private static readonly Vec3f ModelCenter = new Vec3f(8, 8, 8);

    private static ModelTransform Transform(float scale, float originX, float originY, float originZ)
    {
        ModelTransform transform = new ModelTransform { Origin = new FastVec3f(originX, originY, originZ) };
        transform.ScaleXYZ = new FastVec3f(scale, scale, scale);
        return transform;
    }

    private static (double X, double Y, double Z) Place(float[] matrix, Vec3f modelPoint)
    {
        Assert.True(CarriedSmokePlacement.TryTransformModelPoint(
            matrix, modelPoint, out double x, out double y, out double z));
        return (x, y, z);
    }

    private static float[] BodyMatrix(float bodyYaw)
    {
        float[] body = Mat4f.Create();
        CarriedSmokePlacement.LoadBodyMatrix(body, bodyYaw, shapeRotateYDegrees: 0, size: 1);
        return body;
    }

    [Fact]
    public void A_ground_item_emits_from_its_model_point_measured_from_the_transform_origin()
    {
        float[] matrix = Mat4f.Create();
        CarriedSmokePlacement.LoadGroundItemMatrix(matrix,
            Transform(1 / CarriedSmokePlacement.GroundItemScale, 0.5f, 0, 0.5f));

        (double x, double y, double z) = Place(matrix, ModelCenter);

        Assert.Equal(0, x, Tolerance);
        Assert.Equal(0.5, y, Tolerance);
        Assert.Equal(0, z, Tolerance);
    }

    [Fact]
    public void An_unrotated_transform_with_unset_translation_and_rotation_is_read_as_none()
    {
        float[] matrix = Mat4f.Create();
        ModelTransform unset = Transform(1 / CarriedSmokePlacement.GroundItemScale, 0.5f, 0, 0.5f);
        unset.Translation = ModelTransformNoDefaults.defaultTf;
        unset.Rotation = ModelTransformNoDefaults.defaultTf;
        CarriedSmokePlacement.LoadGroundItemMatrix(matrix, unset);

        (double x, double y, double z) = Place(matrix, ModelCenter);

        Assert.Equal(0, x, Tolerance);
        Assert.Equal(0.5, y, Tolerance);
        Assert.Equal(0, z, Tolerance);
    }

    [Fact]
    public void Turning_the_body_half_way_round_mirrors_an_off_center_point_and_keeps_its_height()
    {
        Vec3f offCenter = new Vec3f(20, 12, 8);

        (double x, double y, double z) facing = Place(BodyMatrix(0), offCenter);
        (double x, double y, double z) turned = Place(BodyMatrix(MathF.PI), offCenter);

        Assert.Equal(-facing.x, turned.x, Tolerance);
        Assert.Equal(-facing.z, turned.z, Tolerance);
        Assert.Equal(facing.y, turned.y, Tolerance);
        Assert.Equal(12 / 16.0, facing.y, Tolerance);
    }

    [Fact]
    public void The_body_turns_about_the_entity_position()
    {
        Vec3f aboveCenter = new Vec3f(8, 24, 8);

        foreach (float yaw in new[] { 0f, 1f, MathF.PI })
        {
            var (x, _, z) = Place(BodyMatrix(yaw), aboveCenter);
            Assert.Equal(0, x, Tolerance);
            Assert.Equal(0, z, Tolerance);
        }
    }

    [Fact]
    public void A_held_item_follows_its_attachment_point_offset_in_blocks()
    {
        float[] identity = Mat4f.Create();
        float[] matrix = Mat4f.Create();
        AttachmentPoint hand = new AttachmentPoint { PosX = 16, PosY = 8, PosZ = 0 };
        CarriedSmokePlacement.LoadHeldItemMatrix(matrix, identity, identity, hand, Transform(1, 0.5f, 0.5f, 0.5f));

        (double x, double y, double z) = Place(matrix, ModelCenter);

        Assert.Equal(1.5, x, Tolerance);
        Assert.Equal(1.0, y, Tolerance);
        Assert.Equal(0.5, z, Tolerance);
    }

    [Fact]
    public void A_worn_item_follows_its_element_pose()
    {
        float[] elementPose = Mat4f.Create();
        Mat4f.Translate(elementPose, elementPose, 0, 1.5f, 0);
        float[] matrix = Mat4f.Create();
        CarriedSmokePlacement.LoadWornItemMatrix(matrix, Mat4f.Create(), elementPose);

        var (_, y, _) = Place(matrix, ModelCenter);

        Assert.Equal(2.0, y, Tolerance);
    }

    [Fact]
    public void A_zero_scale_collapses_the_item_to_a_finite_point()
    {
        float[] matrix = Mat4f.Create();
        CarriedSmokePlacement.LoadGroundItemMatrix(matrix, Transform(0, 0.5f, 0, 0.5f));

        (double x, double y, double z) = Place(matrix, new Vec3f(100, -50, 3));

        Assert.True(double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_non_finite_matrix_gives_no_point(float poison)
    {
        float[] matrix = Mat4f.Create();
        matrix[13] = poison;

        Assert.False(CarriedSmokePlacement.TryTransformModelPoint(
            matrix, ModelCenter, out _, out _, out _));
    }

    [Fact]
    public void A_non_finite_body_yaw_gives_no_point()
    {
        Assert.False(CarriedSmokePlacement.TryTransformModelPoint(
            BodyMatrix(float.NaN), ModelCenter, out _, out _, out _));
    }

    [Fact]
    public void A_player_turns_by_the_body_yaw_its_client_reports()
    {
        Assert.Equal(1.25f, CarriedSmokePlacement.CarrierBodyYaw(isPlayer: true, reportedBodyYaw: 1.25f, lookYaw: 3f));
    }

    [Fact]
    public void A_player_whose_client_has_not_reported_a_body_yaw_turns_with_its_look()
    {
        Assert.Equal(3f, CarriedSmokePlacement.CarrierBodyYaw(isPlayer: true, reportedBodyYaw: 0f, lookYaw: 3f));
    }

    [Fact]
    public void A_creature_turns_with_its_own_yaw()
    {
        Assert.Equal(3f, CarriedSmokePlacement.CarrierBodyYaw(isPlayer: false, reportedBodyYaw: 1.25f, lookYaw: 3f));
    }

    [Fact]
    public void Smoke_leaving_a_still_carrier_rises_straight_up()
    {
        FastVec3d velocity = CarriedSmokePlacement.ReleaseVelocity(0, 0, 0);

        Assert.Equal(0, velocity.X);
        Assert.True(velocity.Y > 0, "smoke left a still carrier without rising");
        Assert.Equal(0, velocity.Z);
    }

    [Fact]
    public void Smoke_leaves_a_carrier_slower_than_the_carrier_but_the_same_way()
    {
        double engineTicksPerSecond = CarriedSmokePlacement.EngineMotionTicksPerSecond;
        double carrierSpeedX = 0.1 * engineTicksPerSecond;
        double carrierSpeedZ = -0.02 * engineTicksPerSecond;
        FastVec3d velocity = CarriedSmokePlacement.ReleaseVelocity(0.1, 0, -0.02);

        Assert.InRange(velocity.X, double.Epsilon, carrierSpeedX - Tolerance);
        Assert.InRange(velocity.Z, carrierSpeedZ + Tolerance, -double.Epsilon);
        Assert.Equal(carrierSpeedX / carrierSpeedZ, velocity.X / velocity.Z, Tolerance);
    }

    [Fact]
    public void A_falling_carrier_slows_the_rise_of_its_smoke()
    {
        FastVec3d stillRelease = CarriedSmokePlacement.ReleaseVelocity(0, 0, 0);
        FastVec3d velocity = CarriedSmokePlacement.ReleaseVelocity(0, -0.05, 0);

        Assert.True(velocity.Y < stillRelease.Y, "a falling carrier did not slow its smoke's rise");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_non_finite_carrier_motion_releases_smoke_as_from_a_still_carrier(double poison)
    {
        FastVec3d stillRelease = CarriedSmokePlacement.ReleaseVelocity(0, 0, 0);
        FastVec3d velocity = CarriedSmokePlacement.ReleaseVelocity(0.1, poison, 0.1);

        Assert.Equal(stillRelease.X, velocity.X);
        Assert.Equal(stillRelease.Y, velocity.Y);
        Assert.Equal(stillRelease.Z, velocity.Z);
    }

    private static float[] EntityMatrix(float pitch, float roll, float pivotHeight)
    {
        float[] matrix = Mat4f.Create();
        CarriedSmokePlacement.LoadEntityModelMatrix(matrix, yaw: 0.3f, pitch, roll,
            shapeRotateXDegrees: 0, shapeRotateYDegrees: 0, shapeRotateZDegrees: 0, size: 1, pivotHeight);
        return matrix;
    }

    [Fact]
    public void Pitching_and_rolling_an_entity_turns_its_model_about_the_middle_of_its_selection_box()
    {
        const float pivotHeight = 1.5f;
        Vec3f pivot = new Vec3f(8, pivotHeight * CarriedSmokePlacement.ModelUnitsPerBlock, 8);

        (double x, double y, double z) = Place(EntityMatrix(pitch: 0.7f, roll: -0.4f, pivotHeight), pivot);

        Assert.Equal(0, x, Tolerance);
        Assert.Equal(pivotHeight, y, Tolerance);
        Assert.Equal(0, z, Tolerance);
    }

    [Fact]
    public void Rolling_an_entity_upside_down_puts_a_point_above_its_pivot_below_it()
    {
        const float pivotHeight = 1;
        Vec3f chimneyTop = new Vec3f(8, 3 * CarriedSmokePlacement.ModelUnitsPerBlock, 8);

        (double _, double upright, double _) = Place(EntityMatrix(pitch: 0, roll: 0, pivotHeight), chimneyTop);
        (double _, double overturned, double _) = Place(EntityMatrix(pitch: 0, roll: MathF.PI, pivotHeight), chimneyTop);

        Assert.Equal(3, upright, Tolerance);
        Assert.Equal(-1, overturned, Tolerance);
    }

    [Fact]
    public void A_non_finite_entity_pitch_is_reported_rather_than_placed()
    {
        Assert.False(CarriedSmokePlacement.TryTransformModelPoint(
            EntityMatrix(pitch: float.NaN, roll: 0, pivotHeight: 1), ModelCenter, out _, out _, out _));
    }
}
