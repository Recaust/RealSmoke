namespace RealSmoke;

// The soft-particle fade in particlessphere.fsh turns a depth sample back into a distance in blocks,
// which only works if the shader's zNear and zFar match the ones the projection was built with.
// The engine keeps its own copies private and the player can retune the far plane at runtime, so
// they are read back out of the projection matrix the renderer is already holding.
public static class SphereParticleDepth
{
    public const float FallbackNearPlane = 0.3f;
    public const float FallbackFarPlane = 1500f;

    private const int DepthScaleIndex = 10;
    private const int DepthOffsetIndex = 14;
    private const int PerspectiveMatrixLength = 16;

    public static float NearPlane(float[] projectionMatrix)
    {
        return PlaneAt(projectionMatrix, -1f, FallbackNearPlane);
    }

    public static float FarPlane(float[] projectionMatrix)
    {
        return PlaneAt(projectionMatrix, 1f, FallbackFarPlane);
    }

    private static float PlaneAt(float[] projectionMatrix, float scaleShift, float fallback)
    {
        if (projectionMatrix == null || projectionMatrix.Length < PerspectiveMatrixLength) return fallback;

        float depthScale = projectionMatrix[DepthScaleIndex];
        float depthOffset = projectionMatrix[DepthOffsetIndex];
        float denominator = depthScale + scaleShift;

        if (denominator == 0f) return fallback;

        float plane = depthOffset / denominator;
        return float.IsFinite(plane) && plane > 0f ? plane : fallback;
    }
}
