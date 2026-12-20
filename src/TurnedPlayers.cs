using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

// Players who turn (2.6). An infected player who dies, however they die, rises
// as a zombie named after them, carrying their belongings. Killing it drops them.
//
// Engine order this relies on (Vintage Story 1.22.7, Entity.Die):
//   1. Alive = false
//   2. Api.Event.TriggerEntityDeath   <- OnPlayerEntityDeath runs here
//   3. behaviors' OnEntityDeath       <- the player inventory behaviour only
//      ENQUEUES its drop (EnqueueMainThreadTask), which runs later
// So the belongings are taken out of the slots before vanilla drops anything;
// vanilla then finds the slots empty and nothing is duplicated. With the
// world's "keep inventory" death rule (server attribute keepContents) the
// player keeps everything and the zombie carries nothing.
public static class TurnedPlayerRules
{
    public const string EntityCode = "turnedplayer";
    // Inventory class names (GlobalConstants) vanilla drops on death. Backpack
    // contents live inside the bag stacks, so taking the bags takes them too.
    public static readonly string[] CarriedInventories =
    {
        GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName,
        GlobalConstants.craftingInvClassName, GlobalConstants.mousecursorInvClassName,
    };
    // Worn clothing and armour: vanilla keeps these on death by default.
    public const string WornInventory = GlobalConstants.characterInvClassName;

    public static IEnumerable<string> InventoriesToTake(bool takeWornGear) =>
        takeWornGear ? CarriedInventories.Append(WornInventory) : CarriedInventories;

    // Empties the slots and returns what was in them. The slot list is copied
    // first: taking a bag out of a backpack slot rebuilds that inventory's
    // content slots. Content slots (ItemSlotBagContent) are skipped because
    // their items travel inside the bag stack.
    public static List<ItemStack> TakeAll(IEnumerable<ItemSlot> slots)
    {
        var taken = new List<ItemStack>();
        if (slots == null) return taken;
        foreach (var slot in slots.ToList())
        {
            if (slot == null || slot is ItemSlotBagContent || slot.Empty) continue;
            var stack = slot.TakeOutWhole();
            slot.MarkDirty();
            if (stack != null && stack.StackSize > 0) taken.Add(stack);
        }
        return taken;
    }

    public static List<ItemStack> TakeFromPlayer(EntityPlayer player, bool takeWornGear)
    {
        var taken = new List<ItemStack>();
        var manager = player?.Player?.InventoryManager;
        if (manager == null) return taken;
        foreach (var className in InventoriesToTake(takeWornGear))
        {
            var inventory = manager.GetOwnInventory(className);
            if (inventory != null) taken.AddRange(TakeAll(inventory));
        }
        return taken;
    }

    // An infected player turns however they die (the infection itself, a
    // zombie, a fall, bad food). The infection's own killing blow always counts
    // too, even if the infection mark were already gone.
    public static bool Turns(bool enabled, bool survival, bool infected, bool infectionBlow) =>
        enabled && survival && (infected || infectionBlow);

    public static bool KeepsInventory(EntityPlayer player)
    {
        var attributes = player?.Properties?.Server?.Attributes;
        // Same read as vanilla EntityBehaviorPlayerInventory.OnEntityDeath.
        return attributes?.GetBool("keepContents", false) == true;
    }
}

public sealed class TurnedZombie : Zombie
{
    public const string BelongingsKey = "lastwatch-turned-belongings";
    public const string OwnerUidKey = "lastwatch-turned-uid";
    public const string OwnerNameKey = "lastwatch-turned-name";
    const string CountKey = "count";

    public string OwnerName => WatchedAttributes.GetString(OwnerNameKey);
    public string OwnerUid => WatchedAttributes.GetString(OwnerUidKey);
    public int CarriedStacks => Attributes.GetTreeAttribute(BelongingsKey)?.GetInt(CountKey) ?? 0;
    // Holds someone's belongings: never stored, never expires, never paused away.
    public override bool CanBeStored => false;

