using System;
using System.ComponentModel.DataAnnotations;
using Vintagestory.API.Common;

namespace RealSmoke.Config;

public class ClientConfigManager
{
    private static bool configReadFailureLogged;

    public static void TryToLoadClientConfig(ICoreAPI api)
    {
        if (RealSmokeClientConfig.Instance is not null) return;

        try
        {
            RealSmokeClientConfig.Instance = api.LoadModConfig<RealSmokeClientConfig>(RealSmokeClientConfig.ConfigPath);
            RealSmokeClientConfig.Instance ??= new RealSmokeClientConfig();
            ValidateConfig(RealSmokeClientConfig.Instance);
            api.StoreModConfig(RealSmokeClientConfig.Instance, RealSmokeClientConfig.ConfigPath);
        }
        catch (Exception exception)
        {
            api.Logger.Error(exception);
            api.Logger.Warning("[{0}] using default client config", "RealSmoke");
            RealSmokeClientConfig.Instance = new RealSmokeClientConfig();
        }
    }

    public static void PollClientConfig(ICoreAPI api)
    {
        try
        {
            ApplyPolledConfig(api.LoadModConfig<RealSmokeClientConfig>(RealSmokeClientConfig.ConfigPath));
            configReadFailureLogged = false;
        }
        catch (Exception exception)
        {
            if (configReadFailureLogged) return;
            api.Logger.Error(exception);
            api.Logger.Warning("[RealSmoke] keeping the last valid client config");
            configReadFailureLogged = true;
        }
    }

    public static void SetSquareSmokeParticles(ICoreAPI api, bool square)
    {
        RealSmokeClientConfig.Instance.SquareSmokeParticles = square;
        api.StoreModConfig(RealSmokeClientConfig.Instance, RealSmokeClientConfig.ConfigPath);
    }

    internal static bool ApplyPolledConfig(RealSmokeClientConfig diskConfig)
    {
        ValidateConfig(diskConfig);

        if (RealSmokeClientConfig.Instance.ClientSmokeThickness == diskConfig.ClientSmokeThickness
            && RealSmokeClientConfig.Instance.SquareSmokeParticles == diskConfig.SquareSmokeParticles) return false;
        RealSmokeClientConfig.Instance = diskConfig;
        return true;
    }

    private static void ValidateConfig(RealSmokeClientConfig diskConfig)
    {
        if (diskConfig == null || !Validator.TryValidateObject(
            diskConfig, new ValidationContext(diskConfig), null, true))
        {
            throw new ArgumentException("RealSmokeClient.json contains invalid settings.");
        }
    }

    internal static void UnloadModClientConfig()
    {
        RealSmokeClientConfig.Instance = null;
        configReadFailureLogged = false;
    }
}
