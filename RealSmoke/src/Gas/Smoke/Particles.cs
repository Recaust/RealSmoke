using System;
using System.Reflection;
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
                NatFloat.createUniform(-Math.Sign(motion.X) * 0.15f, 0f),
                NatFloat.createUniform(-Math.Sign(motion.Y) * 0.1f - 0.15f, 0f),
                NatFloat.createUniform(-Math.Sign(motion.Z) * 0.15f, 0f)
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
        yVelocity = GameMath.Clamp(yVelocity, -0.7f, 0.7f);
        float xVelocity = (float) GameMath.Clamp(motion.X, -0.3, 0.3);
        float zVelocity = (float) GameMath.Clamp(motion.Z, -0.3, 0.3);
        
        float steamSize = 0.2f + sizeModifier;
        float steamSizeEvolveModifier = 0.5f * sizeModifier + 1.5f * sizeEvolveModifier;
        float steamBrightness = 145;
        float steamAlpha = GameMath.Clamp(60 + (250 - temperature) / 2.6f, 60, 125);
        float steamQuantity = moistureContent * 8 * GameMath.Clamp(life / 8, 0.5f, 1);
        
        float carbonSize = 0.4f + 4 * sizeModifier + sizeEvolveModifier;
        float carbonBrightness = (100 / GameMath.Clamp(4 * carbonContent, 1, 4));
        float carbonAlpha = 190 * carbonContent * GameMath.Clamp(life / 2, 0.6f,  1);
        float carbonQuantity = carbonContent * 8;
        
        float unburntSize = 0.1f + sizeModifier;
        float unburntSizeEvolveModifier = 0.5f * sizeModifier + 1.1f * sizeEvolveModifier;
        float unburntBrightness = 110;
        float unburntAlpha = 105 * GameMath.Clamp(life * 0.2f, 0.4f, 1);
        float unburntQuantity = unburntContent * 8 * GameMath.Clamp(life / 10, 0.5f, 1);

        EvolvingNatFloat evolvingSteamAlpha = CustomEvolvingNatFloat.CreateSinusoidal(steamAlpha, 1);
        EvolvingNatFloat evolvingUnburntAlpha = CustomEvolvingNatFloat.CreateSinusoidal(unburntAlpha, 1);
        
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
                PosOffset = ZEROES,
                Velocity = new NatFloat[3]
                {
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.1f + sizeModifier * 0.5f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, 0.05f + sizeModifier * 0.5f + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.25f, 0.25f)),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.1f + sizeModifier * 0.5f + zVelocity / 4)
                },
                Quantity = NatFloat.createUniform(steamQuantity, steamQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, steamSizeEvolveModifier + sizeEvolveModifier),
                OpacityEvolve = evolvingSteamAlpha,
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
                PosOffset = ZEROES,
                Velocity = new NatFloat[3]
                {
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.1f + sizeModifier * 0.5f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, 0.05f + sizeModifier * 0.5f + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.25f, 0.25f)),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.1f + sizeModifier * 0.5f + zVelocity / 4)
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
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.1f + sizeModifier * 0.5f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, 0.05f + sizeModifier * 0.5f + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.25f, 0.25f)),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.1f + sizeModifier * 0.5f + zVelocity / 4)
                },
                Quantity = NatFloat.createUniform(unburntQuantity, unburntQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, unburntSizeEvolveModifier + sizeEvolveModifier),
                OpacityEvolve = evolvingUnburntAlpha,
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

public static class CustomEvolvingNatFloat
{
    // Pick an unused slot in the transfuncs array. Original goes 0..11 but has 20 slots
    private static readonly int CUSTOM_INDEX = 18;
    private static bool registered = false;

    public static EvolvingNatFloat Create(System.Func<float, float, float, float> transform, float factor, float? maxValue = null)
    {
        Register(transform);

        var enf = new EvolvingNatFloat((EnumTransformFunction)CUSTOM_INDEX, factor);

        if (maxValue.HasValue)
        {
            var method = typeof(EvolvingNatFloat).GetMethod("setMax", BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(enf, new object[] { maxValue });
        }

        return enf;
    }

    private static void Register(System.Func<float, float, float, float> transform)
    {
        if (registered) return;

        var field = typeof(EvolvingNatFloat).GetField("transfuncs", BindingFlags.NonPublic | BindingFlags.Static);
        var arr = (Delegate[])field.GetValue(null);

        // Register the transform function
        arr[CUSTOM_INDEX] = (TransformFunction)((first, factor, seq) =>
        {
            float val = transform(first, factor, seq);
            return val;
        });

        registered = true;
    }

    // sinusoidal 0 -> max -> 0
    public static EvolvingNatFloat CreateSinusoidal(float maximumValue, float frequency = 1f)
    {
        return Create(
            (first, factor, seq) =>
            {
                double progress = seq * frequency;
                double wave = Math.Sin(Math.PI * progress);
                if (wave < 0) wave = 0;
                return (float)(wave * maximumValue);
            },
            factor: frequency,
            maxValue: maximumValue
        );
    }
}
