using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace RealSmoke;


// Base interfaces for the extensible configuration system
public interface IConfiguratorFactory<TConfig, TCompiledConfig>
{
    TCompiledConfig CreateCompiledConfig(TConfig jsonConfig, BlockEntity blockEntity);
    string ConfigType { get; }
}

public interface IJsonConfig
{
    string ConfigType { get; }
}

public interface ICompiledConfig
{
    string ConfigType { get; }
}

// Generic cache that can handle any configuration type
public class ConfigCache
{
    private static readonly Dictionary<string, ICompiledConfig> _cache = new();
    
    public static TCompiledConfig GetOrCreate<TConfig, TCompiledConfig>(
        string configKey, 
        TConfig jsonConfig, 
        BlockEntity blockEntity,
        IConfiguratorFactory<TConfig, TCompiledConfig> factory)
        where TConfig : IJsonConfig
        where TCompiledConfig : ICompiledConfig
    {
        if (!_cache.TryGetValue(configKey, out var config))
        {
            config = factory.CreateCompiledConfig(jsonConfig, blockEntity);
            _cache[configKey] = config;
        }
        return (TCompiledConfig)config;
    }
}

// Smoke Emitter Implementation
public class SmokeEmitterJsonConfig : IJsonConfig
{
    public string ConfigType => "SmokeEmitter";
    public int SmokeProduction { get; }
    public string IsSmoking { get; }
    public int? ConstantTemperature { get; }
    public string TemperatureFunction { get; }
    public int VentAbove { get; }
    public bool MultiVent { get; }
    public bool CanVentSideways { get; }
    public bool CanVentFront { get; }
    public string ExtinguishFunction { get; }
    public int? ExtinguishParameter { get; }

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
        
        if (ExtinguishFunction == "CoolNow")
        {
            ExtinguishParameter = 1;
        }
        else if (ExtinguishFunction == "KillFire")
        {
            ExtinguishParameter = 0;
        }
    }
}

public class CompiledSmokeConfig : ICompiledConfig
{
    public string ConfigType => "SmokeEmitter";
    public int SmokeProduction { get; set; }
    public int VentAbove { get; set; }
    public bool MultiVent { get; set; }
    public bool CanVentSideways { get; set; }
    public bool CanVentFront { get; set; }
    public System.Func<object, Func<bool>> IsSmokingFactory { get; set; }
    public System.Func<object, Func<int>> TemperatureFunctionFactory { get; set; }
    public System.Func<object, Action> ExtinguishActionFactory { get; set; }
}

public class SmokeEmitterConfiguratorFactory : IConfiguratorFactory<SmokeEmitterJsonConfig, CompiledSmokeConfig>
{
    public string ConfigType => "SmokeEmitter";

    public CompiledSmokeConfig CreateCompiledConfig(SmokeEmitterJsonConfig jsonConfig, BlockEntity blockEntity)
    {
        var configurator = new SmokeEmitterConfigurator(blockEntity, jsonConfig);
        
        return new CompiledSmokeConfig
        {
            SmokeProduction = (int)Math.Ceiling((double)jsonConfig.SmokeProduction),
            VentAbove = jsonConfig.VentAbove,
            MultiVent = jsonConfig.MultiVent,
            CanVentSideways = jsonConfig.CanVentSideways,
            CanVentFront = jsonConfig.CanVentFront,
            IsSmokingFactory = configurator.CreateIsSmokingFactory(),
            TemperatureFunctionFactory = configurator.CreateTemperatureFunctionFactory(),
            ExtinguishActionFactory = configurator.CreateExtinguishActionFactory()
        };
    }
}

public class SmokeEmitterConfigurator
{
    private readonly BlockEntity _blockEntity;
    private readonly SmokeEmitterJsonConfig _config;

    public SmokeEmitterConfigurator(BlockEntity blockEntity, SmokeEmitterJsonConfig config)
    {
        _blockEntity = blockEntity;
        _config = config;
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

        return target =>
        {
            var getter = ReflectionHelper.CreateBoolGetter(target, attribute)
                         ?? throw new InvalidOperationException(
                             $"Cannot find isSmoking attribute '{attribute}' on {target.GetType().Name} or its behaviors");
            return getter;
        };
    }

