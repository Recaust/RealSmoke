using System;
using System.Collections.Generic;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace RealSmoke.Setup;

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

    public static MethodInfo GetMethod(object target, string name, Type[] parameterTypes)
    {
        if (target == null) return null;
        return target.GetType().GetMethod(name, FLAGS, null, parameterTypes, null);
    }
}
