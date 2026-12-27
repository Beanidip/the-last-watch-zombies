using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

// Seventh nights that remember you (2.10). Each player carries how many
// scheduled hordes they have held; veterans draw bigger waves, newcomers on an
// old server start small, and dying in a horde takes one step back. When the
// horde ends everyone hears how it went.
public static class HordeNightRules
{
    // Extra zombies per wave for one player.
    public static int ExtraPerWave(int held, Config c) =>
        c.HordeGrowthEvery <= 0 ? 0 : Math.Min(Math.Max(0, c.HordeGrowthMaxPerWave), Math.Max(0, held) / c.HordeGrowthEvery);

    public static int NextHeld(int held, bool died) => died ? Math.Max(0, held - 1) : Math.Min(10000, Math.Max(0, held) + 1);

    public static string Report(bool scheduled, int kills, int totalKills, int came, int defenders, int fallen, int held, long next)
    {
        string you = kills switch
        {
            0 => "You put none of them down",
            1 => "You put down 1 of them",
            _ => $"You put down {kills} of them"
        };
        string all = defenders > 1 ? $"; together, {defenders} defenders put down {totalKills} of the {came} that came" :
            came > 0 ? $", out of {came} that came" : "";
        string lost = fallen <= 0 ? "Nobody fell." : fallen == 1 ? "1 defender fell." : $"{fallen} defenders fell.";
        string text = $"The horde has ended, but its dead remain. {you}{all}. {lost}";
        if (scheduled) text += held == 1 ? $" You have held 1 seventh night; the next is night {next}."
            : $" You have held {held} seventh nights; the next is night {next}.";
        return text;
    }
}

// The running horde's score, saved beside its remaining time (2.10.1).
public sealed class HordeRecord
{
    public bool Scheduled;
    public int Came, Killed;
    public string[] Defenders = [];
    public string[] Fallen = [];
    public Dictionary<string, int> Kills = new();
}

public partial class SeventhNightSystem
{
    // Server-only, saved with the player; survives death.
    public const string HordesHeldKey = "lastwatch-hordes-held";
    readonly HashSet<string> hordeDefenders = new();
    readonly HashSet<string> hordeFallen = new();
    readonly Dictionary<string, int> hordeKills = new();
    int hordeCame, hordeKillsTotal;
    bool hordeScheduled;

    public static int HordesHeld(EntityPlayer player) => Math.Max(0, player?.Attributes?.GetInt(HordesHeldKey) ?? 0);

    void ResetHordeRecord(bool scheduled)
    {
        hordeDefenders.Clear(); hordeFallen.Clear(); hordeKills.Clear();
        hordeCame = hordeKillsTotal = 0;
        hordeScheduled = scheduled;
        hordeRecordOpen = true;
        NoteHordeDefenders();
    }
    // Another horde called while one runs prolongs it: the score goes on, and a
    // scheduled night stays a scheduled night.
    void OpenHordeRecord(bool scheduled)
    {
        if (!hordeRecordOpen) { ResetHordeRecord(scheduled); return; }
        hordeScheduled |= scheduled;
        NoteHordeDefenders();
    }
    // Marks this horde night as done. False when it already was.
    bool TakeHordeNight(long night)
    {
        if (night == lastNaturalHordeNight) return false;
        lastNaturalHordeNight = night;
        Server.WorldManager.SaveGame.StoreData("seventhnight-last-natural-horde-night", BitConverter.GetBytes(night));
        return true;
    }

