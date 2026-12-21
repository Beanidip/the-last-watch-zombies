using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace SeventhNightZombies;

/// <summary>
/// Survivor zombies: when a Survival player dies, their body rises as a zombie
/// that wears their skin, clothes and backpacks and carries their hotbar.
/// Killing it drops everything it carries.
/// </summary>
public static class SurvivorRules
{
    // Whether a death should create a survivor zombie. Infected deaths have their
    // own switch so a server can keep "infected players turn" without making every
    // death spawn one. An admin spawn pause blocks both, like every other spawn.
    public static bool ShouldRise(Config c, bool infected, bool spawnsPaused) =>
        !spawnsPaused && (c.SurvivorZombieOnPlayerDeath || (infected && c.SurvivorZombieOnInfectedDeath));

    // Used when a server has no translation for the survivor name.
    public static string FallbackName(string owner) =>
        string.IsNullOrWhiteSpace(owner) ? "Survivor Zombie" : "Turned " + owner;

    // What happens to a survivor's belongings when the entity goes away.
    public enum DespawnOutcome { Keep, Store, Drop }

    // Belongings are never destroyed. Chunk unloads and disconnects keep the
    // entity (and its inventory) saved in its chunk. Idle expiry and leaving the
    // simulation range store the whole survivor as dormant, to wake again later.
    // Death drops are handled in Die(). Anything else (/entity remove, a deleted
    // chunk) drops the belongings where it stood.
    public static DespawnOutcome OnDespawn(EnumDespawnReason? reason) => reason switch
    {
        null => DespawnOutcome.Keep,
        EnumDespawnReason.Unload => DespawnOutcome.Keep,
        EnumDespawnReason.Disconnect => DespawnOutcome.Keep,
        EnumDespawnReason.Death => DespawnOutcome.Keep,
        EnumDespawnReason.Expire => DespawnOutcome.Store,
        EnumDespawnReason.OutOfRange => DespawnOutcome.Store,
        _ => DespawnOutcome.Drop
    };
}

/// <summary>
/// Fixed slot layout of the survivor inventory. Indices 0-14 match
/// <see cref="EnumCharacterDressType"/> so the vanilla clothing renderer and
/// skin compositor read them exactly like a player's or a player bot's gear.
/// </summary>
public static class SurvivorLoadout
{
    public const int DressSlots = 15;
    public const int RightHand = 15;
    public const int LeftHand = 16;
    public const int FirstBag = 17;
    public const int BagSlots = 4;
    public const int FirstLoot = FirstBag + BagSlots; // 21
    public const int SlotCount = 48;
    // Vanilla hotbar: 0-9 regular, 10 = skill slot (virtual, never dropped), 11 = offhand.
    public const int HotbarSkillSlot = 10;
    public const int HotbarOffhandSlot = 11;

    // Clothes, armor and backpacks are drawn on the body. Hand items use the
    // held-item renderer; everything else is carried invisibly.
    public static bool IsRenderedGear(int slotId) =>
        slotId >= 0 && slotId < DressSlots || slotId >= FirstBag && slotId < FirstLoot;

    public static bool IsClothingSlot(int slotId) => slotId >= 0 && slotId < DressSlots;

    // Cosmetic copies (keep-inventory worlds, or clothing kept by config) must
    // never be dropped, otherwise killing the zombie would duplicate items.
    public static bool Drops(int slotId, bool cosmeticAll, bool cosmeticClothing) =>
        !cosmeticAll && !(cosmeticClothing && IsClothingSlot(slotId));

