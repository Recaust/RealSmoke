namespace RealSmoke.Smoke;

public static class SmokeThermodynamics
{
    public const float SpecificHeat = 1.5f;
    public const float KelvinOffset = 273.15f;
    public const float Density = 1.3f;
    public const float MinimumAmount = 0.0001f;

    public static float Energy(float temperature, float amount)
    {
        return (temperature + KelvinOffset) * amount * SpecificHeat;
    }

    public static float Temperature(float amount, float energy, float fallback)
    {
        if (!float.IsFinite(amount) || !float.IsFinite(energy) || amount < MinimumAmount)
        {
            return fallback;
        }

        float temperature = UnguardedTemperature(amount, energy);
        return float.IsFinite(temperature) ? temperature : fallback;
    }

    public static float Buoyancy(float amount, float energy, float environmentTemperature)
    {
        float safeEnvironmentTemperature = float.IsFinite(environmentTemperature) ? environmentTemperature : 0;
        return (Temperature(amount, energy, safeEnvironmentTemperature) - safeEnvironmentTemperature) / Density;
    }

    public static float UnguardedTemperature(float amount, float energy)
    {
        return energy / (amount * SpecificHeat) - KelvinOffset;
    }
}
