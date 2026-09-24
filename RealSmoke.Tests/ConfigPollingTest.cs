using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using RealSmoke.Config;
using Vintagestory.API.Common;

namespace RealSmoke.Tests;

[Collection(GlobalConfigCollection.Name)]
public class ConfigPollingTest
{
    private class ApiProxy : DispatchProxy
    {
        public System.Func<MethodInfo, object[], object> InvokeMethod;

        protected override object Invoke(MethodInfo method, object[] arguments) => InvokeMethod(method, arguments);
    }

    [Fact]
    public void Smoke_distance_endpoints_are_accepted_and_values_beyond_them_rejected()
    {
        RealSmokeConfig previous = RealSmokeConfig.Instance;
        try
        {
            RealSmokeConfig.Instance = new RealSmokeConfig();

            ConfigManager.ApplyPolledConfig(WithDistance(RealSmokeConfig.MinimumSmokeDistance));
            ConfigManager.ApplyPolledConfig(WithDistance(RealSmokeConfig.MaximumSmokeDistance));
            Assert.Throws<ArgumentException>(() =>
                ConfigManager.ApplyPolledConfig(WithDistance(RealSmokeConfig.MinimumSmokeDistance - 1)));
            Assert.Throws<ArgumentException>(() =>
                ConfigManager.ApplyPolledConfig(WithDistance(RealSmokeConfig.MaximumSmokeDistance + 1)));
        }
        finally
        {
            RealSmokeConfig.Instance = previous;
        }
    }

    [Fact]
    public void A_config_file_written_by_an_older_version_still_loads_and_validates()
    {
        const string olderConfig = "{\"Enabled\":false,\"EnableParcelAuthority\":true,\"MaxSmokeEntities\":42}";
        RealSmokeConfig previous = RealSmokeConfig.Instance;
        try
        {
            RealSmokeConfig.Instance = new RealSmokeConfig();
            RealSmokeConfig loaded = JsonConvert.DeserializeObject<RealSmokeConfig>(olderConfig);

            Assert.True(ConfigManager.ApplyPolledConfig(loaded));
            Assert.False(RealSmokeConfig.Instance.Enabled);
            Assert.Equal(42, RealSmokeConfig.Instance.MaxSmokeEntities);
        }
        finally
        {
            RealSmokeConfig.Instance = previous;
        }
    }

    private static RealSmokeConfig WithDistance(int distance) => new RealSmokeConfig { MaxSmokeDistanceToPlayer = distance };

    [Fact]
    public void Server_poll_reads_edited_file_and_publishes_only_valid_changes()
    {
        string configFile = Path.GetTempFileName();
        RealSmokeConfig previous = RealSmokeConfig.Instance;
        int published = 0;
        try
        {
            RealSmokeConfig.Instance = new RealSmokeConfig();
            Type worldType = typeof(ICoreAPI).GetProperty("World").PropertyType;
            Type configType = worldType.GetProperty("Config").PropertyType;
            Type loggerType = typeof(ICoreAPI).GetProperty("Logger").PropertyType;
            object worldConfig = Proxy(configType, (method, _) =>
            {
                if (method.Name == "SetString") published++;
                return null;
            });
            object world = Proxy(worldType, (method, _) => method.Name == "get_Config" ? worldConfig : null);
            object logger = Proxy(loggerType, (_, _) => null);
            ICoreAPI api = (ICoreAPI)Proxy(typeof(ICoreAPI), (method, _) => method.Name switch
            {
                "LoadModConfig" => JsonConvert.DeserializeObject<RealSmokeConfig>(File.ReadAllText(configFile)),
                "get_World" => world,
                "get_Logger" => logger,
                _ => throw new InvalidOperationException(method.Name)
            });

            File.WriteAllText(configFile, "{\"SmokeMultiplier\":2,\"MaxSmokeDistanceToPlayer\":250}");
            Assert.True(ConfigManager.PollModConfig(api));
            Assert.Equal(2, RealSmokeConfig.Instance.SmokeMultiplier);
            Assert.Equal(250, RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer);
            Assert.False(ConfigManager.PollModConfig(api));
            Assert.Equal(1, published);

            RealSmokeConfig.Instance.Enabled = false;
            Assert.False(ConfigManager.PollModConfig(api));
            Assert.False(RealSmokeConfig.Instance.Enabled);

            File.WriteAllText(configFile, "{\"MaxSmokeEntities\":-1}");
            Assert.False(ConfigManager.PollModConfig(api));
            Assert.Equal(1, published);
            Assert.Equal(2, RealSmokeConfig.Instance.SmokeMultiplier);
        }
        finally
        {
            RealSmokeConfig.Instance = previous;
            File.Delete(configFile);
        }
    }

    private static object Proxy(Type type, System.Func<MethodInfo, object[], object> handler)
    {
        object proxy = DispatchProxy.Create(type, typeof(ApiProxy));
        ((ApiProxy)proxy).InvokeMethod = handler;
        return proxy;
    }

    [Fact]
    public void Server_poll_applies_changed_settings_and_ignores_repeated_or_invalid_reads()
    {
        RealSmokeConfig previous = RealSmokeConfig.Instance;
        try
        {
            RealSmokeConfig.Instance = new RealSmokeConfig();
            RealSmokeConfig edited = new RealSmokeConfig
            {
                Enabled = false,
                SmokeMultiplier = 2,
                MaxChimneyHeight = 32,
                DissipationRate = 0.5f,
                MaxSmokeEntities = 4000,
                MaxSmokeDistanceToPlayer = 250,
                Asphyxiation = false,
                DisableSmallEmitters = true
            };

            Assert.True(ConfigManager.ApplyPolledConfig(edited));
            Assert.Same(edited, RealSmokeConfig.Instance);
            Assert.False(ConfigManager.ApplyPolledConfig(edited));
            Assert.Throws<ArgumentException>(() => ConfigManager.ApplyPolledConfig(new RealSmokeConfig { MaxSmokeEntities = -1 }));
            Assert.Throws<ArgumentException>(() => ConfigManager.ApplyPolledConfig(new RealSmokeConfig { DissipationRate = float.NaN }));
            Assert.Same(edited, RealSmokeConfig.Instance);
        }
        finally
        {
            RealSmokeConfig.Instance = previous;
        }
    }

    [Fact]
    public void Client_poll_updates_thickness_and_keeps_last_valid_value()
    {
        RealSmokeClientConfig previous = RealSmokeClientConfig.Instance;
        try
        {
            RealSmokeClientConfig.Instance = new RealSmokeClientConfig();
            Assert.True(ClientConfigManager.ApplyPolledConfig(new RealSmokeClientConfig { ClientSmokeThickness = 8 }));
            Assert.Equal(8, RealSmokeClientConfig.Instance.ClientSmokeThickness);
            Assert.Throws<ArgumentException>(() => ClientConfigManager.ApplyPolledConfig(new RealSmokeClientConfig { ClientSmokeThickness = 0 }));
            Assert.Equal(8, RealSmokeClientConfig.Instance.ClientSmokeThickness);
        }
        finally
        {
            RealSmokeClientConfig.Instance = previous;
        }
    }
}
