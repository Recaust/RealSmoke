using System;
using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;

using RealSmoke.Config;

namespace RealSmoke.Config;

public class ConfigManager
{
    public static void EnsureModConfigLoaded(ICoreAPI api)
    {
        if (RealSmokeConfig.Instance is not null) return;

        if (api.Side == EnumAppSide.Server)
        {
            LoadModConfigFromDisk(api);
            StoreModConfigToWorldConfig(api);
        }
        else
        {
            LoadModConfigFromWorldConfig(api);
        }
    }

    private static void LoadModConfigFromDisk(ICoreAPI api)
    {
        try
        {
            RealSmokeConfig.Instance = api.LoadModConfig<RealSmokeConfig>(RealSmokeConfig.ConfigPath);
            RealSmokeConfig.Instance ??= new RealSmokeConfig();
            SaveModConfig(api, RealSmokeConfig.Instance);
        }
        catch(Exception ex)
        {
            api.Logger.Error(ex);
            api.Logger.Warning("[{0}] using default config", "RealSmoke");
            RealSmokeConfig.Instance = new RealSmokeConfig();
        }
    }

    public static void StoreModConfigToWorldConfig(ICoreAPI api)
    {
        var serializedConfig = JsonConvert.SerializeObject(RealSmokeConfig.Instance, Formatting.None);
        var base64EncodedConfig = Convert.ToBase64String(Encoding.UTF8.GetBytes(serializedConfig));

        api.World.Config.SetString(RealSmokeConfig.ConfigPath, base64EncodedConfig);
    }

    private static void LoadModConfigFromWorldConfig(ICoreAPI api)
    {
        var base64EncodedConfig = api.World.Config.GetString(RealSmokeConfig.ConfigPath);
        var serializedConfig = Encoding.UTF8.GetString(Convert.FromBase64String(base64EncodedConfig));

        RealSmokeConfig.Instance = JsonConvert.DeserializeObject<RealSmokeConfig>(serializedConfig);
    }

    public static void SaveModConfig(ICoreAPI api, RealSmokeConfig configInstance)
    {
        api.StoreModConfig(configInstance, RealSmokeConfig.ConfigPath);
    }

    internal static void UnloadModConfig() => RealSmokeConfig.Instance = null;
}