    // Called before SpawnEntity. The belongings are server-only Attributes
    // (saved with the chunk, never sent to clients); the name is watched so
    // the nametag shows it.
    public void Prepare(string ownerUid, string ownerName, IReadOnlyList<ItemStack> stacks)
    {
        WatchedAttributes.SetString(OwnerUidKey, ownerUid ?? "");
        WatchedAttributes.SetString(OwnerNameKey, ownerName ?? "");
        var nametag = WatchedAttributes.GetTreeAttribute("nametag");
        if (nametag == null) { nametag = new TreeAttribute(); WatchedAttributes["nametag"] = nametag; }
        nametag.SetString("name", ownerName ?? "");
        var tree = new TreeAttribute();
        int count = 0;
        if (stacks != null)
            foreach (var stack in stacks)
                if (stack != null && stack.StackSize > 0) tree.SetItemstack("s" + count++, stack);
        tree.SetInt(CountKey, count);
        Attributes[BelongingsKey] = tree;
    }

    public override string GetName()
    {
        string name = OwnerName;
        if (string.IsNullOrEmpty(name))
        {
            const string key = "seventhnightzombies:entity-turnedplayer";
            string localized = Lang.Get(key);
            return localized == key ? "Turned Survivor" : localized;
        }
        const string namedKey = "seventhnightzombies:entity-turnedplayer-named";
        string named = Lang.Get(namedKey, name);
        return named == namedKey ? name + " (turned)" : named;
    }

    public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource damageSourceForDeath = null)
    {
        bool dying = Alive && Api?.Side == EnumAppSide.Server;
        base.Die(reason, damageSourceForDeath);
        if (dying && !Alive) DropBelongings();
    }

    // Every way out except a chunk unload drops the belongings: /entity remove,
    // a deleted chunk, the corpse turning to dust. Unload keeps them on the
    // entity, which is saved with its chunk.
    public override void OnEntityDespawn(EntityDespawnData reason)
    {
        if (Api?.Side == EnumAppSide.Server && reason != null && reason.Reason != EnumDespawnReason.Unload)
            DropBelongings();
        if (Api?.Side == EnumAppSide.Server) system?.OnTurnedZombieGone(this, reason);
        base.OnEntityDespawn(reason);
    }

    // Drops everything once; returns the number of stacks dropped. Stacks of
    // items that no longer exist (a removed mod) are skipped and logged.
    internal int DropBelongings()
    {
        var tree = Attributes.GetTreeAttribute(BelongingsKey);
        if (tree == null || World == null) return 0;
        Attributes.RemoveAttribute(BelongingsKey);
        int count = tree.GetInt(CountKey), dropped = 0;
        var at = Pos.XYZ.AddCopy(0, .25, 0);
        for (int i = 0; i < count; i++)
        {
            var stack = tree.GetItemstack("s" + i);
            if (stack == null) continue;
            if (stack.Collectible == null && !stack.ResolveBlockOrItem(World))
            {
                Api?.Logger?.Warning("The Last Watch Zombies: a turned player's item (id {0}) no longer exists and was not dropped.", stack.Id);
                continue;
            }
            var item = World.SpawnItemEntity(stack, at);
            if (item != null)
            {
                // Same lifetime as vanilla death drops (600 s by default).
                item.Attributes.SetInt("minsecondsToDespawn", GlobalConstants.TimeToDespawnPlayerInventoryDrops);
                if (item.GetBehavior("timeddespawn") is ITimedDespawn timed)
                    timed.DespawnSeconds = GlobalConstants.TimeToDespawnPlayerInventoryDrops;
            }
            dropped++;
        }
        return dropped;
    }
}

// Last known whereabouts of turned players, for /zombieturned. Informational
// only: the belongings live on the entity, so a lost record loses nothing.
public sealed class TurnedRecord
{
    public long EntityId;
    public string PlayerUid = "";
    public string PlayerName = "";
    public double X, Y, Z;
    public int Dimension;
    public int Stacks;
    public double TurnedDay;
}

public partial class SeventhNightSystem
{
    const string TurnedSaveKey = "lastwatch-turned";
    readonly Dictionary<long, TurnedRecord> turnedRecords = new();
    // Players whose death this server tick produced a turned zombie; read by
    // OnDeath (PlayerDeath fires after the entity death) to skip the death Alpha.
    readonly HashSet<string> turnedThisDeath = new();
    // The entity the infection is damaging right now. Lethal damage calls
    // Entity.Die synchronously inside ReceiveDamage, so a death seen while
    // this is set was caused by the infection itself.
    long infectionBlowEntityId;
    // Test seam: takes a dead player's belongings out of their inventories.
    internal System.Func<EntityPlayer, bool, List<ItemStack>> TakeBelongings = TurnedPlayerRules.TakeFromPlayer;

