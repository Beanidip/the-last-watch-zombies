using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeventhNightZombies;

public partial class SeventhNightSystem : ModSystem
{
    internal readonly HashSet<int> SharpenedStakeBlockIds = new();
    internal int LooseStickBlockId;
    internal readonly WorkBudget StakeScanBudget = new();
    public const string InfectionKey = "seventhnight-infection-seconds";
    // Seconds between poison ticks belong to server-only saved entity Attributes.
    // The watched marker above remains for clients, infection checks and old worlds,
    // but no longer dirties the entire player watched tree every server tick.
    internal const string InfectionServerClockKey = "seventhnight-infection-clock-server";
    private const string LegacyPoulticeKey = "seventhnight-honeysulfur-slowed";
    public const string InfectionStartDayKey = "seventhnight-infected-at-day";
    public const string CureDosesKey = "seventhnight-cure-doses";
    public const string CureLastDoseDayKey = "seventhnight-last-cure-dose-day";
    // Added in 2.0.10. Older saves with doses but no record are estimated from
    // the last dose (see FirstDoseDay), never backdated past infection.
    public const string CureFirstDoseDayKey = "seventhnight-first-cure-dose-day";
    // Server-only (Entity.Attributes): calendar day the infected player was last
    // online. Used to pause infection deadlines while offline (2.1).
    public const string InfectionLastSeenDayKey = "seventhnight-infection-last-seen-day";
    // Server-only bool: a Bitter Poultice was used on the current infection.
    // Pre-2.2.2 saves: one-use flag. Still read (counts as one use) and cleared.
    public const string StabilizerUsedKey = "seventhnight-stabilizer-used";
    public const string StabilizerUsesKey = "seventhnight-stabilizer-uses";
    public const string StabilizerLastDayKey = "seventhnight-stabilizer-last-day";
    // Weather / temporal-stability lookups (vanilla on a live server, neutral
    // otherwise); tests substitute a fake.
    IEnvironmentProbe environment;
    public IEnvironmentProbe Environment
    {
        get => environment ??= Server?.ModLoader != null
            ? new VanillaEnvironmentProbe(Server) : NeutralEnvironment.Instance;
        set => environment = value;
    }
    // Cached once per 1 s core tick (RefreshTemporalStorm).
    public bool TemporalStormActive { get; private set; }
    public void RefreshTemporalStorm() => TemporalStormActive = Environment.TemporalStormActive;
    // A temporal storm may let dormant zombies wake outside the normal schedule.
    public bool StormWakeBypassActive => TemporalStormActive && Settings.TemporalStormWakesDormantAnytime;
    // Window for dormant reactivation: the automatic schedule, or an active
    // temporal storm (TemporalStormWakesDormantAnytime). Pause always wins.
    public bool DormantWakeWindowOpen() => Server != null && !SpawnsPaused && GraceDaysLeft <= 0 &&
        (AutomaticSpawnWindowOpen() || StormWakeBypassActive);
    // Players whose offline shift has been applied this session.
    readonly HashSet<string> infectionClockResumed = new();
    // Set on zombies a horde wave placed; they keep it for life.
    public const string HordeSpawnKey = "seventhnight-horde-spawn";
    public const string QuietBandageKey = "seventhnight-quiet-bandage";
    public Config Settings = new();
    public readonly WorkProfiler Profiler = new();
    public readonly WorkBudget AiBudget = new();
    // Number of path searches waiting in the engine's shared async queue.
    // 0 when the engine system is missing (tests, unusual servers).
    internal Func<int> PathQueueDepth = () => 0;
    readonly ZombieMaskService masks = new();
    readonly RotCoveredTunicService tunics = new();
    public ICoreServerAPI Server;
    public IZombiePopulation Population { get; private set; }
    public IZombieWorldDirector WorldDirector { get; private set; }
    // Vanilla reinforcement registry (lazily resolved); tests may substitute it.
    IReinforcementAccess reinforcementAccess;
    public IReinforcementAccess Reinforcement
    {
        get
        {
            if (reinforcementAccess == null && Server?.ModLoader?.GetModSystem<ModSystemBlockReinforcement>() is { } vanilla)
                reinforcementAccess = new VanillaReinforcementAccess(vanilla);
            return reinforcementAccess;
        }
        set => reinforcementAccess = value;
    }
    // One zone director owns all ambient and dormant population accounting.
    IZombieWorldDirector AmbientDirector => WorldDirector;
    public override double ExecuteOrder() => 0.2;
    bool populationLoaded;
    void LoadPopulation()
    {
        try { LoadStakeTimers(); Population.Load(); LoadTurned(); LoadStoredSurvivors(); RebuildActiveZombieRegistry(); populationLoaded = true; }
        catch
        {
            // Event callbacks can be caught and ignored by the engine. Explicitly
            // stop instead of continuing with an empty/uninitialized population.
            // Schedule shutdown on the server loop: stopping synchronously inside
            // world-loading callbacks can leave the engine's startup pipeline stuck.
            Server.Event.RegisterCallback(_ => Server.Server.ShutDown(), 1);
            throw;
        }
        // Optional: a horde that cannot be resumed is only a missed event.
        try { RestoreHorde(); RestoreHordeRecord(); }
        catch (Exception ex) { Server.Logger.Error("The Last Watch Zombies: could not resume the running horde: " + ex.Message); }
    }
    // A running horde is timed in World.ElapsedMilliseconds, which restarts at 0
    // with the server. Its remaining time is saved so a restart mid-horde
    // resumes it (the night is already marked done, so it would never restart).
    const string HordeRemainingKey = "seventhnight-horde-remaining";
    internal static byte[] EncodeHordeRemaining(long remainingMs, long nextWaveMs)
    {
        var bytes = new byte[16];
        BitConverter.GetBytes(Math.Max(0, remainingMs)).CopyTo(bytes, 0);
        BitConverter.GetBytes(Math.Max(0, nextWaveMs)).CopyTo(bytes, 8);
        return bytes;
    }
    void SaveHordeRemaining()
    {
        long now = Server.World.ElapsedMilliseconds;
        Server.WorldManager.SaveGame.StoreData(HordeRemainingKey,
            Horde ? EncodeHordeRemaining(hordeUntilMs - now, nextHordeWaveMs - now) : Array.Empty<byte>());
    }
    void RestoreHorde()
    {
        var data = Server.WorldManager.SaveGame.GetData(HordeRemainingKey);
        if (data?.Length != 16) return;
        long remaining = BitConverter.ToInt64(data, 0), wave = BitConverter.ToInt64(data, 8);
        long max = (long)(Settings.HordeDurationSeconds * 1000);
        if (remaining <= 0) return;
        long now = Server.World.ElapsedMilliseconds;
        hordeUntilMs = now + Math.Min(remaining, max);
        nextHordeWaveMs = now + Math.Clamp(wave, 0, (long)(Settings.HordeWaveIntervalSeconds * 1000));
        lastHorde = true;
        Server.Logger.Notification("The Last Watch Zombies: resumed the horde that was running at shutdown ({0:0} s left).",
            (hordeUntilMs - now) / 1000.0);
    }

    void SavePopulation()
    {
        if (!populationLoaded) return;
        SaveStakeTimers();
        try { SaveHordeRemaining(); SaveHordeRecord(); }
        catch (Exception ex) { Server.Logger.Error("The Last Watch Zombies: saving the running horde failed: " + ex.Message); }
        Population.Save();
        // Informational list; never let it block the population save above.
        try { SaveTurned(); }
        catch (Exception ex) { Server.Logger.Error("The Last Watch Zombies: saving the turned-player list failed: " + ex.Message); }
        // Dormant survivors carry belongings: a failure here must be loud.
        try { SaveStoredSurvivors(); }
        catch (Exception ex) { Server.Logger.Error("The Last Watch Zombies: saving dormant survivor zombies failed: " + ex); }
    }

