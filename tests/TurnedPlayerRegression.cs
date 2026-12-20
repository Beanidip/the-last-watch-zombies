using System.Reflection;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

// 2.6 players who turn: a player killed by the infection itself rises as a
// zombie named after them, carrying their belongings; killing it drops them.
public static partial class VariantRegression
{
    // A player whose lethal hit runs the death handler synchronously, the way
    // EntityBehaviorHealth calls Entity.Die inside ReceiveDamage.
    sealed class DyingPlayer : EntityPlayer
    {
        public Action<DamageSource> OnHit;
        public int Hits;
        public override bool ReceiveDamage(DamageSource source, float damage) { Hits++; OnHit?.Invoke(source); return true; }
    }

    public static void RunTurned(Action<bool, string> check)
    {
        var c = new Config();
        check(c.TurnedPlayersEnabled && c.TurnedPlayerTakesWornGear, "turned: both settings default on");
        check(StandaloneConfigStorage.MainOwns(nameof(Config.TurnedPlayersEnabled)) &&
              StandaloneConfigStorage.MainOwns(nameof(Config.TurnedPlayerTakesWornGear)), "turned: settings live in the main config");
        check(AdminConfiguration.Keys.TryGetValue("turnedplayers", out var k1) && k1 == nameof(Config.TurnedPlayersEnabled) &&
              AdminConfiguration.Keys.TryGetValue("turnedgear", out var k2) && k2 == nameof(Config.TurnedPlayerTakesWornGear),
            "turned: /zombieconfig turnedplayers and turnedgear");

        // ---- who turns: any death while infected, or the infection's own blow
        check(TurnedPlayerRules.Turns(true, true, true, true), "turned: infection death in Survival turns");
        check(TurnedPlayerRules.Turns(true, true, true, false), "turned: any other death while infected turns too");
        check(TurnedPlayerRules.Turns(true, true, false, true), "turned: the infection's blow turns even without the infection mark");
        check(!TurnedPlayerRules.Turns(true, true, false, false), "turned: an uninfected death never turns");
        check(!TurnedPlayerRules.Turns(false, true, true, true), "turned: disabled setting, no turning");
        check(!TurnedPlayerRules.Turns(true, false, true, true), "turned: Creative/Spectator never turns");

        // ---- which inventories (vanilla class names)
        var carried = TurnedPlayerRules.InventoriesToTake(false).ToArray();
        check(carried.SequenceEqual(new[] { "hotbar", "backpack", "craftinggrid", "mouse" }), "turned: carries hotbar, backpacks, crafting grid, held cursor item");
        check(TurnedPlayerRules.InventoriesToTake(true).Contains("character") && !carried.Contains("character"),
            "turned: worn gear only with TurnedPlayerTakesWornGear");
        check(!TurnedPlayerRules.InventoriesToTake(true).Contains("creative") && !TurnedPlayerRules.InventoriesToTake(true).Contains("ground"),
            "turned: never the creative or ground inventories");

        // ---- taking items: slots end empty, bag contents ride inside their bags
        var items = new Dictionary<string, Item>();
        Item MakeItem(string code, int id) => items[code] = new Item { Code = new AssetLocation("game", code), ItemId = id };
        var knife = MakeItem("knife-generic-copper", 501); var bread = MakeItem("bread-spelt-perfect", 502);
        var bag = MakeItem("backpack-normal", 503); var coat = MakeItem("clothes-upperbody-coat", 504);
        var s1 = new ItemSlot(null) { Itemstack = new ItemStack(knife, 1) };
        var s2 = new ItemSlot(null);
        var s3 = new ItemSlot(null) { Itemstack = new ItemStack(bread, 7) };
        var content = new ItemSlotBagContent(null, 0, 0, EnumItemStorageFlags.General) { Itemstack = new ItemStack(bread, 3) };
        var taken = TurnedPlayerRules.TakeAll(new[] { s1, s2, s3, content });
        check(taken.Count == 2 && taken[0].Collectible == knife && taken[1].StackSize == 7, "turned: every filled slot is taken, empty ones skipped");
        check(s1.Empty && s3.Empty, "turned: the player's slots are emptied (vanilla then has nothing to drop: no duplicates)");
        check(!content.Empty, "turned: backpack content slots are left to travel inside the bag stack");
        check(TurnedPlayerRules.TakeAll(null).Count == 0 && TurnedPlayerRules.TakeFromPlayer(null, true).Count == 0,
            "turned: no inventories, nothing taken, no exception");

        // ---- the death itself (fake server)
        var fx = new Fixture(cure: true);
        foreach (var it in items.Values) fx.Items[it.ItemId] = it;
        int takeCalls = 0; bool lastWorn = false;
        fx.Core.TakeBelongings = (p, worn) =>
        {
            takeCalls++; lastWorn = worn;
            var list = new List<ItemStack> { new(knife, 1), new(bag, 1) };
            if (worn) list.Add(new ItemStack(coat, 1));
            return list;
        };
        var dying = new DyingPlayer { Alive = true, World = fx.World, Api = fx.Api, EntityId = 77 };
        dying.WatchedAttributes.SetString("playerUID", "test");
        dying.Pos.SetPos(12.5, 70, -4.5); dying.Pos.Yaw = 1.25f;
        var poison = new DamageSource { Source = EnumDamageSource.Internal, Type = EnumDamageType.Poison, IgnoreInvFrames = true };
        dying.OnHit = s => fx.Core.OnPlayerEntityDeath(dying, s);
        var blow = typeof(SeventhNightSystem).GetMethod("InfectionBlow", Hidden)!;
        var blowField = typeof(SeventhNightSystem).GetField("infectionBlowEntityId", Hidden)!;

        // An uninfected death: no zombie, nothing taken (not even by the fallback).
        int spawnedBefore = fx.Spawned.Count;
        fx.Core.OnPlayerEntityDeath(dying, poison);
        check(fx.Spawned.Count == spawnedBefore && takeCalls == 0, "turned: an uninfected death outside an infection blow does not turn");
        check(!fx.Core.TryTurn(dying, poison, fallback: true) && fx.Spawned.Count == spawnedBefore && takeCalls == 0,
            "turned: the player-death fallback ignores uninfected deaths");

        // The infection's lethal blow.
        blow.Invoke(fx.Core, new object[] { dying, poison, 1000f });
        check((long)blowField.GetValue(fx.Core)! == 0, "turned: the infection-blow marker is cleared after the hit");
        var turned = fx.Spawned.LastOrDefault() as TurnedZombie;
        check(turned != null && fx.Spawned.Count == spawnedBefore + 1, "turned: the infection's killing blow raises one turned zombie");
        check(takeCalls == 1 && lastWorn, "turned: belongings taken once, worn gear included by default");
        check(turned != null && turned.CarriedStacks == 3, "turned: the zombie carries every stack taken");
        check(turned != null && turned.OwnerUid == "test" && !string.IsNullOrEmpty(turned.OwnerName) &&
              turned.WatchedAttributes.GetTreeAttribute("nametag")?.GetString("name") == turned.OwnerName,
            "turned: named after the player (nametag shows the name)");
        check(turned != null && Math.Abs(turned.Pos.X - 12.5) < 1e-9 && Math.Abs(turned.Pos.Y - 70) < 1e-9 &&
              Math.Abs(turned.Pos.Z + 4.5) < 1e-9 && Math.Abs(turned.Pos.Yaw - 1.25f) < 1e-6,
            "turned: rises where the player died, facing the same way");
        check(turned != null && !turned.CanBeStored, "turned: never becomes a stored count, never expires, never removed by pause");
        check(fx.Core.TurnedThisDeath("test"), "turned: the death is remembered for the death message and respawn");

        // The same death delivered twice never makes a second zombie.
        blow.Invoke(fx.Core, new object[] { dying, poison, 1000f });
        check(fx.Spawned.Count == spawnedBefore + 1 && takeCalls == 1, "turned: a repeated death event never duplicates the zombie or the items");

        // PlayerDeath (fires later): the turned death gets no death Alpha.
        fx.Core.Settings.SpawnAlphaOnPlayerDeath = true;
        fx.Day = .9;
        var onDeath = typeof(SeventhNightSystem).GetMethod("OnDeath", Hidden)!;
        var serverPlayer = (IServerPlayer)fx.World.PlayerByUid("test");
        dying.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey, 0);
        int messagesBefore = SilentServerPlayer.Messages.Count;
        var pendingField = typeof(SeventhNightSystem).GetField("pendingDeathAlphas", Hidden)!;
        var pending = (System.Collections.IDictionary)pendingField.GetValue(fx.Core)!;
        // OnDeath reads the infection from the server player's entity.
        fx.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey, 0);
        onDeath.Invoke(fx.Core, new object[] { serverPlayer, poison });
        check(!pending.Contains("test"), "turned: no death Alpha on top of the turned zombie");
        check(SilentServerPlayer.Messages.Skip(messagesBefore).Any(m => m.Contains("has turned and walks with the dead")),
            "turned: everyone is told the player turned and took their belongings");

        // Respawn tells the player and forgets the death.
        var onRespawn = typeof(SeventhNightSystem).GetMethod("OnRespawn", Hidden)!;
        messagesBefore = SilentServerPlayer.Messages.Count;
        onRespawn.Invoke(fx.Core, new object[] { serverPlayer });
        check(SilentServerPlayer.Messages.Skip(messagesBefore).Any(m => m.Contains("Your body rose as a zombie")) && !fx.Core.TurnedThisDeath("test"),
            "turned: on respawn the player learns their body rose and must be hunted");

        // Any death while infected turns: here a zombie's bite finishes them.
        int before = fx.Spawned.Count, takesBefore = takeCalls;
        var bite = new DamageSource { Source = EnumDamageSource.Entity, Type = EnumDamageType.PiercingAttack };
        fx.Core.OnPlayerEntityDeath(dying, bite);
        check(fx.Spawned.Count == before + 1 && takeCalls == takesBefore + 1 && fx.Core.TurnedThisDeath("test"),
            "turned: an infected player killed by a zombie still turns");
        onRespawn.Invoke(fx.Core, new object[] { serverPlayer });

        // Safety net: if the entity-death event never reached the mod, the later
        // player-death event still raises the zombie (once) and no death Alpha.
        fx.Player.World = fx.World; fx.Player.Api = fx.Api;
        fx.Player.WatchedAttributes.SetString("playerUID", "test");
        fx.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey, 0); // respawn cleared it
        before = fx.Spawned.Count;
        onDeath.Invoke(fx.Core, new object[] { serverPlayer, bite });
        check(fx.Spawned.Count == before + 1 && fx.Core.TurnedThisDeath("test") && !pending.Contains("test"),
            "turned: a missed entity-death event is caught by the player-death event");
        onDeath.Invoke(fx.Core, new object[] { serverPlayer, bite });
        check(fx.Spawned.Count == before + 1, "turned: the fallback never raises a second zombie for the same death");
        onRespawn.Invoke(fx.Core, new object[] { serverPlayer });

        // ---- the zombie keeps the belongings through unloads and saves
        var pool = (ZombiePopulation)fx.Core.Population;
        long storedBefore = pool.DormantCount;
        pool.OnDespawn(turned!, new EntityDespawnData { Reason = EnumDespawnReason.Expire });
        pool.OnDespawn(turned!, new EntityDespawnData { Reason = EnumDespawnReason.OutOfRange });
        check(pool.DormantCount == storedBefore && !turned!.IsDormant, "turned: never converted into a stored zombie");

        int dropsBefore = fx.Drops.Count;
        turned!.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Unload });
        check(fx.Drops.Count == dropsBefore && turned.CarriedStacks == 3, "turned: a chunk unload keeps the belongings on the zombie");
        check(fx.Core.TurnedRecords.Any(r => r.EntityId == turned.EntityId), "turned: still listed after an unload");

        // Saved with the chunk: server-only Attributes round-trip, then resolve by item id.
        var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        turned.Attributes.ToBytes(w);
        var reloaded = new TurnedZombie { World = fx.World, Api = fx.Api, Alive = true };
        reloaded.Attributes.FromBytes(new BinaryReader(new MemoryStream(ms.ToArray())));
        check(reloaded.CarriedStacks == 3, "turned: belongings survive a save and reload");
        dropsBefore = fx.Drops.Count;
        check(reloaded.DropBelongings() == 3, "turned: reloaded belongings resolve and drop");
        var dropped = fx.Drops.Skip(dropsBefore).Select(d => d.Code).ToArray();
        check(dropped.Contains("game:knife-generic-copper") && dropped.Contains("game:backpack-normal") && dropped.Contains("game:clothes-upperbody-coat"),
            "turned: exactly the player's items come back");
        check(reloaded.DropBelongings() == 0 && reloaded.CarriedStacks == 0, "turned: belongings drop only once");

        // An item that no longer exists (removed mod) is skipped, not a crash.
        var ghost = new TurnedZombie { World = fx.World, Api = fx.Api, Alive = true };
        ghost.Prepare("x", "Ghost", new[] { new ItemStack(new Item { Code = new AssetLocation("game", "gone"), ItemId = 9999 }, 1) });
        var gms = new MemoryStream(); ghost.Attributes.ToBytes(new BinaryWriter(gms));
        var ghost2 = new TurnedZombie { World = fx.World, Api = fx.Api, Alive = true };
        ghost2.Attributes.FromBytes(new BinaryReader(new MemoryStream(gms.ToArray())));
        check(ghost2.DropBelongings() == 0, "turned: unknown items are skipped and logged, never an exception");

        // Killing it (or any removal other than an unload) drops everything once.
        dropsBefore = fx.Drops.Count;
        turned.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Removed });
        check(fx.Drops.Count == dropsBefore + 3 && turned.CarriedStacks == 0, "turned: removal drops all its belongings");
        check(!fx.Core.TurnedRecords.Any(r => r.EntityId == turned.EntityId), "turned: no longer listed once its belongings are dropped");
        dropsBefore = fx.Drops.Count;
        turned.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Removed });
        check(fx.Drops.Count == dropsBefore, "turned: a second despawn drops nothing more");

        // ---- pause never deletes a turned zombie
        var onNew = typeof(SeventhNightSystem).GetMethod("OnNewZombie", Hidden)!;
        var pausedProp = typeof(SeventhNightSystem).GetProperty("SpawnsPaused", Hidden | BindingFlags.Public);
        var pausedField = pausedProp == null ? typeof(SeventhNightSystem).GetField("SpawnsPaused", Hidden | BindingFlags.Public) : null;
        void SetPaused(bool v) { if (pausedProp != null) pausedProp.SetValue(fx.Core, v); else pausedField!.SetValue(fx.Core, v); }
        SetPaused(true);
        var fresh = (TurnedZombie)fx.Zombie("turnedplayer");
        fresh.Prepare("u2", "Bea", new[] { new ItemStack(knife, 1) });
        var normal = fx.Zombie("zombie");
        int callbacks = fx.Callbacks.Count;
        onNew.Invoke(fx.Core, new object[] { fresh });
        check(fx.Callbacks.Count == callbacks && !fresh.IsDormant, "turned: /zombiepause does not remove a turned zombie");
        onNew.Invoke(fx.Core, new object[] { normal });
        check(fx.Callbacks.Count == callbacks + 1 && normal.IsDormant, "turned: /zombiepause still removes ordinary new zombies");
        SetPaused(false);

        // ---- spawn fallback: no turned zombie possible -> items on the ground, never lost
        var fx2 = new Fixture(cure: true) { NoTurned = true };
        fx2.Core.TakeBelongings = (p, worn) => new List<ItemStack> { new(knife, 1), new(bread, 4) };
        var dying2 = new DyingPlayer { Alive = true, World = fx2.World, Api = fx2.Api, EntityId = 78 };
        dying2.WatchedAttributes.SetString("playerUID", "test");
        dying2.Pos.SetPos(1, 66, 1);
        dying2.OnHit = s => fx2.Core.OnPlayerEntityDeath(dying2, s);
        blow.Invoke(fx2.Core, new object[] { dying2, poison, 1000f });
        check(!fx2.Spawned.OfType<TurnedZombie>().Any() && fx2.Drops.Count == 2 && !fx2.Core.TurnedThisDeath("test"),
            "turned: if no zombie can rise, the belongings drop where the player died");

        // ---- keep-inventory worlds: the zombie rises but takes nothing
        var fx3 = new Fixture(cure: true);
        int fx3Takes = 0;
        fx3.Core.TakeBelongings = (p, worn) => { fx3Takes++; return new List<ItemStack> { new(knife, 1) }; };
        var dying3 = new DyingPlayer { Alive = true, World = fx3.World, Api = fx3.Api, EntityId = 79 };
        dying3.WatchedAttributes.SetString("playerUID", "test");
        var keepTree = new TreeAttribute(); keepTree.SetBool("keepContents", true);
        var props = new EntityProperties { Server = new EntityServerProperties(Array.Empty<JsonObject>(), new Dictionary<string, JsonObject>()) { Attributes = keepTree } };
        typeof(Entity).GetProperty("Properties")!.SetValue(dying3, props);
        check(TurnedPlayerRules.KeepsInventory(dying3) && !TurnedPlayerRules.KeepsInventory(dying), "turned: reads the world's keep-inventory rule like vanilla");
        dying3.OnHit = s => fx3.Core.OnPlayerEntityDeath(dying3, s);
        blow.Invoke(fx3.Core, new object[] { dying3, poison, 1000f });
        var turned3 = fx3.Spawned.OfType<TurnedZombie>().LastOrDefault();
        check(turned3 != null && turned3.CarriedStacks == 0 && fx3Takes == 0, "turned: keep-inventory worlds keep the player's things; the zombie still rises");

        // ---- disabled
        var fx4 = new Fixture(cure: true); fx4.Core.Settings.TurnedPlayersEnabled = false;
        int fx4Takes = 0; fx4.Core.TakeBelongings = (p, worn) => { fx4Takes++; return new List<ItemStack>(); };
        var dying4 = new DyingPlayer { Alive = true, World = fx4.World, Api = fx4.Api, EntityId = 80 };
        dying4.WatchedAttributes.SetString("playerUID", "test");
        dying4.OnHit = s => fx4.Core.OnPlayerEntityDeath(dying4, s);
        blow.Invoke(fx4.Core, new object[] { dying4, poison, 1000f });
        check(!fx4.Spawned.Any() && fx4Takes == 0, "turned: /zombieconfig turnedplayers off restores the old death");

        // ---- worn gear setting off
        var fx5 = new Fixture(cure: true); fx5.Core.Settings.TurnedPlayerTakesWornGear = false;
        bool? fx5Worn = null; fx5.Core.TakeBelongings = (p, worn) => { fx5Worn = worn; return new List<ItemStack>(); };
        var dying5 = new DyingPlayer { Alive = true, World = fx5.World, Api = fx5.Api, EntityId = 81 };
        dying5.WatchedAttributes.SetString("playerUID", "test");
        dying5.OnHit = s => fx5.Core.OnPlayerEntityDeath(dying5, s);
        blow.Invoke(fx5.Core, new object[] { dying5, poison, 1000f });
        check(fx5Worn == false, "turned: turnedgear off leaves worn clothing and armour with the player");

        // ---- the admin list survives a world save and reload
        var fx6 = new Fixture(cure: true);
        fx6.Core.SpawnTurned(new Vec3d(100, 70, 200), 0, 0, "uidA", "Avery", new[] { new ItemStack(knife, 1) });
        var save = typeof(SeventhNightSystem).GetMethod("SaveTurned", Hidden)!;
        var load = typeof(SeventhNightSystem).GetMethod("LoadTurned", Hidden)!;
        save.Invoke(fx6.Core, null);
        check(fx6.Saved.ContainsKey("lastwatch-turned"), "turned: list saved under its own save key");
        load.Invoke(fx6.Core, null);
        check(fx6.Core.TurnedRecords.Count == 1 && fx6.Core.TurnedRecords.First().PlayerName == "Avery" &&
              fx6.Core.TurnedRecords.First().Stacks == 1, "turned: list reloads with name and item count");
        check(fx6.Core.TurnedReport().Contains("Avery") && fx6.Core.TurnedReport().Contains("/tp =100 =70 =200"),
            "turned: /zombieturned shows who, what and where");
        fx6.Saved["lastwatch-turned"] = System.Text.Encoding.UTF8.GetBytes("{not json");
        load.Invoke(fx6.Core, null);
        check(fx6.Core.TurnedRecords.Count == 0, "turned: an unreadable list starts empty (the belongings are on the zombies, not the list)");
        check(new Fixture(cure: true).Core.TurnedReport().StartsWith("No turned players"), "turned: empty list message");

        // ---- engine-order guard: the handler is registered on OnEntityDeath
        // (fires before vanilla queues the inventory drop), not PlayerDeath.
        string src = File.ReadAllText(Path.Combine(FindRepo(), "src", "SeventhNightSystem.cs"));
        check(src.Contains("api.Event.OnEntityDeath += (e, d) => SafeCall.Run(api.Logger, \"core.turnedPlayer\", () => OnPlayerEntityDeath(e, d));"),
            "turned: belongings are taken on OnEntityDeath, before vanilla's queued drop");
        check(src.Contains("InfectionBlow(player, new DamageSource") && src.Contains("InfectionBlow(e, new DamageSource"),
            "turned: both infection damage paths are marked as infection blows");
    }

    static string FindRepo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "modinfo.json"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }
}