    public System.Func<object, Func<int>> CreateTemperatureFunctionFactory()
    {
        if (_config.ConstantTemperature.HasValue)
        {
            int temp = Math.Max(150, (_config.ConstantTemperature.Value-150) / 3);
            return _ => () => temp;
        }

        if (!string.IsNullOrEmpty(_config.TemperatureFunction))
        {
            string tempFunc = _config.TemperatureFunction;
            return targetObject =>
            {
                // Try float first, then int
                var floatGetter = ReflectionHelper.CreateFloatGetter(targetObject, tempFunc);
                if (floatGetter != null)
                    return () => (int)Math.Max(150, (floatGetter() - 150) / 3);

                var intGetter = ReflectionHelper.CreateIntGetter(targetObject, tempFunc);
                if (intGetter != null)
                    return () => (int)Math.Max(150, (intGetter() - 150) / 3);

                throw new InvalidOperationException(
                    $"Cannot find temperatureFunction '{tempFunc}' on {targetObject.GetType().Name}");
            };
        }

        throw new InvalidOperationException("Either 'temperature' or 'temperatureFunction' must be specified in JSON");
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

    private System.Func<object, Action> CreateCoolNowActionFactory()
    {
        int coolValue = _config.ExtinguishParameter ?? 1;
        return targetObject =>
        {
            MethodInfo method = ReflectionHelper.GetMethod( 
                    targetObject,
                    "CoolNow", 
                    new[] { typeof(float), typeof(OnStackToCool) } )
                ?? throw new InvalidOperationException($"Cannot find CoolNow function on {targetObject.GetType().Name}");
            
            return () => method.Invoke(targetObject, new object[] {
                coolValue,
                (OnStackToCool)((slot, pos, targettemp, sizzle) => { })
            });
        };
    }

    private System.Func<object, Action> CreateKillFireActionFactory()
    {
        bool useFuel = (_config.ExtinguishParameter ?? 0) != 0;
        return targetObject =>
        {
            MethodInfo method = ReflectionHelper.GetMethod(targetObject, "KillFire", new[] { typeof(bool) })
                ?? throw new InvalidOperationException($"Cannot find KillFire function on {targetObject.GetType().Name}");
            return () => method.Invoke(targetObject, new object[] { useFuel });
        };
    }
}

// Gas Pump Implementation
public class GasPumpJsonConfig : IJsonConfig
{
    public string ConfigType => "GasPump";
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

public class CompiledGasPumpConfig : ICompiledConfig
{
    public string ConfigType => "GasPump";
    public string InputLocation { get; set; }
    public string[] OutputLocations { get; set; }
    public int OutputDistanceFromInput { get; set; }
    public int AmountLimit { get; set; }
    public System.Func<object, Func<bool>> IsWorkingFactory { get; set; }
}

public class GasPumpConfiguratorFactory : IConfiguratorFactory<GasPumpJsonConfig, CompiledGasPumpConfig>
{
    public string ConfigType => "GasPump";

    public CompiledGasPumpConfig CreateCompiledConfig(GasPumpJsonConfig jsonConfig, BlockEntity blockEntity)
    {
        var configurator = new GasPumpConfigurator(blockEntity, jsonConfig);

        return new CompiledGasPumpConfig
        {
            InputLocation = jsonConfig.InputLocation,
            OutputLocations = jsonConfig.OutputLocations,
            OutputDistanceFromInput = jsonConfig.OutputDistanceFromInput,
            AmountLimit = jsonConfig.AmountLimit,
            IsWorkingFactory = configurator.CreateIsWorkingFactory()
        };
    }
}

public class GasPumpConfigurator
{
    private readonly BlockEntity _blockEntity;
    private readonly GasPumpJsonConfig _config;

    public GasPumpConfigurator(BlockEntity blockEntity, GasPumpJsonConfig config)
    {
        _blockEntity = blockEntity;
        _config = config;
    }

    public System.Func<object, Func<bool>> CreateIsWorkingFactory()
    {
        if (string.IsNullOrEmpty(_config.IsWorking) || _config.IsWorking.ToLower() == "true")
        {
            return _ => () => true;
        }

        if (_config.IsWorking.ToLower() == "false")
        {
            return _ => () => false;
        }

        string attribute = _config.IsWorking;
        return target =>
        {
            var getter = ReflectionHelper.CreateBoolGetter(target, attribute)
                         ?? throw new InvalidOperationException(
                             $"Cannot find isWorking attribute '{attribute}' on {target.GetType().Name}");
            return getter;
        };
    }
}

// Configuration Manager to handle multiple config types
public class ConfigurationManager
{
    private static readonly Dictionary<string, object> _factories = new();

