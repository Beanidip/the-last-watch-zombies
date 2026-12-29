using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SeventhNightZombies;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.Essentials;
using Vintagestory.GameContent;

public static partial class VariantRegression
{
    // 2.10.1: fixes from the second whole-mod read.
    public static void RunReview2101(Action<bool, string> check)
    {
        HordeCredit(check);
        HordeRestart(check);
        HordeAndHeldGround(check);
        EyeBandages(check);
        TunicAndMasks(check);
        OnePlayerFails(check);
        SmallRecords(check);
        WalkingGoals(check);
        FollowingTheAlpha(check); Furniture(check);
        BeforeTheCalendar(check);
        DamagedSurvivor(check);
        HeadHeight(check);
        GraceAndHorde(check);
        CreativePause(check);
        KillBeforeCrash(check);
        CalendarTurnedBack(check);
        OtherDimensionPursuit(check); MapOverlay(check); LogoutOnDeathScreen(check);
        SiegeFromAPath(check); SnowyGround(check);
    }

    static Fixture HordeNight(int held)
    {
        var f = new Fixture(true) { Terrain = 64 }; f.Now = 1000;
        _ = f.Core.OutbreakDays; // the outbreak starts on day 0
        f.Day = 6.8;
        f.Core.SetWorldRulesForTests(0, false);
        f.Player.Attributes.SetInt(SeventhNightSystem.HordesHeldKey, held);
        SilentServerPlayer.Messages.Clear();
        return f;
    }
    static int Held(Fixture f) => SeventhNightSystem.HordesHeld(f.Player);

    static void HordeCredit(Action<bool, string> check)
    {
        static DamageSource Blow(Fixture x) => new() { Source = EnumDamageSource.Player, SourceEntity = x.Player };
        var f = HordeNight(5);
        Call(f.Core, "BeginHorde", true);
        f.Core.NoteZombiePutDown(Blow(f), 4);
        Call(f.Core, "BeginHorde", false);
        SilentServerPlayer.Messages.Clear();
        Call(f.Core, "EndHorde");
        check(Held(f) == 6 && SilentServerPlayer.Messages.Single().Contains("You put down 4 of them"),
            "/zombiehordestart during the seventh night keeps the score and the held night");

        f = HordeNight(5);
        Call(f.Core, "BeginHorde", false);
        Call(f.Core, "EndHorde");
        check(Held(f) == 6 && !f.Core.TryStartScheduledHordeBeforeMigration(true), "a horde summoned in place of the seventh night counts as it");
        Call(f.Core, "BeginHorde", false);
        Call(f.Core, "EndHorde");
        check(Held(f) == 6, "a second one the same night does not count again");

        f = HordeNight(5); f.Day = 4.8;
        Call(f.Core, "BeginHorde", false);
        Call(f.Core, "EndHorde");
        check(Held(f) == 5, "a horde summoned on another night never counts");

        f = HordeNight(5);
        Call(f.Core, "BeginHorde", true);
        f.Now += (long)(f.Core.Settings.HordeDurationSeconds * 1000) + 1;
        SilentServerPlayer.Messages.Clear();
        Call(f.Core, "BeginHorde", false);
        check(Held(f) == 6 && SilentServerPlayer.Messages.Any(m => m.Contains("held 6 seventh nights")),
            "a horde that just ran out is reported before the next one starts");
    }

