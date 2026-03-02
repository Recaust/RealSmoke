
using System;
using System.Reflection;
using Vintagestory.API.MathTools;


namespace RealSmoke;

public static class CustomEvolvingNatFloat
{
    // Pick an unused slot in the transfuncs array. Original goes 0..11 but has 20 slots
    private static readonly int CUSTOM_INDEX = 18;
    private static bool registered = false;

    public static EvolvingNatFloat Create(System.Func<float, float, float, float> transform, float factor, float? maxValue = null)
    {
        Register(transform);

        var enf = new EvolvingNatFloat((EnumTransformFunction)CUSTOM_INDEX, factor);

        if (maxValue.HasValue)
        {
            var method = typeof(EvolvingNatFloat).GetMethod("setMax", BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(enf, new object[] { maxValue });
        }

        return enf;
    }

    private static void Register(System.Func<float, float, float, float> transform)
    {
        if (registered) return;

        var field = typeof(EvolvingNatFloat).GetField("transfuncs", BindingFlags.NonPublic | BindingFlags.Static);
        var arr = (Delegate[])field.GetValue(null);

        // Register the transform function
        arr[CUSTOM_INDEX] = (TransformFunction)((first, factor, seq) =>
        {
            float val = transform(first, factor, seq);
            return val;
        });

        registered = true;
    }

    // sinusoidal 0 -> max -> 0
    public static EvolvingNatFloat CreateSinusoidal(float maximumValue, float frequency = 1f)
    {
        return Create(
            (first, factor, seq) =>
            {
                double progress = seq * frequency;
                double wave = Math.Pow(Math.Sin(Math.PI * progress - 0.05), 2) * progress;
                if (wave < 0) wave = 0;
                return (float)(wave * maximumValue);
            },
            factor: frequency,
            maxValue: maximumValue
        );
    }
}