    /// <summary>
    /// Moves (or copies, for cosmetic slots) a dead player's belongings into
    /// <paramref name="target"/>. Sources may be null. Backpack lists must hold
    /// only the four bag slots: bag contents live inside the bag itemstacks.
    /// Items that do not fit stay in the player's inventory for the vanilla drop.
    /// Returns the number of stacks moved out of the player's inventory.
    /// </summary>
    public static int Fill(IReadOnlyList<ItemSlot> target,
        IReadOnlyList<ItemSlot> character, IReadOnlyList<ItemSlot> hotbar, int activeHotbarSlot,
        IReadOnlyList<ItemSlot> bags, bool takeClothing, bool cosmeticAll)
    {
        int moved = 0;
        int nextLoot = FirstLoot;
        bool cosmeticClothing = cosmeticAll || !takeClothing;

        bool Put(ItemSlot source, int targetIndex, bool copyOnly)
        {
            if (source?.Itemstack == null || targetIndex < 0 || targetIndex >= target.Count) return false;
            var destination = target[targetIndex];
            if (destination == null || destination.Itemstack != null) return false;
            if (copyOnly)
            {
                destination.Itemstack = source.Itemstack.Clone();
                return true;
            }
            destination.Itemstack = source.Itemstack;
            source.Itemstack = null;
            source.MarkDirty();
            moved++;
            return true;
        }
        int NextLootSlot()
        {
            while (nextLoot < target.Count && target[nextLoot]?.Itemstack != null) nextLoot++;
            return nextLoot < target.Count ? nextLoot++ : -1;
        }

        if (character != null)
            for (int i = 0; i < character.Count; i++)
            {
                if (character[i]?.Itemstack == null) continue;
                // Modded extra character slots are carried as loot (or left alone when cosmetic).
                if (i < DressSlots) Put(character[i], i, cosmeticClothing);
                else if (!cosmeticClothing) Put(character[i], NextLootSlot(), false);
            }
        if (bags != null)
            for (int i = 0; i < bags.Count && i < BagSlots; i++)
                Put(bags[i], FirstBag + i, cosmeticAll);
        if (hotbar != null)
            for (int i = 0; i < hotbar.Count; i++)
            {
                if (i == HotbarSkillSlot || hotbar[i]?.Itemstack == null) continue;
                int destination = i == activeHotbarSlot ? RightHand
                    : i == HotbarOffhandSlot ? LeftHand : -1;
                // A cosmetic copy only shows what is in the hands; nothing else is carried.
                if (cosmeticAll) { if (destination >= 0) Put(hotbar[i], destination, true); continue; }
                if (destination < 0 || target[destination]?.Itemstack != null) destination = NextLootSlot();
                Put(hotbar[i], destination, false);
            }
        return moved;
    }

    public static ItemSlot[] Slots(IInventory inventory)
    {
        if (inventory == null) return null;
        var slots = new ItemSlot[inventory.Count];
        for (int i = 0; i < slots.Length; i++) slots[i] = inventory[i];
        return slots;
    }
}

/// <summary>
/// Survivor gear inventory, rendered by the vanilla textured-clothing pipeline
/// (the same base class as player and player-bot inventories).
/// </summary>
public class EntityBehaviorSurvivorInventory : EntityBehaviorTexturedClothing
{
    readonly InventoryGeneric inventory;
    public EntityBehaviorSurvivorInventory(Entity entity) : base(entity)
    {
        inventory = new InventoryGeneric(SurvivorLoadout.SlotCount, null, null);
    }
    public override InventoryBase Inventory => inventory;
    public override string InventoryClassName => "survivorinv";
    public override string PropertyName() => "survivorinventory";

    public override void Initialize(EntityProperties properties, JsonObject attributes)
    {
        Api = entity.World.Api;
        inventory.LateInitialize("survivorinv-" + entity.EntityId, Api);
        loadInv();
        base.Initialize(properties, attributes);
    }

    protected override bool ShouldAddGearToShape(ItemSlot slot) =>
        SurvivorLoadout.IsRenderedGear(inventory.GetSlotId(slot));
}

