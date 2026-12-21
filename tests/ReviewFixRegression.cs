using Newtonsoft.Json;
using SeventhNightZombies;

// 2.7 whole-mod review fixes.
public static class ReviewFixRegression
{
    public static void Run(Action<bool, string> check)
    {
        // Zone pins: "/zombiepin set <pin> spawns 0" must survive a save/load.
        var settings = new JsonSerializerSettings { DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate };
        var pin = ZonePins.Create("t", ZonePinType.Threat, new WatchZone(0, 1, 2));
        pin.SpawnMultiplier = 0;
        var back = JsonConvert.DeserializeObject<ZonePinRecord>(JsonConvert.SerializeObject(pin, settings))!;
        check(back.SpawnMultiplier == 0, "review: a pin's spawns 0 survives a save and reload");
        var plain = ZonePins.Create("s", ZonePinType.Safe, new WatchZone(0, 0, 0));
        plain.Strength = 1; plain.SpawnMultiplier = 1;
        back = JsonConvert.DeserializeObject<ZonePinRecord>(JsonConvert.SerializeObject(plain, settings))!;
        check(back.SpawnMultiplier == 1 && back.Strength == 1, "review: default pin values still reload as 1");
        var save = JsonConvert.DeserializeObject<LastWatchSave>(JsonConvert.SerializeObject(new LastWatchSave { LastDailyRoll = 0 }, settings))!;
        check(save.LastDailyRoll == 0, "review: a daily roll on day 0 is remembered");

        // Horde start window: a 0-minute lead or a time jump past the start hour no longer skips the night.
        var c = new Config { HordeStartHour = 20, HordeMinutesBeforeStartHour = 0 };
        check(SeventhNightSystem.InHordeStartWindow(20.5, c), "review: a 0-minute lead still starts the horde");
        check(!SeventhNightSystem.InHordeStartWindow(19.9, c), "review: never before the lead time");
        c = new Config();
        check(SeventhNightSystem.InHordeStartWindow(17.95, c) && SeventhNightSystem.InHordeStartWindow(23.5, c) &&
              !SeventhNightSystem.InHordeStartWindow(17.5, c), "review: default window runs from 5 minutes before 18:00 until midnight");

        // Running horde survives a restart.
        var bytes = SeventhNightSystem.EncodeHordeRemaining(120_000, 30_000);
        check(bytes.Length == 16 && BitConverter.ToInt64(bytes, 0) == 120_000 && BitConverter.ToInt64(bytes, 8) == 30_000,
            "review: remaining horde time is saved");
        check(BitConverter.ToInt64(SeventhNightSystem.EncodeHordeRemaining(-5, -5), 0) == 0, "review: negative remaining time is clamped");

        // Dormant survivor journal only trusted for the save it belongs to.
        var saved = new StoredSurvivorSnapshot { SaveToken = "a" };
        var journal = new StoredSurvivorSnapshot { SaveToken = "a" };
        check(SeventhNightSystem.ChooseSurvivorSnapshot(saved, journal, out bool ignored) == journal && !ignored,
            "review: journal used when it matches the loaded save");
        journal.SaveToken = "b";
        check(SeventhNightSystem.ChooseSurvivorSnapshot(saved, journal, out ignored) == saved && ignored,
            "review: a restored backup uses its own survivors, not a later journal");
        check(SeventhNightSystem.ChooseSurvivorSnapshot(null, new StoredSurvivorSnapshot(), out ignored) != null && !ignored,
            "review: a crash before the first world save still uses the journal");
        check(SeventhNightSystem.ChooseSurvivorSnapshot(null, journal, out ignored) == null && ignored,
            "review: a pre-2.7 backup ignores a journal from a later save");
        check(SeventhNightSystem.ChooseSurvivorSnapshot(saved, null, out ignored) == saved && !ignored, "review: no journal, save copy");

        // Source guards for paths the fake server cannot drive.
        string Src(string f) => File.ReadAllText(Path.Combine(Repo(), "src", f));
        string core = Src("SeventhNightSystem.cs");
        int alpha = core.IndexOf("bool TrySpawnDeathAlpha", StringComparison.Ordinal);
        string alphaBody = core.Substring(alpha, core.IndexOf("void OnDisconnect", alpha, StringComparison.Ordinal) - alpha);
        check(alphaBody.Contains("Claims.Get(feet)") && alphaBody.Contains(".IsSafe"), "review: death Alphas respect claims and Safe pins");
        string zones = Src("LastWatchZones.cs");
        check(!zones.Contains("if (!player.InventoryManager.TryGiveItemstack(stack))"), "review: /zombieween drops a partially given cure");
        check(core.Contains("RestoreHorde();") && core.Contains("SaveHordeRemaining();"), "review: horde resume is wired into load and save");
    }

    static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "modinfo.json"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }
}