    // O(1) active cap ledger. No per-second living-entity recount.
    // We rebuild once at world load and update via spawn/load/death/despawn.
    // Each entry is the creature's weight: 1 for a zombie, the bodies still
    // standing for a horde (2.3), so a full horde uses 10 of the cap.
    readonly Dictionary<long, int> activeZombieWeights = new();
    readonly HashSet<long> activeHordeIds = new();
    int activeZombieWeightSum;
    public int ActiveZombieCount => activeZombieWeightSum;
    public int ActiveHordeCount => activeHordeIds.Count;
    public bool ActiveZombieCapReached => Settings.MaxActiveZombies > 0 && activeZombieWeightSum >= ActiveCap;
    // Whether `weight` more active slots fit under the cap.
    public bool ActiveZombieRoomFor(int weight) => Settings.MaxActiveZombies <= 0 ||
        activeZombieWeightSum + weight <= ActiveCap;
    void SetActiveWeight(Zombie z)
    {
        int weight = Math.Max(1, z.ActiveWeight);
        if (activeZombieWeights.TryGetValue(z.EntityId, out int old)) activeZombieWeightSum -= old;
        activeZombieWeights[z.EntityId] = weight;
        activeZombieWeightSum += weight;
        if (z is HordeZombie) activeHordeIds.Add(z.EntityId);
    }
    void ClearActiveLedger()
    {
        activeZombieWeights.Clear();
        activeHordeIds.Clear();
        activeZombieWeightSum = 0;
    }
    void TrackZombie(Entity entity)
    {
        if (entity is Zombie z && z.EntityId > 0 && z.Alive && !z.IsDormant)
            SetActiveWeight(z);
        Population.OnLoaded(entity);
        DedupeLoadedSurvivor(entity);
        TrackTurned(entity);
    }
    public void UntrackActiveZombie(Zombie zombie)
    {
        if (zombie == null) return;
        if (activeZombieWeights.Remove(zombie.EntityId, out int old)) activeZombieWeightSum -= old;
        activeHordeIds.Remove(zombie.EntityId);
    }
    // A horde losing bodies frees active slots straight away.
    public void RefreshActiveWeight(Zombie zombie)
    {
        if (zombie != null && activeZombieWeights.ContainsKey(zombie.EntityId)) SetActiveWeight(zombie);
    }
    // Loaded, living hordes (a handful at most, HordeEntityMaxActive).
    public IEnumerable<HordeZombie> ActiveHordes()
    {
        var loaded = Server?.World?.LoadedEntities;
        if (loaded == null) yield break;
        foreach (long id in activeHordeIds)
            if (loaded.TryGetValue(id, out var e) && e is HordeZombie h && h.Alive) yield return h;
    }
    void RebuildActiveZombieRegistry()
    {
        ClearActiveLedger();
        var loaded = Server.World.LoadedEntities;
        if (loaded == null) return;
        foreach (var zombie in loaded.Values.OfType<Zombie>())
            if (zombie.Alive && !zombie.IsDormant && zombie.EntityId > 0)
                SetActiveWeight(zombie);
    }
    // Schedule options are centralized so standalone and Last Watch share rules.
    public bool AutomaticSpawnWindowOpen()
    {
        if (Server == null || SpawnsPaused || GraceDaysLeft > 0) return false;
        if (!Settings.ZombieSpawnNightOnly && !Settings.ZombieSpawnHordeNightOnly) return true;
        return Rules.CanAutomaticallySpawn(OutbreakDays, Server.World.Calendar.TotalDays, Settings);
    }
    bool AmbientSpawnWindowOpen() => AutomaticSpawnWindowOpen() &&
        (!Settings.AmbientSpawnRequiresNight || Rules.IsNight(Server.World.Calendar.TotalDays, Settings));
    // Detection with weather: rain at the zombie shortens it, a temporal storm
    // extends it. Precipitation is sampled only here (budgeted prey scans).
    public float EffectiveDetectionRange(bool alpha, double x, double y, double z) =>
        (float)Rules.WeatherDetectionRange(DetectionRange(alpha), Environment.Precipitation(x, y, z),
            TemporalStormActive && !Horde, Settings); // a storm adds nothing to a horde's 80 blocks
    public float DetectionRange(bool alpha) => (Horde ? Settings.HordeDetectionRange : Settings.DetectionRange)
        + (alpha ? Settings.AlphaDetectionRangeBonus : 0);
    // The Last Watch stores dormant populations; loaded zombie entities are
    // managed by the engine without a separately calculated active total.
    // XYZ contains InternalY (dimension offset). These callers carry dimension
    // separately, so terrain/spawn/storage coordinates must use local Y.
    public static Vec3d LocalPosition(EntityPos pos) => new(pos.X, pos.Y, pos.Z);
    // Track bites from regular and Alpha Zombies separately, so the 4/2
    // thresholds do not mix when both types attack the same player.
    readonly Dictionary<(string PlayerUid, bool Alpha), Queue<double>> hits = new();
    // Capture only death coordinates during the death animation. Spawn the Alpha
    // after a successful normal respawn, never while the death camera is active.
    // Infected: an infected player who did not rise as a survivor zombie (e.g.
    // survivor zombies switched off). Their Alpha ignores the death-Alpha
    // switch and the night-only schedule, but never pause, the cap or claims.
    readonly Dictionary<string, (Vec3d Position, int Dimension, bool Infected)> pendingDeathAlphas = new();
    long tickId, hordeSliceId;
    // Only dormant returns use a fixed cadence: ambient zombies use a vanilla-style probability roll.
    readonly SpawnRetryBackoff spawnRetry = new();
    public string ZoneSpawnStatus(WatchZone zone)
    {
        if (SpawnsPaused) return "all zombie spawns PAUSED; /zombieunpause to resume";
        if (GraceDaysLeft is > 0 and var grace) return $"the world's monster grace timer holds the dead back for {grace:0.0} more day(s)";
        if (!AutomaticSpawnWindowOpen())
            return StormWakeBypassActive ? "temporal storm: dormant zombies may wake at any hour (block light still protects)"
                : "automatic schedule closed (night/horde settings)";
        if (ActiveZombieCapReached) return "active population cap reached";
        long now = Server.World.ElapsedMilliseconds;
        string retry = spawnRetry.RemainingSeconds(zone, now) is var seconds && seconds > 0
            ? $"; placement retry in {seconds}s" : "";
        if (WorldDirector is LastWatchZones pinned && pinned.PinEffect(zone).IsSafe)
            return "Safe zone pin: no ambient spawns, wakes or horde waves here";
        if (!ZoneMayAddActive(zone)) return "this zone already holds its fair share of the active cap; others go first";
        if (WorldDirector?.AmbientWaitsForDormant(zone) == true)
            return "dormant first: stored zombies wake before new ambient ones; light/terrain/claims checked at placement" + retry;
        if (WorldDirector is LastWatchZones zones && zones.AmbientSlotsRemaining(zone) > 0)
        {
            if (Settings.AmbientSpawnRequiresNight && !Rules.IsNight(Server.World.Calendar.TotalDays, Settings))
                return "ambient waiting for night; dormant waiting for ambient allowance";
            return $"ambient first: {zones.AmbientSlotsRemaining(zone)} slots remaining; dormant waiting" + retry;
        }
        if (Population?.HasDormantInZone(zone) != true) return "ambient exhausted; dormant pool empty";
        if (WorldDirector?.CanReactivateDormant(zone) != true) return "daily dormant allowance exhausted";
        return "dormant reactivation eligible; light/terrain/claims checked at placement" + retry;
    }
    double dormantWakeTimer;
    // One cheap Survival-player snapshot serves all zombie presence guards.
    readonly List<(double X, double Y, double Z, int Dimension)> presencePlayers = new();
    long nextPresenceSnapshotMs = -1;
    void RefreshPresenceSnapshot()
    {
        if (Server == null) return;
        long now = Server.World.ElapsedMilliseconds;
        if (now < nextPresenceSnapshotMs && now >= nextPresenceSnapshotMs - 10000) return;
        presencePlayers.Clear();
        foreach (var player in Server.World.AllOnlinePlayers)
        {
            var entity = player.Entity;
            if (entity == null || !entity.Alive || !IsTarget(entity)) continue;
            presencePlayers.Add((entity.Pos.X, entity.Pos.Y, entity.Pos.Z, entity.Pos.Dimension));
        }
        nextPresenceSnapshotMs = now + 5000;
    }
    public bool HasNearbySurvivalPlayer(Vec3d zombiePosition, int dimension, double radius)
    {
        if (Server == null || !Settings.ZombieStayActiveNearPlayers) return false;
        RefreshPresenceSnapshot();
        double radiusSquared = radius * radius;
        foreach (var player in presencePlayers)
        {
            if (player.Dimension != dimension || Math.Abs(player.Y - zombiePosition.Y) > 32) continue;
            double dx = player.X - zombiePosition.X, dz = player.Z - zombiePosition.Z;
            if (dx * dx + dz * dz <= radiusSquared) return true;
        }
        return false;
    }
    long lastSpawnDebugLogMs = -60000;
    long hordeUntilMs;
    long nextHordeWaveMs;
    long nextInitialHordeRetryMs;
    long initialHordeRetryUntilMs;
    // When an opening horde wave is short, keep trying for the missing zombies
    // rather than silently waiting three minutes for the next normal wave.
    readonly Dictionary<string, int> pendingOpeningZombies = new();
    long lastNaturalHordeNight = -1;
    bool lastHorde;
    double? dayOrigin;
    public double OutbreakDays
    {
        get
        {
            if (dayOrigin == null)
            {
                var stored = Server.WorldManager.SaveGame.GetData("seventhnight-day-origin");
                dayOrigin = stored?.Length == 8 ? BitConverter.ToDouble(stored, 0) : Math.Floor(Server.World.Calendar.TotalDays);
                Server.WorldManager.SaveGame.StoreData("seventhnight-day-origin", BitConverter.GetBytes(dayOrigin.Value));
            }
            return Server.World.Calendar.TotalDays - dayOrigin.Value;
        }
    }
    // Natural and commanded hordes both last exactly HordeDurationSeconds
    // of elapsed real-world time (while the world is running).
    public bool Horde => Server != null && Server.World.ElapsedMilliseconds < hordeUntilMs;

    public override void Start(ICoreAPI api)
    {
        api.RegisterEntity("SeventhNightZombie", typeof(Zombie));
        api.RegisterEntity("SeventhNightHorde", typeof(HordeZombie));
        api.RegisterEntity("SeventhNightTurnedZombie", typeof(TurnedZombie));
        api.RegisterEntity("SeventhNightSurvivorZombie", typeof(SurvivorZombie));
        api.RegisterEntityBehaviorClass("survivorinventory", typeof(EntityBehaviorSurvivorInventory));
        api.RegisterEntityBehaviorClass("lastwatchhordebodies", typeof(HordeBodiesBehavior));
        api.RegisterEntityBehaviorClass("lastwatchtemporaryswarm", typeof(TemporaryZombieSwarm));
        api.RegisterItemClass("SeventhNightInfectionCure", typeof(ItemInfectionCure));
        api.RegisterItemClass("SeventhNightBitterPoultice", typeof(ItemBitterPoultice));
        CompatibilityHooks.Install(api);
    }
    public override void AssetsFinalize(ICoreAPI api)
    {
        RotTunicVisuals.InheritGrassShirt(api);
    }