public class SurvivorZombie : Zombie, IBelongingsCarrier
{
    public const string IdKey = "seventhnight-survivor-id";
    // Server-only: this entity is a shell whose belongings live elsewhere (stored record).
    public const string SuppressDropsKey = "seventhnight-survivor-suppress-drops";
    public const string OwnerUidKey = "seventhnight-survivor-owner";
    public const string OwnerNameKey = "seventhnight-survivor-name";
    public const string CosmeticKey = "seventhnight-survivor-cosmetic";
    public const string CosmeticClothingKey = "seventhnight-survivor-cosmetic-clothing";
    public const string InfectedKey = "seventhnight-survivor-infected";
    // Server-only (Attributes): seconds until the body gets up. Persisted with the entity.
    public const string RiseKey = "seventhnight-survivor-rise-seconds";
    // Server-only (Attributes): which dormant-record generation this entity is.
    public const string GenerationKey = "seventhnight-survivor-generation";
    const string LieAnimation = "lie";
    // Subtle grey-green so a survivor reads as "turned" while keeping the player's colours.
    const int SurvivorTint = unchecked((int)0xFFC9D6C0u);

    EntityBehaviorSurvivorInventory gear;
    public EntityBehaviorSurvivorInventory GearBehavior =>
        gear ??= SidedProperties == null ? null : GetBehavior<EntityBehaviorSurvivorInventory>();
    public InventoryBase Gear => GearBehavior?.Inventory;

    // Hand items are shown on clients only. Server-side held-item logic
    // (OnHeldIdle, tool stats) assumes a player and is never run for zombies.
    public override ItemSlot RightHandItemSlot =>
        Api?.Side == EnumAppSide.Client ? Gear?[SurvivorLoadout.RightHand] : null;
    public override ItemSlot LeftHandItemSlot =>
        Api?.Side == EnumAppSide.Client ? Gear?[SurvivorLoadout.LeftHand] : null;

    public override void Initialize(EntityProperties properties, ICoreAPI api, long chunkIndex)
    {
        InheritPlayerSkinParts(api, properties);
        base.Initialize(properties, api, chunkIndex);
        if (api.Side == EnumAppSide.Client) RenderColor = SurvivorTint;
    }

    // Use the live player definition (including skin parts added by other mods),
    // so every look a player can pick renders on their survivor.
    static void InheritPlayerSkinParts(ICoreAPI api, EntityProperties properties)
    {
        if (properties?.Attributes?.Token is not JObject own) return;
        var player = api.World.GetEntityType(new AssetLocation("game:player"));
        if (player?.Attributes == null) return;
        foreach (var key in new[] { "skinnableParts", "disableElements" })
        {
            var token = player.Attributes[key];
            if (token?.Exists == true && own[key] == null) own[key] = token.Token.DeepClone();
        }
    }

    public override string GetName()
    {
        string owner = WatchedAttributes.GetString(OwnerNameKey);
        if (string.IsNullOrWhiteSpace(owner))
        {
            string key = "seventhnightzombies:entity-survivorzombie";
            string localized = Lang.Get(key);
            return localized == key ? SurvivorRules.FallbackName(null) : localized;
        }
        string namedKey = "seventhnightzombies:entity-survivorzombie-named";
        string named = Lang.Get(namedKey, owner);
        return named == namedKey ? SurvivorRules.FallbackName(owner) : named;
    }

    public bool IsRising => Attributes.GetDouble(RiseKey) > 0;
    public int Generation
    {
        get => Attributes.GetInt(GenerationKey);
        set => Attributes.SetInt(GenerationKey, value);
    }
    public string SurvivorId => WatchedAttributes.GetString(IdKey);
    public string OwnerUid => WatchedAttributes.GetString(OwnerUidKey);
    public string OwnerName => WatchedAttributes.GetString(OwnerNameKey);
    public int CarriedStacks
    {
        get
        {
            var gear = Gear;
            if (gear == null || WatchedAttributes.GetBool(CosmeticKey)) return 0;
            bool copies = WatchedAttributes.GetBool(CosmeticClothingKey);
            int n = 0;
            for (int i = 0; i < gear.Count; i++)
                if (gear[i]?.Itemstack != null && SurvivorLoadout.Drops(i, false, copies)) n++;
            return n;
        }
    }

