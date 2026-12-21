using System.Reflection;
using SeventhNightZombies;
using Vintagestory.API.MathTools;

// Scriptable weather / temporal stability for deterministic tests.
public sealed class FakeEnvironment : IEnvironmentProbe
{
    public double Rain;
    public bool Storm;
    public Func<double, double, double, double> Stability = (x, y, z) => 1;
    public int RainSamples, StabilitySamples;
    public float Precipitation(double x, double y, double z) { RainSamples++; return (float)Rain; }
    public float TemporalStability(double x, double y, double z) { StabilitySamples++; return (float)Stability(x, y, z); }
    public bool TemporalStormActive => Storm;
}

// 2.2: weather modifiers and temporal instability (rules + LastWatchZones).
public static class WeatherRegression
{
    public static void Run(Action<bool, string> check)
    {
        Rules_(check);
        Noise(check);
        RiftLeak(check);
        Settings_(check);
    }

    static void Rules_(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        check(Rules.WeatherDetectionRange(32, 0.19, false, c) == 32, "drizzle below the threshold keeps full detection");
        check(Rules.WeatherDetectionRange(32, 0.2, false, c) == 24, "rain at the threshold cuts detection to 75%");
        check(Rules.WeatherDetectionRange(32, 0, true, c) == 48, "temporal storm adds 16 detection");
        check(Rules.WeatherDetectionRange(32, 0.6, true, c) == 40, "rain multiplies, then the storm bonus adds");
        check(Rules.RainAdjustedNoise(0.2, 0.5, c) == 0.1 && Rules.RainAdjustedNoise(0.2, 0.1, c) == 0.2 && Rules.RainAdjustedNoise(0, 1, c) == 0,
              "rain halves zone noise; dry or silent zones unchanged");
        check(Rules.UnstableVariantMultiplier(1.3, c) == 1 && Rules.UnstableVariantMultiplier(1.0, c) == 1, "stable ground: no variant boost");
        check(Math.Abs(Rules.UnstableVariantMultiplier(0, c) - 2.5) < 1e-9 && Math.Abs(Rules.UnstableVariantMultiplier(0.9, c) - 1.75) < 1e-9,
              "variant multiplier rises linearly from the threshold (1.0) to the max at the floor (0.8)");
        var off = new Config { UnstableZoneStabilityThreshold = 0 }; off.Validate();
        check(Rules.UnstableVariantMultiplier(0, off) == 1, "threshold 0 disables variant scaling");
        var s = ZombieVariantRules.ScaledChances(c, 2.5);
        check(Math.Abs(s.Grabber - .1) < 1e-9 && Math.Abs(s.Hive - .05) < 1e-9 && Math.Abs(s.Screamer - .025) < 1e-9 && Math.Abs(s.Bloater - .075) < 1e-9 &&
              Math.Abs(s.Alpha - .025) < 1e-9, "defaults ×2.5: 10% / 5% / 2.5% / 7.5% / alpha 2.5%");
        var heavy = new Config { GrabberSpawnChance = .2, HiveSpawnChance = .2, ScreamerSpawnChance = .2, BloaterSpawnChance = .2, AlphaSpawnChance = 0 }; heavy.Validate();
        var n = ZombieVariantRules.ScaledChances(heavy, 2.5);
        check(Math.Abs(n.Grabber + n.Hive + n.Screamer + n.Bloater - 1) < 1e-9 && Math.Abs(n.Grabber - .25) < 1e-9,
              "scaled chances above 1 are normalized (no ordinary zombies left)");
        check(ZombieVariantRules.Roll(.99, heavy, 2.5) == ZombieVariant.Bloater && ZombieVariantRules.Roll(.5, heavy, 2.5) == ZombieVariant.Screamer &&
              ZombieVariantRules.Roll(.99, heavy, 1) == ZombieVariant.Normal, "roll uses the normalized scaled chances");
        check(Enumerable.Range(0, 1000).All(i => ZombieVariantRules.Roll(i / 1000.0, heavy, 10) != ZombieVariant.Alpha),
              "alphachance 0: Alphas are never rolled");
        var withAlpha = new Config { GrabberSpawnChance = .2, HiveSpawnChance = .2, ScreamerSpawnChance = .2, BloaterSpawnChance = .2, AlphaSpawnChance = .2 }; withAlpha.Validate();
        var na = ZombieVariantRules.ScaledChances(withAlpha, 2.5);
        check(Math.Abs(na.Grabber + na.Hive + na.Screamer + na.Bloater + na.Alpha - 1) < 1e-9 && Math.Abs(na.Alpha - .2) < 1e-9 &&
              ZombieVariantRules.Roll(.99, withAlpha, 2.5) == ZombieVariant.Alpha, "alphas are normalized with the other specials");
        check(Rules.GetSpawnLightMode(false, c, stormDormantWake: true) == Rules.SpawnLightMode.BlockLightOnly &&
              Rules.GetSpawnLightMode(false, c) == Rules.SpawnLightMode.SunAndBlockLight, "storm-allowed dormant wakes ignore sunlight only");
    }

