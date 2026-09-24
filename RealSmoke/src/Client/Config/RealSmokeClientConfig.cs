using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace RealSmoke.Config;

public class RealSmokeClientConfig
{
    public const string ConfigPath = "RealSmokeClient.json";
    public static RealSmokeClientConfig Instance { get; internal set; }
    
    [DefaultValue(5)]
    [Range(1, 10)]
    public int ClientSmokeThickness { get; set; } = 5;
}