    public override void StartClientSide(Vintagestory.API.Client.ICoreClientAPI api)
    {
        // No settings are read here. The server sends its item types, with the mask
        // durabilities set in StartServerSide, to every client that joins.
        CompatibilityHooks.ClientApi = api;
    }
    public override void StartServerSide(ICoreServerAPI api)
    {
        Server = api;
        var pathfinder = api.ModLoader.GetModSystem<Vintagestory.Essentials.PathfindingAsync>();
        if (pathfinder != null) PathQueueDepth = () => pathfinder.PathfinderTasks.Count;
        SharpenedStakeBlockIds.Clear();
        foreach (var block in api.World.Blocks)
            if (PalisadeTrapRules.Matches(block?.Code)) SharpenedStakeBlockIds.Add(block.Id);
        LooseStickBlockId = api.World.GetBlock(new AssetLocation("game:loosestick-free"))?.Id ?? 0;
        if (SharpenedStakeBlockIds.Count != 4 || LooseStickBlockId <= 0)
            api.Logger.Warning("Zombie stakes: expected four directional stakes and game:loosestick-free; found {0} orientations, remnant ID {1}.", SharpenedStakeBlockIds.Count, LooseStickBlockId);
        SpawnsPaused = api.WorldManager.SaveGame.GetData(SpawnPauseKey)?.FirstOrDefault() == 1;
        RegisterVariantCommands(api);
        var lastNight = api.WorldManager.SaveGame.GetData("seventhnight-last-natural-horde-night");
        if (lastNight?.Length == sizeof(long)) lastNaturalHordeNight = BitConverter.ToInt64(lastNight, 0);
        // Standalone server owners use only the two current configuration files.
        Settings = StandaloneConfigStorage.Load(api, out var unreadableConfigFiles);
        // One unified mod: zones and dormant populations are mandatory, never an optional handoff.
        Settings.LastWatchEnabled = true;
        // Merged config values are authoritative; do not run split-mod migrations.
        Settings.UpgradeLastSeenPursuit();
        Settings.Validate();
        Profiler.Enabled = Settings.PerformanceDiagnostics;
        ZombieMaskService.SetMaskDurabilities(api, Settings.FuneralMask1Durability, Settings.OtherFuneralMaskDurability);
        // Both subsystems are now shipped together and share two unified config files.
        // Rewrite (normalize) the files only when both were read; an unreadable
        // file is left exactly as the admin wrote it.
        if (unreadableConfigFiles.Count == 0) StandaloneConfigStorage.Save(api, Settings);
        else api.Logger.Error("The Last Watch Zombies: running with default values for {0}. The file(s) were not rewritten.",
            string.Join(", ", unreadableConfigFiles));
        WorldDirector = api.ModLoader.GetModSystem<LastWatchZones>()
            ?? throw new InvalidOperationException("The Last Watch Zombies: zone controller missing; cannot start.");
        Population = new ZombiePopulation(this);
        api.Logger.Notification($"The Last Watch Zombies: unified zone spawning ready (new ambient limit {Settings.ZombiePopDailyAddLimit}/zone/cycle; dormant {Settings.DormantPopulationCap} seeded globally).");
        api.Event.SaveGameLoaded += LoadPopulation;
        api.Event.GameWorldSave += SavePopulation;
        api.Event.OnEntityLoaded += e => SafeCall.Run(api.Logger, "core.entityLoaded", () => TrackZombie(e));
        api.Event.OnEntitySpawn += e => SafeCall.Run(api.Logger, "core.entitySpawn", () => OnNewZombie(e));
        tickId = api.Event.RegisterGameTickListener(SafeCall.Tick(api.Logger, "core.tick", Tick), 1000);
        hordeSliceId = api.Event.RegisterGameTickListener(SafeCall.Tick(api.Logger, "core.hordeSlice", HordeSliceTick), HordeSliceIntervalMs);
        ReadWorldRules();
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () => SafeCall.Run(api.Logger, "core.worldRules", LogWorldRules));
        api.Event.PlayerDeath += (p, d) => SafeCall.Run(api.Logger, "core.playerDeath", () => OnDeath(p, d));
        // Fires inside Entity.Die, before vanilla queues the player's item drop.
        api.Event.OnEntityDeath += (e, d) => SafeCall.Run(api.Logger, "core.turnedPlayer", () => OnPlayerEntityDeath(e, d));
        RegisterTurnedCommand(api);
        RegisterSurvivorCommands(api);
        api.Event.PlayerDisconnect += p => SafeCall.Run(api.Logger, "core.playerDisconnect", () => OnDisconnect(p));
        api.Event.PlayerRespawn += p => SafeCall.Run(api.Logger, "core.playerRespawn", () => OnRespawn(p));
        // PlayerReady runs after the client has finished loading and selected its character.
        api.Event.PlayerReady += p => SafeCall.Run(api.Logger, "core.playerReady", () => OnPlayerReady(p));
        // Diagnostic spawn exercises the same terrain, light, claims and
        // zone ambient quota checks as normal spawning.
        // It is not a force-spawn command; success increments the daily count.
        AdminConfiguration.Register(api, this);
        api.ChatCommands.Create("zombieperf")
            .WithDescription("Admin: performance counters since diagnostics were enabled (/zombiediagnostics on)")
            .RequiresPrivilege("controlserver").HandleWith(_ => TextCommandResult.Success(Profiler.Report()));
        api.ChatCommands.Create("snambienttest")
            .WithDescription("Admin: attempt one real ambient zombie spawn near your survival character")
            .RequiresPrivilege("controlserver").HandleWith(args =>
            {
                if (SpawnsPaused) return TextCommandResult.Error("Zombie spawns are paused. Use /zombieunpause first.");
                var entity = args.Caller.Player?.Entity;
                if (entity is not EntityPlayer player || !IsTarget(entity))
                    return TextCommandResult.Error("Ambient spawns require a SURVIVAL player, not Creative/Spectator.");
                if (!AmbientSpawnWindowOpen())
                    return TextCommandResult.Error("Automatic spawning is disabled by the current night-only / horde-night-only settings. Try an eligible night or change /zombieconfig.");
                var lastWatch = AmbientDirector;
                if (lastWatch == null)
                    return TextCommandResult.Error("Zone controller unavailable: ambient spawning is disabled to protect the world. Check the server log.");
                if (lastWatch != null)
                {
                    var playerZone = WatchZone.FromBlock((int)Math.Floor(player.Pos.X),
                        (int)Math.Floor(player.Pos.Z), player.Pos.Dimension);
                    if (!lastWatch.CanAddAmbientPopulationSpawn(playerZone, args.Caller.Player?.PlayerUID))
                        return TextCommandResult.Error("No new ambient slots remain in this Last Watch zone this cycle (or The Last Watch is disabled). Check /lastwatch; dormant reactivation uses a separate allowance.");
                    if (lastWatch.AmbientWaitsForDormant(playerZone))
                        return TextCommandResult.Error("This zone wakes its stored (dormant) zombies before creating new ambient ones (DormantWakeBeforeAmbient). Check /lastwatch, or /zombieconfig dormantfirst off.");
                }
                var debug = new SpawnAttemptDiagnostics();
                if (TrySpawnNear(player, Settings.SpawnMinDistance, Settings.SpawnMaxDistance,
                        false, debug, ambientOnly: true))
                    return TextCommandResult.Success("New ambient zombie spawned. Check /lastwatch for this zone's remaining daily allowance.");
                if (lastWatch == null)
                    return TextCommandResult.Error("Zone controller unavailable; see server log.");
                var zone = WatchZone.FromBlock((int)Math.Floor(entity.Pos.X), (int)Math.Floor(entity.Pos.Z), entity.Pos.Dimension);
                return TextCommandResult.Error($"Last Watch ambient spawn failed in zone {zone.X},{zone.Z} " +
                    $"(eligible={lastWatch.CanAmbientPopulationSpawn(zone, args.Caller.Player?.PlayerUID)}). {debug}. " +
                    "Try a safe, dimly lit surface with room to spawn 20-48 blocks away.");
            });
        api.ChatCommands.Create("snambientreset")
            .WithDescription("Admin: reset only the current zone's NEW ambient spawn count for testing")
            .RequiresPrivilege("controlserver")
            .HandleWith(args =>
            {
                var player = args.Caller.Player;
                if (player?.Entity == null || WorldDirector is not LastWatchZones zones)
                    return TextCommandResult.Error("Join the game and verify zone initialization first.");
                var pos = player.Entity.Pos;
                var zone = WatchZone.FromBlock((int)Math.Floor(pos.X), (int)Math.Floor(pos.Z), pos.Dimension);
                zones.ResetCurrentZoneAmbientQuota(zone);
                return TextCommandResult.Success($"Reset NEW ambient quota for zone {zone.X},{zone.Z}. Dormant population and settlement data unchanged.");
            });
        api.ChatCommands.Create("snspawnstatus")
            .WithDescription("Admin: explain ambient spawning eligibility and remaining quotas without spawning a zombie")
            .RequiresPrivilege("controlserver").HandleWith(args =>
            {
                var player = args.Caller.Player;
                var entity = player?.Entity;
                if (entity == null) return TextCommandResult.Error("Join the world as a Survival player first.");
                bool eligible = entity.Alive && IsTarget(entity) && entity.Pos.Dimension == 0;
                bool schedule = AutomaticSpawnWindowOpen();
                bool ambientWindow = AmbientSpawnWindowOpen();
                var director = AmbientDirector;
                string allowance;
                if (director != null)
                {
                    var zone = WatchZone.FromBlock((int)Math.Floor(entity.Pos.X),
                        (int)Math.Floor(entity.Pos.Z), entity.Pos.Dimension);
                    allowance = $"Last Watch zone {zone.X},{zone.Z}: " +
                        (director.CanAddAmbientPopulationSpawn(zone, player.PlayerUID)
                            ? "new-ambient allowance available" : "NO new-ambient allowance (see /lastwatch)");
                }
                else allowance = "zone controller unavailable";
                double days = Server.World.Calendar.TotalDays;
                double hour = (days - Math.Floor(days)) * 24;
                return TextCommandResult.Success(
                    $"Spawns paused={SpawnsPaused}; Survival eligible={eligible}; clock={hour:0.00}h; " +
                    $"schedule open={schedule}; ambient night open={ambientWindow}; " +
                    $"active loaded zombies={activeZombieWeightSum}/{ActiveCap} (hordes {activeHordeIds.Count}, each counts its bodies) " +
                    $"(0 cap means unlimited); {allowance}; light <= {Settings.SpawnMaxLightLevel}; " +
                    $"spawn ring {Settings.SpawnMinDistance}-{Settings.SpawnMaxDistance} blocks; " +
                    $"chance per second={Settings.AmbientSpawnChancePerSecond:0.###}. " +
                    "Use /snambienttest to see terrain/light/claim failure counts.");
            });
        api.ChatCommands.Create("snspawn").WithDescription("Admin: spawn one test zombie near you")
            .RequiresPrivilege("controlserver").HandleWith(args =>
            {
                if (SpawnsPaused) return TextCommandResult.Error("Zombie spawns are paused. Use /zombieunpause first.");
                var origin = args.Caller.Player?.Entity.Pos ?? api.World.DefaultSpawnPosition;
                var point = LocalPosition(origin).Add(3, 1, 0);
                if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos((int)Math.Floor(point.X), (int)Math.Floor(point.Y), (int)Math.Floor(point.Z), origin.Dimension)) == null)
                    return TextCommandResult.Error("Destination chunk is not loaded.");
                return Spawn(point, origin.Dimension) ? TextCommandResult.Success("Spawned a Seventh Night Zombies mob.") : TextCommandResult.Error("Spawn failed; check server log.");
            });
        api.ChatCommands.Create("zombiehordestart").WithDescription("Admin: start a timed zombie horde now")
            .RequiresPrivilege("controlserver").HandleWith(args => StartManualHorde());
        api.ChatCommands.Create("zombiehorde")
            .WithDescription("Show the next horde, its schedule, and active zombie count")
            .RequiresPrivilege("chat")
            .HandleWith(args => TextCommandResult.Success(BuildHordeStatus(args.Caller.Player?.Entity)));
        api.ChatCommands.Create("zombieinfection")
            .WithDescription("Show your infection and Mycobiotic Cure progress")
            .RequiresPrivilege("chat")
            .HandleWith(args => args.Caller.Player?.Entity is EntityPlayer player
                ? TextCommandResult.Success(BuildInfectionStatus(player))
                : TextCommandResult.Error("Run /zombieinfection as a player."));
    }

    string BuildHordeStatus(EntityPlayer player = null)
    {
        double outbreakDays = OutbreakDays;
        double nextNight = NextHordeStartDay();
        long nextNightNumber = (long)Math.Floor(nextNight) + 1;
        // Use IN-GAME days/hours for the schedule, not wall-clock time.
        string until = Rules.FormatGameTimeUntil(nextNight - outbreakDays);
        double hour = Math.Max(0, Settings.HordeStartHour - Settings.HordeMinutesBeforeStartHour / 60.0);
        int hh = (int)Math.Floor(hour);
        int mm = (int)Math.Round((hour - hh) * 60);
        if (mm == 60) { hh++; mm = 0; }
        string cap = Settings.MaxActiveZombies == 0 ? "unlimited" : ActiveCap.ToString();
        string grace = GraceDaysLeft > 0 ? $"This world's monster grace timer keeps the dead down for {Rules.FormatGameTimeUntil(GraceDaysLeft)}. " : "";
        return grace + $"Next horde: night {nextNightNumber} at {hh:00}:{mm:00}, in {until} (in-game). Every {Settings.HordeEveryDays} in-game days. Active zombies: {ActiveZombieCount}/{cap}." +
            (ActiveHordeCount > 0 ? $" Horde creatures: {ActiveHordeCount}/{Settings.HordeEntityMaxActive} (each counts its standing bodies)." : "") +
            (player == null || HordesHeld(player) == 0 ? "" : $" Seventh nights you have held: {HordesHeld(player)} (+{HordeNightRules.ExtraPerWave(HordesHeld(player), Settings)} zombies a wave).");
    }

    string BuildInfectionStatus(EntityPlayer entity)
    {
        if (!entity.WatchedAttributes.HasAttribute(InfectionKey))
            return "Infection status: healthy (not infected). Cure doses needed: 0.";
        int taken = entity.WatchedAttributes.GetInt(CureDosesKey);
        double now = Server.World.Calendar.TotalDays;
        double infectedAt = entity.WatchedAttributes.GetDouble(InfectionStartDayKey, now);
        double elapsed = Math.Max(0, now - infectedAt);
        double lastDose = entity.WatchedAttributes.GetDouble(CureLastDoseDayKey, now);
        double remaining = taken == 0 ? 0 : Math.Max(0, Settings.CureDoseIntervalDays - (now - lastDose));
        string nextDose = remaining > 0 ? $"next dose in {Rules.FormatGameTimeUntil(remaining)}" : "next dose ready";
        double deadline = Rules.FatalDeadlineDay(infectedAt, taken, FirstDoseDay(entity, taken, infectedAt), Settings);
        string fatal = Settings.InfectionFatalEnabled
            ? $"fatal in {Rules.FormatGameTimeUntil(Math.Max(0, deadline - now))}"
            : "fatality disabled";
        if (taken == 0)
            nextDose = Rules.CanStartCure(infectedAt, now, Settings)
                ? $"start the cure within {Rules.FormatGameTimeUntil(Math.Max(0, infectedAt + Settings.CureStartWindowDays - now))}"
                : "too late to start the cure";
        return $"Infection status: INFECTED for {Rules.FormatGameTimeUntil(elapsed)} (in-game). " +
            $"Poison: {Rules.PoisonDamage(Settings):0.##} HP every {Rules.PoisonIntervalSeconds(taken, Settings):0.##} real seconds. " +
            $"Cure doses: {taken}/{Settings.CureDosesRequired}; {nextDose}. {fatal}.";
    }

    void OnPlayerReady(IServerPlayer player)
    {
        if (Server == null || player?.Entity == null) return;
        ResumeInfectionClock(player.Entity);
        player.SendMessage(0,
            $"<font color=\"#FF4040\"><strong>[Seventh Night Zombies]</strong> {BuildHordeStatus(player.Entity)}</font>",
            EnumChatType.Notification);
    }
    // Zombie targeting is separate from player-centric horde spawning.
    // Only Survival-mode players are prey; Creative (2), Spectator (3), and
    // Guest players never become targets even if somebody whitelists "player".
    public static bool IsTarget(Entity e) => e is EntityPlayer p && e.Alive && p.Player != null &&
        p.Player.WorldData?.CurrentGameMode == EnumGameMode.Survival;

    public static bool IsMechanicalOrRustCreature(Entity e)
    {
        if (e == null) return false;
        string code = (e.Code?.Path ?? string.Empty).ToLowerInvariant();
        string kind = e.GetType().Name.ToLowerInvariant();
        string[] forbidden = ["locust", "bell", "drifter", "shiver", "bowtorn", "rust", "mechanical", "clockwork"];
        return forbidden.Any(word => code.Contains(word) || kind.Contains(word));
    }

    // Dynamic code-based inclusion/exclusion rules apply immediately to
    // target acquisition AND to an existing target's continued pursuit/attack.
    public bool CanZombieTarget(Entity e)
    {
        if (e == null || !e.Alive || e is Zombie || e.Code?.ToString() == "seventhnightzombies:zombiebees") return false;
        if (e is not EntityAgent) return false;
        // Player game modes are mandatory protection and cannot be bypassed by
        // the whitelist. Also prevents the v1.1.8 EntityAgent fallback bug.
        if (e is EntityPlayer player)
        {
            if (!IsTarget(e) || WorldNeverHostile || ZombieMaskService.IsProtected(player) || RotCoveredTunicService.IsProtected(player)) return false;
        }

        return TargetCodeIsPrey(e);
    }
    // Whether creatures of this type are prey at all. This used to lower-case
    // and compare several strings for every creature near every zombie on every
    // scan; the answer only depends on the type and three settings, so each type
    // is worked out once (2.10).
    readonly Dictionary<AssetLocation, bool> preyByCode = new();
    (string[] White, string[] Black, bool Animals) preyByCodeFor;
    bool TargetCodeIsPrey(Entity e)
    {
        if (e.Code == null) return JudgeTargetCode(e);
        var now = (Settings.TargetWhitelist, Settings.TargetBlacklist, Settings.IgnoreVanillaAnimals);
        if (!ReferenceEquals(now.Item1, preyByCodeFor.White) || !ReferenceEquals(now.Item2, preyByCodeFor.Black) ||
            now.Item3 != preyByCodeFor.Animals)
        { preyByCode.Clear(); preyByCodeFor = now; }
        if (preyByCode.TryGetValue(e.Code, out bool prey)) return prey;
        return preyByCode[e.Code] = JudgeTargetCode(e);
    }
    bool JudgeTargetCode(Entity e)
    {
        // Rust creatures and machines are never prey, whatever the lists say.
        if (IsMechanicalOrRustCreature(e)) return false;
        bool defaultsToPrey = e is EntityPlayer || !IsFurniture(e) &&
            (IsHumanoidPrey(e) || e.Code?.Domain != "game" || !Settings.IgnoreVanillaAnimals);
        // A whitelist can opt specific vanilla animals in. Blacklists win,
        // including for players and humanoid NPCs.
        return Rules.TargetCodeAllowed(e.Code?.ToString() ?? string.Empty, defaultsToPrey, Settings);
    }

    // Things the game builds as creatures: armour stands and training dummies
    // (other mods add their own) and the story's resonators. A zombie would
    // chase and hit them for ever. The whitelist can still opt one in.
    static bool IsFurniture(Entity e) =>
        e is EntityArmorStand or EntityStrawDummy or EntityLibraryResonator or EntityEchoChamber;

    public static bool IsHumanoidPrey(Entity e)
    {
        if (e == null) return false;
        if (e is EntityPlayer) return true;
        string code = (e.Code?.Path ?? string.Empty).ToLowerInvariant();
        string kind = e.GetType().Name.ToLowerInvariant();
        string shape = (e.Properties?.Client?.Shape?.Base?.Path ?? string.Empty).ToLowerInvariant();
        return code.Contains("trader") || code.Contains("villager") || code.Contains("npc") ||
               code.Contains("humanoid") || code.Contains("seraph") ||
               kind.Contains("trader") || kind.Contains("villager") || kind.Contains("npc") ||
               kind.Contains("humanoid") || kind.Contains("seraph") ||
               shape.Contains("trader") || shape.Contains("villager") ||
               shape.Contains("humanoid") || shape.Contains("seraph") || shape.Contains("player");
    }
    public void Hit(EntityPlayer p, bool alpha)
    {
        if (p.WatchedAttributes.HasAttribute(InfectionKey) || !p.Alive || p.Player == null) return;
        string uid = p.Player.PlayerUID;
        var key = (uid, alpha);
        int required = Rules.GetInfectionHitThreshold(alpha, Settings);
        if (!hits.TryGetValue(key, out var recent)) hits[key] = recent = new();
        if (Rules.RecordHit(recent, Server.World.ElapsedMilliseconds / 1000.0, required, Settings.HitWindowSeconds))
        {
            p.WatchedAttributes.SetDouble(InfectionKey, 0); // infection marker / legacy checkpoint
            p.Attributes.SetDouble(InfectionServerClockKey, 0);
            p.WatchedAttributes.SetDouble(InfectionStartDayKey, Server.World.Calendar.TotalDays);
            p.WatchedAttributes.SetInt(CureDosesKey, 0);
            p.WatchedAttributes.RemoveAttribute(CureLastDoseDayKey);
            p.WatchedAttributes.RemoveAttribute(CureFirstDoseDayKey);
            p.WatchedAttributes.RemoveAttribute(LegacyPoulticeKey);
            p.Attributes.SetDouble(InfectionLastSeenDayKey, Server.World.Calendar.TotalDays);
            ClearStabilizer(p);
            infectionClockResumed.Add(uid);
            ClearHits(uid);
            SyncInfectionDisplay(p);
            // The only infection chat line; details live in Character > Traits.
            Tell(p, Text("seventhnightzombies:infected-acquired",
                "You have acquired the trait: Zombie infection. See Character > Traits."));
        }
        // Bites before infection are counted silently.
    }
    // Called ONLY on the server by the cure item's right-click. Return true to
    // consume one item. Invalid/early uses do not consume supplies.
    public bool TryTakeCureDose(EntityPlayer player)
    {
        if (Server == null || player?.Player == null || !player.Alive) return false;
        if (!player.WatchedAttributes.HasAttribute(InfectionKey))
        {
            Tell(player, "You are not infected; save this cure for someone who needs it.");
            return false;
        }
        ResumeInfectionClock(player); // in creative mode the clock stands still
        double now = Server.World.Calendar.TotalDays;
        double infectedAt = player.WatchedAttributes.GetDouble(InfectionStartDayKey, now);
        int doses = player.WatchedAttributes.GetInt(CureDosesKey);
        if (Rules.IsFatalInfection(infectedAt, now, doses, FirstDoseDay(player, doses, infectedAt), Settings))
        {
            KillFromInfection(player);
            return false;
        }
        if (doses <= 0 && !Rules.CanStartCure(infectedAt, now, Settings))
        {
            Tell(player, $"Too late: the infection took hold more than {Settings.CureStartWindowDays:0.##} in-game day(s) ago. The Mycobiotic Cure can no longer stop it.");
            return false;
        }
        if (doses > 0)
        {
            double last = player.WatchedAttributes.GetDouble(CureLastDoseDayKey, -1);
            double remaining = Settings.CureDoseIntervalDays - (now - last);
            if (!Rules.MayTakeCureDose(doses, last, now, Settings))
            {
                Tell(player, $"Too soon for another dose. Wait {Rules.FormatGameTimeUntil(remaining)} (in-game time).");
                return false;
            }
        }
        doses++;
        // The vanilla health behavior clamps healing to maximum health. Only
        // accepted doses reach this point, so cooldown spam cannot grant HP.
        player.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Internal,
            Type = EnumDamageType.Heal }, 20f);
        if (doses >= Settings.CureDosesRequired)
        {
            player.WatchedAttributes.RemoveAttribute(InfectionKey);
            player.Attributes.RemoveAttribute(InfectionServerClockKey);
            player.WatchedAttributes.RemoveAttribute(InfectionStartDayKey);
            player.WatchedAttributes.RemoveAttribute(CureDosesKey);
            player.WatchedAttributes.RemoveAttribute(CureLastDoseDayKey);
            player.WatchedAttributes.RemoveAttribute(CureFirstDoseDayKey);
            player.Attributes.RemoveAttribute(InfectionLastSeenDayKey);
            ClearStabilizer(player);
            ClearInfectionDisplay(player);
            ClearHits(player.Player.PlayerUID);
            Tell(player, "The Mycobiotic Cure has worked. The infection has been eliminated!");
        }
        else
        {
            player.WatchedAttributes.SetInt(CureDosesKey, doses);
            player.WatchedAttributes.SetDouble(CureLastDoseDayKey, now);
            if (doses == 1)
            {
                player.WatchedAttributes.SetDouble(CureFirstDoseDayKey, now);
                // Make the first treatment grant a full longer interval immediately.
                player.Attributes.SetDouble(InfectionServerClockKey, 0);
                player.WatchedAttributes.SetDouble(InfectionKey, 0);
                Tell(player, $"First Mycobiotic Cure dose received. Poison now strikes every {Rules.PoisonIntervalSeconds(doses, Settings):0} seconds.");
            }
            SyncInfectionDisplay(player);
            Tell(player, $"Mycobiotic Cure dose {doses}/{Settings.CureDosesRequired} applied. Take the next dose after {Settings.CureDoseIntervalDays:0.##} in-game day(s).");
        }
        // ONLY after an accepted dose, while the player is alive. This is the
        // same watched-attribute visual channel as vanilla psychedelic mushrooms.
        // Never touch player controls, movement, camera transforms or death flow.
        if (Settings.CurePsychedelicEnabled) ApplyMycobioticSideEffect(player, doses);
        return true;
    }

    static readonly float[] MushroomPsychedelicStrengths = [0.4f, 0.6f, 0.8f, 1.0f, 1.4f, 2.0f];

    void ApplyMycobioticSideEffect(EntityPlayer player, int acceptedDose)
    {
        if (player == null || !player.Alive || Server == null) return;
        try
        {
            // Map the configurable treatment length onto our ONE ordered list.
            // A normal six-dose course visits every strength; shorter or longer
            // courses still begin weak and end on the strongest mushroom effect.
            int stages = MushroomPsychedelicStrengths.Length;
            int configuredDoses = Math.Max(1, Settings.CureDosesRequired);
            int index = configuredDoses == 1 ? stages - 1 :
                Math.Clamp((int)Math.Round((acceptedDose - 1.0) * (stages - 1) / (configuredDoses - 1)), 0, stages - 1);
            float strength = MushroomPsychedelicStrengths[index];
            player.WatchedAttributes.SetFloat("psychedelic", strength);
            Tell(player, $"Mycobiotic Cure dose {acceptedDose}: the mushroom vision intensifies ({strength:0.0}/2.0).");
        }
        catch (Exception ex)
        {
            // The cure is already successfully administered. A visual-only
            // failure must never interrupt treatment, item consumption or respawning.
            Server.Logger.Warning("Seventh Night Zombies: Mycobiotic visual effect failed: " + ex.Message);
        }
    }

    // Server-controlled irreversible turning when the configured deadline passes.
    void KillFromInfection(EntityPlayer player)
    {
        if (!player.Alive || !player.WatchedAttributes.HasAttribute(InfectionKey)) return;
        Tell(player, "The infection has overcome you. You have turned.");
        // Same value EntityBehaviorHealth.Health reads (watched "health" tree),
        // without requiring the behaviour instance.
        float currentHealth = player.WatchedAttributes.GetTreeAttribute("health")?.GetFloat("currenthealth") ?? 0f;
        float lethalDamage = Math.Max(1000f, currentHealth + 100f);
        InfectionBlow(player, new DamageSource
        {
            Source = EnumDamageSource.Internal,
            Type = EnumDamageType.Poison,
            IgnoreInvFrames = true
        }, lethalDamage);
    }
    // Temporal instability at a spawn site scales special-variant chances.
    // One stability sample per rolled spawn; skipped when it cannot matter.
    internal double SpawnVariantMultiplier(Vec3d pos, int dimension)
    {
        if (dimension != 0 || Settings.UnstableZoneStabilityThreshold <= 0 ||
            Settings.UnstableZoneMaxVariantMultiplier <= 1) return 1;
        return Rules.UnstableVariantMultiplier(Environment.TemporalStability(pos.X, pos.Y, pos.Z), Settings);
    }

    // Bitter Poultice (emergency stabilizer). Called only on the server by the
    // item's right-click; returns true to consume one item.
    public bool TryUseStabilizer(EntityPlayer player)
    {
        if (Server == null || player?.Player == null || !player.Alive) return false;
        var w = player.WatchedAttributes;
        if (!w.HasAttribute(InfectionKey))
        {
            Tell(player, "You are not infected.");
            return false;
        }
        ResumeInfectionClock(player);
        double now = Server.World.Calendar.TotalDays;
        double infectedAt = w.GetDouble(InfectionStartDayKey, now);
        int doses = w.GetInt(CureDosesKey);
        if (Rules.IsFatalInfection(infectedAt, now, doses, FirstDoseDay(player, doses, infectedAt), Settings))
        {
            KillFromInfection(player);
            return false;
        }
        if (doses > 0)
        {
            Tell(player, "Treatment has already begun; a stabilizer will not help now.");
            return false;
        }
        int uses = StabilizerUses(player);
        if (uses >= Settings.StabilizerMaxUses)
        {
            Tell(player, "Your body cannot take another stabilizer for this infection.");
            return false;
        }
        double waitDays = Rules.StabilizerWaitDays(uses, player.Attributes.HasAttribute(StabilizerLastDayKey)
            ? player.Attributes.GetDouble(StabilizerLastDayKey) : (double?)null, now, Settings);
        if (waitDays > 0)
        {
            Tell(player, $"Your body is still reeling from the last stabilizer. Wait about {Math.Max(1, Math.Ceiling(waitDays * 24)):0} more in-game hour(s).");
            return false;
        }
        // Pushing the infection day forward extends both the cure start window
        // and the untreated fatal deadline by the same amount.
        w.SetDouble(InfectionStartDayKey, infectedAt + Settings.StabilizerExtensionDays);
        uses++;
        player.Attributes.SetInt(StabilizerUsesKey, uses);
        player.Attributes.SetDouble(StabilizerLastDayKey, now);
        player.Attributes.RemoveAttribute(StabilizerUsedKey);
        // Vanilla intoxication channel (sway, blur, slurred chat); vanilla
        // decays it over time in EntityBehaviorHunger.
        float intoxication = w.GetFloat("intoxication");
        w.SetFloat("intoxication", Math.Min(1f, intoxication + (float)Settings.StabilizerIntoxicationAmount));
        w.MarkPathDirty("intoxication");
        SyncInfectionDisplay(player);
        Tell(player, $"The bitter poultice burns its way in. The infection is held back by {Settings.StabilizerExtensionDays:0.##} in-game day(s); start the Mycobiotic Cure while you can. (Stabilizers used: {uses}/{Settings.StabilizerMaxUses}.)");
        return true;
    }

    // Uses so far on this infection; a pre-2.2.2 one-use flag counts as one.
    internal static int StabilizerUses(EntityPlayer player)
    {
        int uses = Math.Max(0, player.Attributes.GetInt(StabilizerUsesKey));
        return player.Attributes.GetBool(StabilizerUsedKey) ? Math.Max(uses, 1) : uses;
    }

    static void ClearStabilizer(Entity player)
    {
        player.Attributes.RemoveAttribute(StabilizerUsedKey);
        player.Attributes.RemoveAttribute(StabilizerUsesKey);
        player.Attributes.RemoveAttribute(StabilizerLastDayKey);
    }

    // Offline grace: once per session (login), shift every infection timestamp
    // forward by the in-game time the player was away, so deadlines only run
    // while they are online. Returns true when a shift was applied.
    internal bool ResumeInfectionClock(EntityPlayer player)
    {
        string uid = player?.PlayerUID;
        if (Server == null || string.IsNullOrEmpty(uid) || !infectionClockResumed.Add(uid)) return false;
        var w = player.WatchedAttributes;
        if (!w.HasAttribute(InfectionKey))
        {
            player.Attributes.RemoveAttribute(InfectionLastSeenDayKey);
            return false;
        }
        double now = Server.World.Calendar.TotalDays;
        bool shifted = false;
        if (Settings.InfectionPauseWhileOffline && player.Attributes.HasAttribute(InfectionLastSeenDayKey))
        {
            double offline = Math.Max(0, now - player.Attributes.GetDouble(InfectionLastSeenDayKey));
            if (offline > 0)
            {
                foreach (var key in new[] { InfectionStartDayKey, CureFirstDoseDayKey, CureLastDoseDayKey })
                    if (w.HasAttribute(key)) w.SetDouble(key, w.GetDouble(key) + offline);
                shifted = true;
            }
        }
        player.Attributes.SetDouble(InfectionLastSeenDayKey, now);
        SyncInfectionDisplay(player);
        return shifted;
    }
    // Publish the server's infection deadlines for the client Traits tab.
    internal void SyncInfectionDisplay(EntityPlayer player)
    {
        var w = player?.WatchedAttributes;
        if (w == null || Server == null) return;
        if (!w.HasAttribute(InfectionKey)) { ClearInfectionDisplay(player); return; }
        double now = Server.World.Calendar.TotalDays;
        double infectedAt = w.GetDouble(InfectionStartDayKey, now);
        int doses = w.GetInt(CureDosesKey);
        bool fatalOn = Settings.InfectionFatalEnabled;
        SetIfChanged(w, InfectionTrait.FatalDayKey, fatalOn
            ? Rules.FatalDeadlineDay(infectedAt, doses, FirstDoseDay(player, doses, infectedAt), Settings) : -1);
        SetIfChanged(w, InfectionTrait.CureStartByDayKey, fatalOn ? infectedAt + Settings.CureStartWindowDays : -1);
        SetIfChanged(w, InfectionTrait.NextDoseDayKey, doses > 0
            ? w.GetDouble(CureLastDoseDayKey, now) + Settings.CureDoseIntervalDays : -1);
        if (w.GetInt(InfectionTrait.DosesRequiredKey, -1) != Settings.CureDosesRequired)
            w.SetInt(InfectionTrait.DosesRequiredKey, Settings.CureDosesRequired);
    }
    static void SetIfChanged(Vintagestory.API.Datastructures.ITreeAttribute w, string key, double value)
    {
        if (!w.HasAttribute(key) || Math.Abs(w.GetDouble(key) - value) > 1e-9) w.SetDouble(key, value);
    }
    internal static void ClearInfectionDisplay(EntityPlayer player)
    {
        var w = player?.WatchedAttributes;
        if (w == null) return;
        foreach (var key in new[] { InfectionTrait.FatalDayKey, InfectionTrait.CureStartByDayKey,
                     InfectionTrait.NextDoseDayKey, InfectionTrait.DosesRequiredKey })
            if (w.HasAttribute(key)) w.RemoveAttribute(key);
    }
    // Day of the first accepted dose. Saves from before 2.0.10 have no record:
    // estimate it from the last dose and the regular interval, clamped so it
    // never predates infection.
    double FirstDoseDay(EntityPlayer player, int doses, double infectedAt)
    {
        if (doses <= 0) return infectedAt;
        if (player.WatchedAttributes.HasAttribute(CureFirstDoseDayKey))
            return player.WatchedAttributes.GetDouble(CureFirstDoseDayKey);
        double last = player.WatchedAttributes.GetDouble(CureLastDoseDayKey, infectedAt);
        return Math.Max(infectedAt, last - (doses - 1) * Settings.CureDoseIntervalDays);
    }
    void ClearHits(string uid)
    {
        hits.Remove((uid, false));
        hits.Remove((uid, true));
    }
    // Localized text with an English fallback, so a missing or unloaded
    // language can never interrupt gameplay code that sends a message.
    static string Text(string key, string fallback)
    {
        try
        {
            string text = Lang.Get(key);
            return string.IsNullOrEmpty(text) || text == key ? fallback : text;
        }
        catch { return fallback; }
    }
    void Tell(EntityPlayer p, string message) => (p.Player as IServerPlayer)?.SendMessage(0, message, EnumChatType.Notification);
    // The seventh night's ordinal is stable throughout the afternoon;
    // Rules.IsHorde() only turns true at night and is too late for this event.
    // From the lead time until midnight of the horde day (the night number
    // changes at midnight). Before 2.7 the tick only started inside
    // [lead, start hour): a 0-minute lead, or a sleep/time jump over that
    // short window, skipped the whole horde night.
    internal static bool InHordeStartWindow(double hour, Config c) =>
        hour >= Math.Max(0, c.HordeStartHour - Math.Clamp(c.HordeMinutesBeforeStartHour, 0, 120) / 60.0) && hour < 24;

    public bool TryStartScheduledHordeBeforeMigration(bool atMigrationRoll)
    {
        if (Server == null || SpawnsPaused || Horde || GraceDaysLeft > 0) return false;
        int frequency = Math.Max(1, Settings.HordeEveryDays);
        double days = OutbreakDays;
        long night = (long)Math.Floor(days) + 1;
        if (night <= 0 || night % frequency != 0 || night == lastNaturalHordeNight) return false;
        double calendar = Server.World.Calendar.TotalDays;
        double hour = (calendar - Math.Floor(calendar)) * 24;
        if (!InHordeStartWindow(hour, Settings)) return false;
        if (!Server.World.AllOnlinePlayers.Any(p => p.Entity != null &&
            IsTarget(p.Entity) && p.Entity.Pos.Dimension == 0)) return false;
        BeginHorde(natural: true);
        return true;
    }

    void Tick(float dt)
    {
        SafeCall.Run(Server.Logger, "core.stakeTimers", () => TickStakeTimers(dt));
        RefreshTemporalStorm();
        RefreshDayRhythm();
        if (!populationLoaded) return;
        survivalPlayersOnline = PreyPlayers().Count;
        using var tickTiming = Profiler.Measure("system.tick");
        SafeCall.Run(Server.Logger, "core.dormantSurvivors", () => TickStoredSurvivors(dt));
        // Corpse simulation uses registered zombies, not all loaded entities.
        foreach (var corpse in Population.DeadCorpses())
            SafeCall.Run(Server.Logger, "core.corpse", () => corpse.TickCorpse(dt));
        // Trigger the seventh-night horde shortly BEFORE the sunset migration.
        // LastWatchZones also calls this immediately before its roll, so a
        // server tick order or calendar time jump cannot put migration first.
        TryStartScheduledHordeBeforeMigration(atMigrationRoll: false);
        bool horde = Horde;
        ResumeHordeRecord(horde);
        // Announce the end exactly once. Existing spawned zombies persist.
        if (!horde && lastHorde)
        {
            lastHorde = false;
            EndHorde();
        }
        // The scheduled calendar event and admin command both run BeginHorde.
        // If the first wave was blocked by terrain/claims/chunk constraints,
        // retry missing opening spawns promptly while the horde is still active.
        long nowMs = Server.World.ElapsedMilliseconds;
        if (!SpawnsPaused && horde && pendingOpeningZombies.Count > 0 && nowMs >= nextInitialHordeRetryMs)
        {
            if (nowMs < initialHordeRetryUntilMs)
            {
                RetryOpeningHordeWave();
                nextInitialHordeRetryMs = nowMs + (long)(Settings.HordeInitialRetrySeconds * 1000);
            }
            else
            {
                Server.Logger.Warning($"Seventh Night Zombies: initial horde retries expired; {pendingOpeningZombies.Count} player(s) still lack their minimum opening wave. Check claims, loaded chunks and the active zombie cap.");
                pendingOpeningZombies.Clear();
            }
        }
        if (!SpawnsPaused && horde && Server.World.ElapsedMilliseconds >= nextHordeWaveMs)
        {
            SpawnHordeWave();
            // At most one wave per tick even if the server stalled for minutes.
            nextHordeWaveMs = Server.World.ElapsedMilliseconds + (long)(Settings.HordeWaveIntervalSeconds * 1000);
        }
        // One player (or a modded item they wear) that fails must not cost everyone
        // else their second, or the spawning below.
        foreach (var player in Server.World.AllOnlinePlayers)
            SafeCall.Run(Server.Logger, "core.player", () => TickPlayer(player, dt));
        // Unified zone spawning: at most one successful NEW ambient zombie per
        // occupied zone per opportunity, irrespective of the number of players.
        // Successful spawns spend the zone's shared daily budget.  Dormant
        // reactivations below use a separate queue and never consume this quota.
        bool scheduleOpen = AutomaticSpawnWindowOpen();
        // A temporal storm can open the dormant pass (not ambient) at any hour.
        if (!scheduleOpen && !DormantWakeWindowOpen()) return;
        var players = Server.World.AllOnlinePlayers
            .Where(p => p.Entity != null && IsTarget(p.Entity) && p.Entity.Pos.Dimension == 0)
            .ToArray();
        var occupied = players.GroupBy(p => WatchZone.FromBlock((int)Math.Floor(p.Entity.Pos.X),
            (int)Math.Floor(p.Entity.Pos.Z), p.Entity.Pos.Dimension)).ToArray();
        spawnRetry.Retain(occupied.Select(g => g.Key));
        RecountActiveByZone(occupied.Length);
        long spawnNow = Server.World.ElapsedMilliseconds;
        var director = WorldDirector;
        bool canAddAmbientNow = scheduleOpen && (!Settings.AmbientSpawnRequiresNight ||
            Rules.IsNight(Server.World.Calendar.TotalDays, Settings));
        if (canAddAmbientNow && !ActiveZombieCapReached && director != null)
        {
            double chance = 1 - Math.Pow(1 - Settings.AmbientSpawnChancePerSecond,
                Math.Clamp(dt, 0, 1.5));
            foreach (var group in occupied.OrderBy(_ => Server.World.Rand.Next()))
            {
                if (ActiveZombieCapReached) break;
                // Dormant-first (default): a zone with stored zombies still to wake
                // creates no new ambient zombies until they are back.
                if (!ZoneMayAddActive(group.Key) || !director.CanAddAmbientPopulationSpawn(group.Key, group.First().PlayerUID) ||
                    director.AmbientWaitsForDormant(group.Key) ||
                    !spawnRetry.Ready(group.Key, spawnNow)) continue;
                if (Server.World.Rand.NextDouble() >= chance) continue;
                // Sample a player's neighborhood inside this SAME zone.
                // Do not multiply the zone's opportunities by player count.
                var playersInZone = group.ToArray();
                var player = playersInZone[Server.World.Rand.Next(playersInZone.Length)];
                var diagnostics = Settings.SpawnDebugLogging ? new SpawnAttemptDiagnostics() : null;
                bool spawned = TrySpawnNear(player.Entity, Settings.SpawnMinDistance,
                    Settings.SpawnMaxDistance, false, diagnostics, ambientOnly: true);
                spawnRetry.Record(group.Key, spawnNow, spawned);
                if (spawned) NoteActiveAdded(group.Key, 1);
                if (!spawned && Settings.SpawnDebugLogging &&
                    Server.World.ElapsedMilliseconds - lastSpawnDebugLogMs >= 60000)
                {
                    lastSpawnDebugLogMs = Server.World.ElapsedMilliseconds;
                    Server.Logger.Notification($"The Last Watch Zombies: zone {group.Key} new ambient spawn rejected for {player.PlayerName}: {diagnostics}.");
                }
            }
        }

        // Dormant population waits for the ambient quota to be exhausted,
        // then uses small bounded batches. Unsuccessful wakes remain stored for the next
        // pass. All dormant zombies can eventually return while players occupy
        // the zone and safe positions / free active slots exist.
        if (director == null || Population == null || ActiveZombieCapReached) return;
        dormantWakeTimer += Math.Clamp(dt, 0, 1.5);
        if (dormantWakeTimer < Settings.DormantWakeIntervalSeconds) return;
        dormantWakeTimer = 0;
        int globalBudget = Settings.DormantMaxTotalWakesPerPass;
        foreach (var group in occupied.OrderBy(_ => Server.World.Rand.Next()))
        {
            if (globalBudget <= 0 || ActiveZombieCapReached) break;
            if (!Population.HasDormantInZone(group.Key) || !director.CanReactivateDormant(group.Key) || !ZoneMayAddActive(group.Key) ||
                !spawnRetry.Ready(group.Key, spawnNow)) continue;
            int zoneBatch = director is LastWatchZones pinned
                ? ZonePins.ScaledWakeBatch(Settings.DormantWakeBatchSize, Settings.DormantMaxTotalWakesPerPass, pinned.PinEffect(group.Key))
                : Settings.DormantWakeBatchSize;
            int zoneBudget = Math.Min(zoneBatch, globalBudget);
            foreach (var player in group)
            {
                while (zoneBudget > 0 && globalBudget > 0 && !ActiveZombieCapReached &&
                    Population.HasDormantInZone(group.Key) && director.CanReactivateDormant(group.Key) && ZoneMayAddActive(group.Key))
                {
                    // Spend work budget before searching, including failed placement.
                    zoneBudget--;
                    globalBudget--;
                    int activeBefore = activeZombieWeightSum;
                    bool woke = TrySpawnNear(player.Entity, Settings.SpawnMinDistance,
                        Settings.SpawnMaxDistance, false, null, dormantOnly: true);
                    spawnRetry.Record(group.Key, spawnNow, woke);
                    // One wake can raise a horde creature of ten bodies.
                    if (woke) NoteActiveAdded(group.Key, Math.Max(1, activeZombieWeightSum - activeBefore));
                    if (!woke) break;
                }
                if (zoneBudget == 0 || globalBudget == 0 || ActiveZombieCapReached ||
                    !spawnRetry.Ready(group.Key, spawnNow)) break;
            }
        }
    }
    // Everything one online player needs once a second.
    void TickPlayer(IPlayer player, float dt)
    {
        var e = player.Entity;
        // Do not touch player watched attributes, inventories, durability,
        // damage, or any other client-synced state while the death animation
        // runs. This also prevents tunic/mask ticking on a dead body.
        if (e == null || !e.Alive) return;
        TickRotPoison(e, dt);
        if (!e.Alive) return;
        // Client and server use this synchronized state to suppress only hurt vocalizations.
        bool quiet = HasEyeBandage(player);
        if (e.WatchedAttributes.GetBool(QuietBandageKey) != quiet)
            e.WatchedAttributes.SetBool(QuietBandageKey, quiet);
        TickSleep(e);
        masks.TickPlayer(player, dt, Settings);
        tunics.TickPlayer(player, dt, Settings);
        if (!e.WatchedAttributes.HasAttribute(InfectionKey)) return;
        // Time spent in creative or spectator mode counts as time away: the
        // clock is resumed, not caught up, when survival play goes on.
        if (!IsTarget(e)) { infectionClockResumed.Remove(player.PlayerUID); return; }
        // Apply any offline shift before deadlines are evaluated (no-op once
        // per session; normally already done on PlayerReady), then record
        // that the player is online now (survives crashes to within 1 s).
        ResumeInfectionClock((EntityPlayer)e);
        e.Attributes.SetDouble(InfectionLastSeenDayKey, Server.World.Calendar.TotalDays);
        // The clock uses *in-game* calendar days, including time passed while sleeping.
        // Migrate saves made before InfectionStartDayKey existed, without backdating.
        if (!e.WatchedAttributes.HasAttribute(InfectionStartDayKey))
            e.WatchedAttributes.SetDouble(InfectionStartDayKey, Server.World.Calendar.TotalDays);
        double infectedAt = e.WatchedAttributes.GetDouble(InfectionStartDayKey);
        int dosesTaken = e.WatchedAttributes.GetInt(CureDosesKey);
        // Keeps the Traits-tab deadlines current (old saves, config changes).
        // Writes only when a value actually changes.
        SyncInfectionDisplay((EntityPlayer)e);
        if (Rules.IsFatalInfection(infectedAt, Server.World.Calendar.TotalDays, dosesTaken,
                FirstDoseDay((EntityPlayer)e, dosesTaken, infectedAt), Settings))
        {
            KillFromInfection((EntityPlayer)e);
            return;
        }
        // Clear obsolete poultice state; it no longer has any effect.
        if (e.WatchedAttributes.HasAttribute(LegacyPoulticeKey))
            e.WatchedAttributes.RemoveAttribute(LegacyPoulticeKey);
        int doses = e.WatchedAttributes.GetInt(CureDosesKey);
        double interval = Rules.PoisonIntervalSeconds(doses, Settings);
        // Entity.Attributes are saved with the world but are not synchronized
        // to clients. This keeps the one-second poison clock from forcing
        // repetitive player model/animation and movement attribute updates.
        // Old worlds fall back to their last watched timer checkpoint once.
        double sinceTick = (e.Attributes.HasAttribute(InfectionServerClockKey)
            ? e.Attributes.GetDouble(InfectionServerClockKey)
            : e.WatchedAttributes.GetDouble(InfectionKey)) + dt;
        if (!double.IsFinite(sinceTick) || sinceTick < 0) sinceTick = 0;
        // Preserve fractional real-time seconds. Cap catch-up during server stalls.
        int due = Math.Min(10, (int)(sinceTick / interval));
        double nextClock = due == 10 ? 0 : sinceTick - due * interval;
        e.Attributes.SetDouble(InfectionServerClockKey, nextClock);
        // Update the legacy watched clock only when poison actually ticks
        // (10 or 20 seconds by default), never every server heartbeat.
        if (due > 0) e.WatchedAttributes.SetDouble(InfectionKey, nextClock);
        for (int i = 0; i < due && e.Alive; i++)
        {
            float poison = Rules.PoisonDamage(Settings);
            if (poison > 0)
            {
                InfectionBlow(e, new DamageSource { Source = EnumDamageSource.Internal, Type = EnumDamageType.Poison, IgnoreInvFrames = true }, poison);
            }
        }
    }
    bool TrySpawnNear(EntityPlayer player, SpawnAttemptDiagnostics diagnostics = null) =>
        TrySpawnNear(player, Settings.SpawnMinDistance, Settings.SpawnMaxDistance, false, diagnostics);

    // Diagnostic counters are server-only, never affect entity physics or spawning rules.
    sealed class SpawnAttemptDiagnostics
    {
        public int Zone, Chunk, Surface, Light, Claim, Distance, CapOrEntity;
        public override string ToString() =>
            $"Last Watch quota/zone {Zone}, unloaded chunks {Chunk}, invalid ground/clearance {Surface}, " +
            $"light {Light}, claims {Claim}, nearby players {Distance}, entity/cap {CapOrEntity}";
    }
    // Alpha Zombies are created directly when a player dies, bypassing normal spawn tests.
    // The horde flag overrides block light; claims may be permitted for hordes, but
    // wall/door destruction still has its own claim and reinforcement protections.
    bool TrySpawnNear(EntityPlayer player, int minDistance, int maxDistance, bool isHordeSpawn = false, SpawnAttemptDiagnostics diagnostics = null,
        bool ambientOnly = false, bool dormantOnly = false)
    {
        if (SpawnsPaused) return false;
        if (ambientOnly && dormantOnly) return false;
        if (ActiveZombieCapReached ||
            (!isHordeSpawn && !(dormantOnly ? DormantWakeWindowOpen() : AutomaticSpawnWindowOpen())))
        { if (diagnostics != null) diagnostics.CapOrEntity++; return false; }
        using var timing = Profiler.Measure(isHordeSpawn ? "spawn.horde" : "spawn.ambient");
        var w = Server.World;
        int dimension = player.Pos.Dimension;
        var lightMode = Rules.GetSpawnLightMode(isHordeSpawn, Settings, stormDormantWake: dormantOnly && StormWakeBypassActive);
        // Horde waves bypass the zone's new-ambient limit.
        var lastWatch = isHordeSpawn ? null : AmbientDirector;
        var playerZone = lastWatch != null
            ? WatchZone.FromBlock((int)Math.Floor(player.Pos.X), (int)Math.Floor(player.Pos.Z), dimension)
            : default;
        string spawningPlayerUid = player.Player?.PlayerUID;
        if (!isHordeSpawn && lastWatch == null)
        { if (diagnostics != null) diagnostics.Zone++; return false; }
        if (!isHordeSpawn && lastWatch != null &&
            ((!dormantOnly && !lastWatch.CanAddAmbientPopulationSpawn(playerZone, spawningPlayerUid)) ||
             (ambientOnly && lastWatch.AmbientWaitsForDormant(playerZone)) ||
             (dormantOnly && (Population == null || !Population.HasDormantInZone(playerZone) ||
                                   !lastWatch.CanReactivateDormant(playerZone)))))
        { if (diagnostics != null) diagnostics.Zone++; return false; }
        if (dormantOnly && lastWatch == null)
        { if (diagnostics != null) diagnostics.Zone++; return false; }
        // Choose candidate locations inside the occupied zone, near a player.
        // Never consume a zone allowance until entity creation succeeds.
        // Keep bounded attempts, player spacing, claims, and lighting tests.
        double goldenAngle = 2.399963229728653;
        double startAngle = w.Rand.NextDouble() * Math.PI * 2;
        for (int attempt = 0; attempt < Settings.SpawnPositionAttempts; attempt++)
        {
            int x, z;
            if (lastWatch != null)
            {
                // 75% of attempts favor the near, usually loaded area.
                // Clipping before sampling prevents the far edge of the ring
                // from landing in a neighboring/unoccupied Last Watch zone.
                int sampleRadius = attempt < Settings.SpawnPositionAttempts * 3 / 4
                    ? Math.Min(maxDistance, minDistance + 20) : maxDistance;
                int size = WatchZone.ChunksPerSide * GlobalConstants.ChunkSize;
                int minX = Math.Max((int)Math.Floor(player.Pos.X - sampleRadius), playerZone.X * size);
                int maxX = Math.Min((int)Math.Floor(player.Pos.X + sampleRadius), (playerZone.X + 1) * size - 1);
                int minZ = Math.Max((int)Math.Floor(player.Pos.Z - sampleRadius), playerZone.Z * size);
                int maxZ = Math.Min((int)Math.Floor(player.Pos.Z + sampleRadius), (playerZone.Z + 1) * size - 1);
                if (minX > maxX || minZ > maxZ)
                { if (diagnostics != null) diagnostics.Zone++; continue; }
                x = w.Rand.Next(minX, maxX + 1);
                z = w.Rand.Next(minZ, maxZ + 1);
            }
            else
            {
                // Restore the older near-first golden-angle coverage for
                // standalone ambient and deliberate horde waves.
                double progress = (double)attempt / Math.Max(1, Settings.SpawnPositionAttempts - 1);
                double radius = minDistance + (maxDistance - minDistance) * progress * progress;
                double angle = startAngle + attempt * goldenAngle + (w.Rand.NextDouble() - .5) * .25;
                x = (int)Math.Floor(player.Pos.X + Math.Cos(angle) * radius);
                z = (int)Math.Floor(player.Pos.Z + Math.Sin(angle) * radius);
            }
            double dpx = (x + .5) - player.Pos.X;
            double dpz = (z + .5) - player.Pos.Z;
            double distanceSquared = dpx * dpx + dpz * dpz;
            if (distanceSquared < (double)minDistance * minDistance ||
                distanceSquared > (double)maxDistance * maxDistance)
            { if (diagnostics != null) diagnostics.Distance++; continue; }
            var candidateZone = lastWatch != null ? WatchZone.FromBlock(x, z, dimension) : default;
            // Player eligibility was checked once before the candidate loop.
            // Every candidate must remain in that SAME zone, so rechecking
            // the online-player roster here would only waste work.
            if (lastWatch != null && candidateZone != playerZone)
            { if (diagnostics != null) diagnostics.Zone++; continue; }
            // Safe pins also keep horde-night waves out; they can still spawn
            // just outside the Safe area and walk in.
            if (isHordeSpawn && WorldDirector is LastWatchZones hordePins && hordePins.Pins.Count > 0 &&
                hordePins.PinEffect(WatchZone.FromBlock(x, z, dimension)).IsSafe)
            { if (diagnostics != null) diagnostics.Zone++; continue; }
            Profiler.Count("spawn.surfaceSamples");
            int surface = w.BlockAccessor.GetTerrainMapheightAt(new BlockPos(x, 0, z, dimension));
            // The terrain heightmap is a generation-time estimate, not the actual
            // present-day surface. Scan nearby heights to handle foliage, snow,
            // low structures and terrain changes, instead of requiring exact air.
            int verticalChecks = !isHordeSpawn && Settings.AmbientSpawnSurfaceOnly
                ? 2 * Settings.SpawnSurfaceVerticalTolerance : 16;
            for (int step = 0; step <= verticalChecks; step++)
            {
                int offset = step == 0 ? 0 : (step % 2 == 1 ? (step + 1) / 2 : -step / 2);
                int y = surface + 1 + offset;
                if (y < 1 || Math.Abs(y - player.Pos.Y) > 32) continue;
                var feet = new BlockPos(x, y, z, dimension);
                if (w.BlockAccessor.GetChunkAtBlockPos(feet) == null)
                { if (diagnostics != null) diagnostics.Chunk++; continue; }
                // A monster can stand in tallgrass and similar non-solid plants.
                // Solid blocks and all liquids remain invalid for either body space.
                var head = feet.UpCopy();
                if (w.BlockAccessor.GetChunkAtBlockPos(head) == null ||
                    w.BlockAccessor.GetChunkAtBlockPos(feet.DownCopy()) == null ||
                    GroundCover(feet) is not double cover || !IsClearSpawnSpace(head))
                { if (diagnostics != null) diagnostics.Surface++; continue; }
                var groundPos = feet.DownCopy();
                var ground = w.BlockAccessor.GetBlock(groundPos);
                if (!ground.SideSolid[BlockFacing.UP.Index])
                { if (diagnostics != null) diagnostics.Surface++; continue; }
                if (Settings.ProtectClaims && (!isHordeSpawn || !Settings.HordeSpawnsInClaims) &&
                    (w.Claims.Get(feet)?.Length ?? 0) > 0)
                { if (diagnostics != null) diagnostics.Claim++; continue; }
                // MaxTimeOfDayLight = sunlight for the time of day + block light.
                // Horde waves may instead check block light only (default), so
                // the 17:55 opening wave is not blocked by twilight while torches
                // and lanterns still protect lit areas.
                var lightFeet = feet; var lightHead = head;
                int LightAt(BlockPos at, bool blockOnly) => w.BlockAccessor.GetLightLevel(at,
                    blockOnly ? EnumLightLevelType.OnlyBlockLight : EnumLightLevelType.MaxTimeOfDayLight);
                if (!Rules.SpawnLightAllows(lightMode, blockOnly => LightAt(lightFeet, blockOnly), Settings) ||
                    !Rules.SpawnLightAllows(lightMode, blockOnly => LightAt(lightHead, blockOnly), Settings))
                { if (diagnostics != null) diagnostics.Light++; continue; }
                var point = new Vec3d(x + .5, y + cover, z + .5);
                // Particularly important during batched dormant returns: do not
                // place many zombies into one valid block in the same tick.
                if (w.GetEntitiesAround(point, 1, 2,
                    e => e is Zombie zombie && zombie.Alive).Length > 0)
                { if (diagnostics != null) diagnostics.Surface++; continue; }
                // The target player's minimum is already enforced by the radial search.
                // Don't exclude the entire neighborhood of a multiplayer group.
                if (w.AllOnlinePlayers.Any(p => p.Entity != null && p.Entity.Pos.Dimension == dimension &&
                    Math.Pow(p.Entity.Pos.X - point.X, 2) + Math.Pow(p.Entity.Pos.Z - point.Z, 2) <
                    (double)Settings.SpawnMinimumOtherPlayerDistance * Settings.SpawnMinimumOtherPlayerDistance))
                { if (diagnostics != null) diagnostics.Distance++; continue; }
                bool ambientAddition = !isHordeSpawn && !dormantOnly &&
                    lastWatch != null && lastWatch.CanAddAmbientPopulationSpawn(candidateZone, spawningPlayerUid);
                if (ambientOnly && !ambientAddition && lastWatch != null)
                { if (diagnostics != null) diagnostics.Zone++; continue; }
                bool spawned = dormantOnly || (!isHordeSpawn && lastWatch != null && !ambientAddition)
                    ? Population?.TryReactivateAtZone(candidateZone, point, dimension) == true
                    : Spawn(point, dimension, hordeSpawn: isHordeSpawn);
                if (!spawned)
                { if (diagnostics != null) diagnostics.CapOrEntity++; return false; }
                if (ambientAddition) lastWatch.RecordAmbientPopulationSpawn(candidateZone, spawningPlayerUid);
                return true;
            }
        }
        return false;
    }

    public bool IsClearSpawnSpace(BlockPos pos)
    {
        var w = Server.World.BlockAccessor;
        var block = w.GetBlock(pos);
        if (w.GetBlock(pos, BlockLayersAccess.Fluid).Id != 0) return false;
        // Foliage generally has no collision box. Ignore its item/block ID.
        var boxes = block.GetCollisionBoxes(w, pos);
        return boxes == null || boxes.Length == 0;
    }

    // How high the feet stand in a cell the dead can rise in: 0 when it is clear,
    // the depth of the snow when it is snowed in, null when they cannot. From the
    // second layer on snow has a collision box (at most .25 high), and with only
    // clear cells allowed nothing could rise on snowy ground.
    public double? GroundCover(BlockPos feet)
    {
        if (IsClearSpawnSpace(feet)) return 0;
        var w = Server.World.BlockAccessor;
        var block = w.GetBlock(feet);
        if (w.GetBlock(feet, BlockLayersAccess.Fluid).Id != 0 || (block.BlockMaterial != EnumBlockMaterial.Snow &&
            block.Code?.Path?.Contains("snow", StringComparison.Ordinal) != true)) return null;
        double top = block.GetCollisionBoxes(w, feet).Max(box => box?.Y2 ?? 0);
        return top <= .25 ? top : null;
    }

    public bool Spawn(Vec3d pos, int dimension, bool alpha = false, bool restoring = false, bool hordeSpawn = false, ZombieVariant? variant = null)
    {
        // One shared cap for ambient, hordes, dormant wakes, admin test spawns,
        // and death-created Alphas. It never debits a dormant count on failure.
        if (SpawnsPaused || ActiveZombieCapReached) return false;
        // Zone pins (2.5): a Threat/Epicenter pin may promote a rolled spawn to an
        // Alpha and scales special odds. Explicit variants (Screamer summons,
        // /zombiespawn) and death Alphas are never re-rolled.
        var pin = !alpha && variant == null && WorldDirector is LastWatchZones pinned
            ? pinned.PinEffect(WatchZone.FromBlock((int)Math.Floor(pos.X), (int)Math.Floor(pos.Z), dimension))
            : ZonePinEffect.None;
        if (pin.AlphaChance > 0 && Server.World.Rand.NextDouble() < pin.AlphaChance) alpha = true;
        var chosen = alpha ? ZombieVariant.Alpha : variant ?? ZombieVariantRules.Roll(Server.World.Rand.NextDouble(), Settings,
            SpawnVariantMultiplier(pos, dimension) * pin.VariantMultiplier);
        // The bloater's wider body must fit too. A rolled special that does not fit
        // here rises as a normal zombie instead of wasting a good spot; an asked-for
        // one fails, which never consumes dormant/ambient counts.
        if (chosen != ZombieVariant.Normal && chosen != ZombieVariant.Alpha &&
            !CanFitVariant(pos, dimension, chosen == ZombieVariant.Bloater ? .48 : .33,
                ZombieVariantRules.Height(chosen)))
        {
            if (variant != null) return false;
            chosen = ZombieVariant.Normal;
        }
        var type = Server.World.GetEntityType(new AssetLocation("seventhnightzombies:" + ZombieVariantRules.Code(chosen)));
        if (type == null) { Server.Logger.Error("Seventh Night Zombies: requested zombie entity type is missing."); return false; }
        var e = Server.World.ClassRegistry.CreateEntity(type);
        e.Pos.SetPos(pos);
        e.Pos.Dimension = dimension;
        e.Pos.Yaw = (float)(Server.World.Rand.NextDouble() * Math.PI * 2);
        if (hordeSpawn) e.WatchedAttributes.SetBool(HordeSpawnKey, true);
        Server.World.SpawnEntity(e);
        // OnEntitySpawn normally adds this ID; HashSet protects both event
        // orderings and ensures the next spawn in this wave sees the cap.
        if (e is Zombie zombie && e.EntityId > 0 && zombie.Alive && !zombie.IsDormant)
            SetActiveWeight(zombie);
        return true;
    }
    bool HasEyeBandage(IPlayer player)
    {
        var manager = player.InventoryManager;
        if (manager == null) return false;
        foreach (var inventory in manager.Inventories.Values)
        {
            if (inventory?.ClassName == null || !Settings.EyeBandageInventoryClasses.Any(s =>
                 !string.IsNullOrWhiteSpace(s) && inventory.ClassName.Contains(s, StringComparison.OrdinalIgnoreCase))) continue;
            foreach (var slot in inventory)
                if (!slot.Empty && Rules.IsEyeCovering(slot.Itemstack?.Collectible?.Id ?? -1,
                         slot.Itemstack?.Collectible?.Code?.ToString(), Settings))
                    return true;
        }
        return false;
    }
    TextCommandResult StartManualHorde()
    {
        if (SpawnsPaused) return TextCommandResult.Error("Zombie spawns are paused. Use /zombieunpause first.");
        int count = Server.World.AllOnlinePlayers.Count(p => p.Entity != null &&
            IsTarget(p.Entity) && p.Entity.Pos.Dimension == 0);
        if (count == 0) return TextCommandResult.Error("No online surface survival players to spawn near.");
        int summoned = BeginHorde(natural: false);
        return TextCommandResult.Success($"Horde started for {Settings.HordeDurationSeconds:0} real seconds: spawned {summoned} zombies near {count} players. Further waves every {Settings.HordeWaveIntervalSeconds:0} seconds.");
    }

    // Called by BOTH the seventh-night calendar and /zombiehordestart. The
    // identical announcement, cue and initial spawning run for both pathways.
    int BeginHorde(bool natural)
    {
        // A horde that ran out less than a tick ago still owes its report.
        if (!Horde && hordeRecordOpen) EndHorde();
        // A manual event on a horde night fulfills that night's scheduled event,
        // avoiding another announcement after it ends, and counts as that night.
        // A second one the same night is only a summoned horde.
        double days = OutbreakDays;
        bool scheduled = natural;
        if (natural) TakeHordeNight((long)Math.Floor(days) + 1);
        else if (Rules.IsHorde(days, Settings)) scheduled = TakeHordeNight(Rules.NightNumber(days, Settings));
        long now = Server.World.ElapsedMilliseconds;
        hordeUntilMs = now + (long)(Settings.HordeDurationSeconds * 1000);
        nextHordeWaveMs = now + (long)(Settings.HordeWaveIntervalSeconds * 1000);
        initialHordeRetryUntilMs = now + (long)(Settings.HordeInitialRetryWindowSeconds * 1000);
        nextInitialHordeRetryMs = now + (long)(Settings.HordeInitialRetrySeconds * 1000);
        pendingOpeningZombies.Clear();
        lastHorde = true;
        OpenHordeRecord(scheduled);

        // The manual and scheduled events should give the SAME announcement.
        string announcement = $"A raven cries overhead. A {Settings.HordeDurationSeconds / 60.0:0.#}-minute horde is approaching!";
        foreach (var p in Server.World.AllOnlinePlayers.OfType<IServerPlayer>())
            p.SendMessage(0, announcement, EnumChatType.Notification);

        // IMPORTANT: cues are unconditional for each eligible surface survival
        // player. The old nearby-zombie gate silenced scheduled hordes when
        // their first wave had no suitable spawn locations.
        PlayHordeOpeningSounds();
        int spawned = SpawnHordeWave(initialWave: true);

        // Newly created zombies and old nearby zombies each moan once at the
        // start as additional positional audio, independently of the raven.
        foreach (var zombie in Server.World.LoadedEntities.Values.OfType<Zombie>().Where(z => z.Alive))
            if (Server.World.AllOnlinePlayers.Any(p => p.Entity != null && IsTarget(p.Entity) &&
                p.Entity.Pos.Dimension == zombie.Pos.Dimension &&
                p.Entity.Pos.SquareDistanceTo(zombie.Pos.XYZ) <= 28 * 28))
                zombie.OnHordeStarted();

        if (pendingOpeningZombies.Count > 0)
            Server.Logger.Warning($"Seventh Night Zombies: opening horde wave fell short for {pendingOpeningZombies.Count} player(s); retrying every {Settings.HordeInitialRetrySeconds:0}s for up to {Settings.HordeInitialRetryWindowSeconds:0}s.");
        return spawned;
    }

    void PlayHordeOpeningSounds()
    {
        foreach (var p in Server.World.AllOnlinePlayers.OfType<IServerPlayer>())
        {
            if (p.Entity == null || !IsTarget(p.Entity) || p.Entity.Pos.Dimension != 0) continue;
            Server.World.PlaySoundFor(new AssetLocation("seventhnightzombies:sounds/ravencaw"), p,
                false, Settings.ManualHordeSoundRange, 0.9f);
            string recipientId = p.PlayerUID;
            for (int i = 0; i < Settings.ManualHordeMoans; i++)
            {
                int moanIndex = 1 + Server.World.Rand.Next(3);
                int delay = 400 + i * 550;
                Server.Event.RegisterCallback(SafeCall.Tick(Server.Logger, "core.hordeMoan", _ =>
                {
                    var recipient = Server.World.PlayerByUid(recipientId);
                    if (recipient is IServerPlayer living && living.Entity != null && IsTarget(living.Entity) && living.Entity.Pos.Dimension == 0)
                        Server.World.PlaySoundFor(new AssetLocation($"seventhnightzombies:sounds/moan{moanIndex}"), living,
                            false, Settings.ManualHordeSoundRange, 0.75f);
                }), delay);
            }
        }
    }

    // Queues one wave for everyone on the surface, then places the first part of
    // it at once. A small server gets its whole wave immediately, as before; the
    // rest of a big one follows a few zombies per slice (HordeSliceTick).
    // Returns the zombies placed right away.
    int SpawnHordeWave(bool initialWave = false)
    {
        // A wave still being placed when the next one is due is dropped, not stacked.
        hordeQueue.Clear();
        NoteHordeDefenders();
        int asked = 0, players = 0;
        foreach (var p in Server.World.AllOnlinePlayers.OrderBy(_ => Server.World.Rand.Next()))
        {
            if (p.Entity == null || !IsTarget(p.Entity) || p.Entity.Pos.Dimension != 0) continue;
            int minWave = initialWave ? Settings.HordeInitialMinZombiesPerPlayer : Settings.HordeWaveMinZombiesPerPlayer;
            int wanted = Server.World.Rand.Next(minWave, Settings.HordeWaveMaxZombiesPerPlayer + 1) +
                HordeNightRules.ExtraPerWave(HordesHeld(p.Entity), Settings);
            hordeQueue.Add(p.PlayerUID, wanted, initialWave ? Settings.HordeInitialMinZombiesPerPlayer : 0);
            asked += wanted;
            players++;
        }
        int placed = RunHordeSlice(HordeFirstSlice);
        Server.Logger.Notification($"Seventh Night Zombies: horde wave of {asked} for {players} player(s): {placed} placed at once, {hordeQueue.Count} player(s) still in line (block-light bypass: {Settings.HordeSpawnIgnoreLightLevel}; claims bypass: {Settings.HordeSpawnsInClaims}).");
        return placed;
    }
    public const int HordeFirstSlice = 40;

    // Players the opening wave fell short for get back in line; they are placed
    // by the same slices as a wave.
    void RetryOpeningHordeWave()
    {
        foreach (var entry in pendingOpeningZombies) hordeQueue.Add(entry.Key, entry.Value, entry.Value);
        pendingOpeningZombies.Clear();
        RunHordeSlice(Settings.HordePlacementsPerSlice);
    }
    void OnDeath(IServerPlayer p, DamageSource source)
    {
        if (p?.Entity == null) return;
        // Safety net: the entity-death event normally turned them already.
        if (!turnedThisDeath.Contains(p.PlayerUID))
            SafeCall.Run(Server.Logger, "core.turnedFallback", () => TryTurn(p.Entity, source, fallback: true));
        ClearHits(p.PlayerUID);
        NoteHordeDeath(p.PlayerUID);
        bool infected = p.Entity.WatchedAttributes.HasAttribute(InfectionKey);
        bool eaten = source?.SourceEntity is Zombie;
        bool turned = infected && !eaten && source?.Type == EnumDamageType.Poison;
        bool rose = turnedThisDeath.Contains(p.PlayerUID);
        if (eaten || turned || rose)
        {
            string text = rose
                ? $"{p.PlayerName} has turned and walks with the dead, carrying everything they had."
                : $"{p.PlayerName} was {(eaten ? "eaten" : "turned")}.";
            foreach (var recipient in Server.World.AllOnlinePlayers.OfType<IServerPlayer>())
                recipient.SendMessage(0, text, EnumChatType.Notification);
        }
        // No player attribute, position, health, movement, or animation changes
        // during death. The game must own the death camera and respawn entirely.
        // A UID-keyed record also prevents duplicate Alpha spawns if a mod or
        // engine edge case delivers the same death more than once.
        // A player who rose as a turned zombie IS this death's monster: no Alpha too.
        bool infectedAlpha = DeathAlphaRules.InfectedFallback(infected || turned, rose, SpawnsPaused);
        if (!DeathAlphaRules.Wanted(rose, infectedAlpha, Settings.SpawnAlphaOnPlayerDeath, AutomaticSpawnWindowOpen()))
        {
            pendingDeathAlphas.Remove(p.PlayerUID);
            return;
        }
        if (infectedAlpha)
            Server.Logger.Notification("The Last Watch Zombies: {0} died infected without rising as a survivor zombie; an Alpha zombie will rise instead.", p.PlayerName);
        if (!pendingDeathAlphas.ContainsKey(p.PlayerUID))
            pendingDeathAlphas[p.PlayerUID] = (LocalPosition(p.Entity.Pos), p.Entity.Pos.Dimension, infectedAlpha);
    }
    // Avoid clipping the death camera/corpse with a hostile full-size entity.
    // This checks actual block collisions rather than touching player motion.
    bool TrySpawnDeathAlpha(Vec3d deathPos, int dimension)
    {
        var world = Server.World;
        int centerX = (int)Math.Floor(deathPos.X);
        int centerZ = (int)Math.Floor(deathPos.Z);
        (int dx, int dz)[] offsets =
        [
            (12, 0), (-12, 0), (0, 12), (0, -12),
            (9, 9), (-9, 9), (9, -9), (-9, -9),
            (16, 0), (0, 16), (-16, 0), (0, -16),
            (12, 12), (-12, 12), (12, -12), (-12, -12)
        ];
        int baseY = (int)Math.Floor(deathPos.Y);
        foreach (var (dx, dz) in offsets)
        {
            int x = centerX + dx, z = centerZ + dz;
            for (int yOffset = 0; yOffset <= 6; yOffset++)
            {
                int offsetY = yOffset == 0 ? 0 : (yOffset % 2 == 1 ? (yOffset + 1) / 2 : -yOffset / 2);
                int y = baseY + offsetY;
                if (y < 1) continue;
                var feet = new BlockPos(x, y, z, dimension);
                if (world.BlockAccessor.GetChunkAtBlockPos(feet) == null ||
                    GroundCover(feet) is not double cover || !IsClearSpawnSpace(feet.UpCopy())) continue;
                if (!world.BlockAccessor.GetBlock(feet.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                // Same placement protection as ambient and special spawns:
                // never inside a land claim or a Safe-pinned zone.
                if (Settings.ProtectClaims && (world.Claims.Get(feet)?.Length ?? 0) > 0) continue;
                if (WorldDirector is LastWatchZones pinned && pinned.PinEffect(WatchZone.FromBlock(x, z, dimension)).IsSafe) continue;
                // Death-created Alphas are automatic spawns too. Respect the
                // same configured inclusive light limit used by ordinary zombies.
                if (!Rules.IsSpawnLightSafe(world.BlockAccessor.GetLightLevel(feet,
                        EnumLightLevelType.MaxTimeOfDayLight), Settings) ||
                    !Rules.IsSpawnLightSafe(world.BlockAccessor.GetLightLevel(feet.UpCopy(),
                        EnumLightLevelType.MaxTimeOfDayLight), Settings)) continue;
                // A recently respawned player might be near the original death
                // location. Never place a hostile Alpha directly on any player.
                if (world.AllOnlinePlayers.Any(other => other.Entity != null && other.Entity.Alive &&
                    other.Entity.Pos.Dimension == dimension &&
                    Math.Pow(other.Entity.Pos.X - x - .5, 2) + Math.Pow(other.Entity.Pos.Z - z - .5, 2) < 144))
                    continue;
                return Spawn(new Vec3d(x + .5, y + cover, z + .5), dimension, alpha: true);
            }
        }
        return false;
    }

    void OnDisconnect(IServerPlayer p)
    {
        // In creative the clock stopped at the last survival second: leave it there.
        if (p?.Entity != null && IsTarget(p.Entity) && p.Entity.WatchedAttributes.HasAttribute(InfectionKey))
            p.Entity.Attributes.SetDouble(InfectionLastSeenDayKey, Server.World.Calendar.TotalDays);
        infectionClockResumed.Remove(p.PlayerUID);
        ClearHits(p.PlayerUID);
        masks.Forget(p.PlayerUID);
        // Logging out on the death screen does not call the Alpha off: it lies
        // dormant where the player died.
        if (pendingDeathAlphas.Remove(p.PlayerUID, out var pending) && populationLoaded &&
            !SpawnsPaused && (pending.Infected || AutomaticSpawnWindowOpen()))
            Population?.AddPending(pending.Position, pending.Dimension, alpha: true);
        turnedThisDeath.Remove(p.PlayerUID);
    }

    void OnRespawn(IServerPlayer p)
    {
        if (p?.Entity == null) return;
        // Infection and tunic sickness are cleaned AFTER the game's normal
        // respawn. Never modify the dying entity's watched state during death.
        RotCoveredTunicService.ClearSickness(p.Entity);
        p.Entity.Attributes.RemoveAttribute(RotPoisonKey);
        ClearHits(p.PlayerUID);
        masks.Forget(p.PlayerUID);
        p.Entity.WatchedAttributes.RemoveAttribute(InfectionKey);
        p.Entity.Attributes.RemoveAttribute(InfectionServerClockKey);
        p.Entity.WatchedAttributes.RemoveAttribute(InfectionStartDayKey);
        p.Entity.WatchedAttributes.RemoveAttribute(LegacyPoulticeKey);
        p.Entity.WatchedAttributes.RemoveAttribute(CureDosesKey);
        p.Entity.WatchedAttributes.RemoveAttribute(CureLastDoseDayKey);
        p.Entity.WatchedAttributes.RemoveAttribute(CureFirstDoseDayKey);
        p.Entity.Attributes.RemoveAttribute(InfectionLastSeenDayKey);
        ClearStabilizer(p.Entity);
        ClearInfectionDisplay(p.Entity);
        p.Entity.WatchedAttributes.RemoveAttribute(QuietBandageKey);
        if (turnedThisDeath.Remove(p.PlayerUID))
            p.SendMessage(0, "Your body rose as a zombie where you died, carrying your belongings. " +
                "Hunt it down (or ask your friends to) and kill it to get them back.", EnumChatType.Notification);

        if (!pendingDeathAlphas.TryGetValue(p.PlayerUID, out var pending)) return;
        pendingDeathAlphas.Remove(p.PlayerUID);
        // This scheduled callback is now registered ONLY after player respawn,
        // never during the first-person death animation or respawn transition.
        Server.Event.RegisterCallback(_ =>
        {
            try
            {
                if (SpawnsPaused || (!pending.Infected && !AutomaticSpawnWindowOpen())) return;
                if (!TrySpawnDeathAlpha(pending.Position, pending.Dimension))
                {
                    // No physical space is available: the optional expansion
                    // may preserve a pending Alpha as dormant. Never bypass cap.
                    Population?.AddPending(pending.Position, pending.Dimension, alpha: true);
                    Server.Logger.Warning("Seventh Night Zombies: no safe post-respawn death-Alpha spawn site; saved one dormant Alpha instead.");
                }
            }
            catch (Exception ex)
            {
                Server.Logger.Error("Seventh Night Zombies: post-respawn Alpha spawn failed; player respawn is unaffected: " + ex);
            }
        }, Settings.AlphaDeathSpawnDelayMilliseconds);
    }
    public override void Dispose()
    {
        CompatibilityHooks.Uninstall();
        if (Server == null) return;
        // The engine disposes mod systems BEFORE its final shutdown save
        // (ServerSystemModHandler runs ahead of ServerSystemLoadAndSaveGame), so
        // the GameWorldSave handler removed below would miss it. Store the
        // dormant pool and stake timers now; the engine writes them to disk next.
        try { SavePopulation(); }
        catch (Exception ex) { Server.Logger.Error("The Last Watch Zombies: shutdown save of the dormant population failed: " + ex); }
        pendingDeathAlphas.Clear();
        ClearActiveLedger();
        Server.Event.SaveGameLoaded -= LoadPopulation;
        Server.Event.GameWorldSave -= SavePopulation;
        Server.Event.OnEntityLoaded -= TrackZombie;
        Server.Event.OnEntitySpawn -= OnNewZombie;
        Server.Event.UnregisterGameTickListener(tickId);
        Server.Event.UnregisterGameTickListener(hordeSliceId);
        Server.Event.PlayerDeath -= OnDeath;
        turnedThisDeath.Clear();
        Server.Event.PlayerDisconnect -= OnDisconnect;
        Server.Event.PlayerRespawn -= OnRespawn;
        Server.Event.PlayerReady -= OnPlayerReady;
    }
}

// Which deaths raise a death Alpha (after respawn).
public static class DeathAlphaRules
{
    // An infected death that produced no survivor zombie always gets an Alpha.
    public static bool InfectedFallback(bool infectedDeath, bool rose, bool paused) => infectedDeath && !rose && !paused;
    public static bool Wanted(bool rose, bool infectedFallback, bool deathAlphaSetting, bool automaticWindowOpen) =>
        !rose && (infectedFallback || (deathAlphaSetting && automaticWindowOpen));
}
