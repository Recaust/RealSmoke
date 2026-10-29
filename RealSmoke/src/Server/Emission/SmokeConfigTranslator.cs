using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace RealSmoke;

public static class ConfigCache<TCompiledConfig> where TCompiledConfig : class
{
    private static readonly Dictionary<string, TCompiledConfig> compiledByBlockCode = new();

    public static TCompiledConfig GetOrCreate(string configKey, Func<TCompiledConfig> compile)
    {
        if (!compiledByBlockCode.TryGetValue(configKey, out TCompiledConfig config))
        {
            config = compile();
            compiledByBlockCode[configKey] = config;
        }

        return config;
    }
}

public class SmokeEmitterJsonConfig
{
    private const float VoxelsPerBlock = BlockVoxels.PerBlock;
    private const string AnyBlockCode = "*";

    public int SmokeProduction { get; }
    public string IsSmoking { get; }
    public int? ConstantTemperature { get; }
    public string TemperatureFunction { get; }
    public int VentAbove { get; }
    public bool MultiVent { get; }
    public bool CanVentSideways { get; }
    public bool CanVentFront { get; }
    public string ExtinguishFunction { get; }
    public bool VentAboveCover { get; }
    public string FacingVariant { get; }
    private readonly (string Pattern, Vec3f Voxel)[] emitFromByType;

    public SmokeEmitterJsonConfig(JsonObject properties)
    {
        SmokeProduction = properties["smokeProduction"].AsInt(0);
        IsSmoking = properties["isSmoking"].AsString(null);
        ConstantTemperature = properties["temperature"].Exists ? properties["temperature"].AsInt() : null;
        TemperatureFunction = properties["temperatureFunction"].AsString(null);
        ExtinguishFunction = properties["extinguishFunction"].AsString();
        VentAbove = properties["ventAbove"].AsInt(1);
        MultiVent = properties["multiVent"].AsBool(false);
        CanVentSideways = properties["canVentSideways"].AsBool(true);
        CanVentFront = properties["canVentFront"].AsBool(false);
        VentAboveCover = properties["ventAboveCover"].AsBool(false);
        FacingVariant = properties["facingVariant"].AsString(null);
        emitFromByType = ReadEmitPoints(properties);
    }

    public Vec3d EmitFromFor(string blockCodePath, string facing)
    {
        Vec3f voxel = BlockVariantPoints.FirstMatch(emitFromByType, blockCodePath, null);
        if (voxel == null) return null;

        (float x, float z) = BlockVariantPoints.RotateToFacing(voxel.X / VoxelsPerBlock, voxel.Z / VoxelsPerBlock, facing);
        return new Vec3d(x, voxel.Y / VoxelsPerBlock, z);
    }

    // Kept in the order the patch lists them, so a specific pattern written first wins; a plain emitFrom comes last.
    private static (string, Vec3f)[] ReadEmitPoints(JsonObject properties)
    {
        List<(string, Vec3f)> emitPoints = new List<(string, Vec3f)>();
        if (properties["emitFromByType"].Token is JObject patterns)
        {
            foreach (JProperty pattern in patterns.Properties()) emitPoints.Add((pattern.Name, ReadEmitPoint(pattern.Value)));
        }

        JToken emitFrom = properties["emitFrom"].Token;
        if (emitFrom != null) emitPoints.Add((AnyBlockCode, ReadEmitPoint(emitFrom)));
        return emitPoints.ToArray();
    }

    private static Vec3f ReadEmitPoint(JToken pointToken)
    {
        Vec3f voxel = new Vec3f();
        if (!CarriedSmokeConfig.TryReadPoint(pointToken, voxel))
        {
            throw new InvalidOperationException($"emitFrom needs finite voxel numbers for x, y and z, not {pointToken}");
        }
        return voxel;
    }
}

public class CompiledSmokeConfig
{
    public int SmokeProduction { get; init; }
    public int VentAbove { get; init; }
    public bool MultiVent { get; init; }
    public bool CanVentSideways { get; init; }
    public bool CanVentFront { get; init; }
    public bool VentAboveCover { get; init; }
    public Vec3d EmitFrom { get; init; }
    public System.Func<object, Func<bool>> IsSmokingFactory { get; init; }
    public System.Func<object, Func<int>> TemperatureFunctionFactory { get; init; }
    public System.Func<object, Action> ExtinguishActionFactory { get; init; }
}

public class SmokeEmitterConfigurator
{
    private const int MinimumSmokeTemperature = 150;
    private const float BlockToSmokeTemperatureRatio = 3;
    private const float CoolNowAmount = 1;
    private const bool KillFireConsumesFuel = false;

    private readonly SmokeEmitterJsonConfig _config;

    public SmokeEmitterConfigurator(SmokeEmitterJsonConfig config)
    {
        _config = config;
    }

    public static CompiledSmokeConfig Compile(SmokeEmitterJsonConfig jsonConfig, string blockCodePath, string facing)
    {
        SmokeEmitterConfigurator configurator = new SmokeEmitterConfigurator(jsonConfig);
        return new CompiledSmokeConfig
        {
            SmokeProduction = jsonConfig.SmokeProduction,
            VentAbove = jsonConfig.VentAbove,
            MultiVent = jsonConfig.MultiVent,
            CanVentSideways = jsonConfig.CanVentSideways,
            CanVentFront = jsonConfig.CanVentFront,
            VentAboveCover = jsonConfig.VentAboveCover,
            EmitFrom = jsonConfig.EmitFromFor(blockCodePath, facing),
            IsSmokingFactory = configurator.CreateIsSmokingFactory(),
            TemperatureFunctionFactory = configurator.CreateTemperatureFunctionFactory(),
            ExtinguishActionFactory = configurator.CreateExtinguishActionFactory()
        };
    }

