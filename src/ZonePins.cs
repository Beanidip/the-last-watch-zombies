using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
namespace SeventhNightZombies;

// 2.5 admin zone pins (save v10). A pin marks a square of 96x96 zones around
// a centre zone. Pins are a small in-memory list, evaluated only when a zone
// spawns, wakes, migrates or is inspected; never on a per-tick world scan.
public enum ZonePinType { Safe, Threat, Epicenter }

public sealed class ZonePinRecord
{
    public string Name;
    public int Dimension, ZoneX, ZoneZ;
    public ZonePinType Type;
    public int Radius;
    // The zone save omits default values; [DefaultValue] must match the
    // initializer or a saved 0 would be omitted and reload as 1.
    [DefaultValue(1.0)] public double Strength = 1;
    [DefaultValue(1.0)] public double SpawnMultiplier = 1;
    public double AlphaChance;
    public bool BlockMigration;
    public int EpicenterSunsetFeed;
    public WatchZone Center => new(Dimension, ZoneX, ZoneZ);
}

public readonly record struct ZonePinEffect(bool IsSafe, bool BlocksMigration, double VariantMultiplier,
    double SpawnMultiplier, double AlphaChance, IReadOnlyList<string> PinNames)
{
    public static readonly ZonePinEffect None = new(false, false, 1, 1, 0, Array.Empty<string>());
    public bool Any => PinNames.Count > 0;
}

public static class ZonePins
{
    public const int MaxPins = 100;
    public const int MaxNameLength = 32;
    public const int MaxRadius = 10;
    static readonly Regex NamePattern = new("^[A-Za-z0-9_-]{1," + MaxNameLength + "}$", RegexOptions.CultureInvariant);
    public static bool ValidName(string name) => name != null && NamePattern.IsMatch(name);

    public static int DefaultRadius(ZonePinType t) => t switch { ZonePinType.Safe => 1, ZonePinType.Threat => 3, _ => 5 };

    public static ZonePinRecord Create(string name, ZonePinType type, WatchZone center, int? radius = null) => new()
    {
        Name = name, Type = type, Dimension = center.Dimension, ZoneX = center.X, ZoneZ = center.Z,
        Radius = Math.Clamp(radius ?? DefaultRadius(type), 0, MaxRadius),
        Strength = type switch { ZonePinType.Threat => 1.5, ZonePinType.Epicenter => 2.5, _ => 1.0 },
        SpawnMultiplier = type switch { ZonePinType.Threat => 1.5, ZonePinType.Epicenter => 2.0, _ => 0.0 },
        AlphaChance = type switch { ZonePinType.Threat => 0.02, ZonePinType.Epicenter => 0.05, _ => 0.0 },
        BlockMigration = type == ZonePinType.Safe,
        EpicenterSunsetFeed = type == ZonePinType.Epicenter ? 2 : 0,
    };

    // A record read from a save must already be in range; nothing is clamped
    // or dropped silently (fail closed, like the rest of the zone save).
    public static bool IsValidRecord(ZonePinRecord p) =>
        p != null && ValidName(p.Name) && Enum.IsDefined(p.Type) &&
        p.Radius >= 0 && p.Radius <= MaxRadius &&
        double.IsFinite(p.Strength) && p.Strength >= 0.5 && p.Strength <= 5.0 &&
        double.IsFinite(p.SpawnMultiplier) && p.SpawnMultiplier >= 0 && p.SpawnMultiplier <= 5.0 &&
        double.IsFinite(p.AlphaChance) && p.AlphaChance >= 0 && p.AlphaChance <= 0.5 &&
        p.EpicenterSunsetFeed >= 0 && p.EpicenterSunsetFeed <= 20;

    public static bool Covers(ZonePinRecord pin, WatchZone zone) =>
        pin.Dimension == zone.Dimension && Math.Max(Math.Abs(zone.X - pin.ZoneX), Math.Abs(zone.Z - pin.ZoneZ)) <= pin.Radius;

    public static ZonePinEffect Evaluate(WatchZone zone, IReadOnlyList<ZonePinRecord> pins)
    {
        if (pins == null || pins.Count == 0) return ZonePinEffect.None;
        List<string> names = null;
        bool safe = false, block = false;
        double variant = 1, spawns = 1, alpha = 0;
        bool anyThreat = false;
        foreach (var pin in pins)
        {
            if (pin == null || !Covers(pin, zone)) continue;
            (names ??= new()).Add(pin.Name);
            if (pin.Type == ZonePinType.Safe)
            {
                safe = true;
                block |= pin.BlockMigration;
                continue;
            }
            int d = Math.Max(Math.Abs(zone.X - pin.ZoneX), Math.Abs(zone.Z - pin.ZoneZ));
            double falloff = pin.Type == ZonePinType.Epicenter && pin.Radius > 0 ? 1.0 - d / (double)(pin.Radius + 1) : 1.0;
            double v = 1.0 + (pin.Strength - 1.0) * falloff;
            double s = 1.0 + (pin.SpawnMultiplier - 1.0) * falloff;
            double a = pin.AlphaChance * falloff;
            // Strongest threat wins for each value; overlapping pins never multiply.
            if (!anyThreat) { variant = v; spawns = s; alpha = a; anyThreat = true; }
            else { variant = Math.Max(variant, v); spawns = Math.Max(spawns, s); alpha = Math.Max(alpha, a); }
        }
        if (names == null) return ZonePinEffect.None;
        if (safe) return new ZonePinEffect(true, block, 1, 0, 0, names);
        return new ZonePinEffect(false, false, variant, spawns, alpha, names);
    }

