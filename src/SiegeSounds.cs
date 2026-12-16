using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SeventhNightZombies;

// Audible siege: a zombie strike that damages a block plays that block's
// normal break sound (wood, stone, dirt ...), so players hear walls being
// worked on. A strike that fully breaks a block needs nothing extra: vanilla
// Block.OnBlockBroken already plays the break sound for BreakBlock.
public static class SiegeSounds
{
    // Damage that leaves the block standing: reinforcement worn down or its
    // last point removed. NotReinforced (the caller then breaks the block) and
    // Failed (nothing changed) play nothing here.
    public static bool ShouldPlay(ReinforcementWear.Result result) =>
        result is ReinforcementWear.Result.Reduced or ReinforcementWear.Result.Cleared;

    // The block's own break sound, or null when it has none. A struct made
    // with default() has no pitch/volume curves; rebuild it so the server's
    // sound packet never dereferences a null NatFloat.
    public static SoundAttributes? BreakSound(Block block)
    {
        var sound = block?.Sounds?.Break;
        if (sound?.Location == null) return null;
        var s = sound.Value;
        if (s.Pitch == null || s.Volume == null) s = new SoundAttributes(s.Location, true);
        return s;
    }

    public static void PlayDamage(IWorldAccessor world, Block block, BlockPos pos)
    {
        var sound = BreakSound(block);
        if (sound != null) world.PlaySoundAt(sound.Value, pos, 0);
    }
}
