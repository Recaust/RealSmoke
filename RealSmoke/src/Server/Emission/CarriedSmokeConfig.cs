using System;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace RealSmoke;

[Flags]
public enum CarriedSmokeSituation
{
    None = 0,
    Held = 1,
    Worn = 2,
    Ground = 4
}

public sealed class CarriedSmokeConfig
{
    public const string AttributeKey = "realSmokeCarried";
    private const float ModelCenterCoordinate = 8;
    public const int MinimumSmokeProduction = 1;

    public int SmokeProduction { get; }
    public int SmokeTemperature { get; }
    public CarriedSmokeSituation When { get; }
    public Vec3f EmitFrom { get; }
    public string Element { get; }
    // The server frees every collectible's render transforms once it has sent them to clients.
    public ModelTransform HandTransform { get; private set; }
    public ModelTransform OffHandTransform { get; private set; }
    public ModelTransform GroundTransform { get; private set; }

    private CarriedSmokeConfig(int smokeProduction, int smokeTemperature, CarriedSmokeSituation when,
        Vec3f emitFrom, string element)
    {
        SmokeProduction = smokeProduction;
        SmokeTemperature = smokeTemperature;
        When = when;
        EmitFrom = emitFrom;
        Element = element;
    }

    public bool SmokesWhen(CarriedSmokeSituation situation) => (When & situation) != 0;

    public static bool IsSituationDisabled(CarriedSmokeSituation situation, bool disableEquippedEmitters) =>
        disableEquippedEmitters && situation != CarriedSmokeSituation.Ground;

    public static CarriedSmokeConfig For(CollectibleObject collectible, ILogger logger)
    {
        if (collectible?.Attributes == null || !collectible.Attributes[AttributeKey].Exists) return null;

        string itemCode = collectible.Code.ToString();
        return ConfigCache<CarriedSmokeConfig>.GetOrCreate(itemCode, () =>
            TryParse(collectible.Attributes[AttributeKey], itemCode, logger.Warning, out CarriedSmokeConfig config)
                ? config.WithTransformsOf(collectible)
                : null);
    }

    private CarriedSmokeConfig WithTransformsOf(CollectibleObject collectible)
    {
        HandTransform = collectible.TpHandTransform;
        OffHandTransform = collectible.TpOffHandTransform ?? collectible.TpHandTransform;
        GroundTransform = collectible.GroundTransform;
        return this;
    }

    public static bool TryParse(JsonObject attribute, string itemCode, Action<string> warn, out CarriedSmokeConfig config)
    {
        config = null;
        void Warn(string field, string problem) => warn($"RealSmoke: {AttributeKey}.{field} on {itemCode} {problem}.");

        if (!TryReadSmokeProduction(attribute["smokeProduction"].Token, out int smokeProduction))
        {
            Warn("smokeProduction", $"must be a whole number of at least {MinimumSmokeProduction}; the item gives no smoke");
            return false;
        }

        if (!TryReadFinite(attribute["temperature"].Token, out float temperature))
        {
            Warn("temperature", "must be a finite number; the item gives no smoke");
            return false;
        }

        CarriedSmokeSituation when = ReadSituations(attribute["when"].Token, unknown => Warn("when", $"has unknown value '{unknown}', which is ignored"));
        if (when == CarriedSmokeSituation.None)
        {
            Warn("when", "must list at least one of held, worn or ground; the item gives no smoke");
            return false;
        }

        Vec3f emitFrom = new Vec3f(ModelCenterCoordinate, ModelCenterCoordinate, ModelCenterCoordinate);
        JToken emitFromToken = attribute["emitFrom"].Token;
        if (emitFromToken != null && !TryReadPoint(emitFromToken, emitFrom))
        {
            Warn("emitFrom", "needs finite numbers for x, y and z; the item gives no smoke");
            return false;
        }

        string element = attribute["element"].AsString(null);
        if (element != null && (when & CarriedSmokeSituation.Worn) == 0)
        {
            Warn("element", "is only used when the item is worn, and 'when' does not include worn");
        }

        config = new CarriedSmokeConfig(smokeProduction,
            SmokeEmitterConfigurator.SmokeTemperature(temperature), when, emitFrom, element);
        return true;
    }

    private static CarriedSmokeSituation ReadSituations(JToken whenToken, Action<string> warnUnknown)
    {
        CarriedSmokeSituation when = CarriedSmokeSituation.None;
        if (whenToken is not JArray situations) return when;

        foreach (JToken situationToken in situations) when |= ParseSituation(situationToken);
        if (when == CarriedSmokeSituation.None) return when;

        foreach (JToken situationToken in situations)
        {
            if (ParseSituation(situationToken) == CarriedSmokeSituation.None) warnUnknown(situationToken.ToString());
        }

        return when;
    }

    private static CarriedSmokeSituation ParseSituation(JToken situationToken)
    {
        string situation = situationToken.Type == JTokenType.String ? situationToken.Value<string>() : null;
        return situation?.ToLowerInvariant() switch
        {
            "held" => CarriedSmokeSituation.Held,
            "worn" => CarriedSmokeSituation.Worn,
            "ground" => CarriedSmokeSituation.Ground,
            _ => CarriedSmokeSituation.None
        };
    }

    internal static bool TryReadPoint(JToken pointToken, Vec3f point)
    {
        if (pointToken is not JObject coordinates
            || !TryReadFinite(coordinates["x"], out float x)
            || !TryReadFinite(coordinates["y"], out float y)
            || !TryReadFinite(coordinates["z"], out float z))
        {
            return false;
        }

        point.Set(x, y, z);
        return true;
    }

    internal static bool TryReadSmokeProduction(JToken productionToken, out int smokeProduction)
    {
        smokeProduction = 0;
        if (productionToken?.Type != JTokenType.Integer) return false;

        long production = productionToken.Value<long>();
        if (production < MinimumSmokeProduction || production > int.MaxValue) return false;

        smokeProduction = (int)production;
        return true;
    }

    internal static bool TryReadFinite(JToken numberToken, out float number)
    {
        number = 0;
        if (numberToken?.Type is not (JTokenType.Integer or JTokenType.Float)) return false;

        number = numberToken.Value<float>();
        return float.IsFinite(number);
    }
}
