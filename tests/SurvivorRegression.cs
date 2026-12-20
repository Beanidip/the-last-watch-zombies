using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

// Survivor zombies: a dead player's body rises wearing and carrying their gear.
public static partial class VariantRegression
{
    static ItemStack Stack(string code, int size = 1) =>
        new(new Item { Code = new AssetLocation("game:" + code) }, size);
    static ItemSlot[] Slots(int count, string name) =>
        SurvivorLoadout.Slots(new InventoryGeneric(count, name + "-test", null));
    static int Total(IEnumerable<ItemSlot> slots) => slots.Where(s => s.Itemstack != null).Sum(s => s.StackSize);

    public static void RunSurvivor(Action<bool, string> check)
    {
        // --- When does a body rise? ---
        var c = new Config(); c.Validate();
        check(c.SurvivorZombieOnPlayerDeath && c.SurvivorZombieOnInfectedDeath && c.SurvivorZombieTakesClothing &&
              c.SurvivorZombieRiseSeconds == 15, "survivor zombie defaults");
        check(SurvivorRules.ShouldRise(c, false, false) && SurvivorRules.ShouldRise(c, true, false), "every death rises by default");
        c.SurvivorZombieOnPlayerDeath = false;
        check(!SurvivorRules.ShouldRise(c, false, false) && SurvivorRules.ShouldRise(c, true, false), "infected players still turn when ordinary deaths are off");
        c.SurvivorZombieOnInfectedDeath = false;
        check(!SurvivorRules.ShouldRise(c, true, false), "both switches off disables survivors");
        c = new Config();
        check(!SurvivorRules.ShouldRise(c, true, true) && !SurvivorRules.ShouldRise(c, false, true), "admin spawn pause blocks survivors");

        // --- Belongings are never deleted by a removal path ---
        check(SurvivorRules.OnDespawn(EnumDespawnReason.Unload) == SurvivorRules.DespawnOutcome.Keep &&
              SurvivorRules.OnDespawn(EnumDespawnReason.Disconnect) == SurvivorRules.DespawnOutcome.Keep,
            "chunk unload keeps belongings inside the saved zombie");
        foreach (var reason in new[] { EnumDespawnReason.Expire, EnumDespawnReason.OutOfRange })
            check(SurvivorRules.OnDespawn(reason) == SurvivorRules.DespawnOutcome.Store, "despawning stores the survivor whole: " + reason);
        foreach (var reason in new[] { EnumDespawnReason.Removed, EnumDespawnReason.Combusted })
            check(SurvivorRules.OnDespawn(reason) == SurvivorRules.DespawnOutcome.Drop, "removal drops belongings instead of deleting them: " + reason);

        // --- Config bounds and ownership ---
        var bounds = new Config { SurvivorZombieRiseSeconds = double.NaN }; bounds.Validate();
        check(bounds.SurvivorZombieRiseSeconds == 15, "non-finite rise delay falls back");
        bounds.SurvivorZombieRiseSeconds = 9999; bounds.Validate();
        check(bounds.SurvivorZombieRiseSeconds == 600, "rise delay clamps to ten minutes");
        check(!AdminConfiguration.TrySet(new Config(), nameof(Config.SurvivorZombieRiseSeconds), "700", out _) &&
              AdminConfiguration.TrySet(new Config(), nameof(Config.SurvivorZombieRiseSeconds), "0", out _), "admin rise delay validated");
        check(AdminConfiguration.Keys["survivorzombies"] == nameof(Config.SurvivorZombieOnPlayerDeath) &&
              AdminConfiguration.Keys["infectedsurvivors"] == nameof(Config.SurvivorZombieOnInfectedDeath), "survivor admin keys");
        foreach (var key in new[] { nameof(Config.SurvivorZombieOnPlayerDeath), nameof(Config.SurvivorZombieOnInfectedDeath),
                     nameof(Config.SurvivorZombieTakesClothing), nameof(Config.SurvivorZombieRiseSeconds) })
            check(StandaloneConfigStorage.FileFor(key) == StandaloneConfigStorage.MainFile, "survivor setting in main config: " + key);

        // --- Rendering layout matches the vanilla dress-type indices ---
        check(SurvivorLoadout.IsRenderedGear(0) && SurvivorLoadout.IsRenderedGear(14) && SurvivorLoadout.IsRenderedGear(17) &&
              SurvivorLoadout.IsRenderedGear(20), "clothes and backpacks are drawn");
        check(!SurvivorLoadout.IsRenderedGear(15) && !SurvivorLoadout.IsRenderedGear(16) && !SurvivorLoadout.IsRenderedGear(21) &&
              !SurvivorLoadout.IsRenderedGear(-1), "hands and carried loot are not drawn as gear");
        check((int)EnumCharacterDressType.Face < SurvivorLoadout.DressSlots, "every vanilla dress type fits the clothing slots");

        // --- Taking a dead player's belongings ---
        ItemSlot[] character, hotbar, bags, target;
        void NewPlayer()
        {
            character = Slots(15, "character"); hotbar = Slots(12, "hotbar"); bags = Slots(4, "backpack");
            target = Slots(SurvivorLoadout.SlotCount, "survivorinv");
            character[(int)EnumCharacterDressType.UpperBody].Itemstack = Stack("clothes-upperbody-shirt");
            character[(int)EnumCharacterDressType.Foot].Itemstack = Stack("clothes-foot-boots");
            character[(int)EnumCharacterDressType.Head].Itemstack = Stack("armor-head-plate");
            hotbar[0].Itemstack = Stack("torch", 4);
            hotbar[3].Itemstack = Stack("blade-falx-iron");
            hotbar[7].Itemstack = Stack("bread", 12);
            hotbar[SurvivorLoadout.HotbarSkillSlot].Itemstack = Stack("skillitem");
            hotbar[SurvivorLoadout.HotbarOffhandSlot].Itemstack = Stack("shield");
            bags[0].Itemstack = Stack("backpack"); bags[2].Itemstack = Stack("basket");
        }
        NewPlayer();
        int before = Total(character) + Total(hotbar) + Total(bags);
        int moved = SurvivorLoadout.Fill(target, character, hotbar, 3, bags, takeClothing: true, cosmeticAll: false);
        check(target[(int)EnumCharacterDressType.UpperBody].Itemstack?.Collectible.Code.Path == "clothes-upperbody-shirt" &&
              target[(int)EnumCharacterDressType.Head].Itemstack?.Collectible.Code.Path == "armor-head-plate",
            "clothes and armor keep their dress slot");
        check(target[SurvivorLoadout.RightHand].Itemstack?.Collectible.Code.Path == "blade-falx-iron", "active hotbar item is held");
        check(target[SurvivorLoadout.LeftHand].Itemstack?.Collectible.Code.Path == "shield", "offhand item is held in the left hand");
        check(target[SurvivorLoadout.FirstBag].Itemstack?.Collectible.Code.Path == "backpack" &&
              target[SurvivorLoadout.FirstBag + 2].Itemstack?.Collectible.Code.Path == "basket", "backpacks keep their bag slot");
        check(Enumerable.Range(SurvivorLoadout.FirstLoot, SurvivorLoadout.SlotCount - SurvivorLoadout.FirstLoot)
              .Select(i => target[i].Itemstack?.Collectible.Code.Path).Where(p => p != null).OrderBy(p => p)
              .SequenceEqual(new[] { "bread", "torch" }), "remaining hotbar is carried as loot");
        check(hotbar[SurvivorLoadout.HotbarSkillSlot].Itemstack != null &&
              !target.Any(s => s.Itemstack?.Collectible.Code.Path == "skillitem"), "virtual skill slot is never taken");
        check(Total(character) == 0 && Total(bags) == 0 && hotbar.Count(s => s.Itemstack != null) == 1, "player keeps nothing but the skill slot");
        check(moved == 9 && Total(target) == before - 1, "every stack is conserved: moved, never duplicated or lost");
        check(Enumerable.Range(0, target.Length).All(i => SurvivorLoadout.Drops(i, false, false)), "a real survivor drops every slot");

        // Clothing kept by config: zombie wears copies, player keeps originals, copies never drop.
        NewPlayer();
        SurvivorLoadout.Fill(target, character, hotbar, 0, bags, takeClothing: false, cosmeticAll: false);
        check(Total(character) == 3 && target[(int)EnumCharacterDressType.Foot].Itemstack != null,
            "clothing copies are worn while the player keeps the originals");
        check(!SurvivorLoadout.Drops((int)EnumCharacterDressType.Foot, false, true) && SurvivorLoadout.Drops(SurvivorLoadout.FirstLoot, false, true),
            "copied clothing never drops; carried loot still does");
        check(target[SurvivorLoadout.RightHand].Itemstack?.Collectible.Code.Path == "torch" && hotbar.Count(s => s.Itemstack != null) == 1,
            "hotbar is still carried when clothing is kept");

        // Keep-inventory worlds: purely cosmetic copy, nothing is taken or dropped.
        NewPlayer();
        before = Total(character) + Total(hotbar) + Total(bags);
        moved = SurvivorLoadout.Fill(target, character, hotbar, 3, bags, takeClothing: true, cosmeticAll: true);
        check(moved == 0 && Total(character) + Total(hotbar) + Total(bags) == before, "keep-inventory death takes nothing");
        check(target[(int)EnumCharacterDressType.Head].Itemstack != null && target[SurvivorLoadout.FirstBag].Itemstack != null &&
              target[SurvivorLoadout.RightHand].Itemstack != null, "keep-inventory survivor still looks like the player");
        check(Enumerable.Range(SurvivorLoadout.FirstLoot, SurvivorLoadout.SlotCount - SurvivorLoadout.FirstLoot).All(i => target[i].Itemstack == null),
            "keep-inventory survivor carries no loot");
        check(Enumerable.Range(0, target.Length).All(i => !SurvivorLoadout.Drops(i, true, true)), "cosmetic survivor drops nothing");
        check(!ReferenceEquals(target[(int)EnumCharacterDressType.Head].Itemstack, character[(int)EnumCharacterDressType.Head].Itemstack),
            "cosmetic copies are separate stacks");

        // Overflow stays with the player for the vanilla drop.
        NewPlayer();
        var tiny = Slots(SurvivorLoadout.FirstLoot + 1, "survivorinv");
        SurvivorLoadout.Fill(tiny, character, hotbar, 3, bags, true, false);
        check(hotbar.Count(s => s.Itemstack != null) == 2 && Total(tiny) + Total(hotbar) + Total(character) + Total(bags) == before,
            "items that do not fit stay on the player instead of vanishing");
        check(SurvivorLoadout.Fill(target, null, null, -1, null, true, false) == 0, "missing inventories are tolerated");

        // --- Entity behaviour inside the fake server ---
        var f = new Fixture();
        var survivor = f.Survivor();
        check(SurvivorRules.FallbackName("Beani") == "Turned Beani" && SurvivorRules.FallbackName(" ") == "Survivor Zombie",
            "survivor is named after the dead player");
        check(survivor.VariantKind == ZombieVariant.Normal && !survivor.IsAlpha, "survivor fights like an ordinary zombie");
        survivor.Attributes.SetDouble(SurvivorZombie.RiseKey, 2);
        check((bool)Call(survivor, "AiSuspended", 1f) && survivor.IsRising, "body lies still while rising");
        check(!(bool)Call(survivor, "AiSuspended", 1.5f) && !survivor.IsRising, "body rises after the delay");
        check(!(bool)Call(survivor, "AiSuspended", 1f), "risen survivor keeps its AI");
        check(!survivor.CanBeStored && (bool)typeof(Zombie).GetProperty("IdleExpires", Hidden)!.GetValue(survivor)! &&
              f.Zombie("zombie").CanBeStored,
            "survivors go dormant whole when idle, never as an anonymous count; ordinary zombies still pool");
        f.Core.SetSpawnsPaused(true);
        int removedBefore = f.Removed, callbacksBefore = f.Callbacks.Count;
        Call(f.Core, "OnNewZombie", survivor);
        check(!survivor.IsDormant && f.Callbacks.Count == callbacksBefore && f.Removed == removedBefore,
            "spawn pause never deletes a survivor carrying belongings");
        f.Core.SetSpawnsPaused(false);
        survivor.Alive = false;
        survivor.OnEntityDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Expire });
        check(((ZombiePopulation)f.Core.Population).DormantCount == 0 && !survivor.IsDormant,
            "a survivor never becomes a dormant count");
    }
}
