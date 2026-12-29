using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

// One carried stack of a dormant survivor. Items are saved by CODE, not by
// numeric id, so a stored survivor survives item-id remapping between restarts.
public sealed class StoredSurvivorStack
{
    public int Slot;
    public string Code = "";
    public bool Block;
    public int Size;
    public string Attributes; // base64 TreeAttribute bytes, or null
}

// A survivor zombie that went dormant: everything needed to bring the same
// zombie back (look, name, belongings) at the place it went dormant.
public sealed class StoredSurvivor
{
    public string Id = "";
    public string OwnerUid = "";
    public string OwnerName = "";
    public int Dimension;
    public double X, Y, Z;
    public float Yaw;
    public bool Infected, Cosmetic, CosmeticClothing;
    public string SkinConfig; // base64 TreeAttribute bytes
    public string VoiceType, VoicePitch;
    public double StoredDay;
    // Woke as an entity since the last world save. The record is kept until the
    // next save writes that entity's chunk: after a crash it wakes again instead
    // of being lost (the woken entity, if its chunk was saved, is then stale).
    public bool Awake;
    // Each time the survivor goes dormant (or drops its belongings) the record's
    // generation moves past the entity's, so an older copy of the entity that
    // a crash left in a chunk is recognised and removed without dropping.
    public int Generation;
    // Only a marker: the belongings are on the live entity (saved in its chunk)
    // or were dropped. Kept a while so stale chunk copies are still recognised.
    public bool Tombstone;
    public List<StoredSurvivorStack> Stacks = new();
}

public sealed class StoredSurvivorSnapshot
{
    public int Version = 1;
    // Changes at every world save and is written to both copies. The journal is
    // only trusted when it carries the token of the save actually loaded, so a
    // restored backup (or a copied world) never uses another timeline's records.
    public string SaveToken;
    public List<StoredSurvivor> Survivors = new();
}

public static class SurvivorStorage
{
    public const string SaveKey = "lastwatch-dormant-survivors";
    // A dormant survivor wakes like a stored zombie: when a Survival player is
    // within one Last Watch zone width of it and the dormant wake window is open.
    public const double WakeRangeBlocks = 96;

    public static string Encode(ITreeAttribute tree) =>
        tree is TreeAttribute t ? Convert.ToBase64String(t.ToBytes()) : null;
    public static TreeAttribute Decode(string base64) =>
        string.IsNullOrEmpty(base64) ? null : TreeAttribute.CreateFromBytes(Convert.FromBase64String(base64));

    public static StoredSurvivorStack Capture(int slot, ItemStack stack) => stack?.Collectible?.Code == null ? null : new()
    {
        Slot = slot,
        Code = stack.Collectible.Code.ToString(),
        Block = stack.Class == EnumItemClass.Block,
        Size = stack.StackSize,
        Attributes = stack.Attributes is TreeAttribute a && a.Count > 0 ? Encode(a) : null,
    };

    // Null when the item no longer exists (a removed mod); the caller logs it.
    public static ItemStack Restore(IWorldAccessor world, StoredSurvivorStack stored)
    {
        if (stored == null || string.IsNullOrEmpty(stored.Code) || stored.Size <= 0) return null;
        var code = new AssetLocation(stored.Code);
        CollectibleObject collectible = stored.Block ? world.GetBlock(code) : world.GetItem(code);
        if (collectible == null || collectible.Code == null) return null;
        var stack = new ItemStack(collectible, stored.Size);
        var attributes = Decode(stored.Attributes);
        if (attributes != null) stack.Attributes = attributes;
        return stack;
    }

    // Tombstones older than this (in-game days) are forgotten.
    public const double TombstoneDays = 60;

    public static bool ShouldWake(StoredSurvivor s, IEnumerable<(double X, double Z, int Dimension)> players) =>
        s != null && !s.Awake && !s.Tombstone && players.Any(p => p.Dimension == s.Dimension &&
            (p.X - s.X) * (p.X - s.X) + (p.Z - s.Z) * (p.Z - s.Z) <= WakeRangeBlocks * WakeRangeBlocks);