    static ConfigurationManager()
    {
        RegisterFactory(new SmokeEmitterConfiguratorFactory());
        RegisterFactory(new GasPumpConfiguratorFactory());
    }

    public static void RegisterFactory<TConfig, TCompiledConfig>(IConfiguratorFactory<TConfig, TCompiledConfig> factory)
        where TConfig : IJsonConfig
        where TCompiledConfig : ICompiledConfig
    {
        _factories[factory.ConfigType] = factory;
    }

    public static TCompiledConfig GetOrCreateConfig<TConfig, TCompiledConfig>(
        string configType,
        string configKey,
        TConfig jsonConfig,
        BlockEntity blockEntity)
        where TConfig : IJsonConfig
        where TCompiledConfig : ICompiledConfig
    {
        if (!_factories.TryGetValue(configType, out var factoryObj))
        {
            throw new InvalidOperationException($"No factory registered for config type: {configType}");
        }

        var factory = (IConfiguratorFactory<TConfig, TCompiledConfig>)factoryObj;
        return ConfigCache.GetOrCreate(configKey, jsonConfig, blockEntity, factory);
    }
}

// Utility method for easy access
public static class ConfigHelper
{
    public static CompiledSmokeConfig GetSmokeEmitterConfig(string configKey, JsonObject properties, BlockEntity blockEntity)
    {
        var jsonConfig = new SmokeEmitterJsonConfig(properties);
        return ConfigurationManager.GetOrCreateConfig<SmokeEmitterJsonConfig, CompiledSmokeConfig>(
            "SmokeEmitter", configKey, jsonConfig, blockEntity);
    }

    public static CompiledGasPumpConfig GetGasPumpConfig(string configKey, JsonObject properties, BlockEntity blockEntity)
    {
        var jsonConfig = new GasPumpJsonConfig(properties);
        return ConfigurationManager.GetOrCreateConfig<GasPumpJsonConfig, CompiledGasPumpConfig>(
            "GasPump", configKey, jsonConfig, blockEntity);
    }
}

// Reflection Helper remains the same
public static class ReflectionHelper
{
    private const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static bool HasMember(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return false;
        Type type = target.GetType();
        return type.GetProperty(name, FLAGS) != null || 
               type.GetField(name, FLAGS) != null || 
               type.GetMethod(name, FLAGS, null, Type.EmptyTypes, null) != null;
    }

    public static Func<bool> CreateBoolGetter(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return null;
        Type type = target.GetType();

        PropertyInfo prop = type.GetProperty(name, FLAGS);
        if (prop?.PropertyType == typeof(bool))
            return () => (bool)prop.GetValue(target);

        FieldInfo field = type.GetField(name, FLAGS);
        if (field?.FieldType == typeof(bool))
            return () => (bool)field.GetValue(target);

        MethodInfo method = type.GetMethod(name, FLAGS, null, Type.EmptyTypes, null);
        if (method?.ReturnType == typeof(bool))
            return () => (bool)method.Invoke(target, null);

        return null;
    }

    public static Func<float> CreateFloatGetter(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return null;
        Type type = target.GetType();

        PropertyInfo prop = type.GetProperty(name, FLAGS);
        if (prop?.PropertyType == typeof(float))
            return () => (float)prop.GetValue(target);

        FieldInfo field = type.GetField(name, FLAGS);
        if (field?.FieldType == typeof(float))
            return () => (float)field.GetValue(target);

        MethodInfo method = type.GetMethod(name, FLAGS, null, Type.EmptyTypes, null);
        if (method?.ReturnType == typeof(float))
            return () => (float)method.Invoke(target, null);

        return null;
    }
    
    public static Func<int> CreateIntGetter(object target, string memberName)
    {
        var type = target.GetType();

        var prop = type.GetProperty(memberName, BindingFlags.Public | BindingFlags.Instance);
        if (prop != null && prop.PropertyType == typeof(int))
            return () => (int)prop.GetValue(target);

        var field = type.GetField(memberName, BindingFlags.Public | BindingFlags.Instance);
        if (field != null && field.FieldType == typeof(int))
            return () => (int)field.GetValue(target);

        return null;
    }

    public static MethodInfo GetMethod(object target, string name, Type[] parameterTypes)
    {
        if (target == null) return null;
        return target.GetType().GetMethod(name, FLAGS, null, parameterTypes, null);
    }
}