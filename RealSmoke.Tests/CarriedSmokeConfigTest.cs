using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.Common;

namespace RealSmoke.Tests;

public class CarriedSmokeConfigTest
{
    private const string ItemCode = "mymod:firebomb";
    private const string ValidAttribute =
        "{ smokeProduction: 4, temperature: 900, emitFrom: { x: 8, y: 14, z: 8 }, when: ['held', 'ground'] }";

    private static bool Parse(string json, out CarriedSmokeConfig config, out List<string> warnings)
    {
        List<string> collected = new List<string>();
        warnings = collected;
        return CarriedSmokeConfig.TryParse(new JsonObject(JToken.Parse(json)), ItemCode, collected.Add, out config);
    }

    private static void AssertRejectedWithOneWarning(string json, string field)
    {
        Assert.False(Parse(json, out CarriedSmokeConfig config, out List<string> warnings));
        Assert.Null(config);
        string warning = Assert.Single(warnings);
        Assert.Contains(ItemCode, warning);
        Assert.Contains(field, warning);
    }

    [Fact]
    public void A_valid_attribute_parses_its_situations_point_and_smoke_temperature()
    {
        Assert.True(Parse(ValidAttribute, out CarriedSmokeConfig config, out List<string> warnings));
        Assert.Empty(warnings);
        Assert.Equal(4, config.SmokeProduction);
        Assert.Equal(SmokeEmitterConfigurator.SmokeTemperature(900), config.SmokeTemperature);
        Assert.Equal(CarriedSmokeSituation.Held | CarriedSmokeSituation.Ground, config.When);
        Assert.Equal(14, config.EmitFrom.Y);
    }

    [Fact]
    public void A_missing_emit_point_defaults_to_the_middle_of_a_one_block_model()
    {
        Assert.True(Parse("{ smokeProduction: 2, temperature: 600, when: ['worn'] }",
            out CarriedSmokeConfig config, out _));
        Assert.Equal(8, config.EmitFrom.X);
        Assert.Equal(8, config.EmitFrom.Y);
        Assert.Equal(8, config.EmitFrom.Z);
    }

    [Theory]
    [InlineData("{ temperature: 600, when: ['held'] }")]
    [InlineData("{ smokeProduction: 0, temperature: 600, when: ['held'] }")]
    [InlineData("{ smokeProduction: 'lots', temperature: 600, when: ['held'] }")]
    [InlineData("{ smokeProduction: 2.5, temperature: 600, when: ['held'] }")]
    public void An_invalid_smoke_production_rejects_the_attribute(string json)
    {
        AssertRejectedWithOneWarning(json, "smokeProduction");
    }

    [Theory]
    [InlineData("{ smokeProduction: 2, when: ['held'] }")]
    [InlineData("{ smokeProduction: 2, temperature: 'hot', when: ['held'] }")]
    [InlineData("{ smokeProduction: 2, temperature: NaN, when: ['held'] }")]
    [InlineData("{ smokeProduction: 2, temperature: Infinity, when: ['held'] }")]
    public void An_invalid_temperature_rejects_the_attribute(string json)
    {
        AssertRejectedWithOneWarning(json, "temperature");
    }

    [Theory]
    [InlineData("{ smokeProduction: 2, temperature: 600 }")]
    [InlineData("{ smokeProduction: 2, temperature: 600, when: [] }")]
    [InlineData("{ smokeProduction: 2, temperature: 600, when: ['flying', 'orbiting'] }")]
    [InlineData("{ smokeProduction: 2, temperature: 600, when: 'held' }")]
    public void A_when_with_no_known_situation_rejects_the_attribute(string json)
    {
        AssertRejectedWithOneWarning(json, "when");
    }

    [Theory]
    [InlineData("{ smokeProduction: 2, temperature: 600, when: ['held'], emitFrom: { x: 8, y: 8 } }")]
    [InlineData("{ smokeProduction: 2, temperature: 600, when: ['held'], emitFrom: { x: 8, y: NaN, z: 8 } }")]
    [InlineData("{ smokeProduction: 2, temperature: 600, when: ['held'], emitFrom: { x: -Infinity, y: 8, z: 8 } }")]
    [InlineData("{ smokeProduction: 2, temperature: 600, when: ['held'], emitFrom: { x: 'left', y: 8, z: 8 } }")]
    public void An_emit_point_with_a_missing_or_non_finite_coordinate_rejects_the_attribute(string json)
    {
        AssertRejectedWithOneWarning(json, "emitFrom");
    }

    [Fact]
    public void Unknown_situations_beside_valid_ones_are_warned_about_and_dropped()
    {
        Assert.True(Parse("{ smokeProduction: 2, temperature: 600, when: ['held', 'flying'] }",
            out CarriedSmokeConfig config, out List<string> warnings));
        Assert.Equal(CarriedSmokeSituation.Held, config.When);
        string warning = Assert.Single(warnings);
        Assert.Contains("flying", warning);
        Assert.Contains(ItemCode, warning);
    }

    [Fact]
    public void An_element_on_an_item_that_is_never_worn_is_warned_about_but_accepted()
    {
        Assert.True(Parse("{ smokeProduction: 2, temperature: 600, when: ['held'], element: 'Head' }",
            out CarriedSmokeConfig config, out List<string> warnings));
        Assert.NotNull(config);
        string warning = Assert.Single(warnings);
        Assert.Contains("element", warning);
    }

    [Fact]
    public void An_element_on_a_worn_item_is_kept_without_warning()
    {
        Assert.True(Parse("{ smokeProduction: 2, temperature: 600, when: ['worn'], element: 'Head' }",
            out CarriedSmokeConfig config, out List<string> warnings));
        Assert.Empty(warnings);
        Assert.Equal("Head", config.Element);
    }

    [Fact]
    public void A_config_keeps_its_items_hand_and_ground_transforms_after_the_server_frees_them()
    {
        Item item = new Item
        {
            Code = new AssetLocation("realsmoketest:freed-torch"),
            Attributes = new JsonObject(JToken.Parse($"{{ {CarriedSmokeConfig.AttributeKey}: {ValidAttribute} }}")),
            TpHandTransform = ModelTransform.ItemDefaultTp(),
            GroundTransform = ModelTransform.ItemDefaultGround()
        };
        CarriedSmokeConfig config = CarriedSmokeConfig.For(item, new NullLogger());

        item.FreeRAMServer();

        Assert.NotNull(config.HandTransform);
        Assert.NotNull(config.OffHandTransform);
        Assert.NotNull(config.GroundTransform);
    }

    [Theory]
    [InlineData(CarriedSmokeSituation.Held, true, true)]
    [InlineData(CarriedSmokeSituation.Worn, true, true)]
    [InlineData(CarriedSmokeSituation.Ground, true, false)]
    [InlineData(CarriedSmokeSituation.Held, false, false)]
    [InlineData(CarriedSmokeSituation.Worn, false, false)]
    [InlineData(CarriedSmokeSituation.Ground, false, false)]
    public void Disabling_equipped_emitters_silences_held_and_worn_items_but_not_dropped_ones(
        CarriedSmokeSituation situation, bool disableEquippedEmitters, bool expectedDisabled)
    {
        Assert.Equal(expectedDisabled, CarriedSmokeConfig.IsSituationDisabled(situation, disableEquippedEmitters));
    }
}