    // One player and one stored survivor (2.10). At night within one zone's width;
    // at any hour within `anyHourBlocks`. A full server keeps it asleep, except
    // for the owner: nobody loses their belongings to the zombie cap.
    public static bool ShouldWake(StoredSurvivor s, double x, double z, int dimension, bool isOwner,
        bool nightWindow, double anyHourBlocks, bool capReached)
    {
        if (s == null || s.Awake || s.Tombstone || dimension != s.Dimension || (capReached && !isOwner)) return false;
        double range = Math.Max(nightWindow ? WakeRangeBlocks : 0, anyHourBlocks);
        return range > 0 && (x - s.X) * (x - s.X) + (z - s.Z) * (z - s.Z) <= range * range;
    }

    /// <summary>
    /// True when a loaded survivor entity is an outdated copy whose belongings
    /// now live in the record (dormant), in a newer entity, or were dropped.
    /// Only the entity woken from the current record generation is genuine.
    /// </summary>
    public static bool IsStaleCopy(StoredSurvivor record, int entityGeneration)
    {
        if (record == null) return false;
        if (record.Tombstone) return entityGeneration < record.Generation;
        return !(record.Awake && entityGeneration == record.Generation);
    }
}

public partial class SeventhNightSystem
{
    public const string SurvivorEntityCode = "seventhnightzombies:survivorzombie";
    readonly Dictionary<string, StoredSurvivor> storedSurvivors = new();
    double survivorWakeSeconds;
    public IReadOnlyCollection<StoredSurvivor> StoredSurvivors => storedSurvivors.Values;

    /// <summary>
    /// Creates a survivor zombie that looks like the player and, unless cosmetic,
    /// takes their clothes, backpacks and hotbar. Belongings move only after the
    /// entity spawned; anything not moved stays for the vanilla death drop.
    /// </summary>
    internal SurvivorZombie TryRaiseSurvivor(IServerPlayer player, Vec3d localPos, int dimension,
        bool infected, bool cosmeticAll, double riseSeconds)
    {
        var entityPlayer = player?.Entity;
        if (entityPlayer == null) return null;
        var survivor = CreateSurvivor(FindSurvivorSpot(localPos, dimension), dimension, entityPlayer.Pos.Yaw);
        if (survivor == null) return null;
        // Appearance is copied before spawning so the skin behaviour never randomizes it.
        if (entityPlayer.WatchedAttributes["skinConfig"] is ITreeAttribute skin)
            survivor.WatchedAttributes["skinConfig"] = skin.Clone();
        foreach (var voice in new[] { "voicetype", "voicepitch" })
        {
            string value = entityPlayer.WatchedAttributes.GetString(voice);
            if (value != null) survivor.WatchedAttributes.SetString(voice, value);
        }
        survivor.Prepare(Guid.NewGuid().ToString("N"), player.PlayerUID, player.PlayerName, infected, cosmeticAll,
            cosmeticAll || !Settings.SurvivorZombieTakesClothing, riseSeconds);
        if (!SpawnSurvivor(survivor)) return null;

        var manager = player.InventoryManager;
        var bags = SurvivorLoadout.Slots(manager?.GetOwnInventory(GlobalConstants.backpackInvClassName));
        if (bags != null && bags.Length > SurvivorLoadout.BagSlots) bags = bags.Take(SurvivorLoadout.BagSlots).ToArray();
        SurvivorLoadout.Fill(SurvivorLoadout.Slots(survivor.Gear),
            SurvivorLoadout.Slots(manager?.GetOwnInventory(GlobalConstants.characterInvClassName)),
            SurvivorLoadout.Slots(manager?.GetOwnInventory(GlobalConstants.hotBarInvClassName)),
            manager?.ActiveHotbarSlotNumber ?? -1, bags,
            Settings.SurvivorZombieTakesClothing, cosmeticAll);
        survivor.GearBehavior.storeInv();
        TrackTurned(survivor);
        return survivor;
    }

