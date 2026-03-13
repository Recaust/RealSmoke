using System;
using System.Reflection;
using RealSmoke.Config;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class Particles
{
    private static readonly NatFloat ZERO = NatFloat.createUniform(0f, 0f);
    private static readonly NatFloat ONE = NatFloat.createUniform(1f, 0f);
    
    private static readonly NatFloat[] ZEROES = [
        ZERO,
        ZERO,
        ZERO
    ];
    
    private static readonly NatFloat pilotSize = NatFloat.createUniform(0.05f, 0f);
    private static readonly NatFloat pilotLifeLength = NatFloat.createUniform(0.4f, 0f);
    
    public static AdvancedParticleProperties CreatePilotParticles(
        Vec3d motion,
        AdvancedParticleProperties[] smokeParticles,
        int particleCount
        )
    {
        return new AdvancedParticleProperties()
        {
            HsvaColor = [
                ZERO,
                ZERO,
                ZERO,
                ONE
            ],
            Size = pilotSize,
            DieInLiquid = true,
            Quantity = ONE,
            LifeLength = pilotLifeLength,
            Velocity = ZEROES,
            PosOffset = [
                NatFloat.createUniform(-Math.Sign(motion.X) * 0.15f, 0f),
                NatFloat.createUniform(-Math.Sign(motion.Y) * 0.1f - 0.3f, 0f),
                NatFloat.createUniform(-Math.Sign(motion.Z) * 0.15f, 0f)
            ],
            GravityEffect = ZERO,
            ParticleModel = EnumParticleModel.Quad,
            WindAffectednes = 0,
            TerrainCollision = true,
            SecondarySpawnInterval = NatFloat.createUniform(0.4f / (0.01f + particleCount), 0f),

            SecondaryParticles = smokeParticles
        };
    }

    private static readonly NatFloat smokeSecondarySpawnInterval = NatFloat.createUniform(0.5f, 0f);
    private static readonly NatFloat steamLifeLength = NatFloat.createUniform(1.1f, 0.3f);
    private static readonly NatFloat smokeLifeLength = NatFloat.createUniform(1f, 0.2f);
    
    private static readonly NatFloat unburntHue = NatFloat.createUniform(158, 4);
    private static readonly NatFloat unburntSaturation = NatFloat.createUniform(27, 8);
    private static readonly NatFloat unburntBrightness = NatFloat.createUniform(80, 80 / 6f);
    
    private static readonly NatFloat steamBrightness = NatFloat.createUniform(145, 145 / 8f);
    
    public static AdvancedParticleProperties[] CreateSmokeParticles(
        float moistureContent,
        float carbonContent,
        float unburntContent,
        Vec3d motion,
        float sizeModifier,
        float sizeEvolveModifier,
        bool isOutside,
        bool inSemiporousBlock,
        float temperature,
        float buoyancy,
        AdvancedParticleProperties[] emberParticles)
    {
        int quantity = RealSmokeClientConfig.Instance.ClientSmokeThickness;
        float velocityVarianceModifier = sizeModifier * 0.03f * quantity;
        float yVelocity = (float) motion.Y * 0.5f;
        yVelocity += Math.Abs(yVelocity) > 0.1 ? Math.Sign(buoyancy) * 0.2f : 0;
        yVelocity = GameMath.Clamp(yVelocity, -0.7f, 0.7f);
        float xVelocity;
        float zVelocity;
        if ( isOutside )
        {
            xVelocity = (float) GameMath.Clamp(motion.X, -0.5, 0.5);
            zVelocity = (float) GameMath.Clamp(motion.Z, -0.5, 0.5);
        }
        else
        {
            xVelocity = (float) GameMath.Clamp(motion.X, -0.25, 0.25);
            zVelocity = (float) GameMath.Clamp(motion.Z, -0.25, 0.25);
        }

        float carbonGravity = -buoyancy / 8000 + 0.01f;
        if (inSemiporousBlock)
        {
            carbonGravity = -buoyancy / 8000;
        }
        
        float steamSize = 0.2f + sizeModifier;
        float steamSizeEvolveModifier = 0.1f + sizeModifier + 2.5f * sizeEvolveModifier;
        float steamAlpha = GameMath.Clamp(60 + (250 - temperature) / 2.6f, 60, 135);
        float steamQuantity = moistureContent * quantity;
        
        float carbonSize = Math.Min(1.5f, 0.5f + 2.5f * sizeModifier + 0.5f * sizeEvolveModifier);
        float carbonBrightness = 100 / GameMath.Clamp(4 * carbonContent, 1, 4);
        float carbonAlpha = 190 * carbonContent;
        float carbonQuantity = carbonContent * (quantity / 1.5f);
        
        float unburntSize = 0.1f + sizeModifier;
        float unburntSizeEvolveModifier = 0.1f + sizeModifier + 2f * sizeEvolveModifier;
        float unburntAlpha = 145;
        float unburntQuantity = unburntContent * quantity;

        EvolvingNatFloat evolvingSteamAlpha = CustomEvolvingNatFloat.CreateSinusoidal(steamAlpha, 1);
        EvolvingNatFloat evolvingUnburntAlpha = CustomEvolvingNatFloat.CreateSinusoidal(unburntAlpha, 1);
        
        return new AdvancedParticleProperties[3]
        {
            // steam particles
            new AdvancedParticleProperties
            {
                HsvaColor = [
                    ZERO,
                    ZERO,
                    steamBrightness,
                    NatFloat.createUniform(steamAlpha, steamAlpha / 6)
                ],
                Size = NatFloat.createUniform(steamSize, steamSize / 4),
                GravityEffect = NatFloat.createUniform(-buoyancy / 8000, buoyancy / 16000),
                PosOffset = ZEROES,
                Velocity = [
                    NatFloat.createUniform(xVelocity, 0.1f + velocityVarianceModifier + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, velocityVarianceModifier + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.2f, 0.2f)),
                    NatFloat.createUniform(zVelocity, 0.1f + velocityVarianceModifier + zVelocity / 4)
                ],
                Quantity = NatFloat.createUniform(steamQuantity, steamQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, steamSizeEvolveModifier),
                OpacityEvolve = evolvingSteamAlpha,
                DieInLiquid = true,
                Bounciness = 0.2f,
                ParticleModel = EnumParticleModel.Quad,
                SecondarySpawnInterval = smokeSecondarySpawnInterval,
                LifeLength = steamLifeLength,
                TerrainCollision = true,
                VertexFlags = 0,
                WindAffectednes = 0
            },
            // carbon particles
            new AdvancedParticleProperties
            {
                HsvaColor =
                [
                    ZERO,
                    ZERO,
                    NatFloat.createUniform(carbonBrightness, carbonBrightness / 6),
                    ONE
                ],
                Size = NatFloat.createUniform(carbonSize, 0),
                GravityEffect = NatFloat.createUniform(carbonGravity, buoyancy / 16000),
                PosOffset = ZEROES,
                Velocity = 
                [
                    NatFloat.createUniform(xVelocity, 0.1f + velocityVarianceModifier + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, velocityVarianceModifier + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.2f, 0.2f)),
                    NatFloat.createUniform(zVelocity, 0.1f + velocityVarianceModifier + zVelocity / 4)
                ],
                Quantity = NatFloat.createUniform(carbonQuantity, carbonQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -MathF.Sqrt(carbonSize)),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.ROOT, (int) carbonAlpha * carbonAlpha),
                DieInLiquid = true,
                Bounciness = 0.35f,
                ParticleModel = EnumParticleModel.Quad,
                SecondarySpawnInterval = smokeSecondarySpawnInterval,
                LifeLength = smokeLifeLength,
                TerrainCollision = true,
                VertexFlags = 0,
                WindAffectednes = 0,

                SecondaryParticles = emberParticles
            },
            // unburnt particles
            new AdvancedParticleProperties
            {
                HsvaColor = 
                [
                    unburntHue,
                    unburntSaturation,
                    unburntBrightness,
                    NatFloat.createUniform(unburntAlpha, unburntAlpha / 6)
                ],
                Size = NatFloat.createUniform(unburntSize, unburntSize / 4),
                GravityEffect = NatFloat.createUniform(-buoyancy / 8000, buoyancy / 16000),
                Velocity = 
                [
                    NatFloat.createUniform(xVelocity, 0.1f + velocityVarianceModifier + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, velocityVarianceModifier + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.2f, 0.2f)),
                    NatFloat.createUniform(zVelocity, 0.1f + velocityVarianceModifier + zVelocity / 4)
                ],
                Quantity = NatFloat.createUniform(unburntQuantity, unburntQuantity / 4),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, unburntSizeEvolveModifier),
                OpacityEvolve = evolvingUnburntAlpha,
                DieInLiquid = true,
                Bounciness = 0.2f,
                ParticleModel = EnumParticleModel.Quad,
                SecondarySpawnInterval = smokeSecondarySpawnInterval,
                LifeLength = smokeLifeLength,
                TerrainCollision = true,
                VertexFlags = 0,
                WindAffectednes = 0
            }
        };
    }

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
    
    public static AdvancedParticleProperties[] CreateEmberParticles(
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
            if (method != null)
            {
                method.Invoke(enf, new object[] { maxValue });
            }
        }

        return enf;
    }

    private static void Register(System.Func<float, float, float, float> transform)
    {
        if (registered) return;

        var field = typeof(EvolvingNatFloat).GetField("transfuncs", BindingFlags.NonPublic | BindingFlags.Static);
        
        if (field == null)
        {
            throw new InvalidOperationException("Could not find 'transfuncs' field.");
        }
        
        var arr = field.GetValue(null) as Delegate[];
        
        if (arr == null)
        {
            throw new InvalidOperationException("'transfuncs' field is null or not a Delegate array.");
        }

        if (CUSTOM_INDEX >= arr.Length)
        {
            throw new InvalidOperationException($"CUSTOM_INDEX {CUSTOM_INDEX} is out of bounds for transfuncs array of length {arr.Length}.");
        }

        // Register the transform function
        arr[CUSTOM_INDEX] = (TransformFunction)((first, factor, seq) =>
        {
            return transform(first, factor, seq);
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
