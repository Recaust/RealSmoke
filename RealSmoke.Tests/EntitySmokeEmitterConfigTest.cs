using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

namespace RealSmoke.Tests;

public class EntitySmokeEmitterConfigTest
{
    private const string EntityCode = "mymod:locomotive";

    private static bool Parse(string json, out EntitySmokeEmitterConfig config, out List<string> warnings)
    {
        List<string> collected = new List<string>();
        warnings = collected;
        return EntitySmokeEmitterConfig.TryParse(new JsonObject(JToken.Parse(json)), EntityCode, collected.Add, out config);
    }

    private static void AssertRejectedWithOneWarning(string json, string field)
    {
        Assert.False(Parse(json, out EntitySmokeEmitterConfig config, out List<string> warnings));
        Assert.Null(config);
        string warning = Assert.Single(warnings);
        Assert.Contains(EntityCode, warning);
        Assert.Contains(field, warning);
    }

    [Fact]
    public void Constant_properties_parse_to_a_production_smoke_temperature_and_point()
    {
        Assert.True(Parse("{ smokeProduction: 6, temperature: 800, emitFrom: { x: 8, y: 52, z: 30 } }",
            out EntitySmokeEmitterConfig config, out List<string> warnings));

        Assert.Empty(warnings);
        Assert.Equal(6, config.SmokeProduction);
        Assert.Equal(SmokeEmitterConfigurator.SmokeTemperature(800), config.SmokeTemperature);
        Assert.Equal(52, config.EmitFrom.Y);
        Assert.Null(config.SmokeProductionFunction);
        Assert.Null(config.TemperatureFunction);
    }

    [Fact]
    public void Function_properties_keep_the_member_names_for_the_entity_to_resolve()
    {
        Assert.True(Parse(
            "{ smokeProductionFunction: 'SteamOutput', temperatureFunction: 'FireboxTemperature', isSmoking: 'IsRunning' }",
            out EntitySmokeEmitterConfig config, out _));

        Assert.Null(config.SmokeProduction);
        Assert.Null(config.SmokeTemperature);
        Assert.Equal("SteamOutput", config.SmokeProductionFunction);
        Assert.Equal("FireboxTemperature", config.TemperatureFunction);
        Assert.Equal("IsRunning", config.IsSmoking);
        Assert.Null(config.EmitFrom);
    }

    [Theory]
    [InlineData("{ temperature: 600 }")]
    [InlineData("{ smokeProduction: 0, temperature: 600 }")]
    [InlineData("{ smokeProduction: 2.5, temperature: 600 }")]
    [InlineData("{ smokeProduction: 'lots', temperature: 600 }")]
    [InlineData("{ smokeProductionFunction: '', temperature: 600 }")]
    public void A_missing_or_invalid_smoke_production_rejects_the_emitter(string json)
    {
        AssertRejectedWithOneWarning(json, "smokeProduction");
    }

    [Theory]
    [InlineData("{ smokeProduction: 4 }")]
    [InlineData("{ smokeProduction: 4, temperature: 'hot' }")]
    [InlineData("{ smokeProduction: 4, temperatureFunction: 7 }")]
    public void A_missing_or_invalid_temperature_rejects_the_emitter(string json)
    {
        AssertRejectedWithOneWarning(json, "temperature");
    }

    [Fact]
    public void An_emit_point_with_a_missing_coordinate_rejects_the_emitter()
    {
        AssertRejectedWithOneWarning("{ smokeProduction: 4, temperature: 600, emitFrom: { x: 8, y: 8 } }", "emitFrom");
    }
}