    public IReadOnlyCollection<TurnedRecord> TurnedRecords => turnedRecords.Values;
    internal bool TurnedThisDeath(string uid) => uid != null && turnedThisDeath.Contains(uid);

    void InfectionBlow(EntityPlayer player, DamageSource source, float damage)
    {
        long previous = infectionBlowEntityId;
        infectionBlowEntityId = player.EntityId;
        try { player.ReceiveDamage(source, damage); }
        finally { infectionBlowEntityId = previous; }
    }

    // Primary path: the engine's entity-death event, which runs inside
    // Entity.Die before vanilla queues the inventory drop.
    internal void OnPlayerEntityDeath(Entity entity, DamageSource source)
    {
        if (entity is EntityPlayer player) TryTurn(player, source, fallback: false);
    }

    // Returns true when this death raised (or had already raised) a turned zombie.
    // fallback: called from the later PlayerDeath event in case the entity-death
    // event was missed; whatever is still in the slots is taken then (vanilla's
    // queued drop finds empty slots, or has already dropped the rest; nothing
    // is ever duplicated).
    internal bool TryTurn(EntityPlayer player, DamageSource source, bool fallback)
    {
        if (player == null || Server == null) return false;
        string uid = player.PlayerUID;
        if (string.IsNullOrEmpty(uid)) return false;
        if (turnedThisDeath.Contains(uid)) return true;
        bool infected = player.WatchedAttributes.HasAttribute(InfectionKey);
        bool infectionBlow = infectionBlowEntityId != 0 && infectionBlowEntityId == player.EntityId;
        if (!infected && !infectionBlow) return false;
        string name = player.Player?.PlayerName ?? uid;
        var mode = player.Player?.WorldData?.CurrentGameMode;
        bool survival = mode == EnumGameMode.Survival;
        if (!TurnedPlayerRules.Turns(Settings.TurnedPlayersEnabled, survival, infected, infectionBlow))
        {
            Server.Logger.Notification("The Last Watch Zombies: {0} died infected but did not turn ({1}).", name,
                !Settings.TurnedPlayersEnabled ? "TurnedPlayersEnabled is off" : "game mode " + (mode?.ToString() ?? "unknown"));
            return false;
        }
        if (fallback)
            Server.Logger.Warning("The Last Watch Zombies: {0}'s death reached the mod only through the player-death event; turning them now (items already dropped by the game stay on the ground).", name);

        var stacks = TurnedPlayerRules.KeepsInventory(player)
            ? new List<ItemStack>()
            : TakeBelongings(player, Settings.TurnedPlayerTakesWornGear) ?? new List<ItemStack>();
        TurnedZombie zombie = null;
        try { zombie = SpawnTurned(LocalPosition(player.Pos), player.Pos.Dimension, player.Pos.Yaw, uid, name, stacks); }
        catch (Exception ex) { Server.Logger.Error("The Last Watch Zombies: turned zombie spawn failed: " + ex); }
        if (zombie == null)
        {
            // Never lose a player's things: put them on the ground as vanilla would.
            foreach (var stack in stacks) Server.World.SpawnItemEntity(stack, player.Pos.XYZ.AddCopy(0, .25, 0));
            Server.Logger.Warning("The Last Watch Zombies: {0} turned but no zombie could be created; their belongings were dropped where they died.", name);
            return false;
        }
        turnedThisDeath.Add(uid);
        Server.Logger.Notification("The Last Watch Zombies: {0} turned at {1:0} {2:0} {3:0} (dim {4}) carrying {5} item stack(s) (death: {6} {7}).",
            name, player.Pos.X, player.Pos.Y, player.Pos.Z, player.Pos.Dimension, stacks.Count, source?.Source, source?.Type);
        return true;
    }

    internal TurnedZombie SpawnTurned(Vec3d pos, int dimension, float yaw, string uid, string name, IReadOnlyList<ItemStack> stacks)
    {
        var type = Server.World.GetEntityType(new AssetLocation("seventhnightzombies:" + TurnedPlayerRules.EntityCode));
        if (type == null) return null;
        if (Server.World.ClassRegistry.CreateEntity(type) is not TurnedZombie zombie) return null;
        zombie.Prepare(uid, name, stacks);
        zombie.Pos.SetPos(pos);
        zombie.Pos.Dimension = dimension;
        zombie.Pos.Yaw = yaw;
        Server.World.SpawnEntity(zombie);
        turnedRecords[zombie.EntityId] = new TurnedRecord
        {
            EntityId = zombie.EntityId, PlayerUid = uid ?? "", PlayerName = name ?? "",
            X = pos.X, Y = pos.Y, Z = pos.Z, Dimension = dimension,
            Stacks = zombie.CarriedStacks, TurnedDay = Server.World.Calendar?.TotalDays ?? 0,
        };
        return zombie;
    }