    static void HordeRestart(Action<bool, string> check)
    {
        var f = HordeNight(5);
        Call(f.Core, "BeginHorde", true);
        f.Core.NoteZombiePutDown(new DamageSource { Source = EnumDamageSource.Player, SourceEntity = f.Player }, 3);
        Call(f.Core, "NoteHordeDeath", "test");
        Call(f.Core, "SaveHordeRemaining"); Call(f.Core, "SaveHordeRecord");

        Fixture Restarted(Fixture from, bool withRecord)
        {
            var g = HordeNight(5); g.Now = 50; g.Day = 7.01;
            foreach (var (key, bytes) in from.Saved) g.Saved[key] = bytes;
            if (!withRecord) g.Saved.Remove("seventhnight-horde-record");
            Call(g.Core, "RestoreHorde"); Call(g.Core, "RestoreHordeRecord");
            Call(g.Core, "ResumeHordeRecord", g.Core.Horde);
            return g;
        }
        var after = Restarted(f, true);
        check(after.Core.Horde, "the horde goes on after a restart");
        SilentServerPlayer.Messages.Clear();
        Call(after.Core, "EndHorde");
        check(Held(after) == 4 && SilentServerPlayer.Messages.Single().Contains("You put down 3 of them") &&
              SilentServerPlayer.Messages.Single().Contains("1 defender fell"), "with its score and its fallen");
        Call(after.Core, "SaveHordeRemaining"); after.Now += 10_000_000; Call(after.Core, "SaveHordeRecord");
        check(after.Saved["seventhnight-horde-record"].Length == 0, "no horde, no saved score");

        after = Restarted(f, false);
        Call(after.Core, "EndHorde");
        check(after.Core.Horde && Held(after) == 6, "a save from 2.10.0 without a score still resumes as before");

        var summoned = HordeNight(5); summoned.Day = 4.8;
        Call(summoned.Core, "BeginHorde", false);
        Call(summoned.Core, "SaveHordeRemaining"); Call(summoned.Core, "SaveHordeRecord");
        after = Restarted(summoned, true);
        Call(after.Core, "EndHorde");
        check(Held(after) == 5, "a summoned horde does not turn into a seventh night by restarting");
    }

    static void HordeAndHeldGround(Action<bool, string> check)
    {
        var f = HordeNight(0);
        var director = new LastWatchZones();
        Set(director, "core", f.Core); Set(director, "sapi", f.Api);
        var fresh = f.Zombie("zombie"); fresh.WatchedAttributes.SetBool(SeventhNightSystem.HordeSpawnKey, true);
        f.Loaded[fresh.EntityId] = fresh;
        check(director.ZonesWithWalkingDead().Values.Sum() == 1, "last week's horde zombie still keeps a zone from being clear");
        Call(f.Core, "BeginHorde", true);
        check(director.ZonesWithWalkingDead().Count == 0, "tonight's horde does not");
        var old = f.Zombie("zombie"); f.Loaded[old.EntityId] = old;
        check(director.ZonesWithWalkingDead().Values.Sum() == 1, "an ordinary zombie does, horde or not");
        var crowd = (HordeZombie)f.Zombie("horde");
        check(crowd.WatchedAttributes.GetFloat("regenSpeed", 1) == 1, "creatures heal by default");
        crowd.PrepareMembers(10, 200);
        check(crowd.WatchedAttributes.GetFloat("regenSpeed", 1) == 0, "a horde creature does not: its fallen bodies stay down");
    }

    static void EyeBandages(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        foreach (var item in new[] { "bandageeyes", "bandageleft", "bandageright", "eyepatchleatherleft", "eyepatchstuddedright" })
            check(Rules.IsEyeCovering(1, "game:clothes-face-" + item, c), "vanilla eye covering known by name: " + item);
        check(!Rules.IsEyeCovering(3889, "game:clothes-face-glasses", c) && !Rules.IsEyeCovering(1, "game:bandage-clean", c),
            "neither an item number nor a medical bandage counts");
        Config Migrated(string json)
        {
            var old = new Config(); JsonConvert.PopulateObject(json, old);
            StandaloneConfigStorage.MigrateEyeBandageIds(old); return old;
        }
        check(Migrated("{\"QuietEyeBandageItemIds\":[3889,3890]}").QuietEyeBandageItemIds.Length == 0, "the old default numbers are dropped");
        check(Migrated("{\"QuietEyeBandageItemIds\":[12]}").QuietEyeBandageItemIds.SequenceEqual([12]), "an admin's own numbers are kept");
        check(Migrated("{\"QuietEyeBandageItemIds\":[3889,3890],\"EyeBandageIdsVersion\":1}").QuietEyeBandageItemIds.Length == 2, "only once");
    }

    // The interface has a member that a generated stand-in cannot implement.
    sealed class DressedPlayer : Vintagestory.Server.ServerPlayer, IPlayer
    {
        public DressedPlayer() : base(null, null) { }
        public new EntityPlayer Entity { get; set; }
        public new IPlayerInventoryManager InventoryManager { get; set; }
    }

