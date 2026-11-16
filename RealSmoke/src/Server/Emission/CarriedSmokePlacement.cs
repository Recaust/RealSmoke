using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// Mirrors EntityShapeRenderer.RenderItem, EntityPlayerShapeRenderer.loadModelMatrixForPlayer and
// EntityItemRenderer.LoadModelMatrix, relative to the entity so world coordinates never pass through a float.
public static class CarriedSmokePlacement
{
    public const float ModelUnitsPerBlock = 16;
    public const float GroundItemScale = 0.2f;
    public const double EngineMotionTicksPerSecond = 60;
    private const float ShapeFacingOffsetDegrees = 90;
    private const float BodyCenterOffset = 0.5f;
    public const double ReleaseRiseSpeed = SmokeUtils.VentVerticalSpeed;
    // A thin plume is nearly at rest in the air within a hand's width of a moving source.
    private const double CarrierVelocityShare = 0.5;
    // Smoke starts above the emitting model rather than inside it, so it is not slowed passing through it.
    public const double ReleaseHeightAboveModel = 0.125;

    // Pitch, roll, step pitch, swimming bob and mounts move the plume by less than a parcel's own size.
    public static void LoadBodyMatrix(float[] output, float bodyYaw, float shapeRotateYDegrees, float size) =>
        LoadEntityModelMatrix(output, bodyYaw, 0, 0, 0, shapeRotateYDegrees, 0, size, 0);

    // Mirrors EntityShapeRenderer.loadModelMatrix for an entity that is not climbing, swimming or mounted.
    public static void LoadEntityModelMatrix(float[] output, float yaw, float pitch, float roll,
        float shapeRotateXDegrees, float shapeRotateYDegrees, float shapeRotateZDegrees, float size, float pivotHeight)
    {
        Mat4f.Identity(output);
        Mat4f.Translate(output, output, 0, pivotHeight, 0);
        Mat4f.RotateX(output, output, pitch + shapeRotateXDegrees * GameMath.DEG2RAD);
        Mat4f.RotateY(output, output, yaw + (ShapeFacingOffsetDegrees + shapeRotateYDegrees) * GameMath.DEG2RAD);
        Mat4f.RotateZ(output, output, roll + shapeRotateZDegrees * GameMath.DEG2RAD);
        Mat4f.Translate(output, output, 0, -pivotHeight, 0);
        Mat4f.Scale(output, output, size, size, size);
        Mat4f.Translate(output, output, -BodyCenterOffset, 0, -BodyCenterOffset);
    }

    public static void LoadHeldItemMatrix(float[] output, float[] bodyMatrix, float[] attachmentPoseMatrix,
        AttachmentPoint attachPoint, ModelTransform transform)
    {
        FastVec3f origin = transform.Origin;
        FastVec3f translation = SetOrZero(transform.Translation);
        FastVec3f rotation = SetOrZero(transform.Rotation);
        FastVec3f scale = transform.ScaleXYZ;

        Mat4f.Mul(output, bodyMatrix, attachmentPoseMatrix);
        Mat4f.Translate(output, output, origin.X, origin.Y, origin.Z);
        Mat4f.Scale(output, output, scale.X, scale.Y, scale.Z);
        Mat4f.Translate(output, output,
            (float)(attachPoint.PosX / ModelUnitsPerBlock) + translation.X,
            (float)(attachPoint.PosY / ModelUnitsPerBlock) + translation.Y,
            (float)(attachPoint.PosZ / ModelUnitsPerBlock) + translation.Z);
        Mat4f.RotateByXYZ(output,
            (float)(attachPoint.RotationX + rotation.X) * GameMath.DEG2RAD,
            (float)(attachPoint.RotationY + rotation.Y) * GameMath.DEG2RAD,
            (float)(attachPoint.RotationZ + rotation.Z) * GameMath.DEG2RAD);
        Mat4f.Translate(output, output, -origin.X, -origin.Y, -origin.Z);
    }

    // The wearable's offset inside its own shape needs gear tessellated on the server, so it is left out.
    public static void LoadWornItemMatrix(float[] output, float[] bodyMatrix, float[] elementPoseMatrix)
    {
        Mat4f.Mul(output, bodyMatrix, elementPoseMatrix);
    }

    // The client's random spin about Y and its tumbling never reach the server.
    public static void LoadGroundItemMatrix(float[] output, ModelTransform transform)
    {
        FastVec3f origin = transform.Origin;
        FastVec3f translation = SetOrZero(transform.Translation);
        FastVec3f rotation = SetOrZero(transform.Rotation);
        FastVec3f scale = transform.ScaleXYZ;

        Mat4f.Identity(output);
        Mat4f.Translate(output, output, translation.X, translation.Y, translation.Z);
        Mat4f.Scale(output, output,
            GroundItemScale * scale.X, GroundItemScale * scale.Y, GroundItemScale * scale.Z);
        Mat4f.RotateY(output, output, rotation.Y * GameMath.DEG2RAD);
        Mat4f.RotateZ(output, output, rotation.Z * GameMath.DEG2RAD);
        Mat4f.RotateX(output, output, rotation.X * GameMath.DEG2RAD);
        Mat4f.Translate(output, output, -origin.X, -origin.Y, -origin.Z);
    }

    public static bool TryTransformModelPoint(float[] matrix, Vec3f modelPoint,
        out double offsetX, out double offsetY, out double offsetZ)
    {
        float x = modelPoint.X / ModelUnitsPerBlock;
        float y = modelPoint.Y / ModelUnitsPerBlock;
        float z = modelPoint.Z / ModelUnitsPerBlock;
        offsetX = matrix[0] * x + matrix[4] * y + matrix[8] * z + matrix[12];
        offsetY = matrix[1] * x + matrix[5] * y + matrix[9] * z + matrix[13];
        offsetZ = matrix[2] * x + matrix[6] * y + matrix[10] * z + matrix[14];
        return double.IsFinite(offsetX) && double.IsFinite(offsetY) && double.IsFinite(offsetZ);
    }

    // The server never updates a player's BodyYaw; the client reports it, and reports 0 until it has one.
    public static float CarrierBodyYaw(bool isPlayer, float reportedBodyYaw, float lookYaw) =>
        isPlayer && reportedBodyYaw != 0 ? reportedBodyYaw : lookYaw;

    public static FastVec3d ReleaseVelocity(double carrierMotionX, double carrierMotionY, double carrierMotionZ)
    {
        if (!double.IsFinite(carrierMotionX) || !double.IsFinite(carrierMotionY) || !double.IsFinite(carrierMotionZ))
        {
            return new FastVec3d(0, ReleaseRiseSpeed, 0);
        }

        const double motionToReleaseSpeed = EngineMotionTicksPerSecond * CarrierVelocityShare;
        return new FastVec3d(carrierMotionX * motionToReleaseSpeed,
            carrierMotionY * motionToReleaseSpeed + ReleaseRiseSpeed,
            carrierMotionZ * motionToReleaseSpeed);
    }

    // The engine marks an unset translation or rotation with a sentinel and zeroes it only on the client.
    private static FastVec3f SetOrZero(FastVec3f value) =>
        value.Equals(ModelTransformNoDefaults.defaultTf) ? default : value;
}
