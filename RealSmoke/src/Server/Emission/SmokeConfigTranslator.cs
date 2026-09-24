using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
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
    public int SmokeProduction { get; }
    public string IsSmoking { get; }
    public int? ConstantTemperature { get; }
    public string TemperatureFunction { get; }
    public int VentAbove { get; }
    public bool MultiVent { get; }
    public bool CanVentSideways { get; }
    public bool CanVentFront { get; }
    public string ExtinguishFunction { get; }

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
    }
}

public class CompiledSmokeConfig
{
    public int SmokeProduction { get; init; }
    public int VentAbove { get; init; }
    public bool MultiVent { get; init; }
    public bool CanVentSideways { get; init; }
    public bool CanVentFront { get; init; }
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

    private readonly BlockEntity _blockEntity;
    private readonly SmokeEmitterJsonConfig _config;

    public SmokeEmitterConfigurator(BlockEntity blockEntity, SmokeEmitterJsonConfig config)
    {
        _blockEntity = blockEntity;
        _config = config;
    }

    public static CompiledSmokeConfig Compile(SmokeEmitterJsonConfig jsonConfig, BlockEntity blockEntity)
    {
        SmokeEmitterConfigurator configurator = new SmokeEmitterConfigurator(blockEntity, jsonConfig);
        return new CompiledSmokeConfig
        {
            SmokeProduction = jsonConfig.SmokeProduction,
            VentAbove = jsonConfig.VentAbove,
            MultiVent = jsonConfig.MultiVent,
            CanVentSideways = jsonConfig.CanVentSideways,
            CanVentFront = jsonConfig.CanVentFront,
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
        if (string.IsNullOrEmpty(_config.IsSmoking))
        {
            return _ => () => true;
        }

        string attribute = _config.IsSmoking;
        Type beType = _blockEntity.GetType();

        if (beType == typeof(BlockEntityTorchHolder) && attribute == "Filled")
        {
            return target => target is BlockEntityTorchHolder t
                ? () => t.Block is BlockTorchHolder holder && !holder.Empty
                : static () => false;
        }

        return target => ReflectionHelper.CreateGetter<bool>(target, attribute)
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
    public string InputLocation { get; }
    public string[] OutputLocations { get; }
    public int OutputDistanceFromInput { get; }
    public int AmountLimit { get; }
    public string IsWorking { get; }

    public GasPumpJsonConfig(JsonObject properties)
    {
        InputLocation = properties["inputLocation"].AsString("below");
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

public static class ReflectionHelper
{
    private const BindingFlags MemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static Func<T> CreateGetter<T>(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return null;
        Type type = target.GetType();

        PropertyInfo property = type.GetProperty(name, MemberFlags);
        if (property?.PropertyType == typeof(T))
            return () => (T)property.GetValue(target);

        FieldInfo field = type.GetField(name, MemberFlags);
        if (field?.FieldType == typeof(T))
            return () => (T)field.GetValue(target);

        MethodInfo method = type.GetMethod(name, MemberFlags, null, Type.EmptyTypes, null);
        if (method?.ReturnType == typeof(T))
            return () => (T)method.Invoke(target, null);

        return null;
    }

    public static MethodInfo GetMethod(object target, string name, Type[] parameterTypes)
    {
        if (target == null) return null;
        return target.GetType().GetMethod(name, MemberFlags, null, parameterTypes, null);
    }
}
