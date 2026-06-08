using System;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace RealSmoke.Setup;

public class SmokeEmitterJsonConfig : IJsonConfig
{
    public string ConfigType => "SmokeEmitter";
    public int SmokeProduction { get; }
    public float CarbonContent { get; }
    public float MoistureContent { get; }
    public string IsSmoking { get; }
    public int? ConstantTemperature { get; }
    public string TemperatureFunction { get; }
    public int VentAboveHeight { get; }
    public bool CanVentSideways { get; }
    public bool CanVentFront { get; }
    public string ExtinguishFunction { get; }
    public int? ExtinguishParameter { get; }

    public SmokeEmitterJsonConfig(JsonObject properties)
    {
        SmokeProduction = properties["smokeProduction"].AsInt(0);
        CarbonContent = properties["carbonContent"].AsFloat(-1);
        MoistureContent = properties["moistureContent"].AsFloat(-1);
        IsSmoking = properties["isSmoking"].AsString(null);
        ConstantTemperature = properties["temperature"].Exists ? properties["temperature"].AsInt() : null;
        TemperatureFunction = properties["temperatureFunction"].AsString(null);
        ExtinguishFunction = properties["extinguishFunction"].AsString();
        VentAboveHeight = properties["ventAbove"].AsInt(1);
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
    public float CarbonContent { get; set; }
    public float MoistureContent { get; set; }
    public int VentAboveHeight { get; set; }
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
            CarbonContent = jsonConfig.CarbonContent,
            MoistureContent = jsonConfig.MoistureContent,
            VentAboveHeight = jsonConfig.VentAboveHeight,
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
                var getter = ReflectionHelper.CreateFloatGetter(targetObject, tempFunc)
                    ?? throw new InvalidOperationException($"Cannot find temperatureFunction '{tempFunc}' on {targetObject.GetType().Name}");
                return () => (int)Math.Max(150, (getter()-150) / 3);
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
