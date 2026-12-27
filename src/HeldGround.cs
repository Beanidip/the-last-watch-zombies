using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

// Held ground (2.10): a zone somebody keeps clear gets quieter. Each sunset a
// zone where a Survival player stands, nobody died and no dead are left (none
// stored, none walking) counts one held night, and one zombie fewer rises there
// per night. A death takes two nights back, an empty zone loses one per sunset.
// Migrations, hordes and pins are untouched: held ground is calmer, never safe.
// The horde starts minutes before the sunset roll, so the zombies it has just
// brought do not make a clear zone count as dirty that evening.
public static class HeldGroundRules
{
    public static int Next(int held, bool lived, bool clear, int deaths, int max)
    {
        held = Math.Clamp(held, 0, Math.Max(0, max));
        if (deaths > 0) return Math.Max(0, held - 2);
        if (!lived) return Math.Max(0, held - 1);
        return clear ? Math.Min(Math.Max(0, max), held + 1) : held;
    }

    // Most nights that can count: down to HeldGroundMinimum new zombies.
    public static int MaxHeld(Config c) => !c.HeldGroundEnabled ? 0 :
        Math.Max(0, c.ZombiePopDailyAddLimit - c.HeldGroundMinimum);

    public static int AmbientLimit(int baseLimit, int held, Config c)
    {
        if (!c.HeldGroundEnabled || held <= 0 || baseLimit <= c.HeldGroundMinimum) return baseLimit;
        return Math.Max(c.HeldGroundMinimum, baseLimit - held);
    }

    // What players standing there are told; null = nothing changed.
    public static string Message(int before, int after, int limit)
    {
        if (after == before) return null;
        string rise = limit <= 0 ? "none will rise" : limit == 1 ? "at most 1 will rise" : $"at most {limit} will rise";
        if (after > before)
            return before == 0 ? $"You have kept this ground clear. It is starting to hold: {rise} here tonight."
                : $"This ground is holding. Tonight {rise} here.";
        return after == 0 ? "The dead have taken this ground back." : $"Your hold on this ground is slipping: {rise} here tonight.";
    }

    // A zone kept from counting by a last few stragglers says so.
    public const int StragglersTold = 3;
    public static string Stragglers(long left) => left < 1 || left > StragglersTold ? null :
        left == 1 ? "This ground is nearly clear: 1 of the dead is still in it." : $"This ground is nearly clear: {left} of the dead are still in it.";

    public static string BellLine(int held, int max) =>
        held <= 0 || max <= 0 ? null : held >= max ? "This ground is held; few of the dead rise here now."
            : "This ground is beginning to hold against the dead.";
}

public sealed partial class LastWatchZones
{
    public int HeldNights(WatchZone zone) => zones.TryGetValue(zone, out var state) ? state.HeldNights : 0;

    // At the real sunset roll only, before the daily counters reset. `walking`
    // holds the zones that still have loaded, living zombies.
    internal void UpdateHeldGround(ISet<WatchZone> lived, IReadOnlyDictionary<WatchZone, int> walking)
    {
        var c = core.Settings;
        int max = HeldGroundRules.MaxHeld(c);
        foreach (var key in lived) if (max > 0) GetOrCreate(key);
        foreach (var zone in zones.Values)
        {
            if (zone.HeldNights == 0 && !lived.Contains(zone.Key)) continue;
            int before = zone.HeldNights;
            bool home = lived.Contains(zone.Key);
            long left = walking.GetValueOrDefault(zone.Key) + Population.DormantInZone(zone.Key);
            zone.HeldNights = HeldGroundRules.Next(before, home, left == 0, zone.PlayerDeaths, max);
            if (PinEffect(zone.Key).IsSafe) continue;
            string text = HeldGroundRules.Message(before, zone.HeldNights, AmbientLimit(zone.Key)) ??
                (home && zone.PlayerDeaths == 0 && max > 0 ? HeldGroundRules.Stragglers(left) : null);
            if (text == null) continue;
            foreach (var p in sapi.World.AllOnlinePlayers.OfType<IServerPlayer>())
                if (p.Entity != null && SeventhNightSystem.IsTarget(p.Entity) &&
                    WatchZone.FromBlock((int)Math.Floor(p.Entity.Pos.X), (int)Math.Floor(p.Entity.Pos.Z), p.Entity.Pos.Dimension) == zone.Key)
                    p.SendMessage(0, text, EnumChatType.Notification);
        }
    }
    internal Dictionary<WatchZone, int> ZonesWithWalkingDead()
    {
        var result = new Dictionary<WatchZone, int>();
        foreach (var e in sapi.World.LoadedEntities?.Values ?? Enumerable.Empty<Entity>())
            if (e is Zombie z && z.Alive && !z.IsDormant &&
                !(core.Horde && z.WatchedAttributes.GetBool(SeventhNightSystem.HordeSpawnKey)))
            {
                var zone = WatchZone.FromBlock((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Z), e.Pos.Dimension);
                result[zone] = result.GetValueOrDefault(zone) + z.ActiveWeight;
            }
        return result;
    }
}
