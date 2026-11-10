using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using RealSmoke.Config;
using Vintagestory.API.Common;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class ConfigPollingTest
{
    private class ApiProxy : DispatchProxy
    {
        public System.Func<MethodInfo, object[], object> InvokeMethod;

        protected override object Invoke(MethodInfo method, object[] arguments) => InvokeMethod(method, arguments);
    }

    [Theory]
    [InlineData("FollowingTransportResponseSeconds")]
    [InlineData("FollowingDriftDecaySeconds")]
    [InlineData("FollowingMinimumSlackBlocks")]
    [InlineData("FollowingCorrectionResponseSeconds")]
    [InlineData("FollowingMaximumCorrectionSpeed")]
    [InlineData("FollowingMaximumExcessSeparationBlocks")]
    public void Obsolete_following_settings_are_ignored_and_not_saved(string setting)
    {
        RealSmokeClientConfig previous = RealSmokeClientConfig.Instance;
        try
        {
            RealSmokeClientConfig.Instance = new RealSmokeClientConfig();
            RealSmokeClientConfig loaded = JsonConvert.DeserializeObject<RealSmokeClientConfig>(
                "{\"" + setting + "\":-1}");
            Assert.False(ClientConfigManager.ApplyPolledConfig(loaded));
            Assert.DoesNotContain(setting, JsonConvert.SerializeObject(loaded));
        }
        finally
        {
            RealSmokeClientConfig.Instance = previous;
        }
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
        const string olderConfig = "{\"Enabled\":false,\"EnableParcelAuthority\":true,\"MaxSmokeParcels\":42}";
        RealSmokeConfig previous = RealSmokeConfig.Instance;
        try
        {
            RealSmokeConfig.Instance = new RealSmokeConfig();
            RealSmokeConfig loaded = JsonConvert.DeserializeObject<RealSmokeConfig>(olderConfig);

            Assert.True(ConfigManager.ApplyPolledConfig(loaded));
            Assert.False(RealSmokeConfig.Instance.Enabled);
            Assert.Equal(42, RealSmokeConfig.Instance.MaxSmokeParcels);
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
            ICoreAPI api = RecordingApi(() => published++, () => JsonConvert.DeserializeObject<RealSmokeConfig>(File.ReadAllText(configFile)));
            ConfigManager.PublishIfChanged(api);
            published = 0;

            File.WriteAllText(configFile, "{\"SmokeMultiplier\":2,\"MaxSmokeDistanceToPlayer\":250}");
            Assert.True(ConfigManager.PollModConfig(api));
            Assert.Equal(2, RealSmokeConfig.Instance.SmokeMultiplier);
            Assert.Equal(250, RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer);
            Assert.True(ConfigManager.PublishIfChanged(api));
            Assert.False(ConfigManager.PollModConfig(api));
            Assert.False(ConfigManager.PublishIfChanged(api));
            Assert.Equal(1, published);

            File.WriteAllText(configFile, "{\"MaxSmokeParcels\":-1}");
            Assert.False(ConfigManager.PollModConfig(api));
            Assert.False(ConfigManager.PublishIfChanged(api));
            Assert.Equal(1, published);
            Assert.Equal(2, RealSmokeConfig.Instance.SmokeMultiplier);
        }
        finally
        {
            ConfigManager.UnloadModConfig();
            RealSmokeConfig.Instance = previous;
            File.Delete(configFile);
        }
    }

    [Fact]
    public void An_in_place_edit_with_no_file_change_is_published_once()
    {
        RealSmokeConfig previous = RealSmokeConfig.Instance;
        int published = 0;
        try
        {
            RealSmokeConfig.Instance = new RealSmokeConfig();
            ICoreAPI api = RecordingApi(() => published++, () => RealSmokeConfig.Instance);
            ConfigManager.PublishIfChanged(api);
            published = 0;

            RealSmokeConfig.Instance.Enabled = false;

            Assert.False(ConfigManager.PollModConfig(api));
            Assert.True(ConfigManager.PublishIfChanged(api));
            Assert.False(ConfigManager.PublishIfChanged(api));
            Assert.Equal(1, published);
        }
        finally
        {
            ConfigManager.UnloadModConfig();
            RealSmokeConfig.Instance = previous;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_chosen_particle_shape_is_saved_and_survives_the_next_poll(bool square)
    {
        RealSmokeClientConfig previous = RealSmokeClientConfig.Instance;
        try
        {
            RealSmokeClientConfig.Instance = new RealSmokeClientConfig { SquareSmokeParticles = !square };
            string storedJson = null;
            ICoreAPI api = (ICoreAPI)Proxy(typeof(ICoreAPI), (method, arguments) => method.Name switch
            {
                "StoreModConfig" => storedJson = JsonConvert.SerializeObject(arguments[0]),
                "LoadModConfig" => JsonConvert.DeserializeObject<RealSmokeClientConfig>(storedJson),
                _ => throw new InvalidOperationException(method.Name)
            });

            ClientConfigManager.SetSquareSmokeParticles(api, square);
            ClientConfigManager.PollClientConfig(api);

            Assert.Equal(square, RealSmokeClientConfig.Instance.SquareSmokeParticles);
        }
        finally
        {
            ClientConfigManager.UnloadModClientConfig();
            RealSmokeClientConfig.Instance = previous;
        }
    }

    private static ICoreAPI RecordingApi(Action onPublished, Func<RealSmokeConfig> loadModConfig)
    {
        Type worldType = typeof(ICoreAPI).GetProperty("World").PropertyType;
        Type configType = worldType.GetProperty("Config").PropertyType;
        Type loggerType = typeof(ICoreAPI).GetProperty("Logger").PropertyType;
        object worldConfig = Proxy(configType, (method, _) =>
        {
            if (method.Name == "SetString") onPublished();
            return null;
        });
        object world = Proxy(worldType, (method, _) => method.Name == "get_Config" ? worldConfig : null);
        object logger = Proxy(loggerType, (_, _) => null);
        return (ICoreAPI)Proxy(typeof(ICoreAPI), (method, _) => method.Name switch
        {
            "LoadModConfig" => loadModConfig(),
            "get_World" => world,
            "get_Logger" => logger,
            _ => throw new InvalidOperationException(method.Name)
        });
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
                MaxSmokeParcels = 4000,
                MaxSmokeDistanceToPlayer = 250,
                Asphyxiation = false,
                DisableSmallEmitters = true,
                DisableEquippedEmitters = true
            };

            Assert.True(ConfigManager.ApplyPolledConfig(edited));
            Assert.Same(edited, RealSmokeConfig.Instance);
            Assert.False(ConfigManager.ApplyPolledConfig(edited));
            Assert.Throws<ArgumentException>(() => ConfigManager.ApplyPolledConfig(new RealSmokeConfig { MaxSmokeParcels = -1 }));
            Assert.Throws<ArgumentException>(() => ConfigManager.ApplyPolledConfig(new RealSmokeConfig { DissipationRate = float.NaN }));
            Assert.Same(edited, RealSmokeConfig.Instance);
        }
        finally
        {
            RealSmokeConfig.Instance = previous;
        }
    }

    [Fact]
    public void Client_poll_applies_square_style_changes_without_a_thickness_change()
    {
        RealSmokeClientConfig previous = RealSmokeClientConfig.Instance;
        try
        {
            RealSmokeClientConfig.Instance = new RealSmokeClientConfig();
            RealSmokeClientConfig squareConfig = JsonConvert.DeserializeObject<RealSmokeClientConfig>(
                "{\"SquareSmokeParticles\":true}");

            Assert.True(ClientConfigManager.ApplyPolledConfig(squareConfig));
            Assert.Same(squareConfig, RealSmokeClientConfig.Instance);
            Assert.False(ClientConfigManager.ApplyPolledConfig(squareConfig));
            Assert.Throws<ArgumentException>(() => ClientConfigManager.ApplyPolledConfig(
                JsonConvert.DeserializeObject<RealSmokeClientConfig>(
                    "{\"SquareSmokeParticles\":false,\"ClientSmokeThickness\":0}")));
            Assert.Same(squareConfig, RealSmokeClientConfig.Instance);
            Assert.True(ClientConfigManager.ApplyPolledConfig(new RealSmokeClientConfig()));
            Assert.False(ClientConfigManager.ApplyPolledConfig(new RealSmokeClientConfig()));
        }
        finally
        {
            RealSmokeClientConfig.Instance = previous;
        }
    }

    [Fact]
    public void Client_poll_ignores_obsolete_sphere_tuning_but_keeps_particle_preferences()
    {
        RealSmokeClientConfig previous = RealSmokeClientConfig.Instance;
        try
        {
            RealSmokeClientConfig.Instance = new RealSmokeClientConfig();
            RealSmokeClientConfig edited = JsonConvert.DeserializeObject<RealSmokeClientConfig>(
                "{\"ClientSmokeThickness\":10,\"SquareSmokeParticles\":true,\"SphereShapeFrequency\":0.507}");
            Assert.True(ClientConfigManager.ApplyPolledConfig(edited));
            Assert.Equal(10, RealSmokeClientConfig.Instance.ClientSmokeThickness);
            Assert.True(RealSmokeClientConfig.Instance.SquareSmokeParticles);
            RealSmokeClientConfig obsoleteEdit = JsonConvert.DeserializeObject<RealSmokeClientConfig>(
                "{\"ClientSmokeThickness\":10,\"SquareSmokeParticles\":true,\"SphereShapeFrequency\":-1}");
            Assert.False(ClientConfigManager.ApplyPolledConfig(obsoleteEdit));
            Assert.Same(edited, RealSmokeClientConfig.Instance);
            Assert.DoesNotContain("SphereShapeFrequency", JsonConvert.SerializeObject(edited));
            Assert.True(ClientConfigManager.ApplyPolledConfig(new RealSmokeClientConfig()));
        }
        finally
        {
            RealSmokeClientConfig.Instance = previous;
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
