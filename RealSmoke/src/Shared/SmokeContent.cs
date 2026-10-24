using System;

namespace RealSmoke.Smoke;

public readonly struct SmokeContent
{
    private const float MinimumContent = 0;
    private const float MaximumContent = 1;

    public float Carbon { get; }
    public float Moisture { get; }
    public float Unburnt { get; }

    public SmokeContent(float carbon, float moisture, float unburnt)
    {
        Carbon = ClampContent(carbon);
        Moisture = ClampContent(moisture);
        Unburnt = ClampContent(unburnt);
    }

    public SmokeContent Merge(SmokeContent arriving, int arrivedAmount, int resultingAmount)
    {
        if (arrivedAmount <= 0 || resultingAmount <= 0 || arrivedAmount > resultingAmount)
        {
            return this;
        }

        int presentAmount = resultingAmount - arrivedAmount;
        return new SmokeContent(
            WeightedAverage(Carbon, arriving.Carbon, presentAmount, arrivedAmount, resultingAmount),
            WeightedAverage(Moisture, arriving.Moisture, presentAmount, arrivedAmount, resultingAmount),
            WeightedAverage(Unburnt, arriving.Unburnt, presentAmount, arrivedAmount, resultingAmount));
    }

    private static float WeightedAverage(float present, float arriving, int presentAmount, int arrivedAmount, int resultingAmount)
    {
        return (present * presentAmount + arriving * arrivedAmount) / resultingAmount;
    }

    private static float ClampContent(float value)
    {
        if (float.IsNaN(value))
        {
            return MinimumContent;
        }

        if (float.IsPositiveInfinity(value))
        {
            return MaximumContent;
        }

        if (float.IsNegativeInfinity(value))
        {
            return MinimumContent;
        }

        return Math.Clamp(value, MinimumContent, MaximumContent);
    }
}