    static (LastWatchZones director, SeventhNightSystem core, ZombiePopulation pool, FakeEnvironment env) Director()
    {
        var core = new SeventhNightSystem();
        var env = new FakeEnvironment();
        core.Environment = env;
        var pool = new ZombiePopulation(core);
        typeof(SeventhNightSystem).GetProperty("Population")!.SetValue(core, pool);
        var director = new LastWatchZones();
        typeof(LastWatchZones).GetField("core", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(director, core);
        return (director, core, pool, env);
    }

    static void Noise(Action<bool, string> check)
    {
        var (director, _, _, env) = Director();
        var zone = new WatchZone(0, 2, -1);
        env.Rain = 0.5;
        check(Math.Abs(director.ZoneNoiseContribution(zone, 0.2, 110) - 0.1) < 1e-9, "sunset noise halves in rain at the zone centre");
        env.Rain = 0.1;
        check(Math.Abs(director.ZoneNoiseContribution(zone, 0.2, 110) - 0.2) < 1e-9, "dry zone keeps its full noise");
        int samples = env.RainSamples;
        check(director.ZoneNoiseContribution(zone, 0, 110) == 0 && env.RainSamples == samples, "silent zones never sample the weather");
    }

    static void RiftLeak(Action<bool, string> check)
    {
        var (director, core, pool, env) = Director();
        var unstable = new WatchZone(0, 0, 0);
        var stable = new WatchZone(0, 1, 0);
        var full = new WatchZone(0, 2, 0);
        var otherDim = new WatchZone(1, 0, 0);
        env.Stability = (x, y, z) => x < 96 ? 0.5 : x < 192 ? 0.95 : 0.3;
        for (int i = 0; i < 10; i++) pool.AddPending(new Vec3d(200, 64, 10), 0, false); // zone (2,0): at the zone cap
        var zones = new[] { unstable, stable, full, otherDim };
        int added = director.RunRiftLeak(zones, 110);
        check(added == 1 && pool.DormantInZone(unstable) == 1 && pool.DormantInZone(stable) == 0 && pool.DormantInZone(full) == 10,
              "rift leak adds one dormant only to unstable zones under the zone cap");
        var entry = pool.MigrationSnapshot().Single(c => WatchZone.FromChunk(c.X, c.Z, c.Dimension) == unstable);
        check(entry.X == 1 && entry.Z == 1 && entry.Y == 110 / 32 && entry.Normal == 1 && entry.Alpha == 0, "leak lands in the zone's centre chunk as a normal");
        int sampled = env.StabilitySamples;
        director.RunRiftLeak(zones, 110);
        check(env.StabilitySamples == sampled && pool.DormantInZone(unstable) == 2, "zone stability is cached (sampled once per zone)");
        core.Settings.UnstableZoneRiftLeakZoneCap = 2;
        check(director.RunRiftLeak(zones, 110) == 0 && pool.DormantInZone(unstable) == 2, "UnstableZoneRiftLeakZoneCap stops the leak");
        core.Settings.UnstableZoneRiftLeakZoneCap = 10;
        core.Settings.DormantPopulationCap = (int)pool.DormantCount;
        check(director.RunRiftLeak(zones, 110) == 0, "DormantPopulationCap stops the leak");
        core.Settings.DormantPopulationCap = 250;
        core.Settings.UnstableZoneRiftLeakEnabled = false;
        check(director.RunRiftLeak(zones, 110) == 0, "rift leak can be disabled");
        core.Settings.UnstableZoneRiftLeakEnabled = true;
        // A storm depresses vanilla stability: never cache or leak from an unsampled zone during one.
        var fresh = new WatchZone(0, 5, 5);
        env.Storm = true; core.RefreshTemporalStorm();
        sampled = env.StabilitySamples;
        check(director.RunRiftLeak(new[] { fresh }, 110) == 0 && env.StabilitySamples == sampled, "uncached zones are not sampled during a storm");
        env.Storm = false; core.RefreshTemporalStorm();
        env.Stability = (x, y, z) => 0.1;
        check(director.RunRiftLeak(new[] { fresh }, 110) == 1, "after the storm the zone is sampled and can leak");
        check(pool.VerifyDormantCount(), "dormant counter stays consistent through leaks");
    }

    static void Settings_(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        check(c.StabilizerExtensionDays == 1.5 && c.StabilizerIntoxicationAmount == .9 && c.RainDetectionRangeMultiplier == .75 &&
              c.RainNoiseMultiplier == .5 && c.RainPrecipitationThreshold == .2 && c.TemporalStormDetectionBonus == 16 &&
              c.TemporalStormWakesDormantAnytime && c.UnstableZoneStabilityThreshold == 1.0 && c.UnstableZoneStabilityFloor == .8 && c.UnstableZoneMaxVariantMultiplier == 2.5 &&
              c.UnstableZoneRiftLeakEnabled && c.UnstableZoneRiftLeakThreshold == .9 && c.UnstableZoneRiftLeakZoneCap == 10 &&
              c.UnstableZoneRiftLeakPerSunsetCap == 20, "2.2 defaults (instability recalibrated in 2.2.1)");
        var hi = new Config { StabilizerExtensionDays = 99, StabilizerIntoxicationAmount = 5, RainDetectionRangeMultiplier = 5, RainNoiseMultiplier = 5,
            RainPrecipitationThreshold = 5, TemporalStormDetectionBonus = 999, UnstableZoneStabilityThreshold = 9, UnstableZoneMaxVariantMultiplier = 99,
            UnstableZoneRiftLeakThreshold = 9, UnstableZoneRiftLeakZoneCap = 999 };
        hi.Validate();
        var lo = new Config { StabilizerExtensionDays = 0, StabilizerIntoxicationAmount = -1, RainDetectionRangeMultiplier = 0, RainNoiseMultiplier = -1,
            RainPrecipitationThreshold = 0, TemporalStormDetectionBonus = -5, UnstableZoneStabilityThreshold = -1, UnstableZoneMaxVariantMultiplier = 0,
            UnstableZoneRiftLeakThreshold = -1, UnstableZoneRiftLeakZoneCap = -5 };
        lo.Validate();
        check(hi.StabilizerExtensionDays == 7 && hi.StabilizerIntoxicationAmount == 1 && hi.RainDetectionRangeMultiplier == 1 && hi.RainNoiseMultiplier == 1 &&
              hi.RainPrecipitationThreshold == 1 && hi.TemporalStormDetectionBonus == 64 && hi.UnstableZoneStabilityThreshold == 1.5 &&
              hi.UnstableZoneMaxVariantMultiplier == 10 && hi.UnstableZoneRiftLeakThreshold == 1.5 && hi.UnstableZoneRiftLeakZoneCap == 100, "2.2 upper bounds");
        check(lo.StabilizerExtensionDays == .25 && lo.StabilizerIntoxicationAmount == 0 && lo.RainDetectionRangeMultiplier == .25 && lo.RainNoiseMultiplier == 0 &&
              lo.RainPrecipitationThreshold == .05 && lo.TemporalStormDetectionBonus == 0 && lo.UnstableZoneStabilityThreshold == 0 &&
              lo.UnstableZoneMaxVariantMultiplier == 1 && lo.UnstableZoneRiftLeakThreshold == 0 && lo.UnstableZoneRiftLeakZoneCap == 0, "2.2 lower bounds");
        foreach (var name in new[] { nameof(Config.StabilizerExtensionDays), nameof(Config.RainDetectionRangeMultiplier), nameof(Config.TemporalStormDetectionBonus),
                     nameof(Config.TemporalStormWakesDormantAnytime), nameof(Config.UnstableZoneMaxVariantMultiplier), nameof(Config.UnstableZoneRiftLeakEnabled) })
            check(StandaloneConfigStorage.FileFor(name) == StandaloneConfigStorage.MainFile, "main config: " + name);
        foreach (var name in new[] { nameof(Config.StabilizerIntoxicationAmount), nameof(Config.RainNoiseMultiplier), nameof(Config.RainPrecipitationThreshold),
                     nameof(Config.UnstableZoneStabilityThreshold), nameof(Config.UnstableZoneRiftLeakThreshold), nameof(Config.UnstableZoneRiftLeakZoneCap) })
            check(StandaloneConfigStorage.FileFor(name) == StandaloneConfigStorage.AdvancedFile, "advanced config: " + name);
        var names = new Dictionary<string, string> { ["stabilizerdays"] = nameof(Config.StabilizerExtensionDays),
            ["raindetection"] = nameof(Config.RainDetectionRangeMultiplier), ["stormdetection"] = nameof(Config.TemporalStormDetectionBonus),
            ["stormwakesdormant"] = nameof(Config.TemporalStormWakesDormantAnytime), ["unstablevariantmult"] = nameof(Config.UnstableZoneMaxVariantMultiplier),
            ["riftleak"] = nameof(Config.UnstableZoneRiftLeakEnabled) };
        check(names.All(p => AdminConfiguration.Keys.TryGetValue(p.Key, out var f) && f == p.Value), "2.2 /zombieconfig names");
        // 2.2.2: Bitter Poultice up to 3 uses, 24 in-game hours apart.
        check(c.StabilizerMaxUses == 3 && c.StabilizerMinIntervalHours == 24, "2.2.2 stabilizer defaults: 3 uses, 24 h apart");
        var shi = new Config { StabilizerMaxUses = 99, StabilizerMinIntervalHours = 9999 }; shi.Validate();
        var slo = new Config { StabilizerMaxUses = 0, StabilizerMinIntervalHours = -5 }; slo.Validate();
        var snan = new Config { StabilizerMinIntervalHours = double.NaN }; snan.Validate();
        check(shi.StabilizerMaxUses == 10 && shi.StabilizerMinIntervalHours == 168 && slo.StabilizerMaxUses == 1 &&
              slo.StabilizerMinIntervalHours == 0 && snan.StabilizerMinIntervalHours == 24, "2.2.2 stabilizer bounds");
        check(StandaloneConfigStorage.FileFor(nameof(Config.StabilizerMaxUses)) == StandaloneConfigStorage.MainFile &&
              StandaloneConfigStorage.FileFor(nameof(Config.StabilizerMinIntervalHours)) == StandaloneConfigStorage.AdvancedFile,
              "stabilizer uses in the main config, interval in advanced");
        check(AdminConfiguration.Keys.TryGetValue("stabilizeruses", out var su) && su == nameof(Config.StabilizerMaxUses), "/zombieconfig stabilizeruses");
        check(new NeutralEnvironment().Precipitation(0, 0, 0) == 0 && NeutralEnvironment.Instance.TemporalStability(0, 0, 0) == 1 &&
              !NeutralEnvironment.Instance.TemporalStormActive, "neutral environment fallback: dry, stable, no storm");
        check(new SeventhNightSystem().Environment is NeutralEnvironment, "no server: environment degrades to neutral");
    }
}
