using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace SeventhNightZombies;

// What makes a zombie notice a player (2.10). One formula, no per-player noise
// simulation:
//
//   notice range = weather-adjusted range x (sneaking or sprinting) x (behind cover)
//
// A zombie that is already chasing keeps its prey for as long as it can see it,
// however the player walks. Break its line of sight AND sneak to shake it off.
// During a horde cover does not help: the dead know where the living are.
public static class ZombieSenses
{
    public static double NoticeRange(double baseRange, bool sneaking, bool sprinting, bool hidden, bool horde, Config c)
    {
        double range = baseRange;
        if (sneaking) range *= c.SneakDetectionRangeMultiplier;
        else if (sprinting) range *= c.SprintDetectionRangeMultiplier;
        if (hidden && !horde) range *= c.HiddenDetectionRangeMultiplier;
        return range;
    }

    // The farthest a player can be noticed at all (sprinting in the open); used
    // to skip everything else cheaply.
    public static double MaxRange(double baseRange, Config c) =>
        baseRange * Math.Max(1, c.SprintDetectionRangeMultiplier);

    // Can a zombie that is NOT chasing this player notice them on this scan?
    public static bool CanAcquire(double distanceSquared, double baseRange, bool sneaking, bool sprinting,
        bool hidden, bool horde, double roll, Config c)
    {
        if (distanceSquared <= c.SneakAlwaysDetectedDistance * c.SneakAlwaysDetectedDistance) return true;
        double range = NoticeRange(baseRange, sneaking, sprinting, hidden, horde, c);
        if (distanceSquared > range * range) return false;
        return !sneaking || roll < c.SneakAcquireChance;
    }

    // Does a zombie keep the player it is already chasing? In sight: always,
    // within its full range. Out of sight: by sound, unless the player sneaks,
    // which is then judged like a fresh notice.
    public static bool KeepsPrey(double distanceSquared, double baseRange, bool sneaking, bool sprinting,
        bool hidden, bool horde, double roll, Config c)
    {
        double full = MaxRange(baseRange, c);
        if (distanceSquared > full * full) return false;
        if (!hidden || !sneaking) return true;
        return CanAcquire(distanceSquared, baseRange, sneaking, sprinting, hidden, horde, roll, c);
    }
}

// Exact straight-line tests between two points through the block grid. The old
// check sampled nine points and treated any block with a collision box as a
// full cube, so an open door or a ladder made a player untouchable while a
// long line could step right over a wall.
public static class SightLine
{
    // Walks every block cell the segment passes, in order (start and end cells
    // included). `visit` returns true to stop; the result says whether it did.
    public static bool Walk(double x0, double y0, double z0, double x1, double y1, double z1, System.Func<int, int, int, bool> visit)
    {
        int x = (int)Math.Floor(x0), y = (int)Math.Floor(y0), z = (int)Math.Floor(z0);
        int ex = (int)Math.Floor(x1), ey = (int)Math.Floor(y1), ez = (int)Math.Floor(z1);
        double dx = x1 - x0, dy = y1 - y0, dz = z1 - z0;
        int sx = Math.Sign(dx), sy = Math.Sign(dy), sz = Math.Sign(dz);
        double tx = Next(x0, dx, x), ty = Next(y0, dy, y), tz = Next(z0, dz, z);
        double stepX = dx == 0 ? double.PositiveInfinity : Math.Abs(1 / dx),
               stepY = dy == 0 ? double.PositiveInfinity : Math.Abs(1 / dy),
               stepZ = dz == 0 ? double.PositiveInfinity : Math.Abs(1 / dz);
        int cells = Math.Abs(ex - x) + Math.Abs(ey - y) + Math.Abs(ez - z);
        for (int i = 0; ; i++)
        {
            if (visit(x, y, z)) return true;
            if (i >= cells) return false;
            if (tx <= ty && tx <= tz) { x += sx; tx += stepX; }
            else if (ty <= tz) { y += sy; ty += stepY; }
            else { z += sz; tz += stepZ; }
        }
        static double Next(double from, double d, int cell) =>
            d == 0 ? double.PositiveInfinity : ((d > 0 ? cell + 1 : cell) - from) / d;
    }

    // Does the segment touch this box (given in block-local coordinates)?
    public static bool Hits(double x0, double y0, double z0, double x1, double y1, double z1,
        int cx, int cy, int cz, Cuboidf box)
    {
        double lo = 0, hi = 1;
        return Clip(x0, x1 - x0, cx + box.X1, cx + box.X2, ref lo, ref hi) &&
               Clip(y0, y1 - y0, cy + box.Y1, cy + box.Y2, ref lo, ref hi) &&
               Clip(z0, z1 - z0, cz + box.Z1, cz + box.Z2, ref lo, ref hi);
    }
    static bool Clip(double from, double d, double a, double b, ref double lo, ref double hi)
    {
        if (Math.Abs(d) < 1e-9) return from >= a && from <= b;
        double t0 = (a - from) / d, t1 = (b - from) / d;
        if (t0 > t1) (t0, t1) = (t1, t0);
        lo = Math.Max(lo, t0); hi = Math.Min(hi, t1);
        return lo <= hi;
    }

    // Nothing solid in the way: for bites, leaps, bursts and screams. `ignore` is
    // the block being reached for.
    public static bool Clear(IBlockAccessor blocks, Vec3d from, Vec3d to, int dimension, BlockPos ignore = null)
    {
        var pos = new BlockPos(0, 0, 0, dimension);
        return !Walk(from.X, from.Y, from.Z, to.X, to.Y, to.Z, (x, y, z) =>
        {
            pos.Set(x, y, z);
            if (ignore != null && pos.Equals(ignore)) return false;
            var block = blocks.GetBlock(pos);
            if (block == null || block.Id == 0) return false;
            var boxes = block.GetCollisionBoxes(blocks, pos);
            if (boxes == null) return false;
            foreach (var box in boxes)
                if (box != null && Hits(from.X, from.Y, from.Z, to.X, to.Y, to.Z, x, y, z, box)) return true;
            return false;
        });
    }

    // Something you cannot see through in the way: walls, earth, closed terrain.
    // Glass, fences, leaves and doors do not hide a player.
    public static bool Hidden(IBlockAccessor blocks, Vec3d from, Vec3d to, int dimension)
    {
        var pos = new BlockPos(0, 0, 0, dimension);
        int sx = (int)Math.Floor(from.X), sy = (int)Math.Floor(from.Y), sz = (int)Math.Floor(from.Z);
        int ex = (int)Math.Floor(to.X), ey = (int)Math.Floor(to.Y), ez = (int)Math.Floor(to.Z);
        return Walk(from.X, from.Y, from.Z, to.X, to.Y, to.Z, (x, y, z) =>
        {
            if ((x == sx && y == sy && z == sz) || (x == ex && y == ey && z == ez)) return false;
            pos.Set(x, y, z);
            var block = blocks.GetBlock(pos);
            if (block == null || block.Id == 0) return false;
            return block.SideOpaque[BlockFacing.NORTH.Index] && block.SideOpaque[BlockFacing.EAST.Index];
        });
    }
}
