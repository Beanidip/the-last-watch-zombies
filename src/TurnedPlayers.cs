using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

// Players who turn. Since 2.7 a dead player (always, if infected) rises as a
// survivor zombie (SurvivorZombie.cs / SurvivorSpawning.cs) that looks like
// them and carries their belongings. Killing it drops them.
//
// Engine order this relies on (Vintage Story 1.22.7, Entity.Die):
//   1. Alive = false
//   2. Api.Event.TriggerEntityDeath   <- OnPlayerEntityDeath runs here
//   3. behaviors' OnEntityDeath       <- the player inventory behaviour only
//      ENQUEUES its drop (EnqueueMainThreadTask), which runs later
// So the belongings are moved out of the slots before vanilla drops anything;
// vanilla then finds the slots empty and nothing is duplicated. With the
// world's "keep inventory" death rule (server attribute keepContents) the
// player keeps everything and the zombie carries copies for looks only.
public static class TurnedPlayerRules
{
    public const string EntityCode = "turnedplayer";

    public static bool KeepsInventory(EntityPlayer player)
    {
        var attributes = player?.Properties?.Server?.Attributes;
        // Same read as vanilla EntityBehaviorPlayerInventory.OnEntityDeath.
        return attributes?.GetBool("keepContents", false) == true;
    }
}

// A zombie that carries a player's belongings: the 2.6 turned zombie (kept so
// existing worlds load and still drop what they carry) and the survivor zombie.
public interface IBelongingsCarrier
{
    string OwnerUid { get; }
    string OwnerName { get; }
    int CarriedStacks { get; }
}

// 2.6 turned player. No longer created (survivor zombies replaced it); kept so
// turned zombies already in a world keep their belongings and drop them.
public sealed class TurnedZombie : Zombie, IBelongingsCarrier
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
        string name = player.Player?.PlayerName ?? uid;
        var mode = player.Player?.WorldData?.CurrentGameMode;
        bool infectedDeath = infected || infectionBlow;
        if (mode != EnumGameMode.Survival || !SurvivorRules.ShouldRise(Settings, infectedDeath, SpawnsPaused || GraceDaysLeft > 0))
        {
            if (infectedDeath)
                Server.Logger.Notification("The Last Watch Zombies: {0} died infected but did not turn ({1}).", name,
                    SpawnsPaused ? "zombie spawning is paused"
                    : GraceDaysLeft > 0 ? "the world's monster grace timer is running"
                    : mode != EnumGameMode.Survival ? "game mode " + (mode?.ToString() ?? "unknown")
                    : "SurvivorZombieOnInfectedDeath is off");
            return false;
        }
        if (player.Player is not IServerPlayer serverPlayer) return false;
        if (fallback)
            Server.Logger.Warning("The Last Watch Zombies: {0}'s death reached the mod only through the player-death event; raising their survivor now (items already dropped by the game stay on the ground).", name);
        // A survivor takes the belongings itself, only once it exists. If it
        // cannot be created, everything stays for the vanilla death drop.
        var survivor = TryRaiseSurvivor(serverPlayer, LocalPosition(player.Pos), player.Pos.Dimension,
            infectedDeath, cosmeticAll: TurnedPlayerRules.KeepsInventory(player),
            riseSeconds: Settings.SurvivorZombieRiseSeconds);
        if (survivor == null)
        {
            Server.Logger.Warning("The Last Watch Zombies: no survivor zombie could be created for {0}; the normal death drop applies.", name);
            return false;
        }
        turnedThisDeath.Add(uid);
        Server.Logger.Notification("The Last Watch Zombies: {0} rose as a survivor zombie at {1:0} {2:0} {3:0} (dim {4}) carrying {5} item stack(s) (infected: {6}; death: {7} {8}).",
            name, player.Pos.X, player.Pos.Y, player.Pos.Z, player.Pos.Dimension, survivor.CarriedStacks, infectedDeath,
            source?.Source, source?.Type);
        return true;
    }

    // Called from TurnedZombie.OnEntityDespawn: an unload updates the last
    // known position; anything else means it is gone for good.
    internal void OnTurnedZombieGone(Zombie zombie, EntityDespawnData reason)
    {
        if (zombie == null) return;
        if (reason?.Reason == EnumDespawnReason.Unload)
        {
            if (turnedRecords.TryGetValue(zombie.EntityId, out var record)) UpdateRecord(record, zombie);
            return;
        }
        turnedRecords.Remove(zombie.EntityId);
    }

    void UpdateRecord(TurnedRecord record, Zombie zombie)
    {
        record.X = zombie.Pos.X; record.Y = zombie.Pos.Y; record.Z = zombie.Pos.Z;
        record.Dimension = zombie.Pos.Dimension; record.Stacks = (zombie as IBelongingsCarrier)?.CarriedStacks ?? 0;
    }

    // A turned zombie that is loaded but not in the list (record lost, or a
    // creature spawned another way) is added back with what it carries.
    void TrackTurned(Entity entity)
    {
        if (entity is not Zombie zombie || entity is not IBelongingsCarrier carrier ||
            !zombie.Alive || zombie.EntityId <= 0) return;
        if (!turnedRecords.TryGetValue(zombie.EntityId, out var record))
            turnedRecords[zombie.EntityId] = record = new TurnedRecord
            {
                EntityId = zombie.EntityId, PlayerUid = carrier.OwnerUid ?? "", PlayerName = carrier.OwnerName ?? "",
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
                if (loaded.TryGetValue(record.EntityId, out var e) && e is Zombie zombie && e is IBelongingsCarrier && zombie.Alive)
                    UpdateRecord(record, zombie);
        var json = JsonConvert.SerializeObject(turnedRecords.Values.OrderBy(r => r.TurnedDay).ToList());
        Server.WorldManager.SaveGame.StoreData(TurnedSaveKey, System.Text.Encoding.UTF8.GetBytes(json));
    }

    internal string TurnedReport()
    {
        var dormant = StoredSurvivors.Where(s => !s.Awake && !s.Tombstone).ToList();
        if (turnedRecords.Count == 0 && dormant.Count == 0) return "No turned players are walking the world.";
        double today = Server.World.Calendar?.TotalDays ?? 0;
        var lines = turnedRecords.Values.OrderBy(r => r.TurnedDay).Select(r =>
            $"{r.PlayerName}: {r.Stacks} item stack(s), turned {Math.Max(0, today - r.TurnedDay):0.#} day(s) ago, " +
            $"last seen at /tp ={r.X:0} ={r.Y:0} ={r.Z:0}" + (r.Dimension != 0 ? $" (dimension {r.Dimension})" : ""))
            .Concat(dormant.OrderBy(s => s.StoredDay).Select(s =>
            $"{s.OwnerName}: {s.Stacks.Count} item stack(s), DORMANT for {Math.Max(0, today - s.StoredDay):0.#} day(s) " +
            $"at /tp ={s.X:0} ={s.Y:0} ={s.Z:0}" + (s.Dimension != 0 ? $" (dimension {s.Dimension})" : "") +
            " (wakes when a player comes near during the wake window)"));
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