    // Scaled per-zone new-ambient quota (halves round up). 0 stays 0.
    public static int ScaledAmbientLimit(int baseLimit, ZonePinEffect e)
    {
        if (baseLimit <= 0) return 0;
        if (e.IsSafe) return 0;
        return Math.Max(0, (int)Math.Round(baseLimit * e.SpawnMultiplier, MidpointRounding.AwayFromZero));
    }

    // Scaled per-zone wake batch: at least 1, never above the per-pass total.
    public static int ScaledWakeBatch(int baseBatch, int maxTotal, ZonePinEffect e)
    {
        int scaled = (int)Math.Round(baseBatch * e.SpawnMultiplier, MidpointRounding.AwayFromZero);
        return Math.Clamp(scaled, 1, Math.Max(1, maxTotal));
    }

    // Walks a migration one zone step at a time toward `dest` and stops before
    // the first blocked zone; null if the very first step is blocked. A
    // two-zone horde move can therefore never jump over a Safe strip.
    public static WatchZone? ClipMigration(WatchZone from, WatchZone dest, Func<WatchZone, bool> blocked)
    {
        if (blocked == null || dest == from) return dest;
        var current = from;
        while (current != dest)
        {
            var next = LastWatchZones.StepToward(current, dest);
            if (blocked(next)) return current == from ? null : current;
            current = next;
        }
        return current;
    }

    // Applies `/zombiepin set` values: clamps into range and refuses settings
    // that do nothing for that pin type. Returns an error or null on success.
    public static string Set(ZonePinRecord pin, string setting, string value, out string applied)
    {
        applied = null;
        static bool Num(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
        switch ((setting ?? "").ToLowerInvariant())
        {
            case "radius":
                if (!Num(value, out double r)) return "radius must be a whole number 0-10.";
                pin.Radius = Math.Clamp((int)Math.Round(r), 0, MaxRadius);
                applied = pin.Radius.ToString(CultureInfo.InvariantCulture); return null;
            case "strength":
                if (pin.Type == ZonePinType.Safe) return "strength does nothing on a Safe pin.";
                if (!Num(value, out double st)) return "strength must be a number 0.5-5.";
                pin.Strength = Math.Clamp(st, 0.5, 5.0);
                applied = pin.Strength.ToString("0.##", CultureInfo.InvariantCulture); return null;
            case "spawns":
                if (pin.Type == ZonePinType.Safe) return "spawns does nothing on a Safe pin (Safe zones spawn nothing).";
                if (!Num(value, out double sp)) return "spawns must be a number 0-5.";
                pin.SpawnMultiplier = Math.Clamp(sp, 0, 5.0);
                applied = pin.SpawnMultiplier.ToString("0.##", CultureInfo.InvariantCulture); return null;
            case "alphachance":
                if (pin.Type == ZonePinType.Safe) return "alphachance does nothing on a Safe pin.";
                if (!Num(value, out double ac)) return "alphachance must be a number 0-0.5.";
                pin.AlphaChance = Math.Clamp(ac, 0, 0.5);
                applied = pin.AlphaChance.ToString("0.###", CultureInfo.InvariantCulture); return null;
            case "blockmigration":
                if (pin.Type != ZonePinType.Safe) return "blockmigration only applies to Safe pins.";
                bool? b = (value ?? "").ToLowerInvariant() switch
                    { "true" or "on" or "yes" or "1" => true, "false" or "off" or "no" or "0" => false, _ => null };
                if (b == null) return "blockmigration must be true or false.";
                pin.BlockMigration = b.Value;
                applied = b.Value ? "true" : "false"; return null;
            case "sunsetfeed":
                if (pin.Type != ZonePinType.Epicenter) return "sunsetfeed only applies to Epicenter pins.";
                if (!Num(value, out double f)) return "sunsetfeed must be a whole number 0-20.";
                pin.EpicenterSunsetFeed = Math.Clamp((int)Math.Round(f), 0, 20);
                applied = pin.EpicenterSunsetFeed.ToString(CultureInfo.InvariantCulture); return null;
            default:
                return "Unknown setting. Use radius, strength, spawns, alphachance, blockmigration or sunsetfeed.";
        }
    }

    public static string Describe(ZonePinRecord p) => p.Type switch
    {
        ZonePinType.Safe => $"{p.Name}: Safe at zone {p.ZoneX},{p.ZoneZ} (dim {p.Dimension}), radius {p.Radius}, blocks migration {(p.BlockMigration ? "yes" : "no")}",
        ZonePinType.Threat => $"{p.Name}: Threat at zone {p.ZoneX},{p.ZoneZ} (dim {p.Dimension}), radius {p.Radius}, spawns {p.SpawnMultiplier:0.##}x, specials {p.Strength:0.##}x, alpha {p.AlphaChance * 100:0.#}%",
        _ => $"{p.Name}: Epicenter at zone {p.ZoneX},{p.ZoneZ} (dim {p.Dimension}), radius {p.Radius}, spawns {p.SpawnMultiplier:0.##}x, specials {p.Strength:0.##}x, alpha {p.AlphaChance * 100:0.#}% (at centre, fading outward), sunset feed {p.EpicenterSunsetFeed}",
    };

    public static string DescribeEffect(ZonePinEffect e)
    {
        if (!e.Any) return "Pin: none";
        string names = string.Join(", ", e.PinNames);
        if (e.IsSafe) return $"Pin: Safe ({names}) — no ambient spawns, wakes or horde waves{(e.BlocksMigration ? "; stored zombies cannot migrate in" : "")}";
        return $"Pin: {names} — spawns {e.SpawnMultiplier:0.##}x, specials {e.VariantMultiplier:0.##}x, alpha {e.AlphaChance * 100:0.#}%";
    }
}
