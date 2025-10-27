using System;
using System.Collections.Generic;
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
    
    private static readonly NatFloat pilotSize = NatFloat.createUniform(0.01f, 0f);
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
            Bounciness = 0.1f,
            Quantity = ONE,
            LifeLength = pilotLifeLength,
            Velocity = ZEROES,
            PosOffset = [
                NatFloat.createUniform(-Math.Sign(motion.X) * 0.15f, 0f),
                NatFloat.createUniform(-Math.Sign(motion.Y) * 0.1f - 0.15f, 0f),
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
    private static readonly NatFloat unburntSaturation = NatFloat.createUniform(24, 8);
    private static readonly NatFloat unburntBrightness = NatFloat.createUniform(95, 95 / 6f);
    
    private static readonly NatFloat steamBrightness = NatFloat.createUniform(145, 145 / 8f);
    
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
        int quantity = RealSmokeConfig.Instance.ClientSmokeThickness; 
        float yVelocity = (float) motion.Y * 0.5f;
        yVelocity += Math.Abs(yVelocity) > 0.1 ? Math.Sign(buoyancy) * 0.2f : 0;
        yVelocity = GameMath.Clamp(yVelocity, -0.7f, 0.7f);
        float xVelocity = (float) GameMath.Clamp(motion.X, -0.3, 0.3);
        float zVelocity = (float) GameMath.Clamp(motion.Z, -0.3, 0.3);
        
        float steamSize = 0.2f + sizeModifier;
        float steamSizeEvolveModifier = 0.1f + sizeModifier + 2.5f * sizeEvolveModifier;
        float steamAlpha = NearestFive(GameMath.Clamp(60 + (250 - temperature) / 2.6f, 60, 125));
        float steamQuantity = NearestQuarter(moistureContent * quantity * GameMath.Clamp(life / 8, 0.5f, 1));
        
        float carbonSize = 0.5f + 2.5f * sizeModifier + sizeEvolveModifier;
        float carbonBrightness = NearestFive(100 / GameMath.Clamp(4 * carbonContent, 1, 4));
        float carbonAlpha = 190 * carbonContent * GameMath.Clamp(life / 2, 0.6f,  1);
        float carbonQuantity = NearestQuarter(carbonContent * quantity);
        
        float unburntSize = 0.1f + sizeModifier;
        float unburntSizeEvolveModifier = 0.1f + sizeModifier + 2f * sizeEvolveModifier;
        float unburntAlpha = NearestFive(120 * GameMath.Clamp(life * 0.2f, 0.4f, 1));
        float unburntQuantity = NearestQuarter(unburntContent * quantity * GameMath.Clamp(life / 10, 0.5f, 1));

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
                    NF.U(steamAlpha, steamAlpha / 6)
                ],
                Size = NatFloat.createUniform(steamSize, steamSize / 4),
                GravityEffect = NatFloat.createUniform(-buoyancy / 7500, buoyancy / 18000),
                PosOffset = ZEROES,
                Velocity = [
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.1f + sizeModifier * 0.3f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, 0.05f + sizeModifier * 0.3f + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.25f, 0.25f)),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.1f + sizeModifier * 0.3f + zVelocity / 4)
                ],
                Quantity = NF.U(steamQuantity, steamQuantity / 4),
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
                    NF.U(carbonBrightness, carbonBrightness / 6),
                    ONE
                ],
                Size = NatFloat.createUniform(carbonSize, 0),
                GravityEffect = NatFloat.createUniform(-buoyancy / 7500 + 0.015f, buoyancy / 18000),
                PosOffset = ZEROES,
                Velocity = 
                [
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.1f + sizeModifier * 0.3f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, 0.05f + sizeModifier * 0.3f + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.25f, 0.25f)),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.1f + sizeModifier * 0.3f + zVelocity / 4)
                ],
                Quantity = NF.U(carbonQuantity, carbonQuantity / 4),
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
                    NF.U(unburntAlpha, unburntAlpha / 6)
                ],
                Size = NatFloat.createUniform(unburntSize, unburntSize / 4),
                GravityEffect = NatFloat.createUniform(-buoyancy / 7500, buoyancy / 18000),
                Velocity = 
                [
                    NatFloat.createUniform(xVelocity + (float) wind.X, 0.1f + sizeModifier * 0.3f + xVelocity / 4),
                    NatFloat.createUniform(yVelocity, 0.05f + sizeModifier * 0.3f + yVelocity / 4 + GameMath.Clamp(buoyancy / 512, -0.25f, 0.25f)),
                    NatFloat.createUniform(zVelocity + (float) wind.Z, 0.1f + sizeModifier * 0.3f + zVelocity / 4)
                ],
                Quantity = NF.U(unburntQuantity, unburntQuantity / 4),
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

    private static readonly NatFloat emberGreenness = NatFloat.createUniform(255, 80);
    private static readonly NatFloat emberBlueness = NatFloat.createUniform(255, 50);
    private static readonly NatFloat emberOpacity = NatFloat.createUniform(255, 0);
    private static readonly NatFloat emberSize = NatFloat.createUniform(0.22f, 0.1f);
    private static readonly NatFloat emberGravity = NatFloat.createUniform(0f, 0.35f);
    private static readonly EvolvingNatFloat emberOpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -255f);
    private static readonly EvolvingNatFloat emberSizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -0.5f);
    private static readonly NatFloat[] emberPosOffset = [
        NatFloat.createUniform(0, 0.25f),
        NatFloat.createUniform(0, 0.25f),
        NatFloat.createUniform(0, 0.25f)
    ];
    private static readonly NatFloat emberSecondarySpawnInterval = NatFloat.createUniform(0.2f, 0.1f);
    private static readonly NatFloat emberLifeLength = NatFloat.createUniform(0.2f, 0.2f);
    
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
                HsvaColor = 
                [
                    emberRedness,
                    emberGreenness,
                    emberBlueness,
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
                TerrainCollision = false,
                WindAffectednes = 0,
                LifeLength = emberLifeLength
            }
        };
    }
    private static int NearestFive(float n)
    {
        return (int) (Math.Round(n * 5f) / 5);
    }

    private static float NearestQuarter(double n)
    {
        return (float) Math.Round(n * 4f) / 4f;
    }
}


public static class NF
{
    private static readonly Dictionary<(float, float), NatFloat> cache = new();

    public static NatFloat U(float avg, float var)
    {
        if ( ! cache.TryGetValue((avg, var), out var nf))
        {
            cache[(avg, var)] = nf = NatFloat.createUniform(avg, var);
        }

        return nf;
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
