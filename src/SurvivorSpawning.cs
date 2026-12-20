using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

public partial class SeventhNightSystem
{
    public const string SurvivorEntityCode = "seventhnightzombies:survivorzombie";
    // Players whose last death produced a survivor zombie. PlayerDeath fires a
    // little after the entity death, and must then skip the legacy death Alpha.
    readonly HashSet<string> survivorDeaths = new();

    // Entity death fires synchronously inside Entity.Die, BEFORE the vanilla
    // player-inventory behaviour queues its "drop inventory" task for the next
    // frame. Moving belongings here therefore never races the vanilla drop:
    // whatever we did not move is dropped by vanilla exactly as before.
    void OnEntityDeathForSurvivor(Entity entity, DamageSource source)
    {
        if (entity is not EntityPlayer player || Server == null) return;
        if (player.Player is not IServerPlayer serverPlayer ||
            serverPlayer.WorldData?.CurrentGameMode != EnumGameMode.Survival) return;
        bool infected = player.WatchedAttributes.HasAttribute(InfectionKey);
        if (!SurvivorRules.ShouldRise(Settings, infected, SpawnsPaused)) return;
        try
        {
            bool keepInventory = player.Properties?.Server?.Attributes?.GetBool("keepContents", false) == true;
            var survivor = TryRaiseSurvivor(serverPlayer, LocalPosition(player.Pos), player.Pos.Dimension,
                infected, cosmeticAll: keepInventory, riseSeconds: Settings.SurvivorZombieRiseSeconds);
            if (survivor != null) survivorDeaths.Add(serverPlayer.PlayerUID);
        }
        catch (Exception ex)
        {
            // Never interfere with the death itself. Anything not yet moved is
            // still in the player's inventory and drops the vanilla way.
            Server.Logger.Error("Seventh Night Zombies: survivor zombie creation failed; vanilla death drops still apply: " + ex);
        }
    }

    /// <summary>
    /// Creates a survivor zombie that looks like <paramref name="player"/> and,
    /// unless cosmetic, takes their clothes, backpacks and hotbar. Belongings are
    /// only moved after the entity has been successfully spawned.
    /// </summary>
    internal SurvivorZombie TryRaiseSurvivor(IServerPlayer player, Vec3d localPos, int dimension,
        bool infected, bool cosmeticAll, double riseSeconds)
    {
        var entityPlayer = player?.Entity;
        if (entityPlayer == null) return null;
        var type = Server.World.GetEntityType(new AssetLocation(SurvivorEntityCode));
        if (type == null) { Server.Logger.Error("Seventh Night Zombies: survivor zombie entity type is missing."); return null; }
        if (Server.World.ClassRegistry.CreateEntity(type) is not SurvivorZombie survivor) return null;

        survivor.Pos.SetPos(FindSurvivorSpot(localPos, dimension));
        survivor.Pos.Dimension = dimension;
        survivor.Pos.Yaw = entityPlayer.Pos.Yaw;
        // Appearance is copied before spawning so the skin behaviour never randomizes it.
        if (entityPlayer.WatchedAttributes["skinConfig"] is ITreeAttribute skin)
            survivor.WatchedAttributes["skinConfig"] = skin.Clone();
        foreach (var voice in new[] { "voicetype", "voicepitch" })
        {
            string value = entityPlayer.WatchedAttributes.GetString(voice);
            if (value != null) survivor.WatchedAttributes.SetString(voice, value);
        }
        survivor.WatchedAttributes.SetString(SurvivorZombie.OwnerUidKey, player.PlayerUID);
        survivor.WatchedAttributes.SetString(SurvivorZombie.OwnerNameKey, player.PlayerName);
        survivor.WatchedAttributes.SetBool(SurvivorZombie.InfectedKey, infected);
        survivor.WatchedAttributes.SetBool(SurvivorZombie.CosmeticKey, cosmeticAll);
        survivor.WatchedAttributes.SetBool(SurvivorZombie.CosmeticClothingKey,
            cosmeticAll || !Settings.SurvivorZombieTakesClothing);
        if (riseSeconds > 0) survivor.Attributes.SetDouble(SurvivorZombie.RiseKey, riseSeconds);

        Server.World.SpawnEntity(survivor);
        // Repair mode or a failed spawn leaves the entity unregistered: keep everything on the player.
        if (survivor.EntityId <= 0 || Server.World.LoadedEntities?.ContainsKey(survivor.EntityId) != true)
            return null;
        if (survivor.Alive && !survivor.IsDormant) activeZombieIds.Add(survivor.EntityId);
        var gear = survivor.Gear;
        if (gear == null)
        {
            Server.World.DespawnEntity(survivor, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            return null;
        }

        var manager = player.InventoryManager;
        var bags = SurvivorLoadout.Slots(manager?.GetOwnInventory(GlobalConstants.backpackInvClassName));
        if (bags != null && bags.Length > SurvivorLoadout.BagSlots) bags = bags.Take(SurvivorLoadout.BagSlots).ToArray();
        SurvivorLoadout.Fill(SurvivorLoadout.Slots(gear),
            SurvivorLoadout.Slots(manager?.GetOwnInventory(GlobalConstants.characterInvClassName)),
            SurvivorLoadout.Slots(manager?.GetOwnInventory(GlobalConstants.hotBarInvClassName)),
            manager?.ActiveHotbarSlotNumber ?? -1, bags,
            Settings.SurvivorZombieTakesClothing, cosmeticAll);
        survivor.GearBehavior.storeInv();
        return survivor;
    }

    // Lie next to the player's own body rather than inside it; never search far,
    // so belongings stay where the player died. Falls back to the death spot.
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
                if (!IsClearSpawnSpace(feet) || !IsClearSpawnSpace(feet.UpCopy())) continue;
                if (!Server.World.BlockAccessor.GetBlock(feet.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                return new Vec3d(feet.X + .5, feet.Y, feet.Z + .5);
            }
        return deathPos.Clone();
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