    SurvivorZombie CreateSurvivor(Vec3d pos, int dimension, float yaw)
    {
        var type = Server.World.GetEntityType(new AssetLocation(SurvivorEntityCode));
        if (type == null) { Server.Logger.Error("The Last Watch Zombies: survivor zombie entity type is missing."); return null; }
        if (Server.World.ClassRegistry.CreateEntity(type) is not SurvivorZombie survivor) return null;
        survivor.Pos.SetPos(pos);
        survivor.Pos.Dimension = dimension;
        survivor.Pos.Yaw = yaw;
        return survivor;
    }

    // Repair mode or a failed spawn leaves the entity unregistered.
    bool SpawnSurvivor(SurvivorZombie survivor)
    {
        Server.World.SpawnEntity(survivor);
        if (survivor.EntityId <= 0 || Server.World.LoadedEntities?.ContainsKey(survivor.EntityId) != true) return false;
        if (survivor.Gear == null)
        {
            survivor.Attributes.SetBool(SurvivorZombie.SuppressDropsKey, true);
            Server.World.DespawnEntity(survivor, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            return false;
        }
        if (survivor.Alive && !survivor.IsDormant) SetActiveWeight(survivor);
        return true;
    }

    // Lie next to the body rather than inside it; never search far, so the
    // belongings stay where the player died. Falls back to the exact spot.
    Vec3d FindSurvivorSpot(Vec3d deathPos, int dimension)
    {
        int cx = (int)Math.Floor(deathPos.X), cy = (int)Math.Floor(deathPos.Y), cz = (int)Math.Floor(deathPos.Z);
        (int dx, int dz)[] offsets =
        [
            (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1),
            (2, 0), (-2, 0), (0, 2), (0, -2), (0, 0)
        ];
        foreach (var (dx, dz) in offsets)
            foreach (int dy in new[] { 0, 1, -1, 2, -2 })
            {
                var feet = new BlockPos(cx + dx, cy + dy, cz + dz, dimension);
                if (feet.Y < 1 || Server.World.BlockAccessor.GetChunkAtBlockPos(feet) == null) continue;
                if (GroundCover(feet) is not double cover || !IsClearSpawnSpace(feet.UpCopy())) continue;
                if (!Server.World.BlockAccessor.GetBlock(feet.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                return new Vec3d(feet.X + .5, feet.Y + cover, feet.Z + .5);
            }
        return deathPos.Clone();
    }

    // ---------- Dormancy: a survivor is never deleted, it is stored whole ----------

    /// <summary>
    /// Stores an idle (expired) or out-of-range survivor with its look and
    /// belongings. The entity's own inventory is emptied only after the record
    /// exists, so nothing can drop twice or be lost. Returns false if it could not
    /// be stored (the caller then drops the belongings instead).
    /// </summary>
    internal bool StoreSurvivor(SurvivorZombie survivor)
    {
        if (survivor == null || Server == null) return false;
        string id = survivor.SurvivorId;
        if (string.IsNullOrEmpty(id)) id = Guid.NewGuid().ToString("N");
        storedSurvivors.TryGetValue(id, out var previous);
        var record = new StoredSurvivor
        {
            Id = id,
            Generation = Math.Max(previous?.Generation ?? 0, survivor.Generation) + 1,
            OwnerUid = survivor.WatchedAttributes.GetString(SurvivorZombie.OwnerUidKey) ?? "",
            OwnerName = survivor.WatchedAttributes.GetString(SurvivorZombie.OwnerNameKey) ?? "",
            Dimension = survivor.Pos.Dimension,
            X = survivor.Pos.X, Y = survivor.Pos.Y, Z = survivor.Pos.Z, Yaw = survivor.Pos.Yaw,
            Infected = survivor.WatchedAttributes.GetBool(SurvivorZombie.InfectedKey),
            Cosmetic = survivor.WatchedAttributes.GetBool(SurvivorZombie.CosmeticKey),
            CosmeticClothing = survivor.WatchedAttributes.GetBool(SurvivorZombie.CosmeticClothingKey),
            SkinConfig = SurvivorStorage.Encode(survivor.WatchedAttributes["skinConfig"] as ITreeAttribute),
            VoiceType = survivor.WatchedAttributes.GetString("voicetype"),
            VoicePitch = survivor.WatchedAttributes.GetString("voicepitch"),
            StoredDay = Server.World.Calendar?.TotalDays ?? 0,
        };
        var gear = survivor.Gear;
        if (gear != null)
            for (int i = 0; i < gear.Count; i++)
            {
                var captured = SurvivorStorage.Capture(i, gear[i]?.Itemstack);
                if (captured != null) record.Stacks.Add(captured);
            }
        storedSurvivors[id] = record;
        WriteSurvivorJournal();
        // The entity is now only a shell: never drop from it again.
        survivor.Attributes.SetBool(SurvivorZombie.SuppressDropsKey, true);
        if (gear != null) for (int i = 0; i < gear.Count; i++) if (gear[i] != null) gear[i].Itemstack = null;
        Server.Logger.Notification("The Last Watch Zombies: {0}'s survivor zombie went dormant at {1:0} {2:0} {3:0} (dim {4}) carrying {5} stack(s).",
            record.OwnerName, record.X, record.Y, record.Z, record.Dimension, record.Stacks.Count);
        return true;
    }

    // Runs from the 1 s system tick; checks every DormantWakeIntervalSeconds.
    void TickStoredSurvivors(float dt)
    {
        if (storedSurvivors.Count == 0) return;
        survivorWakeSeconds += dt;
        if (survivorWakeSeconds < Settings.DormantWakeIntervalSeconds) return;
        survivorWakeSeconds = 0;
        if (SpawnsPaused) return;
        // At night (or in a storm) a survivor wakes like any stored zombie. It also
        // carries someone's belongings, so walking up to it wakes it at any hour
        // (2.10): before, a body that had settled could only be fought at night,
        // by an owner who had nothing left to fight with.
        bool night = DormantWakeWindowOpen();
        int near = AnyHourWakeBlocks;
        if (!night && near <= 0) return;
        var players = PreyPlayers();
        if (players.Count == 0) return;
        foreach (var record in storedSurvivors.Values.ToList())
        {
            if (record.Awake || record.Tombstone) continue;
            foreach (var p in players)
            {
                if (!SurvivorStorage.ShouldWake(record, p.Pos.X, p.Pos.Z, p.Pos.Dimension, p.PlayerUID == record.OwnerUid,
                        night, near, ActiveZombieCapReached)) continue;
                // One damaged record must not keep every other survivor asleep.
                SafeCall.Run(Server.Logger, "survivor.wake", () => WakeStoredSurvivor(record));
                break;
            }
        }
    }

    // Kept inside the keep-active radius, or a woken survivor would settle again
    // while its visitor is still walking up to it.
    int AnyHourWakeBlocks => Math.Min(Settings.SurvivorZombieAnyHourWakeBlocks, Math.Max(0, Settings.ZombieKeepActiveRadiusBlocks - 8));

    internal SurvivorZombie WakeStoredSurvivor(StoredSurvivor record)
    {
        if (record == null || record.Awake || record.Tombstone) return null;
        var at = new Vec3d(record.X, record.Y, record.Z);
        // The chunk must be loaded so the zombie stands on real ground.
        if (Server.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos((int)Math.Floor(at.X),
                (int)Math.Floor(at.Y), (int)Math.Floor(at.Z), record.Dimension)) == null) return null;
        var survivor = CreateSurvivor(FindSurvivorSpot(at, record.Dimension), record.Dimension, record.Yaw);
        if (survivor == null) return null;
        // An unreadable look is no reason to keep someone's belongings asleep.
        TreeAttribute skin = null;
        SafeCall.Run(Server.Logger, "survivor.skin", () => skin = SurvivorStorage.Decode(record.SkinConfig));
        if (skin != null) survivor.WatchedAttributes["skinConfig"] = skin;
        if (record.VoiceType != null) survivor.WatchedAttributes.SetString("voicetype", record.VoiceType);
        if (record.VoicePitch != null) survivor.WatchedAttributes.SetString("voicepitch", record.VoicePitch);
        survivor.Prepare(record.Id, record.OwnerUid, record.OwnerName, record.Infected, record.Cosmetic,
            record.CosmeticClothing, riseSeconds: 3);
        survivor.Generation = record.Generation;
        // Awake before spawning: the spawn event must see this as the genuine copy.
        record.Awake = true;
        try
        {
            if (!SpawnSurvivor(survivor)) { record.Awake = false; return null; }
            RestoreBelongings(survivor, record);
        }
        catch
        {
            // The body's setup, another mod or an item failed half way. A record left
            // awake would be cleared at the next world save, and the belongings with
            // it: stay dormant and try again later, without the unfinished body.
            record.Awake = false;
            survivor.Attributes.SetBool(SurvivorZombie.SuppressDropsKey, true);
            if (Server.World.LoadedEntities?.ContainsKey(survivor.EntityId) == true)
                Server.World.DespawnEntity(survivor, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            throw;
        }
        WriteSurvivorJournal();
        TrackTurned(survivor);
        Server.Logger.Notification("The Last Watch Zombies: {0}'s survivor zombie woke at {1:0} {2:0} {3:0}.",
            record.OwnerName, survivor.Pos.X, survivor.Pos.Y, survivor.Pos.Z);
        return survivor;
    }

    void RestoreBelongings(SurvivorZombie survivor, StoredSurvivor record)
    {
        var gear = survivor.Gear;
        foreach (var stored in record.Stacks)
        {
            // Guarded one by one: a stack that cannot be read must not cost the
            // owner the stacks after it.
            ItemStack stack = null;
            SafeCall.Run(Server.Logger, "survivor.stack", () => stack = SurvivorStorage.Restore(Server.World, stored));
            if (stack == null)
            {
                Server.Logger.Warning("The Last Watch Zombies: {0}'s survivor carried {1}, which no longer exists or could not be read; it was not restored.",
                    record.OwnerName, stored?.Code);
                continue;
            }
            var slot = stored.Slot >= 0 && stored.Slot < gear.Count && gear[stored.Slot].Itemstack == null
                ? gear[stored.Slot] : gear.FirstOrDefault(s => s.Itemstack == null && gear.GetSlotId(s) >= SurvivorLoadout.FirstLoot);
            if (slot != null) slot.Itemstack = stack;
            else Server.World.SpawnItemEntity(stack, survivor.Pos.XYZ.AddCopy(0, .5, 0));
        }
        survivor.GearBehavior.storeInv();
    }

    // A survivor entity loaded from a chunk while its stored record exists is a
    // stale copy (e.g. the chunk was saved before it went dormant): the record
    // wins, the shell is removed without dropping anything.
    void DedupeLoadedSurvivor(Entity entity)
    {
        if (entity is not SurvivorZombie survivor || string.IsNullOrEmpty(survivor.SurvivorId) ||
            !storedSurvivors.TryGetValue(survivor.SurvivorId, out var record) ||
            !SurvivorStorage.IsStaleCopy(record, survivor.Generation)) return;
        Server.Logger.Notification("The Last Watch Zombies: removed an outdated copy of {0}'s survivor zombie (its belongings are kept elsewhere).",
            record.OwnerName);
        survivor.Attributes.SetBool(SurvivorZombie.SuppressDropsKey, true);
        survivor.IsDormant = true;
        Server.Event.RegisterCallback(SafeCall.Tick(Server.Logger, "survivor.dedupe", _ =>
        {
            if (Server.World.LoadedEntities.ContainsKey(survivor.EntityId))
                Server.World.DespawnEntity(survivor, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
        }), 0);
    }

    // The survivor's belongings hit the ground (killed or removed): leave a
    // tombstone so no older copy of it can ever drop them a second time.
    internal void OnSurvivorBelongingsDropped(SurvivorZombie survivor)
    {
        string id = survivor?.SurvivorId;
        if (string.IsNullOrEmpty(id) || Server == null) return;
        storedSurvivors.TryGetValue(id, out var previous);
        if (previous == null && survivor.Generation == 0) return; // never dormant: no copies can exist
        storedSurvivors[id] = new StoredSurvivor
        {
            Id = id, OwnerUid = survivor.OwnerUid ?? "", OwnerName = survivor.OwnerName ?? "",
            Generation = Math.Max(previous?.Generation ?? 0, survivor.Generation) + 1,
            Tombstone = true, StoredDay = Server.World.Calendar?.TotalDays ?? 0,
        };
        WriteSurvivorJournal();
    }

    // Write-through journal next to the world (ModData/<world id>/): a dormant
    // survivor is on disk the moment it goes dormant or wakes, not only at the
    // next autosave, so a crash cannot lose it. The SaveGame copy is a mirror.
    string survivorJournalPath;
    string SurvivorJournalPath
    {
        get
        {
            if (survivorJournalPath != null) return survivorJournalPath;
            string world = Server.WorldManager.SaveGame.SavegameIdentifier;
            if (string.IsNullOrEmpty(world)) return null;
            string dir = Server.GetOrCreateDataPath(Path.Combine("ModData", world));
            return survivorJournalPath = Path.Combine(dir, "lastwatch-dormant-survivors.json");
        }
    }

    string survivorSaveToken;
    byte[] SurvivorSnapshotBytes() => Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(
        new StoredSurvivorSnapshot { SaveToken = survivorSaveToken, Survivors = storedSurvivors.Values.OrderBy(s => s.StoredDay).ToList() }));

    // Journal if it belongs to the loaded save, else the save's own copy.
    internal static StoredSurvivorSnapshot ChooseSurvivorSnapshot(StoredSurvivorSnapshot saved, StoredSurvivorSnapshot journal,
        out bool journalIgnored)
    {
        journalIgnored = journal != null && journal.SaveToken != saved?.SaveToken;
        return journal != null && !journalIgnored ? journal : saved;
    }

    // A kill is only as durable as the loot. Player inventories reach the disk at
    // the world save alone, so after a crash whoever picked the belongings up no
    // longer has them, and the journal's tombstone would remove the survivor that
    // still does. Where the save knows the same survivor from before the kill, the
    // save wins. After a clean stop both copies agree and nothing changes.
    internal static int UndoUnsavedKills(StoredSurvivorSnapshot chosen, StoredSurvivorSnapshot saved)
    {
        if (chosen == null || saved == null || ReferenceEquals(chosen, saved)) return 0;
        int undone = 0;
        for (int i = 0; i < chosen.Survivors.Count; i++)
        {
            var record = chosen.Survivors[i];
            if (record?.Tombstone != true) continue;
            var before = saved.Survivors.Find(s => s != null && s.Id == record.Id);
            if (before == null || before.Generation >= record.Generation) continue;
            chosen.Survivors[i] = before;
            undone++;
        }
        return undone;
    }

    void WriteSurvivorJournal()
    {
        try
        {
            string path = SurvivorJournalPath;
            if (path == null) return;
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, SurvivorSnapshotBytes());
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            // The SaveGame mirror is still written at the next world save.
            Server.Logger.Error("The Last Watch Zombies: could not write the dormant survivor journal: " + ex.Message);
        }
    }

    internal static StoredSurvivorSnapshot ParseSurvivorSnapshot(byte[] data)
    {
        // Like the dormant population: fail visibly rather than overwrite
        // someone's stored belongings with an empty list on the next save.
        var snapshot = JsonConvert.DeserializeObject<StoredSurvivorSnapshot>(Encoding.UTF8.GetString(data));
        if (snapshot == null || snapshot.Version != 1 || snapshot.Survivors == null)
            throw new InvalidDataException("The Last Watch Zombies: invalid dormant survivor save.");
        return snapshot;
    }

    void LoadStoredSurvivors()
    {
        storedSurvivors.Clear();
        survivorSaveToken = null;
        // The save's copy must be readable (throws otherwise, like the dormant pool).
        byte[] savedData = Server.WorldManager.SaveGame.GetData(SurvivorStorage.SaveKey);
        var saved = savedData == null || savedData.Length == 0 ? null : ParseSurvivorSnapshot(savedData);
        StoredSurvivorSnapshot journal = null;
        string path = SurvivorJournalPath;
        try { if (path != null && File.Exists(path)) journal = ParseSurvivorSnapshot(File.ReadAllBytes(path)); }
        catch (Exception ex)
        {
            Server.Logger.Warning("The Last Watch Zombies: the dormant survivor journal is unreadable; using the copy in the save ({0}).", ex.Message);
        }
        var snapshot = ChooseSurvivorSnapshot(saved, journal, out bool ignored);
        if (ignored)
            Server.Logger.Warning("The Last Watch Zombies: the dormant survivor journal belongs to another save of this world (restored backup or copied world); using the copy in the save.");
        if (snapshot == null) return;
        int undone = UndoUnsavedKills(snapshot, saved);
        if (undone > 0)
            Server.Logger.Notification("The Last Watch Zombies: {0} survivor zombie(s) killed after the last world save are back with their belongings (the server did not stop cleanly).", undone);
        survivorSaveToken = snapshot.SaveToken;
        foreach (var s in snapshot.Survivors)
            if (s != null && !string.IsNullOrEmpty(s.Id))
            {
                // Woke before a crash: the record still holds the belongings, so it
                // wakes again and any copy of the woken entity is treated as stale.
                s.Awake = false;
                s.Stacks ??= new();
                storedSurvivors[s.Id] = s;
            }
    }

    // World save writes every chunk, so survivors that woke are now safe in
    // their chunks: their records shrink to tombstones.
    void SaveStoredSurvivors()
    {
        double today = Server.World.Calendar?.TotalDays ?? 0;
        foreach (var record in storedSurvivors.Values.ToList())
        {
            if (record.Awake)
            {
                // The woken entity (and its belongings) is now saved in its chunk.
                record.Awake = false; record.Tombstone = true; record.Stacks.Clear(); record.StoredDay = today;
            }
            else if (record.Tombstone && today - record.StoredDay > SurvivorStorage.TombstoneDays)
                storedSurvivors.Remove(record.Id);
        }
        survivorSaveToken = Guid.NewGuid().ToString("N");
        Server.WorldManager.SaveGame.StoreData(SurvivorStorage.SaveKey, SurvivorSnapshotBytes());
        WriteSurvivorJournal();
    }

    void RegisterSurvivorCommands(ICoreServerAPI api)
    {
        api.ChatCommands.Create("zombiesurvivortest").RequiresPrivilege("controlserver")
            .WithDescription("Spawn a cosmetic survivor zombie copy of yourself (your items are copied for looks, never taken or dropped)")
            .HandleWith(args =>
            {
                if (SpawnsPaused) return TextCommandResult.Error("Spawning is paused. Use /zombieunpause first.");
                if (args.Caller.Player is not IServerPlayer player || player.Entity == null)
                    return TextCommandResult.Error("Run this command in-game.");
                var ahead = LocalPosition(player.Entity.Pos).Add(
                    -Math.Sin(player.Entity.Pos.Yaw) * 3, 0, -Math.Cos(player.Entity.Pos.Yaw) * 3);
                return TryRaiseSurvivor(player, ahead, player.Entity.Pos.Dimension, infected: false,
                        cosmeticAll: true, riseSeconds: 3) != null
                    ? TextCommandResult.Success("A survivor zombie that looks like you rises in 3 seconds. It drops nothing.")
                    : TextCommandResult.Error("Could not spawn a survivor zombie (see server log).");
            });
    }
}
