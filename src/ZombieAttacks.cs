namespace SeventhNightZombies;

// Which attack animation a blow plays. The codes match the entity files and
// scripts/build-zombie-animations.py. Only looks change: damage, reach and
// timing are the same for all of them.
public static class ZombieAttacks
{
    public const string Default = "attack", Bite = "attackbite";
    public static readonly string[] Codes = { Default, "attackleft", "attackgrab", Bite };

    // At random among those this body has, but not the one it just used, and not
    // one that is still easing out: the engine ignores a start while it plays.
    public static string Pick(Func<string, bool> defined, Func<string, bool> playing, string last, Random rand)
    {
        var free = Codes.Where(code => defined(code) && !playing(code)).ToList();
        if (free.Count > 1) free.Remove(last);
        return free.Count == 0 ? Default : free[rand.Next(free.Count)];
    }
}
