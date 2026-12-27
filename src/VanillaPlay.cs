using System.Globalization;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeventhNightZombies;

// Rules that keep the dead in step with the vanilla world (2.10): the world's
// own monster settings, the day/night rhythm and sleeping.
public static class VanillaPlayRules
{
    // World setting "Monster grace timer" (graceTimer): days before monsters
    // appear. Counted from the world's first day with this mod.
    public static double GraceDaysLeft(double outbreakDays, double graceDays, bool respected) =>
        respected && graceDays > 0 && double.IsFinite(graceDays) ? Math.Max(0, graceDays - outbreakDays) : 0;

    public static double ParseGraceDays(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double days) && double.IsFinite(days)
            ? Math.Clamp(days, 0, 1000) : 0;

    // By day, outside storms and hordes, idle zombies go to ground early. A
    // server that lets zombies spawn by day keeps them up by day too.
    public static bool DeadSettle(double worldDays, bool horde, bool storm, Config c) =>
        c.DeadSettleByDay && c.ZombieSpawnNightOnly && !horde && !storm && !Rules.IsNight(worldDays, c);
}

public partial class SeventhNightSystem
{
    // Read once at start: world settings cannot change while the server runs.
    double? worldGraceDays;
    bool? worldNeverHostile;
    void ReadWorldRules()
    {
        ITreeAttribute world = null;
        try { world = Server?.World?.Config; } catch { /* test worlds have none */ }
        worldGraceDays ??= VanillaPlayRules.ParseGraceDays(world?.GetString("graceTimer", "0"));
        worldNeverHostile ??= world?.GetString("creatureHostility", "aggressive") == "off";
    }
    // Reported once the game runs: only then does the calendar show today.
    void LogWorldRules()
    {
        if (GraceDaysLeft > 0) Server.Logger.Notification("The Last Watch Zombies: this world's monster grace timer keeps the dead down for {0:0.0} more day(s).", GraceDaysLeft);
        if (WorldNeverHostile) Server.Logger.Notification("The Last Watch Zombies: this world's creatures are never hostile, so zombies do not hunt players (RespectWorldMonsterSettings).");
    }
    internal void SetWorldRulesForTests(double graceDays, bool neverHostile)
    { worldGraceDays = graceDays; worldNeverHostile = neverHostile; }

    // In-game days until the dead may rise at all (0 = now).
    public double GraceDaysLeft
    {
        get
        {
            if (Server == null || !Settings.RespectWorldMonsterSettings) return 0;
            if (worldGraceDays == null) ReadWorldRules();
            if (worldGraceDays is not > 0) return 0;
            // The engine starts mods before it creates the calendar.
            return Server.World.Calendar == null ? worldGraceDays.Value
                : VanillaPlayRules.GraceDaysLeft(OutbreakDays, worldGraceDays.Value, true);
        }
    }
    // "Creature hostility: never hostile" worlds: zombies leave players alone.
    public bool WorldNeverHostile
    {
        get
        {
            if (Server == null || !Settings.RespectWorldMonsterSettings) return false;
            if (worldNeverHostile == null) ReadWorldRules();
            return worldNeverHostile == true;
        }
    }

    // Refreshed once per core tick; read by every idle zombie.
    public bool DeadSettleNow { get; private set; }
    public int DayKeepActiveRadius => Math.Min(Settings.DayKeepActiveRadiusBlocks, Settings.ZombieKeepActiveRadiusBlocks);
    internal void RefreshDayRhythm() => DeadSettleNow = Server?.World?.Calendar != null &&
        VanillaPlayRules.DeadSettle(Server.World.Calendar.TotalDays, Horde, TemporalStormActive, Settings);

    // Online, living Survival players, refreshed at most every half second. The
    // entities are live, so positions and stealth are always current.
    readonly List<EntityPlayer> preyPlayers = new();
    long preyPlayersUntilMs = -1;
    public IReadOnlyList<EntityPlayer> PreyPlayers()
    {
        long now = Server.World.ElapsedMilliseconds;
        if (now < preyPlayersUntilMs && preyPlayersUntilMs - now <= 500) return preyPlayers;
        preyPlayers.Clear();
        foreach (var player in Server.World.AllOnlinePlayers)
            if (player.Entity != null && IsTarget(player.Entity)) preyPlayers.Add(player.Entity);
        preyPlayersUntilMs = now + 500;
        return preyPlayers;
    }

    // You cannot sleep through the dead: not while a horde is running, nor
    // while a zombie within SleepDangerBlocks is hunting you. Vanilla does the
    // same for temporal storms.
    internal string SleepBlockedReason(EntityPlayer player)
    {
        if (Settings.SleepDangerBlocks <= 0 || player == null || !IsTarget(player)) return null;
        if (Horde && player.Pos.Dimension == 0) return "You cannot sleep while the horde is out there.";
        var loaded = Server.World.LoadedEntities;
        if (loaded == null) return null;
        double limit = Settings.SleepDangerBlocks * (double)Settings.SleepDangerBlocks;
        foreach (long id in activeZombieWeights.Keys)
            if (loaded.TryGetValue(id, out var e) && e is Zombie z && z.Alive && ReferenceEquals(z.Prey, player) &&
                z.Pos.Dimension == player.Pos.Dimension && z.Pos.SquareDistanceTo(player.Pos.XYZ) <= limit)
                return "Something dead is hunting you. You cannot sleep.";
        return null;
    }
    void TickSleep(EntityPlayer player)
    {
        if (player.MountedOn is not BlockEntityBed || SleepBlockedReason(player) is not string reason) return;
        if (player.TryUnmount()) Tell(player, reason);
    }
}
