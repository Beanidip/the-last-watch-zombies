using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

// Right-clicking a watchtower bell gives a diegetic, qualitative reading of the
// dormant dead in its zone and the 8 adjacent zones. Counts come straight from
// the dormant pool index; no world scan and no raw numbers for players.
public sealed class BlockWatchtowerBell : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (blockSel?.Position == null || byPlayer == null) return base.OnBlockInteractStart(world, byPlayer, blockSel);
        if (world.Side == EnumAppSide.Server && byPlayer is IServerPlayer player)
            world.Api.ModLoader.GetModSystem<LastWatchZones>()?.InspectBell(player, blockSel.Position);
        return true;
    }
}

public static class BellReport
{
    public enum Threat { Quiet, Restless, Gathering, Overrun }

    public static Threat Level(long dormant, int overrunThreshold) =>
        dormant <= 0 ? Threat.Quiet
        : dormant >= Math.Max(1, overrunThreshold) ? Threat.Overrun
        : dormant >= Math.Max(2, overrunThreshold / 3) ? Threat.Gathering
        : Threat.Restless;

    // dx = +east, dz = +south (Vintage Story: north is -Z).
    public static string Direction(int dx, int dz) => (dx, dz) switch
    {
        (0, -1) => "north", (0, 1) => "south", (1, 0) => "east", (-1, 0) => "west",
        (1, -1) => "north-east", (-1, -1) => "north-west", (1, 1) => "south-east", (-1, 1) => "south-west",
        _ => "nearby"
    };

    public static string Describe(long own, IReadOnlyDictionary<(int Dx, int Dz), long> neighbours, int overrunThreshold)
    {
        var here = Level(own, overrunThreshold);
        string first = here switch
        {
            Threat.Overrun => "The bell thrums under your hand. The dead are thick here; this ground is overrun.",
            Threat.Gathering => "The bell trembles. Many of the dead are gathering close to the watchtower.",
            Threat.Restless => "The bell gives a faint, uneasy note. A few of the dead are restless nearby.",
            _ => "The bell hangs still. The land around the watchtower is quiet."
        };
        var heaviest = neighbours?.Where(n => n.Value > 0).OrderByDescending(n => n.Value)
            .ThenBy(n => Math.Abs(n.Key.Dx) + Math.Abs(n.Key.Dz)).Select(n => ((int, int)?)n.Key).FirstOrDefault();
        if (heaviest is not (int dx, int dz)) return first;
        string dir = Direction(dx, dz);
        string second = Level(neighbours[(dx, dz)], overrunThreshold) switch
        {
            Threat.Overrun => $"To the {dir}, a great mass of the dead lies in wait.",
            Threat.Gathering => $"To the {dir}, the dead are gathering.",
            _ => $"Something stirs to the {dir}."
        };
        return first + " " + second;
    }
}
