using System.Reflection;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

// Players who turn (2.7): a dead player rises as a survivor zombie (always when
// infected). Survivors never lose their belongings: they go dormant whole and
// wake again; restarts and crashes never delete or duplicate them.
// The 2.6 TurnedZombie stays loadable for worlds that already have one.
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
        // ---- retired 2.6 settings: read from old files, never written or offered
        foreach (var key in new[] { nameof(Config.TurnedPlayersEnabled), nameof(Config.TurnedPlayerTakesWornGear) })
            check(StandaloneConfigStorage.IsRetired(key) && !StandaloneConfigStorage.MainKeys.Contains(key) &&
                  !AdminConfiguration.Keys.Values.Contains(key), "turned: retired 2.6 setting " + key);
        check(AdminConfiguration.Keys["survivorclothing"] == nameof(Config.SurvivorZombieTakesClothing) &&
              AdminConfiguration.Keys["survivorrise"] == nameof(Config.SurvivorZombieRiseSeconds), "turned: survivor admin keys");

        var items = new Dictionary<string, Item>();
        Item MakeItem(string code, int id) => items[code] = new Item { Code = new AssetLocation("game", code), ItemId = id };
        var knife = MakeItem("knife-generic-copper", 501); var bread = MakeItem("bread-spelt-perfect", 502);
        var bag = MakeItem("backpack-normal", 503);

        // ---- the death itself (fake server)
        var fx = new Fixture(cure: true);
        foreach (var it in items.Values) fx.Items[it.ItemId] = it;
        fx.Core.Settings.SurvivorZombieOnPlayerDeath = false; // infected deaths only, first
        var dying = new DyingPlayer { Alive = true, World = fx.World, Api = fx.Api, EntityId = 77 };
        dying.WatchedAttributes.SetString("playerUID", "test");
        dying.Pos.SetPos(12.5, 70, -4.5); dying.Pos.Yaw = 1.25f;
        var poison = new DamageSource { Source = EnumDamageSource.Internal, Type = EnumDamageType.Poison, IgnoreInvFrames = true };
        dying.OnHit = s => fx.Core.OnPlayerEntityDeath(dying, s);
        var blow = typeof(SeventhNightSystem).GetMethod("InfectionBlow", Hidden)!;
        var blowField = typeof(SeventhNightSystem).GetField("infectionBlowEntityId", Hidden)!;
        SurvivorZombie LastSurvivor(Fixture f) => f.Spawned.OfType<SurvivorZombie>().LastOrDefault();

        int spawnedBefore = fx.Spawned.Count;
        fx.Core.OnPlayerEntityDeath(dying, poison);
        check(fx.Spawned.Count == spawnedBefore, "turned: with ordinary deaths off, an uninfected death does not rise");
        check(!fx.Core.TryTurn(dying, poison, fallback: true) && fx.Spawned.Count == spawnedBefore,
            "turned: the player-death fallback follows the same rule");

        blow.Invoke(fx.Core, new object[] { dying, poison, 1000f });
        check((long)blowField.GetValue(fx.Core)! == 0, "turned: the infection-blow marker is cleared after the hit");
        var risen = LastSurvivor(fx);
        check(risen != null && fx.Spawned.Count == spawnedBefore + 1, "turned: the infection's killing blow raises one survivor zombie");
        check(risen != null && risen.OwnerUid == "test" && !string.IsNullOrEmpty(risen.SurvivorId) &&
              risen.WatchedAttributes.GetBool(SurvivorZombie.InfectedKey), "turned: the survivor belongs to the player and is marked infected");
        check(risen != null && risen.IsRising && !risen.CanBeStored, "turned: lies still first; never a stored count");
        check(fx.Core.TurnedThisDeath("test") && fx.Core.TurnedRecords.Any(r => r.EntityId == risen!.EntityId),
            "turned: the death is remembered and the survivor is listed in /zombieturned");

        blow.Invoke(fx.Core, new object[] { dying, poison, 1000f });
        check(fx.Spawned.Count == spawnedBefore + 1, "turned: a repeated death event never raises a second survivor");

        // PlayerDeath (fires later): no death Alpha, a server message.
        fx.Core.Settings.SpawnAlphaOnPlayerDeath = true;
        fx.Day = .9;
        var onDeath = typeof(SeventhNightSystem).GetMethod("OnDeath", Hidden)!;
        var serverPlayer = (IServerPlayer)fx.World.PlayerByUid("test");
        int messagesBefore = SilentServerPlayer.Messages.Count;
        var pending = (System.Collections.IDictionary)typeof(SeventhNightSystem).GetField("pendingDeathAlphas", Hidden)!.GetValue(fx.Core)!;
        fx.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey, 0);
        onDeath.Invoke(fx.Core, new object[] { serverPlayer, poison });
        check(!pending.Contains("test"), "turned: no death Alpha on top of the survivor zombie");
        check(SilentServerPlayer.Messages.Skip(messagesBefore).Any(m => m.Contains("has turned and walks with the dead")),
            "turned: everyone is told the player turned");
        var onRespawn = typeof(SeventhNightSystem).GetMethod("OnRespawn", Hidden)!;
        messagesBefore = SilentServerPlayer.Messages.Count;
        onRespawn.Invoke(fx.Core, new object[] { serverPlayer });
        check(SilentServerPlayer.Messages.Skip(messagesBefore).Any(m => m.Contains("Your body rose as a zombie")) && !fx.Core.TurnedThisDeath("test"),
            "turned: on respawn the player learns their body rose");

        // Any death while infected turns: a zombie's bite finishes them.
        int before = fx.Spawned.Count;
        dying.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey, 0);
        fx.Core.OnPlayerEntityDeath(dying, new DamageSource { Source = EnumDamageSource.Entity, Type = EnumDamageType.PiercingAttack });
        check(fx.Spawned.Count == before + 1 && fx.Core.TurnedThisDeath("test"), "turned: an infected player killed by a zombie still turns");
        onRespawn.Invoke(fx.Core, new object[] { serverPlayer });
        dying.WatchedAttributes.RemoveAttribute(SeventhNightSystem.InfectionKey);

        // Every death rises by default.
        fx.Core.Settings.SurvivorZombieOnPlayerDeath = true;
        before = fx.Spawned.Count;
        fx.Core.OnPlayerEntityDeath(dying, new DamageSource { Source = EnumDamageSource.Fall, Type = EnumDamageType.Gravity });
        check(fx.Spawned.Count == before + 1 && !LastSurvivor(fx)!.WatchedAttributes.GetBool(SurvivorZombie.InfectedKey),
            "turned: an ordinary death rises too (default)");
        onRespawn.Invoke(fx.Core, new object[] { serverPlayer });

        // Safety net: a missed entity-death event is caught by PlayerDeath, once.
        fx.Player.World = fx.World; fx.Player.Api = fx.Api;
        before = fx.Spawned.Count;
        onDeath.Invoke(fx.Core, new object[] { serverPlayer, poison });
        onDeath.Invoke(fx.Core, new object[] { serverPlayer, poison });
        check(fx.Spawned.Count == before + 1 && fx.Core.TurnedThisDeath("test") && !pending.Contains("test"),
            "turned: the player-death fallback raises exactly one survivor");
        onRespawn.Invoke(fx.Core, new object[] { serverPlayer });

        // Survivor zombies switched off: an infected death raises an Alpha instead,
        // even with the ordinary death Alpha off and outside the night schedule.
        check(DeathAlphaRules.InfectedFallback(true, false, false) && !DeathAlphaRules.InfectedFallback(true, true, false) &&
              !DeathAlphaRules.InfectedFallback(false, false, false) && !DeathAlphaRules.InfectedFallback(true, false, true),
            "alpha fallback: only infected deaths without a survivor, never while paused");
        check(DeathAlphaRules.Wanted(false, true, false, false) && !DeathAlphaRules.Wanted(true, true, true, true) &&
              DeathAlphaRules.Wanted(false, false, true, true) && !DeathAlphaRules.Wanted(false, false, true, false) &&
              !DeathAlphaRules.Wanted(false, false, false, true), "alpha fallback: ordinary death Alphas keep their switch and schedule");
        var fa = new Fixture(cure: true);
        fa.Core.Settings.SurvivorZombieOnPlayerDeath = false; fa.Core.Settings.SurvivorZombieOnInfectedDeath = false;
        fa.Core.Settings.SpawnAlphaOnPlayerDeath = false;
        var faPlayer = (IServerPlayer)fa.World.PlayerByUid("test");
        fa.Player.World = fa.World; fa.Player.Api = fa.Api;
        fa.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey, 0);
        onDeath.Invoke(fa.Core, new object[] { faPlayer, poison });
        var faPending = (System.Collections.IDictionary)typeof(SeventhNightSystem).GetField("pendingDeathAlphas", Hidden)!.GetValue(fa.Core)!;
        check(!fa.Spawned.OfType<SurvivorZombie>().Any() && faPending.Contains("test"),
            "alpha fallback: survivors off, an infected death queues an Alpha");
        check(faPending["test"] is ValueTuple<Vec3d, int, bool> entry && entry.Item3, "alpha fallback: marked as the infected Alpha");
        fa.Player.WatchedAttributes.RemoveAttribute(SeventhNightSystem.InfectionKey);
        faPending.Clear();
        onDeath.Invoke(fa.Core, new object[] { faPlayer, poison });
        check(!faPending.Contains("test"), "alpha fallback: an uninfected death with death Alphas off gets none");

        // No survivor possible (no inventory behaviour): the vanilla drop applies.
        var fx2 = new Fixture(cure: true) { NoSurvivorGear = true };
        var dying2 = new DyingPlayer { Alive = true, World = fx2.World, Api = fx2.Api, EntityId = 78 };
        dying2.WatchedAttributes.SetString("playerUID", "test");
        int removed2 = fx2.Removed;
        fx2.Core.OnPlayerEntityDeath(dying2, poison);
        check(!fx2.Core.TurnedThisDeath("test") && fx2.Removed == removed2 + 1 && fx2.Drops.Count == 0,
            "turned: a survivor without an inventory is removed at once and the player keeps the normal death drop");

        // Pause: no survivor at all; but an existing one is never removed by pause.
        var fx3 = new Fixture(cure: true); fx3.Core.SetSpawnsPaused(true);
        var dying3 = new DyingPlayer { Alive = true, World = fx3.World, Api = fx3.Api, EntityId = 79 };
        dying3.WatchedAttributes.SetString("playerUID", "test");
        fx3.Core.OnPlayerEntityDeath(dying3, poison);
        check(!fx3.Spawned.Any(), "turned: /zombiepause stops new survivors");

        // ---- dormancy: a survivor is never deleted, it is stored whole
        var fd = new Fixture(cure: true);
        foreach (var it in items.Values) fd.Items[it.ItemId] = it;
        // Raised directly, the way TryTurn does.
        var survivor = fd.Core.TryRaiseSurvivor((IServerPlayer)fd.World.PlayerByUid("test"), new Vec3d(40.5, 65, 40.5), 0,
            infected: true, cosmeticAll: false, riseSeconds: 15)!;
        check(survivor != null && survivor.Gear != null, "dormant: survivor raised with its inventory");
        survivor!.WatchedAttributes["skinConfig"] = new TreeAttribute(); ((TreeAttribute)survivor.WatchedAttributes["skinConfig"]).SetString("hair", "braid");
        survivor.Gear![(int)EnumCharacterDressType.Head].Itemstack = new ItemStack(knife, 1);
        survivor.Gear[SurvivorLoadout.FirstBag].Itemstack = new ItemStack(bag, 1);
        survivor.Gear[SurvivorLoadout.FirstLoot].Itemstack = new ItemStack(bread, 7);
        survivor.Gear[SurvivorLoadout.FirstLoot].Itemstack.Attributes.SetString("note", "kept");
        check(survivor.CarriedStacks == 3, "dormant: survivor carries three stacks");

        int drops = fd.Drops.Count;
        survivor.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Unload });
        check(fd.Drops.Count == drops && survivor.CarriedStacks == 3 && !fd.Core.StoredSurvivors.Any(),
            "dormant: a chunk unload keeps everything on the entity (saved with the chunk)");

        long pooled = ((ZombiePopulation)fd.Core.Population).DormantCount;
        survivor.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Expire });
        var record = fd.Core.StoredSurvivors.SingleOrDefault();
        check(record != null && record.Stacks.Count == 3 && !record.Awake && !record.Tombstone && record.Generation == 1,
            "dormant: idle expiry stores the whole survivor with its belongings");
        check(fd.Drops.Count == drops && survivor.Gear.All(s => s.Itemstack == null) && survivor.Attributes.GetBool(SurvivorZombie.SuppressDropsKey),
            "dormant: nothing drops and the old entity is an empty shell");
        check(((ZombiePopulation)fd.Core.Population).DormantCount == pooled, "dormant: never becomes an anonymous stored count");
        check(fd.Core.TurnedReport().Contains("DORMANT"), "dormant: /zombieturned lists dormant survivors");
        survivor.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Removed });
        check(fd.Drops.Count == drops, "dormant: the shell never drops anything later");

        // Out of range stores too; other removals drop (never delete).
        check(SurvivorRules.OnDespawn(EnumDespawnReason.OutOfRange) == SurvivorRules.DespawnOutcome.Store &&
              SurvivorRules.OnDespawn(EnumDespawnReason.Expire) == SurvivorRules.DespawnOutcome.Store, "dormant: expire and out-of-range store");
        check(SurvivorRules.OnDespawn(EnumDespawnReason.Unload) == SurvivorRules.DespawnOutcome.Keep &&
              SurvivorRules.OnDespawn(EnumDespawnReason.Disconnect) == SurvivorRules.DespawnOutcome.Keep &&
              SurvivorRules.OnDespawn(EnumDespawnReason.Death) == SurvivorRules.DespawnOutcome.Keep &&
              SurvivorRules.OnDespawn(null) == SurvivorRules.DespawnOutcome.Keep, "dormant: unloads keep; deaths drop once in Die");
        check(SurvivorRules.OnDespawn(EnumDespawnReason.Removed) == SurvivorRules.DespawnOutcome.Drop &&
              SurvivorRules.OnDespawn(EnumDespawnReason.Combusted) == SurvivorRules.DespawnOutcome.Drop, "dormant: removal drops instead of deleting");

        // Server restart: the SaveGame mirror (and journal) brings it back.
        var save = typeof(SeventhNightSystem).GetMethod("SaveStoredSurvivors", Hidden)!;
        var load = typeof(SeventhNightSystem).GetMethod("LoadStoredSurvivors", Hidden)!;
        save.Invoke(fd.Core, null);
        check(fd.Saved.ContainsKey(SurvivorStorage.SaveKey), "dormant: saved under its own save key");
        var restarted = new Fixture(cure: true);
        foreach (var it in items.Values) restarted.Items[it.ItemId] = it;
        restarted.Saved[SurvivorStorage.SaveKey] = fd.Saved[SurvivorStorage.SaveKey];
        load.Invoke(restarted.Core, null);
        var reloaded = restarted.Core.StoredSurvivors.SingleOrDefault();
        check(reloaded != null && reloaded.Stacks.Count == 3 && reloaded.OwnerUid == "test" && reloaded.Infected,
            "restart: the dormant survivor and its belongings are back after a restart");

        // It wakes like other dormant zombies: only near a player.
        check(!SurvivorStorage.ShouldWake(reloaded, new[] { (500.0, 500.0, 0) }), "wake: not when every player is far away");
        check(!SurvivorStorage.ShouldWake(reloaded, new[] { (40.0, 40.0, 1) }), "wake: not from another dimension");
        check(SurvivorStorage.ShouldWake(reloaded, new[] { (100.0, 40.0, 0) }), "wake: a player within range wakes it");
        var woken = restarted.Core.WakeStoredSurvivor(reloaded!);
        check(woken != null && reloaded!.Awake && woken.Generation == reloaded.Generation && woken.SurvivorId == reloaded.Id,
            "wake: the same survivor comes back");
        check(woken != null && woken.CarriedStacks == 3 && woken.Gear![SurvivorLoadout.FirstBag].Itemstack?.Collectible.Code == bag.Code &&
              woken.Gear[SurvivorLoadout.FirstLoot].Itemstack?.Attributes.GetString("note") == "kept" &&
              woken.Gear[(int)EnumCharacterDressType.Head].Itemstack?.Collectible.Code == knife.Code,
            "wake: every stack returns to its slot with its attributes");
        check(woken != null && (woken.WatchedAttributes["skinConfig"] as ITreeAttribute)?.GetString("hair") == "braid" && woken.IsRising,
            "wake: it keeps the player's look and gets up again");
        check(!SurvivorStorage.ShouldWake(reloaded!, new[] { (40.0, 40.0, 0) }) && restarted.Core.WakeStoredSurvivor(reloaded!) == null,
            "wake: an awake survivor is never woken twice");
        var dedupe = typeof(SeventhNightSystem).GetMethod("DedupeLoadedSurvivor", Hidden)!;
        int cb = restarted.Callbacks.Count;
        dedupe.Invoke(restarted.Core, new object[] { woken! });
        check(restarted.Callbacks.Count == cb && !woken!.IsDormant, "wake: the woken survivor is the genuine copy");

        // Crash before the next world save: the record still holds everything and
        // the half-saved woken entity, if it reloads, is stale.
        var crashed = new Fixture(cure: true);
        foreach (var it in items.Values) crashed.Items[it.ItemId] = it;
        var journal = typeof(SeventhNightSystem).GetMethod("SurvivorSnapshotBytes", Hidden)!;
        crashed.Saved[SurvivorStorage.SaveKey] = (byte[])journal.Invoke(restarted.Core, null)!;
        load.Invoke(crashed.Core, null);
        var afterCrash = crashed.Core.StoredSurvivors.Single();
        check(!afterCrash.Awake && afterCrash.Stacks.Count == 3, "crash: a survivor woken before a crash wakes again with its belongings");
        var staleCopy = crashed.Survivor(withGear: true);
        staleCopy.WatchedAttributes.SetString(SurvivorZombie.IdKey, afterCrash.Id); staleCopy.Generation = afterCrash.Generation;
        staleCopy.Gear![0].Itemstack = new ItemStack(knife, 1);
        cb = crashed.Callbacks.Count; int removed = crashed.Removed; drops = crashed.Drops.Count;
        crashed.Loaded[staleCopy.EntityId] = staleCopy;
        dedupe.Invoke(crashed.Core, new object[] { staleCopy });
        check(crashed.Callbacks.Count == cb + 1 && staleCopy.IsDormant && staleCopy.Attributes.GetBool(SurvivorZombie.SuppressDropsKey),
            "crash: an outdated copy in a chunk is removed");
        crashed.Callbacks.Last()(0);
        staleCopy.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Removed });
        check(crashed.Removed == removed + 1 && crashed.Drops.Count == drops, "crash: the outdated copy drops nothing (no duplicated items)");

        // World save: the woken survivor's chunk now holds it, the record shrinks to a tombstone.
        save.Invoke(restarted.Core, null);
        var tomb = restarted.Core.StoredSurvivors.Single();
        check(tomb.Tombstone && tomb.Stacks.Count == 0 && !tomb.Awake, "save: a woken survivor's record becomes a tombstone");
        cb = restarted.Callbacks.Count;
        dedupe.Invoke(restarted.Core, new object[] { woken! });
        check(restarted.Callbacks.Count == cb, "save: the saved survivor is still genuine after the save");
        var older = restarted.Survivor(withGear: true);
        older.WatchedAttributes.SetString(SurvivorZombie.IdKey, tomb.Id); older.Generation = tomb.Generation - 1;
        dedupe.Invoke(restarted.Core, new object[] { older });
        check(restarted.Callbacks.Count == cb + 1, "save: a pre-dormancy copy is still recognised as outdated");

        // Killing it drops everything once and leaves a tombstone above its generation.
        drops = restarted.Drops.Count;
        KillSurvivor(woken!);
        check(restarted.Drops.Count == drops + 3 && woken.CarriedStacks == 0, "kill: the survivor drops all its belongings");
        var killed = restarted.Core.StoredSurvivors.Single();
        check(killed.Tombstone && SurvivorStorage.IsStaleCopy(killed, woken.Generation), "kill: no copy of it can ever drop them again");
        restarted.Day = SurvivorStorage.TombstoneDays + 1;
        save.Invoke(restarted.Core, null);
        check(!restarted.Core.StoredSurvivors.Any(), "save: old tombstones are forgotten");

        // A survivor that never went dormant leaves nothing behind when killed.
        var plain = fd.Core.TryRaiseSurvivor((IServerPlayer)fd.World.PlayerByUid("test"), new Vec3d(1.5, 65, 1.5), 0, false, false, 0)!;
        int storedBefore = fd.Core.StoredSurvivors.Count;
        KillSurvivor(plain);
        check(fd.Core.StoredSurvivors.Count == storedBefore, "kill: a survivor that never slept needs no tombstone");

        // A corrupted save fails loudly instead of wiping stored belongings.
        var bad = new Fixture(cure: true);
        bad.Saved[SurvivorStorage.SaveKey] = System.Text.Encoding.UTF8.GetBytes("{\"Version\":9}");
        bool threw = false;
        try { load.Invoke(bad.Core, null); } catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { threw = true; }
        check(threw, "restart: an unreadable dormant-survivor save stops the load (nothing is overwritten)");

        // An item that no longer exists is skipped, not a crash.
        var ghostRecord = new StoredSurvivor { Id = "ghost", OwnerName = "Ghost", X = 2.5, Y = 65, Z = 2.5 };
        ghostRecord.Stacks.Add(new StoredSurvivorStack { Slot = SurvivorLoadout.FirstLoot, Code = "game:gone", Block = true, Size = 1 });
        var ghostWake = new Fixture(cure: true);
        check(ghostWake.Core.WakeStoredSurvivor(ghostRecord)?.CarriedStacks == 0, "wake: missing items are skipped and logged");

        // ---- legacy 2.6 turned zombies already in a world keep and drop their belongings
        var lf = new Fixture(cure: true);
        foreach (var it in items.Values) lf.Items[it.ItemId] = it;
        var legacy = (TurnedZombie)lf.Zombie("turnedplayer");
        legacy.Prepare("u2", "Bea", new[] { new ItemStack(knife, 1), new ItemStack(bread, 2) });
        typeof(SeventhNightSystem).GetMethod("TrackTurned", Hidden)!.Invoke(lf.Core, new object[] { legacy });
        check(lf.Core.TurnedRecords.Any(r => r.PlayerName == "Bea" && r.Stacks == 2), "legacy: a 2.6 turned zombie is listed");
        drops = lf.Drops.Count;
        legacy.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Unload });
        check(lf.Drops.Count == drops && legacy.CarriedStacks == 2, "legacy: an unload keeps its belongings");
        var ms = new MemoryStream(); legacy.Attributes.ToBytes(new BinaryWriter(ms));
        var legacyReloaded = new TurnedZombie { World = lf.World, Api = lf.Api, Alive = true };
        legacyReloaded.Attributes.FromBytes(new BinaryReader(new MemoryStream(ms.ToArray())));
        check(legacyReloaded.CarriedStacks == 2 && legacyReloaded.DropBelongings() == 2 && legacyReloaded.DropBelongings() == 0,
            "legacy: saved belongings reload and drop exactly once");
        legacy.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Removed });
        check(lf.Drops.Count == drops + 4 && !lf.Core.TurnedRecords.Any(), "legacy: removal drops everything and unlists it");

        // ---- engine-order guard: the handler is registered on OnEntityDeath
        string src = File.ReadAllText(Path.Combine(FindRepo(), "src", "SeventhNightSystem.cs"));
        check(src.Contains("api.Event.OnEntityDeath += (e, d) => SafeCall.Run(api.Logger, \"core.turnedPlayer\", () => OnPlayerEntityDeath(e, d));"),
            "turned: belongings are moved on OnEntityDeath, before vanilla's queued drop");
        check(src.Contains("LoadStoredSurvivors(); RebuildActiveZombieRegistry();") && src.Contains("SaveStoredSurvivors();") &&
              src.Contains("TickStoredSurvivors(dt)") && src.Contains("DedupeLoadedSurvivor(entity);"),
            "dormant: survivor storage is loaded, saved, woken and deduplicated by the core system");
    }

    // The survivor's own Die logic runs first; the engine's base Die then needs
    // real entity properties (drops, behaviours) the fake server does not have.
    static void KillSurvivor(SurvivorZombie survivor)
    {
        try { survivor.Die(EnumDespawnReason.Death); }
        catch (NullReferenceException e) when (e.StackTrace?.Contains("Entity.GetDrops") == true) { }
    }

    static string FindRepo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "modinfo.json"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }
}
