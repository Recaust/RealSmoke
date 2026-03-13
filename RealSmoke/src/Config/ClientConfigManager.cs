using System;
using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;

using RealSmoke.Config;

namespace RealSmoke.Config;

public class ClientConfigManager
{
    public static void TryToLoadClientConfig(ICoreAPI api)
    {
        if (RealSmokeClientConfig.Instance is not null) return;

        if (api.Side == EnumAppSide.Client)
        {
            LoadModClientConfigFromDisk(api);
            StoreModClientConfigToWorldConfig(api);
        }
    }

    private static void LoadModClientConfigFromDisk(ICoreAPI api)
    {
        try
        {
            RealSmokeClientConfig.Instance = api.LoadModConfig<RealSmokeClientConfig>(RealSmokeClientConfig.ConfigPath);
            RealSmokeClientConfig.Instance ??= new RealSmokeClientConfig();
            SaveModClientConfig(api, RealSmokeClientConfig.Instance);
        }
        catch(Exception ex)
        {
            api.Logger.Error(ex);
            api.Logger.Warning("[{0}] using default client config", "RealSmoke");
            RealSmokeClientConfig.Instance = new RealSmokeClientConfig();
        }
    }

    public static void StoreModClientConfigToWorldConfig(ICoreAPI api)
    {
        var serializedConfig = JsonConvert.SerializeObject(RealSmokeClientConfig.Instance, Formatting.None);
        var base64EncodedConfig = Convert.ToBase64String(Encoding.UTF8.GetBytes(serializedConfig));

        api.World.Config.SetString(RealSmokeClientConfig.ConfigPath, base64EncodedConfig);
    }

    public static void SaveModClientConfig(ICoreAPI api, RealSmokeClientConfig configInstance)
    {
        api.StoreModConfig(configInstance, RealSmokeClientConfig.ConfigPath);
    }

    internal static void UnloadModClientConfig() => RealSmokeClientConfig.Instance = null;
}