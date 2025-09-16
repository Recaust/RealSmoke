using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace RealSmoke.Setup;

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