    const string HordeRecordKey = "seventhnight-horde-record";
    void SaveHordeRecord()
    {
        byte[] data = Array.Empty<byte>();
        if (Horde && hordeRecordOpen)
            data = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new HordeRecord
            {
                Scheduled = hordeScheduled, Came = hordeCame, Killed = hordeKillsTotal,
                Defenders = hordeDefenders.ToArray(), Fallen = hordeFallen.ToArray(), Kills = new(hordeKills)
            }));
        Server.WorldManager.SaveGame.StoreData(HordeRecordKey, data);
    }
    // Only after RestoreHorde brought the horde itself back.
    void RestoreHordeRecord()
    {
        var data = Server.WorldManager.SaveGame.GetData(HordeRecordKey);
        if (!Horde || data == null || data.Length == 0) return;
        var record = JsonConvert.DeserializeObject<HordeRecord>(Encoding.UTF8.GetString(data));
        if (record == null) return;
        hordeDefenders.Clear(); hordeFallen.Clear(); hordeKills.Clear();
        hordeDefenders.UnionWith((record.Defenders ?? []).Where(uid => uid != null));
        hordeFallen.UnionWith((record.Fallen ?? []).Where(uid => uid != null));
        foreach (var (uid, kills) in record.Kills ?? new()) hordeKills[uid] = Math.Max(0, kills);
        hordeCame = Math.Max(0, record.Came);
        hordeKillsTotal = Math.Max(0, record.Killed);
        hordeScheduled = record.Scheduled;
        hordeRecordOpen = true;
    }

    // A horde saved by a version without a record (before 2.10.1) goes on after
    // the restart; whoever is online then counts as defending it.
    bool hordeRecordOpen;
    void ResumeHordeRecord(bool horde)
    {
        if (!horde || hordeRecordOpen) return;
        ResetHordeRecord(Rules.IsHorde(OutbreakDays, Settings));
    }
    void NoteHordeDefenders()
    {
        foreach (var p in Server.World.AllOnlinePlayers)
            if (p.Entity != null && IsTarget(p.Entity) && p.Entity.Pos.Dimension == 0) hordeDefenders.Add(p.PlayerUID);
    }
    void NoteHordePlaced(int count) => hordeCame += Math.Max(0, count);

    // A zombie (or `bodies` of a horde creature) put down while a horde runs.
    internal void NoteZombiePutDown(DamageSource source, int bodies)
    {
        if (!Horde || bodies <= 0) return;
        hordeKillsTotal += bodies;
        if (source?.GetCauseEntity() is EntityPlayer killer && killer.PlayerUID is string uid)
            hordeKills[uid] = hordeKills.GetValueOrDefault(uid) + bodies;
    }
    void NoteHordeDeath(string uid)
    {
        if (Horde && uid != null && hordeDefenders.Contains(uid)) hordeFallen.Add(uid);
    }

    // Outbreak day of the next scheduled horde. None comes inside the world's
    // monster grace timer.
    internal double NextHordeStartDay() => Rules.NextNaturalHordeStartDay(OutbreakDays + GraceDaysLeft, Settings);

    // Runs once when the horde ends.
    void EndHorde()
    {
        hordeQueue.Clear();
        pendingOpeningZombies.Clear();
        long next = (long)Math.Floor(NextHordeStartDay()) + 1;
        foreach (var p in Server.World.AllOnlinePlayers.OfType<IServerPlayer>())
        {
            bool defended = hordeDefenders.Contains(p.PlayerUID) && p.Entity != null;
            if (!defended)
            {
                p.SendMessage(0, "The horde has ended, but its dead remain.", EnumChatType.Notification);
                continue;
            }
            int held = HordesHeld(p.Entity);
            if (hordeScheduled)
            {
                held = HordeNightRules.NextHeld(held, hordeFallen.Contains(p.PlayerUID));
                p.Entity.Attributes.SetInt(HordesHeldKey, held);
            }
            p.SendMessage(0, HordeNightRules.Report(hordeScheduled, hordeKills.GetValueOrDefault(p.PlayerUID), hordeKillsTotal,
                Math.Max(hordeCame, hordeKillsTotal), hordeDefenders.Count, hordeFallen.Count, held, next), EnumChatType.Notification);
        }
        ResetHordeRecord(false);
        hordeDefenders.Clear();
        hordeRecordOpen = false;
    }
}
