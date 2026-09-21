using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class EmberParticles
{
    private static readonly NatFloat emberSaturation = NatFloat.createUniform(255, 80);
    private static readonly NatFloat emberBrightness = NatFloat.createUniform(255, 50);
    private static readonly NatFloat emberOpacity = NatFloat.createUniform(255, 0);
    private static readonly NatFloat emberSize = NatFloat.createUniform(0.2f, 0.12f);
    private static readonly NatFloat emberGravity = NatFloat.createUniform(0f, 0.35f);
    private static readonly EvolvingNatFloat emberOpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -255f);
    private static readonly EvolvingNatFloat emberSizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -0.5f);
    private static readonly NatFloat[] emberPosOffset = [
        NatFloat.createUniform(0, 0.125f),
        NatFloat.createUniform(0, 0.125f),
        NatFloat.createUniform(0, 0.125f)
    ];
    private static readonly NatFloat emberSecondarySpawnInterval = NatFloat.createUniform(0.2f, 0.1f);
    private static readonly NatFloat emberLifeLength = NatFloat.createUniform(0.2f, 0.2f);
    
    public static AdvancedParticleProperties[] Create(
        Vec3d motion,
        float buoyancy,
        NatFloat emberHue,
        NatFloat emberQuantity)
    {
        return new AdvancedParticleProperties[1]
        {
            new AdvancedParticleProperties
            {
                HsvaColor = 
                [
                    emberHue,
                    emberSaturation,
                    emberBrightness,
                    emberOpacity
                ],
                Size = emberSize,
                GravityEffect = emberGravity,
                OpacityEvolve = emberOpacityEvolve,
                SizeEvolve = emberSizeEvolve,
                Quantity = emberQuantity,
                DieInLiquid = true,
                SecondarySpawnInterval = emberSecondarySpawnInterval,
                Velocity = 
                [
                    NatFloat.createUniform((float)GameMath.Clamp(motion.X * 1.5f, -2, 2), 0.5f),
                    NatFloat.createUniform(buoyancy / 80, buoyancy / 80 / 2),
                    NatFloat.createUniform((float)GameMath.Clamp(motion.Z * 1.5f, -2, 2), 0.5f)
                ],
                PosOffset = emberPosOffset,
                ParticleModel = EnumParticleModel.Cube,
                VertexFlags = 255,
                TerrainCollision = true,
                WindAffectednes = 0,
                LifeLength = emberLifeLength
            }
        };
    }
}
