using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace RealSmoke.Config;

public class RealSmokeConfig
{
    public const string ConfigPath = "RealSmoke.json";
    public const int MinimumSmokeDistance = 0;
    public const int MaximumSmokeDistance = 1500;
    public static RealSmokeConfig Instance { get; internal set; }

    [DefaultValue(true)]
    public bool Enabled { get; set; } = true;
    
    [DefaultValue(1.0f)]
    [Range(0f, 4f)]
    public float SmokeMultiplier { get; set; } = 1.0f;

    [DefaultValue(16)]
    [Range(1, 64)]
    public int MaxChimneyHeight { get; set; } = 16;
    
    [DefaultValue(0.14f)]
    [Range(0.01f, 1f)]
    public float DissipationRate { get; set; } = 0.14f;

    [DefaultValue(3000)]
    [Range(0, 20000)]
    public int MaxSmokeEntities { get; set; } = 3000;
    
    [DefaultValue(500)]
    [Range(MinimumSmokeDistance, MaximumSmokeDistance)]
    public int MaxSmokeDistanceToPlayer { get; set; } = 500;
    
    [DefaultValue(50f)]
    [Range(0f, 10000f)]
    public float MaxBandwidthMegabitsPerSecond { get; set; } = 50f;

    [DefaultValue(true)]
    public bool Asphyxiation { get; set; } = true;

    [DefaultValue(false)]
    public bool DisableSmallEmitters { get; set; } = false;
}