    // Called before SpawnEntity.
    public void Prepare(string id, string ownerUid, string ownerName, bool infected, bool cosmeticAll,
        bool cosmeticClothing, double riseSeconds)
    {
        WatchedAttributes.SetString(IdKey, id ?? "");
        WatchedAttributes.SetString(OwnerUidKey, ownerUid ?? "");
        WatchedAttributes.SetString(OwnerNameKey, ownerName ?? "");
        WatchedAttributes.SetBool(InfectedKey, infected);
        WatchedAttributes.SetBool(CosmeticKey, cosmeticAll);
        WatchedAttributes.SetBool(CosmeticClothingKey, cosmeticClothing);
        if (riseSeconds > 0) Attributes.SetDouble(RiseKey, riseSeconds);
    }

    // Never a stored COUNT, never removed by /zombiepause; but idle expiry
    // stores the whole survivor (look and belongings) to wake again later.
    public override bool CanBeStored => false;
    protected override bool IdleExpires => true;

    // The body lies where the player fell until it rises; AI stays off meanwhile.
    protected override bool AiSuspended(float dt)
    {
        double remaining = Attributes.GetDouble(RiseKey);
        if (remaining <= 0) return false;
        remaining -= Math.Max(0, dt);
        if (remaining <= 0)
        {
            Attributes.RemoveAttribute(RiseKey);
            AnimManager?.StopAnimation(LieAnimation);
            PlayMoan();
            return false;
        }
        Attributes.SetDouble(RiseKey, remaining);
        if (AnimManager != null && !AnimManager.IsAnimationActive(LieAnimation)) AnimManager.StartAnimation(LieAnimation);
        return true;
    }

    public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource damageSourceForDeath = null)
    {
        if (Alive && reason == EnumDespawnReason.Death && Api?.Side == EnumAppSide.Server &&
            !Attributes.GetBool(SuppressDropsKey))
        {
            Attributes.RemoveAttribute(RiseKey);
            DropBelongings();
            system?.OnSurvivorBelongingsDropped(this);
        }
        base.Die(reason, damageSourceForDeath);
    }

    public override void OnEntityDespawn(EntityDespawnData reason)
    {
        if (Api?.Side == EnumAppSide.Server && !Attributes.GetBool(SuppressDropsKey))
        {
            var outcome = SurvivorRules.OnDespawn(reason?.Reason);
            if (outcome == SurvivorRules.DespawnOutcome.Store && system?.StoreSurvivor(this) != true)
                outcome = SurvivorRules.DespawnOutcome.Drop;
            if (outcome == SurvivorRules.DespawnOutcome.Drop)
            {
                DropBelongings();
                system?.OnSurvivorBelongingsDropped(this);
            }
        }
        if (Api?.Side == EnumAppSide.Server) system?.OnTurnedZombieGone(this, reason);
        base.OnEntityDespawn(reason);
    }

    public int DropBelongings()
    {
        var inventory = Gear;
        if (inventory == null) return 0;
        bool cosmeticAll = WatchedAttributes.GetBool(CosmeticKey);
        bool cosmeticClothing = WatchedAttributes.GetBool(CosmeticClothingKey);
        int dropped = 0;
        for (int i = 0; i < inventory.Count; i++)
        {
            var slot = inventory[i];
            if (slot?.Itemstack == null) continue;
            if (SurvivorLoadout.Drops(i, cosmeticAll, cosmeticClothing))
            {
                var item = World.SpawnItemEntity(slot.Itemstack, Pos.XYZ.AddCopy(0, .5, 0));
                if (item != null)
                {
                    // Same lifetime as vanilla death drops (600 s by default).
                    item.Attributes.SetInt("minsecondsToDespawn", GlobalConstants.TimeToDespawnPlayerInventoryDrops);
                    if (item.GetBehavior("timeddespawn") is ITimedDespawn timed)
                        timed.DespawnSeconds = GlobalConstants.TimeToDespawnPlayerInventoryDrops;
                }
                dropped++;
            }
            slot.Itemstack = null;
        }
        if (dropped > 0 || cosmeticAll || cosmeticClothing) GearBehavior?.storeInv();
        return dropped;
    }
}
