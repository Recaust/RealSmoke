using Vintagestory.API.Common;

namespace RealSmoke.Setup;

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