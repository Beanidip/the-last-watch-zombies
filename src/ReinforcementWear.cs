using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeventhNightZombies;

// Narrow view of vanilla block reinforcement so siege strikes and Bloater
// deaths share one owner-preserving rule, and tests can supply a fake store.
public interface IReinforcementAccess
{
    BlockReinforcement Get(BlockPos pos);
    void Clear(BlockPos pos);
    bool Strengthen(BlockPos pos, IPlayer owner, int strength, int groupUid);
    bool IsReinforced(BlockPos pos);
}

public sealed class VanillaReinforcementAccess : IReinforcementAccess
{
    readonly ModSystemBlockReinforcement system;
    public VanillaReinforcementAccess(ModSystemBlockReinforcement system) { this.system = system; }
    public BlockReinforcement Get(BlockPos pos) => system.GetReinforcment(pos);
    public void Clear(BlockPos pos) => system.ClearReinforcement(pos);
    public bool Strengthen(BlockPos pos, IPlayer owner, int strength, int groupUid) =>
        system.StrengthenBlock(pos, owner, strength, groupUid);
    public bool IsReinforced(BlockPos pos) => system.IsReinforced(pos);
}

public static class ReinforcementWear
{
    public enum Result { NotReinforced, Reduced, Cleared, OwnerUnknown, Failed }

    // Remove `damage` strength from a reinforced block. Remaining strength is
    // re-applied under the ORIGINAL owner and group; if that owner cannot be
    // resolved nothing changes (fail closed). Strength reaching 0 clears the
    // reinforcement only. Never breaks or replaces the block itself.
    public static Result Wear(IReinforcementAccess access, BlockPos pos, int damage,
        System.Func<BlockReinforcement, IPlayer> resolveOwner, ILogger logger = null)
    {
        var data = access?.Get(pos);
        if (data == null || data.Strength <= 0) return Result.NotReinforced;
        if (damage <= 0) return Result.Reduced;
        int remaining = data.Strength - damage;
        if (remaining <= 0)
        {
            access.Clear(pos);
            return Result.Cleared;
        }
        var owner = resolveOwner?.Invoke(data);
        if (owner == null) return Result.OwnerUnknown;
        try
        {
            access.Clear(pos);
            access.Strengthen(pos, owner, remaining, data.GroupUid);
            return Result.Reduced;
        }
        catch (Exception ex)
        {
            logger?.Warning("Seventh Night Zombies: unable to adjust reinforcement at " + pos + ": " + ex.Message);
            // Clear may have succeeded before the error: restore the old state.
            try { if (!access.IsReinforced(pos)) access.Strengthen(pos, owner, data.Strength, data.GroupUid); }
            catch (Exception restoreEx)
            {
                logger?.Error("Seventh Night Zombies: reinforcement restoration failed at " + pos + ": " + restoreEx.Message);
            }
            return Result.Failed;
        }
    }
}