    // Called from TurnedZombie.OnEntityDespawn: an unload updates the last
    // known position; anything else means it is gone for good.
    internal void OnTurnedZombieGone(TurnedZombie zombie, EntityDespawnData reason)
    {
        if (zombie == null) return;
        if (reason?.Reason == EnumDespawnReason.Unload)
        {
            if (turnedRecords.TryGetValue(zombie.EntityId, out var record)) UpdateRecord(record, zombie);
            return;
        }
        turnedRecords.Remove(zombie.EntityId);
    }

    void UpdateRecord(TurnedRecord record, TurnedZombie zombie)
    {
        record.X = zombie.Pos.X; record.Y = zombie.Pos.Y; record.Z = zombie.Pos.Z;
        record.Dimension = zombie.Pos.Dimension; record.Stacks = zombie.CarriedStacks;
    }

    // A turned zombie that is loaded but not in the list (record lost, or a
    // creature spawned another way) is added back with what it carries.
    void TrackTurned(Entity entity)
    {
        if (entity is not TurnedZombie zombie || !zombie.Alive || zombie.EntityId <= 0) return;
        if (!turnedRecords.TryGetValue(zombie.EntityId, out var record))
            turnedRecords[zombie.EntityId] = record = new TurnedRecord
            {
                EntityId = zombie.EntityId, PlayerUid = zombie.OwnerUid ?? "", PlayerName = zombie.OwnerName ?? "",
                TurnedDay = Server.World.Calendar?.TotalDays ?? 0,
            };
        UpdateRecord(record, zombie);
    }

    void LoadTurned()
    {
        turnedRecords.Clear();
        try
        {
            byte[] data = Server.WorldManager.SaveGame.GetData(TurnedSaveKey);
            if (data == null || data.Length == 0) return;
            var list = JsonConvert.DeserializeObject<List<TurnedRecord>>(System.Text.Encoding.UTF8.GetString(data));
            if (list == null) return;
            foreach (var record in list)
                if (record != null && record.EntityId > 0) turnedRecords[record.EntityId] = record;
        }
        catch (Exception ex)
        {
            // Informational list only; belongings live on the zombies themselves.
            Server.Logger.Error("The Last Watch Zombies: the turned-player list could not be read and starts empty: " + ex.Message);
            turnedRecords.Clear();
        }
    }

    void SaveTurned()
    {
        var loaded = Server.World.LoadedEntities;
        if (loaded != null)
            foreach (var record in turnedRecords.Values)
                if (loaded.TryGetValue(record.EntityId, out var e) && e is TurnedZombie zombie && zombie.Alive)
                    UpdateRecord(record, zombie);
        var json = JsonConvert.SerializeObject(turnedRecords.Values.OrderBy(r => r.TurnedDay).ToList());
        Server.WorldManager.SaveGame.StoreData(TurnedSaveKey, System.Text.Encoding.UTF8.GetBytes(json));
    }

    internal string TurnedReport()
    {
        if (turnedRecords.Count == 0) return "No turned players are walking the world.";
        double today = Server.World.Calendar?.TotalDays ?? 0;
        var lines = turnedRecords.Values.OrderBy(r => r.TurnedDay).Select(r =>
            $"{r.PlayerName}: {r.Stacks} item stack(s), turned {Math.Max(0, today - r.TurnedDay):0.#} day(s) ago, " +
            $"last seen at /tp ={r.X:0} ={r.Y:0} ={r.Z:0}" + (r.Dimension != 0 ? $" (dimension {r.Dimension})" : ""));
        return "Turned players (last known positions):\n" + string.Join("\n", lines);
    }

    void RegisterTurnedCommand(ICoreServerAPI api)
    {
        api.ChatCommands.Create("zombieturned")
            .WithDescription("Admin: list players who turned into zombies, what they carry and where they were last seen")
            .RequiresPrivilege("controlserver")
            .HandleWith(_ => TextCommandResult.Success(TurnedReport()));
    }
}