    public static int SmokeTemperature(float blockTemperature)
    {
        if (!float.IsFinite(blockTemperature)) return MinimumSmokeTemperature;
        return (int)Math.Max(MinimumSmokeTemperature,
            (blockTemperature - MinimumSmokeTemperature) / BlockToSmokeTemperatureRatio);
    }

    public System.Func<object, Func<bool>> CreateIsSmokingFactory()
    {
        string attribute = _config.IsSmoking;
        return target => BlockStatePredicate.Create(target, attribute)
            ?? throw new InvalidOperationException(
                $"Cannot find isSmoking attribute '{attribute}' on {target.GetType().Name} or its behaviors");
    }

    public System.Func<object, Func<int>> CreateTemperatureFunctionFactory()
    {
        if (_config.ConstantTemperature.HasValue)
        {
            int temperature = SmokeTemperature(_config.ConstantTemperature.Value);
            return _ => () => temperature;
        }

        if (string.IsNullOrEmpty(_config.TemperatureFunction))
        {
            throw new InvalidOperationException("Either 'temperature' or 'temperatureFunction' must be specified in JSON");
        }

        string temperatureFunction = _config.TemperatureFunction;
        return targetObject =>
        {
            Func<float> floatGetter = ReflectionHelper.CreateGetter<float>(targetObject, temperatureFunction);
            if (floatGetter != null) return () => SmokeTemperature(floatGetter());

            Func<int> intGetter = ReflectionHelper.CreateGetter<int>(targetObject, temperatureFunction);
            if (intGetter != null) return () => SmokeTemperature(intGetter());

            throw new InvalidOperationException(
                $"Cannot find temperatureFunction '{temperatureFunction}' on {targetObject.GetType().Name}");
        };
    }

    public System.Func<object, Action> CreateExtinguishActionFactory()
    {
        if (string.IsNullOrEmpty(_config.ExtinguishFunction))
            return _ => null;

        return _config.ExtinguishFunction switch
        {
            "CoolNow" => CreateCoolNowActionFactory(),
            "KillFire" => CreateKillFireActionFactory(),
            _ => throw new InvalidOperationException($"Unknown extinguishFunction: {_config.ExtinguishFunction}")
        };
    }

    private static System.Func<object, Action> CreateCoolNowActionFactory()
    {
        return targetObject =>
        {
            MethodInfo method = ReflectionHelper.GetMethod(
                    targetObject,
                    "CoolNow",
                    new[] { typeof(float), typeof(OnStackToCool) })
                ?? throw new InvalidOperationException($"Cannot find CoolNow function on {targetObject.GetType().Name}");

            return () => method.Invoke(targetObject, new object[] {
                CoolNowAmount,
                (OnStackToCool)((slot, pos, targettemp, sizzle) => { })
            });
        };
    }

    private static System.Func<object, Action> CreateKillFireActionFactory()
    {
        return targetObject =>
        {
            MethodInfo method = ReflectionHelper.GetMethod(targetObject, "KillFire", new[] { typeof(bool) })
                ?? throw new InvalidOperationException($"Cannot find KillFire function on {targetObject.GetType().Name}");
            return () => method.Invoke(targetObject, new object[] { KillFireConsumesFuel });
        };
    }
}

public class GasPumpJsonConfig
{
    private const string InputLocationKey = "inputLocation";
    private const string BelowInputLocation = "below";

    public string InputLocation { get; }
    public string[] OutputLocations { get; }
    public int OutputDistanceFromInput { get; }
    public int AmountLimit { get; }
    public string IsWorking { get; }

    public GasPumpJsonConfig(JsonObject properties)
    {
        InputLocation = properties[InputLocationKey].AsString(BelowInputLocation);
        OutputLocations = properties["outputLocations"].AsArray()
            ?.Select(v => v.AsString())
            ?.ToArray() ?? new[] { "above" };
        OutputDistanceFromInput = properties["outputDistanceFromInput"].AsInt(1);
        AmountLimit = properties["amountLimit"].AsInt(64);
        IsWorking = properties["isWorking"].AsString("true");
    }

}

public class CompiledGasPumpConfig
{
    public string InputLocation { get; init; }
    public string[] OutputLocations { get; init; }
    public int OutputDistanceFromInput { get; init; }
    public int AmountLimit { get; init; }
    public System.Func<object, Func<bool>> IsWorkingFactory { get; init; }

    public static CompiledGasPumpConfig Compile(GasPumpJsonConfig jsonConfig)
    {
        return new CompiledGasPumpConfig
        {
            InputLocation = jsonConfig.InputLocation,
            OutputLocations = jsonConfig.OutputLocations,
            OutputDistanceFromInput = jsonConfig.OutputDistanceFromInput,
            AmountLimit = jsonConfig.AmountLimit,
            IsWorkingFactory = CreateIsWorkingFactory(jsonConfig.IsWorking)
        };
    }

    private static System.Func<object, Func<bool>> CreateIsWorkingFactory(string isWorking)
    {
        if (string.IsNullOrEmpty(isWorking) || isWorking.ToLower() == "true")
        {
            return _ => () => true;
        }

        if (isWorking.ToLower() == "false")
        {
            return _ => () => false;
        }

        return target => ReflectionHelper.CreateGetter<bool>(target, isWorking)
            ?? throw new InvalidOperationException(
                $"Cannot find isWorking attribute '{isWorking}' on {target.GetType().Name}");
    }
}
