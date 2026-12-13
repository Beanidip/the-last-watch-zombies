using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeventhNightZombies;

// Weather and temporal-stability lookups behind one small interface, so every
// rule can be tested deterministically without a live server. Verified 1.22.7
// APIs: WeatherSystemBase.GetPrecipitation(double, double, double) and
// SystemTemporalStability.GetTemporalStability(double, double, double) /
// StormData.nowStormActive.
public interface IEnvironmentProbe
{
    // 0 = dry. Vanilla: max(0, rain cloudness - 0.5).
    float Precipitation(double x, double y, double z);
    // 1 = stable (vanilla range 0..1.5; 2 when temporal stability is disabled).
    // Includes the current storm's glitch strength.
    float TemporalStability(double x, double y, double z);
    bool TemporalStormActive { get; }
}

// Safe fallback: dry, stable, no storm.
public sealed class NeutralEnvironment : IEnvironmentProbe
{
    public static readonly NeutralEnvironment Instance = new();
    public float Precipitation(double x, double y, double z) => 0f;
    public float TemporalStability(double x, double y, double z) => 1f;
    public bool TemporalStormActive => false;
}

// Live server lookups; any missing system or engine exception degrades to the
// neutral values instead of breaking AI, spawning or the sunset roll.
public sealed class VanillaEnvironmentProbe : IEnvironmentProbe
{
    readonly ICoreServerAPI api;
    WeatherSystemServer weather;
    SystemTemporalStability stability;
    public VanillaEnvironmentProbe(ICoreServerAPI api) { this.api = api; }

    public float Precipitation(double x, double y, double z)
    {
        try
        {
            weather ??= api.ModLoader.GetModSystem<WeatherSystemServer>();
            return weather?.GetPrecipitation(x, y, z) ?? 0f;
        }
        catch { return 0f; }
    }

    public float TemporalStability(double x, double y, double z)
    {
        try
        {
            stability ??= api.ModLoader.GetModSystem<SystemTemporalStability>();
            return stability?.GetTemporalStability(x, y, z) ?? 1f;
        }
        catch { return 1f; }
    }

    public bool TemporalStormActive
    {
        get
        {
            try
            {
                stability ??= api.ModLoader.GetModSystem<SystemTemporalStability>();
                return stability?.StormData?.nowStormActive == true;
            }
            catch { return false; }
        }
    }
}