    static void TunicAndMasks(Action<bool, string> check)
    {
        var grass = new Item { Code = new AssetLocation("game:clothes-upperbody-grass"), GuiTransform = new ModelTransform { Scale = 1.69f },
            Textures = new Dictionary<string, CompositeTexture> { ["cloth"] = new(new AssetLocation("game:cloth")) } };
        var tunic = new Item { Code = new AssetLocation(RotCoveredTunicService.ItemCode) };
        var world = Fake.Make<IWorldAccessor>((m, a) => m.Name != "GetItem" ? null :
            ((AssetLocation)a[0]).Domain == "game" ? grass : tunic);
        var logger = Fake.Make<ILogger>((m, a) => null);
        RotTunicVisuals.InheritGrassShirt(Fake.Make<ICoreAPI>((m, a) => m.Name switch
            { "get_Side" => EnumAppSide.Server, "get_World" => world, "get_Logger" => logger, _ => null }));
        check(tunic.GuiTransform?.ScaleXYZ.X == 1.69f && !ReferenceEquals(tunic.GuiTransform, grass.GuiTransform),
            "the Rot Covered Tunic takes its icon placement from the grass shirt");

        // Worn for part of the drain time: remembered on the item, not sent to every client.
        var inventory = new InventoryGeneric(1, "character-test", null);
        tunic.Durability = 20;
        var worn = new ItemStack(tunic);
        worn.Attributes.SetBool("seventhnightzombies-rot-tunic-first-wear", true);
        inventory[0].Itemstack = worn;
        int synced = 0;
        inventory.SlotModified += _ => synced++;
        var wearer = new EntityPlayer();
        var manager = Fake.Make<IPlayerInventoryManager>((m, a) => m.Name == "get_Inventories"
            ? new Dictionary<string, IInventory> { ["character"] = inventory } : null);
        var player = (DressedPlayer)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DressedPlayer));
        player.Entity = wearer; player.InventoryManager = manager;
        var service = new RotCoveredTunicService();
        for (int i = 0; i < 3; i++) service.TickPlayer(player, 1, new Config { RotTunicDrainSeconds = 30 });
        check(worn.Attributes.GetDouble("seventhnightzombies-rot-tunic-wear-elapsed") == 3 && synced == 0,
            "a worn tunic is only sent to the clients when it loses durability");
    }

    static void OnePlayerFails(Action<bool, string> check)
    {
        var f = HordeNight(0); f.Day = 6.75;
        Set(f.Core, "populationLoaded", true);
        // A player whose inventory (or modded item) throws every second.
        Set(f.Core, "masks", null);
        long before = SafeCall.Failures("core.player");
        Exception thrown = null;
        try { Call(f.Core, "Tick", 1f); } catch (Exception e) { thrown = e; }
        check(thrown == null && SafeCall.Failures("core.player") == before + 1, "one failing player is skipped, the rest of the second goes on: " + thrown?.InnerException);
    }

    static void SmallRecords(Action<bool, string> check)
    {
        var world = new StabilityRegression.World();
        var director = StabilityRegression.Director(world, out var zones);
        director.UpdateBonfire(new BlockPos(5, 64, 5, 0), 0, 0);
        check(zones.Count == 0, "removing a bonfire that was never lit leaves no zone record");

        var f = new Fixture();
        f.Saved["thelastwatch-stake-timers"] = Encoding.UTF8.GetBytes("[null,{\"Code\":null,\"Remaining\":3}]");
        bool loaded = true;
        try { Call(f.Core, "LoadStakeTimers"); } catch { loaded = false; }
        check(loaded, "a damaged stake timer entry is skipped, not fatal to the world load");
    }

    static void WalkingGoals(Action<bool, string> check)
    {
        // Ground is solid up to y=64: the block to stand in is 65.
        var f = new Fixture();
        int? Find(int y, int up, int down) => StandingRoom.Find(f.World.BlockAccessor, 6, y, 0, 0, up, down);
        check(Find(65, 0, 2) == 65 && Find(66, 0, 2) == 65 && Find(67, 0, 2) == 65, "a jumping player is sought on the ground below");
        check(Find(68, 0, 2) == null && Find(62, 4, 4) == 65 && Find(60, 4, 4) == null, "uphill and downhill, within the limits");
        var slab = new Block { BlockId = 5, CollisionBoxes = new[] { new Cuboidf(0, 0, 0, 1, .5f, 1) } };
        var air = new Block { BlockId = 0, CollisionBoxes = Array.Empty<Cuboidf>() };
        var blocks = Fake.Make<IBlockAccessor>((m, a) => m.Name == "GetBlock" ? ((BlockPos)a[0]).Y == 65 ? slab : air : null);
        check(StandingRoom.Find(blocks, 0, 66, 0, 0, 0, 2) == 66 && StandingRoom.CanStand(blocks, 0, 65, 0, 0), "a slab is stood on");

        var z = f.Zombie("zombie"); f.Now = 5000;
        Set(z, "lastKnownPreyPosition", new Vec3d(20, 65, 0));
        Set(z, "lostPreyUntilMs", 20000L); Set(z, "nextLostPreyRouteMs", 20000L);
        Set(z, "routePending", true);
        check((bool)Call(z, "FollowLastKnownPrey", f.Now), "the search for lost prey goes on while its route is being worked out");
        Set(z, "routePending", false);
        check(!(bool)Call(z, "FollowLastKnownPrey", f.Now), "no way to where the prey was last seen: the zombie moves on instead of standing still");
    }

    // Records where a zombie asks to go instead of searching for a way there.
    sealed class RouteCatcher : WaypointsTraverser
    {
        public Vec3d Goal;
        public RouteCatcher() : base(null) { }
        public override bool NavigateTo_Async(Vec3d target, float movingSpeed, float targetDistance, Action OnGoalReached,
            Action OnStuck, Action onNoPath = null, int searchDepth = 999, int mhdistanceTolerance = 0, EnumAICreatureType? creatureType = null)
        { Goal = target; return true; }
    }
    static void FollowingTheAlpha(Action<bool, string> check)
    {
        var f = new Fixture(); f.Now = 5000;
        var z = f.Zombie("zombie"); var alpha = f.Zombie("alphazombie");
        z.Pos.SetPos(.5, 65, .5); alpha.Pos.SetPos(12.5, 66.4, .5);
        alpha.State = EnumEntityState.Active;
        var routes = (RouteCatcher)RuntimeHelpers.GetUninitializedObject(typeof(RouteCatcher));
        Set(z, "path", routes); Set(z, "alphaLeader", alpha);
        check((bool)Call(z, "FollowAlpha", f.Now) && routes.Goal?.Y == 65 && routes.Goal.X == 12.5,
            "a pack follows its Alpha to the ground below it, also while the Alpha steps up or down: " + routes.Goal);
    }

    static void Furniture(Action<bool, string> check)
    {
        var f = new Fixture();
        var stand = (EntityArmorStand)RuntimeHelpers.GetUninitializedObject(typeof(EntityArmorStand));
        stand.Code = new AssetLocation("othermod:wardrobe-stand");
        check(!(bool)Call(f.Core, "JudgeTargetCode", stand), "another mod's armour stand is not prey");
        f.Core.Settings.TargetWhitelist = ["othermod:wardrobe-stand"];
        check((bool)Call(f.Core, "JudgeTargetCode", stand), "unless the server lists it as a target");
    }

    // The engine starts mods before it creates the calendar: a grace timer
    // (the Exploration play style has one) must not stop the mod from starting.
    static void BeforeTheCalendar(Action<bool, string> check)
    {
        var f = new Fixture { NoCalendar = true };
        f.Core.SetWorldRulesForTests(5, false);
        double left = -1; Exception thrown = null;
        try { left = f.Core.GraceDaysLeft; } catch (Exception e) { thrown = e; }
        check(thrown == null && left == 5, "the grace timer can be read while the server is still starting: " + thrown?.Message);
        check(!f.Saved.ContainsKey("seventhnight-day-origin"), "reading it early does not fix the first day of the outbreak");
    }

    static void DamagedSurvivor(Action<bool, string> check)
    {
        var f = new Fixture(cure: true);
        var record = new StoredSurvivor { Id = "torn", OwnerName = "Torn", X = 2.5, Y = 65, Z = 2.5, SkinConfig = "not base64" };
        record.Stacks.Add(new StoredSurvivorStack { Slot = SurvivorLoadout.FirstLoot, Code = "game:knife", Size = 1, Attributes = "not base64" });
        record.Stacks.Add(new StoredSurvivorStack { Slot = SurvivorLoadout.FirstLoot + 1, Code = "game:bread", Size = 2 });
        SurvivorZombie woken = null;
        try { woken = f.Core.WakeStoredSurvivor(record); } catch { }
        check(woken?.CarriedStacks == 1, "a survivor with one unreadable stack and look still wakes with the rest");

        // Something (another mod, say) throws half way through the wake.
        var g = new Fixture(cure: true) { SpawnFails = true };
        var kept = new StoredSurvivor { Id = "kept", OwnerName = "Kept", X = 2.5, Y = 65, Z = 2.5 };
        kept.Stacks.Add(new StoredSurvivorStack { Slot = SurvivorLoadout.FirstLoot, Code = "game:bread", Size = 2 });
        try { g.Core.WakeStoredSurvivor(kept); } catch (InvalidOperationException) { }
        check(!kept.Awake && !kept.Tombstone && kept.Stacks.Count == 1 && g.Removed == 1,
            "a wake that fails half way keeps the belongings stored and removes the body");
        g.SpawnFails = false;
        check(g.Core.WakeStoredSurvivor(kept)?.CarriedStacks == 1, "and the next try wakes it with everything");
    }

    static void HeadHeight(Action<bool, string> check)
    {
        var f = new Fixture();
        var z = f.Zombie("zombie");
        bool Straight() => (bool)Call(z, "CanDirectPursue", new Vec3d(6.5, 65, .5));
        check(Straight(), "open ground: straight at the prey");
        f.Beam = (3, 65);
        check(!Straight(), "a block at leg height needs a route");
        f.Beam = (3, 66);
        check(!Straight(), "so does a beam at head height");
        // Caught on a corner: new headings alone must not go on for ever.
        void Field(string name, object value) => typeof(Zombie).GetField(name, Hidden)!.SetValue(z, value);
        bool Stalled() => (bool)Call(z, "DirectWalkStalled");
        Field("directPursuitActive", true);
        int headings = 1;
        while (!Stalled() && headings < 20) headings++;
        check(headings == Zombie.DirectStallLimit + 1, "a zombie that gets nowhere on a straight walk asks for a route");
        bool walking = false;
        for (int i = 0; i < 10; i++) { z.Pos.X += .3; walking |= Stalled(); }
        check(!walking, "one that is walking keeps going straight");
    }

    static void SnowyGround(Action<bool, string> check)
    {
        var f = HordeNight(0);
        bool Rises(double y) => (bool)Call(f.Core, "TrySpawnDeathAlpha", new Vec3d(.5, 65, .5), 0) && f.Spawned.Last().Pos.Y == y;
        check(Rises(65), "bare ground: the dead rise");
        f.SnowTop = .125f;
        check(f.Core.GroundCover(new BlockPos(3, 65, 3, 0)) == .125, "deep snow is ground cover, not an obstacle");
        check(Rises(65.125) && f.Core.CanFitVariant(new Vec3d(3.5, 65.125, 3.5), 0, .33), "they rise on deep snow, standing on it");
        check(((Vec3d)Call(f.Core, "FindSurvivorSpot", new Vec3d(.5, 65.125, .5), 0)).Y == 65.125, "a survivor too");
        var z = f.Zombie("zombie"); z.Pos.SetPos(.5, 65.125, .5);
        check((bool)Call(z, "ClearBiteTo", new BlockPos(1, 65, 0, 0)), "snow does not keep a zombie from Rot Concentrate");
        z.Pos.Y = 65;
        check((bool)Call(z, "CanDirectPursue", new Vec3d(6.5, 65, .5)), "nor from walking straight at its prey");
        f.SnowTop = .5f;
        check(f.Core.GroundCover(new BlockPos(3, 65, 3, 0)) == null, "a half-high block is an obstacle");
    }

    static void SiegeFromAPath(Action<bool, string> check)
    {
        var f = new Fixture(true) { Beam = (1, 65) };
        f.Player.Pos.SetPos(6.5, 65, .5);
        var z = f.Zombie("zombie"); z.Pos.SetPos(.5, 65, .5);
        typeof(Zombie).GetField("target", Hidden)!.SetValue(z, f.Player);
        BlockPos Struck() => (BlockPos)typeof(Zombie).GetMethod("FindSiegeObstruction", Hidden)!.Invoke(z, null);
        check(Struck() is { X: 1, Y: 65 }, "siege from level ground: the wall in front");
        f.StonePath = true; z.Pos.Y = 64.9375;
        check(Struck() is { X: 1, Y: 65 }, "siege from a stone path or farmland: the wall, not the ground");
        f.Beam = (1, 66);
        check(Struck() is { X: 1, Y: 66 }, "and the block at head height after it");
        f.OpenDoor = true;
        check(Struck() == null, "an open door at the side is not in the way");
        f.Beam = null;
        check(Struck() == null, "the path itself is never what stops a zombie");

        f = new Fixture(true) { Doorway = true };
        f.Player.Pos.SetPos(6.5, 65, .5);
        foreach (var (code, sides) in new[] { ("zombie", false), ("horde", true) })
        {
            z = f.Zombie(code); z.Pos.SetPos(.5, 65, .5);
            typeof(Zombie).GetField("target", Hidden)!.SetValue(z, f.Player);
            check(sides ? Struck() is { X: 1, Y: 65, Z: -1 or 1 } : Struck() == null,
                sides ? "a crowd breaks the sides of a doorway too narrow for it" : "one zombie walks through an open doorway");
        }
        f.Doorway = false;
        check(Struck() == null, "and nothing where the way is wide enough");
    }

    static void GraceAndHorde(Action<bool, string> check)
    {
        var f = HordeNight(0); f.Day = 3;
        check(Math.Floor(f.Core.NextHordeStartDay()) + 1 == 7, "the first horde is announced for night 7");
        f.Core.SetWorldRulesForTests(10, false);
        check(Math.Floor(f.Core.NextHordeStartDay()) + 1 == 14, "a ten-day grace timer moves the announced horde to night 14");
    }

    static void LogoutOnDeathScreen(Action<bool, string> check)
    {
        var f = HordeNight(0);
        typeof(SeventhNightSystem).GetField("populationLoaded", Hidden)!.SetValue(f.Core, true);
        var pending = (Dictionary<string, (Vec3d, int, bool)>)typeof(SeventhNightSystem).GetField("pendingDeathAlphas", Hidden)!.GetValue(f.Core)!;
        pending[f.Player.Player.PlayerUID] = (new Vec3d(5, 100, 5), 0, true);
        long before = ((ZombiePopulation)f.Core.Population).DormantCount;
        Call(f.Core, "OnDisconnect", f.Player.Player);
        check(pending.Count == 0 && ((ZombiePopulation)f.Core.Population).DormantCount == before + 1, "logging out on the death screen leaves the Alpha dormant");
    }

    static void CreativePause(Action<bool, string> check)
    {
        var f = HordeNight(0); f.Day = 2;
        var player = f.Player.Player;
        void Mode(EnumGameMode mode) => player.WorldData.GetType().GetField("GameMode", Hidden | BindingFlags.Public)!.SetValue(player.WorldData, mode);
        f.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey, 0);
        f.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionStartDayKey, 1);
        Call(f.Core, "TickPlayer", player, 1f);
        Mode(EnumGameMode.Creative);
        f.Day = 2.5; Call(f.Core, "TickPlayer", player, 1f);
        f.Day = 30; Call(f.Core, "TickPlayer", player, 1f);
        check(f.Core.TryTakeCureDose(f.Player) && f.Player.Alive, "a cure taken in creative mode is not too late");
        f.Player.WatchedAttributes.SetInt(SeventhNightSystem.CureDosesKey, 0);
        f.Day = 40; Call(f.Core, "TickPlayer", player, 1f);
        Call(f.Core, "OnDisconnect", player); // logging out in creative keeps the pause
        Mode(EnumGameMode.Survival);
        Call(f.Core, "TickPlayer", player, 1f);
        check(f.Player.Alive && Math.Abs(f.Player.WatchedAttributes.GetDouble(SeventhNightSystem.InfectionStartDayKey) - 39) < .01,
            "days in creative mode do not count towards the infection's deadline");
    }

    // The journal remembers a kill at once, the looter's inventory only at the
    // next world save: after a crash the survivor must come back, not vanish.
    static void KillBeforeCrash(Action<bool, string> check)
    {
        static StoredSurvivorSnapshot Copy(params StoredSurvivor[] s) => new() { SaveToken = "t", Survivors = s.ToList() };
        StoredSurvivor Killed(string id) => new() { Id = id, Generation = 3, Tombstone = true };
        var stored = new StoredSurvivor { Id = "a", Generation = 2 };
        stored.Stacks.Add(new StoredSurvivorStack { Code = "game:knife", Size = 1 });
        var saved = Copy(stored, new StoredSurvivor { Id = "b", Generation = 2, Tombstone = true });
        var journal = Copy(Killed("a"), Killed("b"), Killed("c"));
        check(SeventhNightSystem.UndoUnsavedKills(journal, saved) == 2, "kills made after the last world save are undone by a crash");
        check(journal.Survivors[0].Stacks.Count == 1 && !journal.Survivors[0].Tombstone, "a survivor asleep at the save sleeps there again with its belongings");
        check(!SurvivorStorage.IsStaleCopy(journal.Survivors[1], 2), "one that was awake at the save is genuine again");
        check(journal.Survivors[2].Tombstone, "one the save never knew stays dead: its owner has the belongings back");
        var same = Copy(Killed("a"));
        check(SeventhNightSystem.UndoUnsavedKills(same, Copy(Killed("a"))) == 0 && same.Survivors[0].Tombstone, "after a clean stop a kill is final");
    }

    static void CalendarTurnedBack(Action<bool, string> check)
    {
        var f = new Fixture { Day = 3.5 };
        var zones = new LastWatchZones();
        void Set(string name, object value) => typeof(LastWatchZones).GetField(name, Hidden)!.SetValue(zones, value);
        Set("sapi", f.Api); Set("core", f.Core); Set("zonesLoaded", true); Set("lastRoll", 40L);
        Call(zones, "Tick", 5f);
        check((long)typeof(LastWatchZones).GetField("lastRoll", Hidden)!.GetValue(zones)! == 2, "with the calendar turned back, the next sunset rolls again");
    }

    // With the minimap on the game never reports the map as opened.
    static void MapOverlay(Action<bool, string> check)
    {
        var layer = new LastWatchMapLayer(new Fixture().Api, null);
        bool Shown() => (bool)typeof(LastWatchMapLayer).GetField("authorized", Hidden)!.GetValue(layer)!;
        void Receive(bool hidden) => layer.OnDataFromServer(System.Text.Encoding.UTF8.GetBytes(
            Newtonsoft.Json.JsonConvert.SerializeObject(new LastWatchMapLayer.MapSnapshot { Hidden = hidden })));
        Receive(false); check(Shown(), "a snapshot shows the zombie overlay");
        Receive(true); check(!Shown(), "switching it off hides it without reopening the map");
        var sent = (Dictionary<string, long>)typeof(LastWatchMapLayer).GetField("lastSentMs", Hidden)!.GetValue(layer)!;
        check(layer.RefreshDue("a", 5), "an admin who has had no snapshot gets one");
        sent["a"] = 5;
        check(!layer.RefreshDue("a", 9000) && layer.RefreshDue("a", 10005), "looking around refreshes it at most every ten seconds");
    }

    static void OtherDimensionPursuit(Action<bool, string> check)
    {
        var f = new Fixture();
        var z = f.Zombie("zombie");
        z.Pos.Dimension = 1;
        check((bool)Call(z, "CanDirectPursue", z.Pos.XYZ.AddCopy(5, 0, 0)), "zombies also walk straight at prey outside the overworld");
    }
}
