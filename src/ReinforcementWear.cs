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
    // Lower strength in place: owner, group and padlock are untouched.
    void Consume(BlockPos pos, int amount);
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
    public void Consume(BlockPos pos, int amount) => system.ConsumeStrength(pos, amount);
}

public static class ReinforcementWear
{
    public enum Result { NotReinforced, Reduced, Cleared, Failed }

    // Remove `damage` strength from a reinforced block with vanilla
    // ConsumeStrength, which edits the record in place: the owner, group,
    // padlock and lock item are all kept, and no owner lookup is needed.
    // Strength reaching 0 clears the reinforcement only. Never breaks or
    // replaces the block itself. (Before 2.2.1 this cleared and re-applied
    // the reinforcement, which silently dropped padlocks.)
    public static Result Wear(IReinforcementAccess access, BlockPos pos, int damage, ILogger logger = null)
    {
        var data = access?.Get(pos);
        if (data == null || data.Strength <= 0) return Result.NotReinforced;
        if (damage <= 0) return Result.Reduced;
        try
        {
            if (data.Strength - damage <= 0)
            {
                access.Clear(pos);
                return Result.Cleared;
            }
            access.Consume(pos, damage);
            return Result.Reduced;
        }
        catch (Exception ex)
        {
            logger?.Warning("Seventh Night Zombies: unable to adjust reinforcement at " + pos + ": " + ex.Message);
            return Result.Failed;
        }
    }
}
