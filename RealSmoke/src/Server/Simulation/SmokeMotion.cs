using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeMotion
{
    private const float SmokeDragCoefficient = 0.2f;
    private const float BuoyancyAccelerationScale = 0.005f;
    private const float WindImpulseScale = 0.5f;
    // A full neighboring parcel (64) pushes at about 0.25 blocks/s², the strongest the pairwise
    // repulsion it replaced would apply.
    private const double DensityPushPerAmount = 0.004;
    // About half a degree from ambient, so smoke that has cooled to the air around it stops
    // alternating between the rising and the sinking flow search.
    private const float NeutralBuoyancy = 0.4f;

    public static void ApplyNonWindForces(
        float deltaTime,
        float environmentTemperature,
        float amount,
        float energy,
        double randomX,
        double randomY,
        double randomZ,
        ref double velocityX,
        ref double velocityY,
        ref double velocityZ)
    {
        double x = FiniteComponent(velocityX);
        double y = FiniteComponent(velocityY);
        double z = FiniteComponent(velocityZ);
        float safeDeltaTime = SafeDeltaTime(deltaTime);
        float buoyancy = SmokeThermodynamics.Buoyancy(amount, energy, environmentTemperature);

        y += buoyancy * BuoyancyAccelerationScale * safeDeltaTime;
        x += RandomDisplacement(randomX, safeDeltaTime);
        y += RandomDisplacement(randomY, safeDeltaTime);
        z += RandomDisplacement(randomZ, safeDeltaTime);
        GasUtils.ApplyDrag(ref x, ref y, ref z, SmokeDragCoefficient, safeDeltaTime);

        velocityX = x;
        velocityY = y;
        velocityZ = z;
    }

    public static int BuoyancySign(float buoyancy)
    {
        return float.IsFinite(buoyancy) && Math.Abs(buoyancy) >= NeutralBuoyancy ? Math.Sign(buoyancy) : 0;
    }

    public static void ApplyDensityPush(float deltaTime, ReadOnlySpan<float> neighborAmountsByFace, int openFaceBits,
        ref double velocityX, ref double velocityY, ref double velocityZ)
    {
        float safeDeltaTime = SafeDeltaTime(deltaTime);
        for (int face = 0; face < SmokeCellFaces.FaceCount && face < neighborAmountsByFace.Length; face++)
        {
            float neighborAmount = neighborAmountsByFace[face];
            if ((openFaceBits & (1 << face)) == 0 || !float.IsFinite(neighborAmount)) continue;

            Vec3i towardNeighbor = BlockFacing.ALLFACES[face].Normali;
            double push = -neighborAmount * DensityPushPerAmount * safeDeltaTime;
            velocityX = FiniteComponent(velocityX) + towardNeighbor.X * push;
            velocityY = FiniteComponent(velocityY) + towardNeighbor.Y * push;
            velocityZ = FiniteComponent(velocityZ) + towardNeighbor.Z * push;
        }
    }

    public static void ApplyWind(float deltaTime, double windX, double windZ, ref double velocityX, ref double velocityZ)
    {
        float safeDeltaTime = SafeDeltaTime(deltaTime);
        velocityX = FiniteComponent(velocityX) + FiniteComponent(windX) * safeDeltaTime * WindImpulseScale;
        velocityZ = FiniteComponent(velocityZ) + FiniteComponent(windZ) * safeDeltaTime * WindImpulseScale;
    }

    private static float SafeDeltaTime(float deltaTime)
    {
        return float.IsFinite(deltaTime) && deltaTime > 0 ? deltaTime : 0;
    }

    private static double RandomDisplacement(double randomValue, float deltaTime)
    {
        return double.IsFinite(randomValue) ? (randomValue - 0.5) * deltaTime : 0;
    }

    private static double FiniteComponent(double value)
    {
        return double.IsFinite(value) ? value : 0;
    }
}
