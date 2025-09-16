using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class Particles
{
    private static NatFloat ZERO = NatFloat.createUniform(0f, 0f);
    
    private static NatFloat[] ZEROES = new NatFloat[3]
    {
        ZERO,
        ZERO,
        ZERO
    };
    
    private static NatFloat[] DummyParticleHSVA = new NatFloat[4]
    {
        ZERO,
        ZERO,
        ZERO,
        NatFloat.createUniform(1, 0)
    };

    private static NatFloat[] EmberPosOffset = new NatFloat[3]
    {
        NatFloat.createUniform(0, 0.25f),
        NatFloat.createUniform(0, 0.25f),
        NatFloat.createUniform(0, 0.25f)
    };

    public static AdvancedParticleProperties CreatePilotParticles(
        Vec3d motion,
        AdvancedParticleProperties[] smokeParticles,
        int particleCount
        )
    {
        return new AdvancedParticleProperties()
        {
            HsvaColor = DummyParticleHSVA,
            Size = NatFloat.createUniform(0.01f, 0),
            DieInLiquid = true,
            Bounciness = 0.1f,
            Quantity = NatFloat.createUniform(1, 0),
            LifeLength = NatFloat.createUniform(0.4f, 0),
            Velocity = ZEROES,
            PosOffset = new NatFloat[3]
            {
                NatFloat.createUniform(-Math.Sign(motion.X) * 0.1f, 0f),
                NatFloat.createUniform(-Math.Sign(motion.Y) * 0.1f, 0f),
                NatFloat.createUniform(-Math.Sign(motion.Z) * 0.1f, 0f)
            },
            GravityEffect = ZERO,
            ParticleModel = EnumParticleModel.Quad,
            WindAffectednes = 0,
            TerrainCollision = true,
            SecondarySpawnInterval = NatFloat.createUniform(0.4f / particleCount, 0f),

            SecondaryParticles = smokeParticles
        };
    }

    public static AdvancedParticleProperties[] CreateSmokeParticles(
        float moistureContent,
        float carbonContent,
        float unburntContent,
        Vec3d motion,
        float sizeModifier,
        float sizeEvolveModifier,
        float life,
        float temperature,
        Vec3d wind,
        float buoyancy,
        AdvancedParticleProperties[] emberParticles)
    {
        float yVelocity = (float)motion.Y * 0.5f;
        yVelocity += Math.Abs(yVelocity) > 0.1 ? Math.Sign(buoyancy) * 0.2f : 0;
        float xVelocity = (float) GameMath.Clamp(motion.X, -0.4, 0.4);
        float zVelocity = (float) GameMath.Clamp(motion.Z, -0.4, 0.4);
        
        float steamSize = sizeModifier;
        float steamSizeEvolveModifier = 1f + (2f * sizeModifier);
        float steamBrightness = 145;
        float steamAlpha = GameMath.Clamp(60 + (250 - temperature) / 2.6f, 60, 130);
        float steamQuantity = moistureContent * 12 * GameMath.Clamp(life / 8, 0.5f, 1);
        
        float carbonSize = carbonContent * 0.2f + 2 * sizeModifier + 2 * sizeEvolveModifier;
        float carbonBrightness = (100 / GameMath.Clamp(3 * carbonContent, 1, 3));
        float carbonAlpha = 180 * carbonContent * GameMath.Clamp(life / 2, 0.6f,  1);
        float carbonQuantity = carbonContent * 12;
        
        float unburntSize = sizeModifier;
        float unburntSizeEvolveModifier = 1f + (1.5f * sizeModifier);
        float unburntBrightness = 115;
        float unburntAlpha = 105 * GameMath.Clamp(life * 0.2f, 0.4f, 1);
        float unburntQuantity = unburntContent * 12 * GameMath.Clamp(life / 10, 0.5f, 1);
        
        return new AdvancedParticleProperties[3]
        {
            // steam particles
            new AdvancedParticleProperties
            {
                HsvaColor = new NatFloat[4]
                {
                    ZERO,
                    ZERO,
                    NatFloat.createUniform(steamBrightness, steamBrightness / 8),
                    NatFloat.createUniform(steamAlpha, steamAlpha / 8)
                },
                Size = NatFloat.createUniform(steamSize, steamSize / 4),
                GravityEffect = NatFloat.createUniform(-buoyancy / 12000, buoyancy / 18000),
                Velocity = new NatFloat[3]
                {
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.25f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, yVelocity * 0.3f + buoyancy / 200 / 2),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.25f + zVelocity / 4)
                },  
                PosOffset = new NatFloat[3]
                {
                    NatFloat.createUniform(0f, 0.05f + sizeEvolveModifier / 1.5f),
                    NatFloat.createUniform(0f, 0.05f + sizeEvolveModifier / 1.5f),
                    NatFloat.createUniform(0f, 0.05f + sizeEvolveModifier / 1.5f)
                },
                Quantity = NatFloat.createUniform(steamQuantity, steamQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, steamSizeEvolveModifier + sizeEvolveModifier),
                // opacity must be decreased more rapidly than sqrt because particles blink when alpha is near zero
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, (int) -(MathF.Sqrt(steamAlpha * 1.4f))),
                DieInLiquid = true,
                Bounciness = 0.2f,
                ParticleModel = EnumParticleModel.Quad,
                SecondarySpawnInterval = NatFloat.createUniform(0.5f, 0f),
                LifeLength = NatFloat.createUniform(1.1f, 0.3f),
                TerrainCollision = true,
                VertexFlags = 0,
                WindAffectednes = 0
            },
            // carbon particles
            new AdvancedParticleProperties
            {
                HsvaColor = new NatFloat[4]
                {
                    ZERO,
                    ZERO,
                    NatFloat.createUniform(carbonBrightness, carbonBrightness / 6),
                    NatFloat.createUniform(1, 0f)
                },
                Size = NatFloat.createUniform(carbonSize, carbonSize / 4),
                GravityEffect = NatFloat.createUniform(-buoyancy / 12000 + 0.01f, buoyancy / 18000),
                Velocity = new NatFloat[3]
                {
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.25f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, yVelocity * 0.3f + buoyancy / 200 / 2),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.25f + zVelocity / 4)
                },  
                PosOffset = new NatFloat[3]
                {
                    NatFloat.createUniform(0f, sizeEvolveModifier / 2),
                    NatFloat.createUniform(0f, sizeEvolveModifier / 2),
                    NatFloat.createUniform(0f, sizeEvolveModifier / 2)
                },
                Quantity = NatFloat.createUniform(carbonQuantity, carbonQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -MathF.Sqrt(carbonSize)),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.ROOT, (int) carbonAlpha * carbonAlpha),
                DieInLiquid = true,
                Bounciness = 0.35f,
                ParticleModel = EnumParticleModel.Quad,
                SecondarySpawnInterval = NatFloat.createUniform(0.5f, 0f),
                LifeLength = NatFloat.createUniform(1f, 0.2f),
                TerrainCollision = true,
                VertexFlags = 0,
                WindAffectednes = 0,

                SecondaryParticles = emberParticles
            },
            // unburnt particles
            new AdvancedParticleProperties
            {
                HsvaColor = new NatFloat[4]
                {
                    ZERO,
                    ZERO,
                    NatFloat.createUniform(unburntBrightness, unburntBrightness / 6),
                    NatFloat.createUniform(unburntAlpha, unburntAlpha / 6)
                },
                Size = NatFloat.createUniform(unburntSize, unburntSize / 4),
                GravityEffect = NatFloat.createUniform(-buoyancy / 12000, buoyancy / 18000),
                Velocity = new NatFloat[3]
                {
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.25f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, yVelocity * 0.3f + buoyancy / 200 / 2),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.25f + zVelocity / 4)
                },  
                PosOffset = new NatFloat[3]
                {
                    NatFloat.createUniform(0f, 0.05f + sizeEvolveModifier / 1.5f),
                    NatFloat.createUniform(0f, 0.05f + sizeEvolveModifier / 1.5f),
                    NatFloat.createUniform(0f, 0.05f + sizeEvolveModifier / 1.5f)
                },
                Quantity = NatFloat.createUniform(unburntQuantity, unburntQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, unburntSizeEvolveModifier + sizeEvolveModifier),
                // opacity must be decreased more rapidly than sqrt because particles blink when alpha is near zero
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, (int) -(MathF.Sqrt(unburntAlpha * 1.4f))),
                DieInLiquid = true,
                Bounciness = 0.2f,
                ParticleModel = EnumParticleModel.Quad,
                SecondarySpawnInterval = NatFloat.createUniform(0.5f, 0f),
                LifeLength = NatFloat.createUniform(1f, 0.2f),
                TerrainCollision = true,
                VertexFlags = 0,
                WindAffectednes = 0
            }
        };
    }

    public static AdvancedParticleProperties[] CreateEmberParticles(
        Vec3d motion,
        float buoyancy,
        NatFloat emberRedness,
        NatFloat emberQuantity)
    {
        return new AdvancedParticleProperties[1]
        {
            new AdvancedParticleProperties
            {
                HsvaColor = new NatFloat[4]
                {
                    emberRedness,
                    NatFloat.createUniform(255, 80),
                    NatFloat.createUniform(255, 50),
                    NatFloat.createUniform(255, 0)
                },
                Size = NatFloat.createUniform(0.22f, 0.1f),
                GravityEffect = NatFloat.createUniform(0f, 0.35f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -255f),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -0.5f),
                Quantity = emberQuantity,
                DieInLiquid = true,
                SecondarySpawnInterval = NatFloat.createUniform(0.2f, 0.1f),
                Velocity = new NatFloat[3]
                {
                    NatFloat.createUniform((float)GameMath.Clamp(motion.X * 1.5f, -2, 2), 0.5f),
                    NatFloat.createUniform(buoyancy / 80, buoyancy / 80 / 2),
                    NatFloat.createUniform((float)GameMath.Clamp(motion.Z * 1.5f, -2, 2), 0.5f)
                },
                PosOffset = EmberPosOffset,
                ParticleModel = EnumParticleModel.Cube,
                VertexFlags = 255,
                TerrainCollision = false,
                WindAffectednes = 0,
                LifeLength = NatFloat.createUniform(0.2f, 0.2f)
            }
        };
    }
}