using System.ComponentModel.DataAnnotations;

namespace RealSmoke.Config;

public class RealSmokeClientConfig
{
    public const string ConfigPath = "RealSmokeClient.json";
    public static RealSmokeClientConfig Instance { get; internal set; }
    
    [Range(1, 10)]
    public int ClientSmokeThickness { get; set; } = 5;

    public bool SquareSmokeParticles { get; set; }

}
