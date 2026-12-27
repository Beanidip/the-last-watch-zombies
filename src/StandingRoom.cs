using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SeventhNightZombies;

// Finds the block a two-block-high body stands in. The engine's path search
// accepts only that exact block as its goal: one block too high or too low and
// it tries every node it is allowed (1200 to 1500) before it gives up.
public static class StandingRoom
{
    // Nearest standable Y in the column: the same height first, then one down,
    // one up, two down... within the given limits. Null when there is none.
    public static int? Find(IBlockAccessor blocks, int x, int y, int z, int dimension, int up, int down)
    {
        if (CanStand(blocks, x, y, z, dimension)) return y;
        for (int step = 1; step <= Math.Max(up, down); step++)
        {
            if (step <= down && CanStand(blocks, x, y - step, z, dimension)) return y - step;
            if (step <= up && CanStand(blocks, x, y + step, z, dimension)) return y + step;
        }
        return null;
    }

    public static bool CanStand(IBlockAccessor blocks, int x, int y, int z, int dimension)
    {
        if (y < 1) return false;
        var pos = new BlockPos(x, y + 1, z, dimension);
        if (Top(blocks, pos) > 0) return false;
        pos.Y = y;
        // A slab, path or snow layer is stood on within its own block.
        float feet = Top(blocks, pos);
        if (feet > 0) return feet < 1;
        pos.Y = y - 1;
        return Top(blocks, pos) > 0 || blocks.GetBlock(pos, BlockLayersAccess.Fluid)?.IsLiquid() == true;
    }

    // Height of the block's collision boxes, 0 when it has none.
    static float Top(IBlockAccessor blocks, BlockPos pos)
    {
        float top = 0;
        foreach (var box in blocks.GetBlock(pos)?.GetCollisionBoxes(blocks, pos) ?? [])
            if (box != null) top = Math.Max(top, box.Y2);
        return top;
    }
}
