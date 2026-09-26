using System.ComponentModel.DataAnnotations;

namespace RealSmoke.Config;

public class RealSmokeConfig
{
    public const string ConfigPath = "RealSmoke.json";
    public const int MinimumSmokeDistance = 0;
    public const int MaximumSmokeDistance = 1500;
    public const int DefaultSmokeDistance = 500;
    public static RealSmokeConfig Instance { get; internal set; }

    public bool Enabled { get; set; } = true;

    [Range(0f, 4f)]
    public float SmokeMultiplier { get; set; } = 1.0f;

    [Range(1, 64)]
    public int MaxChimneyHeight { get; set; } = 16;

    [Range(0.01f, 1f)]
    public float DissipationRate { get; set; } = 0.12f;

    [Range(0, 20000)]
    public int MaxSmokeEntities { get; set; } = 5000;

    [Range(MinimumSmokeDistance, MaximumSmokeDistance)]
    public int MaxSmokeDistanceToPlayer { get; set; } = DefaultSmokeDistance;

    [Range(0f, 10000f)]
    public float MaxBandwidthMegabitsPerSecond { get; set; } = 50f;

    [Range(0f, 1f)]
    public float BuoyancyToFlowConversion { get; set; } = 0.5f;

    public bool Asphyxiation { get; set; } = true;

    public bool DisableSmallEmitters { get; set; } = false;
}
