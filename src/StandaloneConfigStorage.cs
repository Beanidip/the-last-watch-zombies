using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.Client;

namespace SeventhNightZombies;

/// <summary>
/// Unified The Last Watch Zombies: one gameplay config and one advanced config.
/// The old four split-mod JSON files are intentionally not loaded.
/// </summary>
public static class StandaloneConfigStorage
{
    public const string MainFile = "thelastwatchzombiesconfigmain.json";
    public const string AdvancedFile = "thelastwatchzombiesconfigadvanced.json";


    // Accept legacy JSON on read, but do not advertise inactive settings on write.
    public static readonly HashSet<string> RetiredKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(Config.LastWatchEnabled),
        nameof(Config.MaxNaturalZombiesPerPlayerPerNight),
        nameof(Config.AlphaFollowPlayerBreakChance),
        nameof(Config.NpcPlayerRetargetChance),
        nameof(Config.NpcPlayerRetargetIntervalSeconds),
        nameof(Config.DormantWakeRangeMultiplier),
        nameof(Config.RoamShambleSideDriftBlocks),
        nameof(Config.RoamShambleSpeedVariation),
        nameof(Config.LostTargetFollowThroughSeconds),
        nameof(Config.LostTargetTurnSeconds),
        nameof(Config.LostTargetTurnAngleDegrees),
        nameof(Config.LostTargetFollowThroughDistanceBlocks),
        nameof(Config.SiegeRepathDelaySeconds),
        nameof(Config.ManualHordeMinDistance),
        nameof(Config.ManualHordeMaxDistance),
        nameof(Config.HordeInitialFallbackMaxDistance),
        nameof(Config.HordeInitialRecoveryMaxDistance),
        nameof(Config.ZoneChangesBonusPerBlock),
        nameof(Config.ZoneHotspotBonus),
        nameof(Config.ZoneHotspotBlocksChanged),
        nameof(Config.ZoneAttractionMinBlocksChanged),
        // 2.6 turned players were replaced by survivor zombies (2.7).
        nameof(Config.TurnedPlayersEnabled),
        nameof(Config.TurnedPlayerTakesWornGear),
        // Removed fields: a saved value is ignored (or migrated, see Load).
        LegacyCorpseSmallHidesKey,
    };
    // Corpses dropped small raw hides until 2.0.10; rusty gears replaced them.
    public const string LegacyCorpseSmallHidesKey = "CorpseSmallHides";
    public static bool IsRetired(string name) => RetiredKeys.Contains(name);

    // Unified setting ownership for the user-facing main/advanced JSON files.
    public static readonly string[] LastWatchMainKeyOrder =
    {
        nameof(Config.ZombiePopDailyAddLimit),
        nameof(Config.DormantPopulationCap),
        nameof(Config.DormantReactivationPerZonePerDay),
        nameof(Config.DormantWakeBatchSize),
        nameof(Config.DormantWakeIntervalSeconds),
        nameof(Config.ZoneMigrationHour),
        nameof(Config.HordeMigrationMaxZoneSteps),
        nameof(Config.ZoneBaseDailyMigrationChance),
        nameof(Config.ZoneMaxDailyMigrationChance),
        nameof(Config.ZonePlayerPresenceBonus),
        nameof(Config.ZoneSettlementBonus),
        nameof(Config.ZoneStrongholdBonus),
        nameof(Config.ZoneBonfireAttractionBonus),
        nameof(Config.ZoneStonePathBonusPerBlock),
        nameof(Config.ZoneDeathBonusPerDeath),
        nameof(Config.ZoneTraderDormantSeed),
        nameof(Config.ZoneMigrationChatAnnouncement),
        nameof(Config.ZoneBellRangeZones),
        nameof(Config.ZoneBellOverrunThreshold),
        nameof(Config.ZoneFarmAnimalThreshold),
        nameof(Config.ZoneFarmAnimalAttractionBonus),
        nameof(Config.ZoneFireActivityBonus),
    };
    public static readonly HashSet<string> LastWatchMainKeys =
        new(LastWatchMainKeyOrder, StringComparer.OrdinalIgnoreCase);

    public static readonly HashSet<string> MainKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(Config.GrabberSpawnChance), nameof(Config.HiveSpawnChance),
        nameof(Config.ScreamerSpawnChance), nameof(Config.BloaterSpawnChance),
        nameof(Config.AlphaSpawnChance),
        nameof(Config.GrabberLeapCooldownSeconds), nameof(Config.HiveBeeCooldownSeconds),
        nameof(Config.BloaterBurstRadius), nameof(Config.BloaterBurstDamage),
        nameof(Config.BloaterRotDrop), nameof(Config.BloaterPoisonSeconds),
        nameof(Config.BloaterPoisonDamagePerSecond),
        nameof(Config.MaxActiveZombies),
        nameof(Config.ZombieSpawnNightOnly),
        nameof(Config.ZombieSpawnHordeNightOnly),
        nameof(Config.AmbientSpawnRequiresNight),
        nameof(Config.NightStartsAtHour),
        nameof(Config.NightEndsAtHour),
        nameof(Config.AmbientSpawnChancePerSecond),
        nameof(Config.SpawnMaxLightLevel),
        nameof(Config.SpawnMinDistance),
        nameof(Config.SpawnMaxDistance),
        nameof(Config.SpawnAlphaOnPlayerDeath),
        nameof(Config.ZombieIdleDespawnSeconds),
        nameof(Config.NpcTraderInterestSeconds),
        nameof(Config.ZombieStayActiveNearPlayers),
        nameof(Config.ZombieKeepActiveRadiusBlocks),
        nameof(Config.ZombiePresenceCheckSeconds),
        nameof(Config.ZombieLostTargetPursuitSeconds),
        nameof(Config.HordeEveryDays),
        nameof(Config.HordeStartHour),
        nameof(Config.HordeMinutesBeforeStartHour),
        nameof(Config.HordeDurationSeconds),
        nameof(Config.HordeWaveIntervalSeconds),
        nameof(Config.HordeInitialMinZombiesPerPlayer),
        nameof(Config.HordeWaveMinZombiesPerPlayer),
        nameof(Config.HordeWaveMaxZombiesPerPlayer),
        nameof(Config.HordeSpawnIgnoreLightLevel),
        nameof(Config.HordeSpawnsInClaims),
        nameof(Config.HordeInitialRetrySeconds),
        nameof(Config.HordeInitialRetryWindowSeconds),
        nameof(Config.BlockBreakingEnabled),
        nameof(Config.BlockBreakIntervalSeconds),
        nameof(Config.BlockBreakChance),
        nameof(Config.HordeBlockBreakChance),
        nameof(Config.NonHordeBlockReinforcementDamage),
        nameof(Config.HordeBlockReinforcementDamage),
        nameof(Config.ProtectClaims),
        nameof(Config.ProtectReinforcedBlocks),
        nameof(Config.HordeOpensDoors),
        nameof(Config.AttackDamage),
        nameof(Config.AttackCooldownSeconds),
        nameof(Config.MoveSpeed),
        nameof(Config.AlphaSpeedMultiplier),
        nameof(Config.AlphaAttackDamageMultiplier),
        nameof(Config.DetectionRange),
        nameof(Config.HordeDetectionRange),
        nameof(Config.AlphaDetectionRangeBonus),
        nameof(Config.NpcPlayerRetargetChance),
        nameof(Config.NpcPlayerRetargetIntervalSeconds),
        nameof(Config.TargetWhitelist),
        nameof(Config.TargetBlacklist),
        nameof(Config.IgnoreVanillaAnimals),
        nameof(Config.CorpseDelaySeconds),
        nameof(Config.CorpseRot),
        nameof(Config.CorpseBones),
        nameof(Config.CorpseRustyGears),
        nameof(Config.AlphaFuneralMaskChanceDenominator),
        nameof(Config.AlphaFuneralMaskItemCodes),
        nameof(Config.FuneralMask1Durability),
        nameof(Config.OtherFuneralMaskDurability),
        nameof(Config.NormalHitsToInfect),
        nameof(Config.AlphaHitsToInfect),
        nameof(Config.HitWindowSeconds),
        nameof(Config.InfectionTickSeconds),
        nameof(Config.InfectionDamagePerTick),
        nameof(Config.InfectionFatalEnabled),
        nameof(Config.InfectionFatalDays),
        nameof(Config.CureDosesRequired),
        nameof(Config.CureDoseIntervalDays),
        nameof(Config.CureStartWindowDays),
        nameof(Config.InfectionPauseWhileOffline),
        nameof(Config.StabilizerExtensionDays),
        nameof(Config.StabilizerMaxUses),
        nameof(Config.HordeEntityEnabled),
        nameof(Config.HordeEntityMembers),
        nameof(Config.HordeEntityHealth),
        nameof(Config.HordeEntityDormantThreshold),
        nameof(Config.HordeEntityMaxActive),
        nameof(Config.RainDetectionRangeMultiplier),
        nameof(Config.TemporalStormDetectionBonus),
        nameof(Config.TemporalStormWakesDormantAnytime),
        nameof(Config.UnstableZoneMaxVariantMultiplier),
        nameof(Config.UnstableZoneRiftLeakEnabled),
        nameof(Config.HordeSpawnIgnoreSunLight),
        nameof(Config.DormantWakeBeforeAmbient),
        nameof(Config.BloaterReinforcementDamage),
        nameof(Config.TreatedInfectionTickSeconds),
        nameof(Config.CurePsychedelicEnabled),
        nameof(Config.SurvivorZombieOnPlayerDeath),
        nameof(Config.SurvivorZombieOnInfectedDeath),
        nameof(Config.SurvivorZombieTakesClothing),
        nameof(Config.SurvivorZombieRiseSeconds),
        nameof(Config.SurvivorZombieAnyHourWakeBlocks),
        nameof(Config.RespectWorldMonsterSettings),
        nameof(Config.DeadSettleByDay),
        nameof(Config.SleepDangerBlocks),
        nameof(Config.StoredZombiesPerExtraPlayer),
        nameof(Config.ActiveZombiesPerExtraPlayer),
        nameof(Config.ActiveZombieCeiling),
        nameof(Config.HordeGrowthEvery),
        nameof(Config.HordeGrowthMaxPerWave),
        nameof(Config.HeldGroundEnabled),
        nameof(Config.HeldGroundMinimum),
        nameof(Config.HordeSiegesClaims),
        nameof(Config.SprintDetectionRangeMultiplier),
        nameof(Config.HiddenDetectionRangeMultiplier),
    };

    public static bool MainOwns(string key) => MainKeys.Contains(key) || LastWatchMainKeys.Contains(key) ||
        key.Equals("zombiepopdailyaddlimit", StringComparison.OrdinalIgnoreCase);
    public static string FileFor(string fieldName) => MainOwns(fieldName) ? MainFile : AdvancedFile;

    private static void Overlay(Config target, JObject json)
    {
        if (json != null) JsonConvert.PopulateObject(json.ToString(), target);
    }

    // Starting with v1.6.18, admins delete old config files before updating.
    // Never import settings from the obsolete monolithic config.
    public static Config Load(ICoreServerAPI api) => Load(api, out _);

    // A config file that cannot be read (bad JSON, a wrong value type, a locked
    // file) must never stop the mod: an unstarted mod system makes every zombie
    // entity fail to initialize and the engine then deletes them from their
    // chunks. Unreadable files are skipped (defaults used instead) and reported
    // through `failedFiles`; the caller must not rewrite them, so the admin's
    // edits survive until the typo is fixed.
    public static Config Load(ICoreServerAPI api, out List<string> failedFiles)
    {
        failedFiles = new List<string>();
        var advanced = TryRead(api, AdvancedFile, failedFiles);
        var main = TryRead(api, MainFile, failedFiles);
        var settings = new Config();
        Overlay(settings, advanced);
        Overlay(settings, main);
        MigrateCorpseDrops(settings, advanced, main);
        MigrateInstabilityDefaults(settings, advanced, main);
        MigrateEyeBandageIds(settings);
        return settings;
    }

    // 2.2.0 measured instability from 0 stability, which surface ground never
    // reaches, so its defaults (0.85 / 0.7) made the feature inert. Files
    // written by 2.2.0 have no UnstableZoneStabilityFloor key: there, values
    // still equal to the 2.2.0 defaults move to the 2.2.1 defaults. Any other
    // value is the admin's choice and is kept. Once saved, the floor key
    // exists and this never runs again.
    public static void MigrateInstabilityDefaults(Config settings, params JObject[] files)
    {
        if (files.Any(f => f?.Properties().Any(p => p.Name.Equals(nameof(Config.UnstableZoneStabilityFloor),
                StringComparison.OrdinalIgnoreCase)) == true)) return;
        var defaults = new Config();
        if (settings.UnstableZoneStabilityThreshold == 0.85)
            settings.UnstableZoneStabilityThreshold = defaults.UnstableZoneStabilityThreshold;
        if (settings.UnstableZoneRiftLeakThreshold == 0.7)
            settings.UnstableZoneRiftLeakThreshold = defaults.UnstableZoneRiftLeakThreshold;
    }

    // Until 2.10.1 two item numbers from one old world marked "eye bandages".
    // Item numbers differ per world, so elsewhere they muted whoever wore some
    // other item; vanilla's bandages are now known by name. The old default
    // pair is dropped once; any other list is the admin's and is kept.
    public static void MigrateEyeBandageIds(Config settings)
    {
        if (settings.EyeBandageIdsVersion >= 1) return;
        if (settings.QuietEyeBandageItemIds?.SequenceEqual([3889, 3890]) == true) settings.QuietEyeBandageItemIds = [];
        settings.EyeBandageIdsVersion = 1;
    }

    static JObject TryRead(ICoreAPI api, string file, List<string> failed)
    {
        try
        {
            var json = api.LoadModConfig<JObject>(file);
            // Prove every value fits its field before accepting the file.
            if (json != null) JsonConvert.PopulateObject(json.ToString(), new Config());
            return json;
        }
        catch (Exception ex)
        {
            failed.Add(file);
            api.Logger.Error("The Last Watch Zombies: could not read ModConfig/{0} ({1}). Using default values for every setting in that file " +
                "and leaving the file untouched; fix it and restart the game or server.", file, ex.Message);
            return null;
        }
    }

    // One-time carry-over: an admin-chosen small-hide count becomes the rusty
    // gear count, unless the new key is already present. The old key is then
    // dropped by Save because it is retired.
    public static void MigrateCorpseDrops(Config settings, params JObject[] files)
    {
        if (files.Any(f => f?.Properties().Any(p => p.Name.Equals(nameof(Config.CorpseRustyGears),
                StringComparison.OrdinalIgnoreCase)) == true)) return;
        foreach (var file in files.Reverse())
        {
            var legacy = file?.Properties().FirstOrDefault(p =>
                p.Name.Equals(LegacyCorpseSmallHidesKey, StringComparison.OrdinalIgnoreCase));
            if (legacy == null || legacy.Value.Type != JTokenType.Integer) continue;
            settings.CorpseRustyGears = (int)legacy.Value;
            return;
        }
    }

    public static Config LoadClient(ICoreClientAPI api)
    {
        var settings = new Config();
        // As on the server: a typo in a file costs its values, not the mod.
        foreach (string file in new[] { AdvancedFile, MainFile })
            Overlay(settings, TryRead(api, file, new List<string>()));
        return settings;
    }

    public static void Save(ICoreServerAPI api, Config settings)
    {
        var main = new JObject();
        var advanced = new JObject();
        foreach (var prop in JObject.FromObject(settings).Properties())
        {
            if (IsRetired(prop.Name)) continue;
            (MainOwns(prop.Name) ? main : advanced)[prop.Name] = prop.Value.DeepClone();
        }
        api.StoreModConfig(main, MainFile);
        api.StoreModConfig(advanced, AdvancedFile);
    }
}
