using System;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;

namespace RealSmoke.Config;

public class ConfigManager
{
    private const string EnabledWorldConfigKey = "RealSmokeEnabled";
    private static bool configReadFailureLogged;
    private static string lastDiskConfig;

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

    public static bool PollModConfig(ICoreAPI api)
    {
        bool changed = false;
        try
        {
            RealSmokeConfig diskConfig = api.LoadModConfig<RealSmokeConfig>(RealSmokeConfig.ConfigPath);
            string serializedDiskConfig = JsonConvert.SerializeObject(diskConfig);
            if (serializedDiskConfig == lastDiskConfig) return false;
            changed = ApplyPolledConfig(diskConfig);
            lastDiskConfig = serializedDiskConfig;
            configReadFailureLogged = false;
            if (!changed) return false;

            StoreModConfigToWorldConfig(api);
            PublishEnabled(api);
            return true;
        }
        catch (Exception exception)
        {
            if (configReadFailureLogged) return changed;
            api.Logger.Error(exception);
            api.Logger.Warning("[RealSmoke] keeping the last valid config");
            configReadFailureLogged = true;
            return changed;
        }
    }

    internal static bool ApplyPolledConfig(RealSmokeConfig diskConfig)
    {
        if (diskConfig == null || !Validator.TryValidateObject(
            diskConfig, new ValidationContext(diskConfig), null, true))
        {
            throw new ArgumentException("RealSmoke.json contains invalid settings.");
        }

        if (JsonConvert.SerializeObject(RealSmokeConfig.Instance) == JsonConvert.SerializeObject(diskConfig)) return false;
        RealSmokeConfig.Instance = diskConfig;
        return true;
    }

    private static void LoadModConfigFromDisk(ICoreAPI api)
    {
        try
        {
            RealSmokeConfig.Instance = api.LoadModConfig<RealSmokeConfig>(RealSmokeConfig.ConfigPath);
            RealSmokeConfig.Instance ??= new RealSmokeConfig();
            SaveModConfig(api, RealSmokeConfig.Instance);
            lastDiskConfig = JsonConvert.SerializeObject(RealSmokeConfig.Instance);
        }
        catch(Exception ex)
        {
            api.Logger.Error(ex);
            api.Logger.Warning("[{0}] using default config", "RealSmoke");
            RealSmokeConfig.Instance = new RealSmokeConfig();
        }
    }

    public static void SetEnabled(ICoreAPI api, bool enabled)
    {
        RealSmokeConfig.Instance.Enabled = enabled;
        PublishEnabled(api);
    }

    public static void PublishEnabled(ICoreAPI api)
    {
        api.World.Config.SetBool(EnabledWorldConfigKey, RealSmokeConfig.Instance.Enabled);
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

    internal static void UnloadModConfig()
    {
        RealSmokeConfig.Instance = null;
        configReadFailureLogged = false;
        lastDiskConfig = null;
    }
}
