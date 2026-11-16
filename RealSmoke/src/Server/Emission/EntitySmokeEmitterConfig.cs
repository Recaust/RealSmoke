using System;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// A constant is used over the function naming the same quantity when both are given, as on the block emitter.
public sealed class EntitySmokeEmitterConfig
{
    public int? SmokeProduction { get; private init; }
    public string SmokeProductionFunction { get; private init; }
    public int? SmokeTemperature { get; private init; }
    public string TemperatureFunction { get; private init; }
    public string IsSmoking { get; private init; }
    public Vec3f EmitFrom { get; private init; }

    public static bool TryParse(JsonObject properties, string entityCode, Action<string> warn,
        out EntitySmokeEmitterConfig config)
    {
        config = null;
        void Warn(string field, string problem) =>
            warn($"RealSmoke: {EntityBehaviorRealSmokeEmitter.Code}.{field} on {entityCode} {problem}; the entity gives no smoke.");

        JToken productionToken = properties["smokeProduction"].Token;
        string productionFunction = MemberName(properties["smokeProductionFunction"].Token);
        int smokeProduction = 0;
        if (productionToken != null
                ? !CarriedSmokeConfig.TryReadSmokeProduction(productionToken, out smokeProduction)
                : productionFunction == null)
        {
            Warn("smokeProduction",
                $"must be a whole number of at least {CarriedSmokeConfig.MinimumSmokeProduction}, or smokeProductionFunction a member name");
            return false;
        }

        JToken temperatureToken = properties["temperature"].Token;
        string temperatureFunction = MemberName(properties["temperatureFunction"].Token);
        float temperature = 0;
        if (temperatureToken != null
                ? !CarriedSmokeConfig.TryReadFinite(temperatureToken, out temperature)
                : temperatureFunction == null)
        {
            Warn("temperature", "must be a finite number, or temperatureFunction a member name");
            return false;
        }

        Vec3f emitFrom = null;
        JToken emitFromToken = properties["emitFrom"].Token;
        if (emitFromToken != null && !CarriedSmokeConfig.TryReadPoint(emitFromToken, emitFrom = new Vec3f()))
        {
            Warn("emitFrom", "needs finite numbers for x, y and z");
            return false;
        }

        config = new EntitySmokeEmitterConfig
        {
            SmokeProduction = productionToken == null ? null : smokeProduction,
            SmokeProductionFunction = productionToken == null ? productionFunction : null,
            SmokeTemperature = temperatureToken == null ? null : SmokeEmitterConfigurator.SmokeTemperature(temperature),
            TemperatureFunction = temperatureToken == null ? temperatureFunction : null,
            IsSmoking = MemberName(properties["isSmoking"].Token),
            EmitFrom = emitFrom
        };
        return true;
    }

    private static string MemberName(JToken nameToken) =>
        nameToken?.Type == JTokenType.String && nameToken.Value<string>() is { Length: > 0 } name ? name : null;
}
