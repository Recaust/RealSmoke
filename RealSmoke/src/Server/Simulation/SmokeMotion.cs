using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeMotion
{
    private const float SmokeDragCoefficient = 0.2f;
    private const float BuoyancyAccelerationScale = 0.005f;
    // The engine's wind is a strength from 0 to about 1; full strength moves air at the speed the
    // smoke used to reach when wind pushed it as a force.
    public const double AirSpeedPerWindStrength = 1.6;
    // A full neighboring parcel (64) pushes at about 0.25 blocks/s².
    private const double DensityPushPerAmount = 0.004;
    private const float FullCellAmount = 1 / SmokeParcelLimits.VolumePerAmount;
    // Smoke with no way out is damped toward rest where the density push holds it.
    private const double SettlingDampingPerSecond = 2;
    // Random impulses reach ±0.1 per axis at a 100 ms step, so smoke keeps milling instead of freezing.
    private const double RandomWalkScale = 2;
    private const float NeutralBuoyancy = 3f;

    // Drag acts on the parcel's speed through the air, so smoke the wind carries is not braked by
    // that sideways travel and rises as freely as smoke in still air.
    public static void ApplyForces(
        float deltaTime,
        float environmentTemperature,
        float amount,
        float energy,
        double windX,
        double windZ,
        double randomX,
        double randomY,
        double randomZ,
        bool isSettling,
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
        double airX = FiniteComponent(windX) * AirSpeedPerWindStrength;
        double airZ = FiniteComponent(windZ) * AirSpeedPerWindStrength;
        double throughAirX = x - airX, throughAirZ = z - airZ;
        GasUtils.ApplyDrag(ref throughAirX, ref y, ref throughAirZ, SmokeDragCoefficient, safeDeltaTime);
        x = throughAirX + airX;
        z = throughAirZ + airZ;
        if (isSettling)
        {
            double keptShare = Math.Max(0, 1 - SettlingDampingPerSecond * safeDeltaTime);
            x *= keptShare;
            y *= keptShare;
            z *= keptShare;
        }

        velocityX = x;
        velocityY = y;
        velocityZ = z;
    }

    public static int BuoyancySign(float buoyancy)
    {
        return float.IsFinite(buoyancy) && Math.Abs(buoyancy) >= NeutralBuoyancy ? Math.Sign(buoyancy) : 0;
    }

    // A wall pushes back as if it held as much smoke as the parcel's own cell, or the one-sided push
    // from open neighbors drives smoke into walls and corners. A ceiling or floor pushes back only with
    // the smoke its ceiling layer cannot hold, since the layer never rests outside its own cell; below
    // that, buoyancy and the layer decide how far smoke sits from it.
    public static void ApplyDensityPush(float deltaTime, ReadOnlySpan<float> neighborAmountsByFace, int openFaceBits,
        float ownCellAmount, ref double velocityX, ref double velocityY, ref double velocityZ)
    {
        float safeDeltaTime = SafeDeltaTime(deltaTime);
        float overflowAmount = Math.Max(0, ownCellAmount - FullCellAmount);
        for (int face = 0; face < SmokeCellFaces.FaceCount && face < neighborAmountsByFace.Length; face++)
        {
            Vec3i towardNeighbor = BlockFacing.ALLFACES[face].Normali;
            bool isOpen = (openFaceBits & (1 << face)) != 0;
            float pushingAmount = isOpen ? neighborAmountsByFace[face]
                : towardNeighbor.Y != 0 ? overflowAmount
                : ownCellAmount;
            if (!float.IsFinite(pushingAmount)) continue;

            double push = -pushingAmount * DensityPushPerAmount * safeDeltaTime;
            velocityX = FiniteComponent(velocityX) + towardNeighbor.X * push;
            velocityY = FiniteComponent(velocityY) + towardNeighbor.Y * push;
            velocityZ = FiniteComponent(velocityZ) + towardNeighbor.Z * push;
        }
    }

    private static float SafeDeltaTime(float deltaTime)
    {
        return float.IsFinite(deltaTime) && deltaTime > 0 ? deltaTime : 0;
    }

    private static double RandomDisplacement(double randomValue, float deltaTime)
    {
        return double.IsFinite(randomValue) ? (randomValue - 0.5) * deltaTime * RandomWalkScale : 0;
    }

    private static double FiniteComponent(double value)
    {
        return double.IsFinite(value) ? value : 0;
    }
}
