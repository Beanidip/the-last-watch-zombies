using System.Reflection;
using System.Runtime.CompilerServices;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Essentials;

public static partial class VariantRegression
{
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Set(object o,string field,object value)=>o.GetType().GetField(field,Hidden)!.SetValue(o,value);
    static object Call(object o,string method,params object[] args)=>o.GetType().GetMethod(method,Hidden)!.Invoke(o,args)!;
    static void Kind(Entity entity,string code)
    { entity.Code=new AssetLocation("seventhnightzombies:"+code); typeof(Entity).GetProperty("Properties")!.SetValue(entity,new EntityProperties{Code=entity.Code}); }
    public static void Run(Action<bool,string> check)
    {
        var config=new Config();
        check(ZombieVariantRules.Roll(.01,config)==ZombieVariant.Grabber,"grabber chance branch");
        check(ZombieVariantRules.Roll(.05,config)==ZombieVariant.Hive,"hive chance branch");
        check(ZombieVariantRules.Roll(.065,config)==ZombieVariant.Screamer,"screamer chance branch");
        check(ZombieVariantRules.Roll(.08,config)==ZombieVariant.Bloater,"bloater chance branch");
        check(ZombieVariantRules.Roll(.5,config)==ZombieVariant.Normal,"ordinary remainder");
        check(ZombieVariantRules.Roll(.105,config)==ZombieVariant.Alpha,"alpha chance branch (special pool, after the bloater)");
        check(Enumerable.Range(0,1000).Count(i=>ZombieVariantRules.Roll(i/1000.0,config)==ZombieVariant.Alpha)==10,"alphas: 1% of rolls by default");
        var noAlpha=new Config{AlphaSpawnChance=0};
        for(int i=0;i<100;i++)check(ZombieVariantRules.Roll(i/100.0,noAlpha)!=ZombieVariant.Alpha,"alphachance 0: rolls never create Alpha");
        config.GrabberSpawnChance=1;config.HiveSpawnChance=1;config.Validate();
        check(config.GrabberSpawnChance+config.HiveSpawnChance+config.ScreamerSpawnChance+config.BloaterSpawnChance<=1.000001,"variant chances normalize");
        var leap=ZombieVariantRules.LeapMotion(-3,4);
        check(leap.X<0 && leap.Z>0 && leap.Y>0 && Math.Abs(Math.Sqrt(leap.X*leap.X+leap.Z*leap.Z)-.22)<.00001,"leap direction and bounded speed");
        check(ZombieVariantRules.LeapMotion(0,0).X==0,"zero-distance leap is finite");
        var f=new Fixture();
        f.Core.SetSpawnsPaused(true);
        check(f.Saved.Single().Value[0]==1 && f.Core.SpawnsPaused,"pause persists into world data immediately");
        check(!f.Core.AutomaticSpawnWindowOpen(),"pause closes automatic spawn window");
        foreach(var kind in Enum.GetValues<ZombieVariant>())
            check(!f.Core.Spawn(new Vec3d(20,65,20),0,variant:kind),"pause blocks central spawn "+kind);
        var screamer=f.Zombie("screamer");
        check(!f.Core.TrySpawnScreamerReinforcement(screamer),"pause blocks Screamer summons");
        check(!f.Core.TryReleaseBees(f.Zombie("hivezombie")),"pause blocks bees");
        var creative=f.Zombie("grabber"); Call(f.Core,"OnNewZombie",creative);
        check(creative.IsDormant && f.Callbacks.Count==1,"pause suppresses creative/external new zombie");
        f.Callbacks[0](0);
        check(f.Removed==1,"suppressed new entity is removed without pooling");
        var pool=(ZombiePopulation)f.Core.Population;
        pool.AddPending(new Vec3d(0,65,0),0,false);
        check(!pool.TryReactivateAtZone(new WatchZone(0,0,0),new Vec3d(20,65,20),0) && pool.DormantCount==1,
            "paused reactivation preserves dormant count");
        var existing=f.Zombie("zombie");Call(f.Core,"TrackZombie",existing);
        check(!existing.IsDormant && existing.Alive,"paused reload preserves existing zombies");
        f.Core.SetSpawnsPaused(false);
        check(!f.Core.SpawnsPaused && f.Saved.Single().Value[0]==0,"unpause updates saved state");
        // A concrete existing target triggers one saved scream, then exactly ten normals.
        // Legacy instant scream (no wind-up); the wind-up is tested in RunCounterplay.
        f.Core.Settings.ScreamerWindupSeconds=0;
        Set(screamer,"target",f.Target);
        Call(screamer,"TickVariant",.5f);
        check(screamer.Attributes.GetBool("lastwatch-scream-used") && screamer.Attributes.GetInt("lastwatch-scream-remaining")==10,"scream arms ten reinforcements once");
        f.Core.SetSpawnsPaused(true);
        var remaining=screamer.Attributes.GetDouble("lastwatch-scream-retry-seconds");
        Call(screamer,"TickVariant",.5f);
        check(screamer.Attributes.GetInt("lastwatch-scream-remaining")==10 && screamer.Attributes.GetDouble("lastwatch-scream-retry-seconds")==remaining,"pause freezes pending summon count and retry clock");
        f.Core.SetSpawnsPaused(false);
        for(int i=0;i<12;i++){f.Now+=500;Call(screamer,"TickVariant",.5f);}
        check(f.Spawned.OfType<Zombie>().Count()==10,"screamer emits ten zombies in bounded ticks");
        check(f.Spawned.OfType<Zombie>().All(z=>z.VariantKind==ZombieVariant.Normal),"reinforcements cannot chain special variants");
        for(int i=0;i<10;i++){f.Now+=500;Call(screamer,"TickVariant",.5f);}
        check(f.Spawned.Count==10 && screamer.Attributes.GetInt("lastwatch-scream-remaining")==0,"used Screamer never starts another wave");
        f.Core.Settings.MaxActiveZombies=f.Core.ActiveZombieCount;
        check(!f.Core.Spawn(new Vec3d(20,65,20),0,variant:ZombieVariant.Grabber),"special variants respect active cap");
        check(!f.Core.TrySpawnScreamerReinforcement(screamer),"reinforcements respect active cap");
        f.Core.Settings.MaxActiveZombies=250;
        var blockedScreamer=f.Zombie("screamer");
        blockedScreamer.Attributes.SetBool("lastwatch-scream-used",true);
        blockedScreamer.Attributes.SetInt("lastwatch-scream-remaining",10);
        blockedScreamer.Attributes.SetDouble("lastwatch-scream-retry-seconds",.5);
        Call(blockedScreamer,"TickVariant",.5f);
        check(blockedScreamer.Attributes.GetInt("lastwatch-scream-remaining")==0,"expired summon queue discards unplaceable remainder");
        // Work cap counts failed searches too.
        f.Blocked=true;f.Now+=2000;
        int before=f.BlockChecks;
        for(int i=0;i<12;i++)f.Core.TrySpawnScreamerReinforcement(screamer);
        int after=f.BlockChecks;
        f.Core.TrySpawnScreamerReinforcement(screamer);
        check(after>before && after==f.BlockChecks,"global special work budget stops repeated failed terrain searches");
        f.Blocked=false;f.Now+=2000;
        var hive=f.Zombie("hivezombie");Set(hive,"target",f.Target);
        Call(hive,"TickVariant",.5f);
        check(f.Spawned.Count(e=>e.Code?.Path=="zombiebees")==1,"hive releases one vanilla-based bee swarm");
        Call(hive,"TickVariant",.5f);
        check(f.Spawned.Count(e=>e.Code?.Path=="zombiebees")==1,"bee cooldown prevents per-tick emission");
        var bees=f.Spawned.Last();
        check(!f.Core.CanZombieTarget(bees),"zombies do not fight their own bees");
        var behavior=new TemporaryZombieSwarm(bees);
        bees.Attributes.SetDouble("lastwatch-swarm-age",19.5);
        behavior.OnGameTick(.5f);
        check(!bees.Alive,"bee swarm expires after twenty simulated seconds");
        var grabber=f.Zombie("grabber");Set(grabber,"target",f.Target);grabber.OnGround=true;
        Call(grabber,"TickVariant",.5f);
        check(grabber.Pos.Motion.Y>0 && grabber.Pos.Motion.X>0 && !grabber.OnGround,"grounded Grabber launches toward prey");
        check(grabber.Attributes.GetDouble("lastwatch-ability-cooldown")>=8,"leap stores cooldown");
        var bloater=f.Zombie("bloater");
        Call(bloater,"OnVariantKilled");Call(bloater,"OnVariantKilled");
        check(f.RotDropped==32,"bloater burst drops extra rot only once");
        check(f.Player.Damage==4 && f.Player.Attributes.GetDouble(SeventhNightSystem.RotPoisonKey)==10,"nearby survivor receives burst and temporary poison");
        for(int i=0;i<10;i++)Call(f.Core,"TickRotPoison",f.Player,1f);
        check(f.Player.Damage==9 && !f.Player.Attributes.HasAttribute(SeventhNightSystem.RotPoisonKey),"poison deals bounded damage and expires");
        Call(f.Core,"TickRotPoison",f.Player,1f);
        check(f.Player.Damage==9,"expired poison cannot tick again");
        check(!f.Player.WatchedAttributes.HasAttribute(SeventhNightSystem.InfectionKey),"rot poison is distinct from bite infection");
        f.Player.Pos.SetPos(20,65,0);
        Call(f.Zombie("bloater"),"OnVariantKilled");
        check(f.Player.Damage==9,"distant survivor is outside burst radius");
        f.Player.Pos.SetPos(1,65,0);f.Blocked=true;
        Call(f.Zombie("bloater"),"OnVariantKilled");
        check(f.Player.Damage==9,"solid obstruction blocks burst");
        f.Blocked=false;f.Player.Pos.Dimension=1;
        Call(f.Zombie("bloater"),"OnVariantKilled");
        check(f.Player.Damage==9,"burst cannot cross dimensions");
        f.Player.Pos.Dimension=0;
        int dropsBeforeExpiry=f.RotDropped;
        var expiry=f.Zombie("bloater");expiry.Die(EnumDespawnReason.Expire);
        check(f.RotDropped==dropsBeforeExpiry && !expiry.WatchedAttributes.GetBool("lastwatch-burst-used"),"natural expiry cannot burst or drop rot");
    }
    public static void RunRelease5(Action<bool,string> check)
    {
        var f=new Fixture(true);
        f.LowCeiling=true;
        check(f.Core.CanFitVariant(new Vec3d(20,65,20),0,.33),"ordinary zombie fits two-block space");
        // 2.2.2: every type shares the zombie model and its 1.85-block body,
        // so special types need exactly the headroom of an ordinary zombie.
        foreach(var kind in new[]{ZombieVariant.Grabber,ZombieVariant.Hive,ZombieVariant.Screamer,ZombieVariant.Bloater})
            check(ZombieVariantRules.Height(kind)==ZombieVariantRules.Height(ZombieVariant.Normal),"same spawn headroom as a normal zombie: "+kind);
        f.Core.Settings.CurePsychedelicEnabled=false;
        check(!f.Core.TryTakeCureDose(f.Player) && f.Player.Healing==0,"uninfected cure rejection cannot heal");
        f.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey,0);
        check(f.Core.TryTakeCureDose(f.Player) && f.Player.Healing==20,"accepted cure dose heals twenty HP");
        check(!f.Core.TryTakeCureDose(f.Player) && f.Player.Healing==20,"early repeated cure cannot heal");
        f.Day=f.Core.Settings.CureDoseIntervalDays;
        check(f.Core.TryTakeCureDose(f.Player) && f.Player.Healing==40,"next valid dose also heals twenty HP");
        f.Player.Alive=false;f.Day+=2;
        check(!f.Core.TryTakeCureDose(f.Player) && f.Player.Healing==40,"dead player cannot consume cure or heal");
    }
    // 2.0.10: cure start window and corpse rusty gears, through the real server code.
    public static void RunStability(Action<bool,string> check)
    {
        var f=new Fixture(true);
        f.Core.Settings.CurePsychedelicEnabled=false;
        f.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionKey,0);
        f.Player.WatchedAttributes.SetDouble(SeventhNightSystem.InfectionStartDayKey,0);
        f.Day=2.01;
        check(!f.Core.TryTakeCureDose(f.Player) && f.Player.Healing==0 &&
            f.Player.WatchedAttributes.GetInt(SeventhNightSystem.CureDosesKey)==0,"first dose after the 2-day window is refused and not consumed");
        f.Day=2.0;
        check(f.Core.TryTakeCureDose(f.Player) && f.Player.WatchedAttributes.GetInt(SeventhNightSystem.CureDosesKey)==1,"first dose at exactly 2 days is accepted");
        check(Math.Abs(f.Player.WatchedAttributes.GetDouble(SeventhNightSystem.CureFirstDoseDayKey)-2.0)<1e-9,"first dose day recorded");
        var w=f.Player.WatchedAttributes;
        check(Math.Abs(w.GetDouble(InfectionTrait.FatalDayKey)-8)<1e-9 && Math.Abs(w.GetDouble(InfectionTrait.NextDoseDayKey)-3)<1e-9 &&
            w.GetInt(InfectionTrait.DosesRequiredKey)==6,"server publishes treated deadlines for the Traits tab");
        bool allAccepted=true;
        for(int dose=2;dose<=f.Core.Settings.CureDosesRequired;dose++)
        {
            f.Day=2.0+(dose-1)*f.Core.Settings.CureDoseIntervalDays;
            allAccepted&=f.Player.Alive && f.Core.TryTakeCureDose(f.Player);
        }
        check(allAccepted && !f.Player.WatchedAttributes.HasAttribute(SeventhNightSystem.InfectionKey),"course started on day 2 completes on day 7 without dying");
        check(!f.Player.WatchedAttributes.HasAttribute(SeventhNightSystem.CureFirstDoseDayKey),"cure clears the first-dose record");
        check(!w.HasAttribute(InfectionTrait.FatalDayKey) && !w.HasAttribute(InfectionTrait.NextDoseDayKey) &&
            InfectionTrait.Describe(w,7,(k,a)=>k)==null,"cure removes the infection trait");

        var bitten=new Fixture(true);
        SilentServerPlayer.Messages.Clear();
        for(int bite=0;bite<bitten.Core.Settings.NormalHitsToInfect;bite++){bitten.Now+=1000;bitten.Core.Hit(bitten.Player,false);}
        check(bitten.Player.WatchedAttributes.HasAttribute(SeventhNightSystem.InfectionKey),"four regular bites infect");
        check(SilentServerPlayer.Messages.Count==1 && SilentServerPlayer.Messages[0].Contains("acquired the trait: Zombie infection"),
            "infection sends exactly one chat message (the trait notice), no per-bite counters");
        bitten.Now+=1000;bitten.Core.Hit(bitten.Player,false);
        check(SilentServerPlayer.Messages.Count==1,"bites after infection stay silent");

        var corpse=f.Zombie("zombie");
        typeof(Zombie).GetMethod("PoofIntoDustAndDropLoot",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(corpse,null);
        check(f.Drops.Contains(("game:gear-rusty",f.Core.Settings.CorpseRustyGears)),"corpse drops rusty gears");
        check(!f.Drops.Any(d=>d.Code!=null && d.Code.Contains("hide")),"corpse no longer drops hide");
        check(f.Drops.Contains(("game:rot",3)) && f.Drops.Contains(("game:bone",2)),"other corpse loot unchanged");
    }
    // 2.1: offline infection clock, Screamer wind-up, Bloater reinforcement strip.
    public static void RunCounterplay(Action<bool,string> check)
    {
        var w0=SeventhNightSystem.InfectionStartDayKey;
        // --- Offline infection grace: untreated
        var f=new Fixture(true);
        var pw=f.Player.WatchedAttributes;
        pw.SetDouble(SeventhNightSystem.InfectionKey,0);pw.SetDouble(w0,1);
        f.Player.Attributes.SetDouble(SeventhNightSystem.InfectionLastSeenDayKey,1.5);
        f.Day=4.5;
        check(f.Core.ResumeInfectionClock(f.Player),"login after 3 offline days shifts the infection clock");
        check(Math.Abs(pw.GetDouble(w0)-4)<1e-9 && Math.Abs(f.Player.Attributes.GetDouble(SeventhNightSystem.InfectionLastSeenDayKey)-4.5)<1e-9,
            "untreated: infection day shifted by offline time; last-seen updated");
        check(Math.Abs(pw.GetDouble(InfectionTrait.FatalDayKey)-11)<1e-9 && Math.Abs(pw.GetDouble(InfectionTrait.CureStartByDayKey)-6)<1e-9,
            "Traits deadlines republished immediately after the shift");
        f.Day=9;
        check(!f.Core.ResumeInfectionClock(f.Player) && Math.Abs(pw.GetDouble(w0)-4)<1e-9,"shift applies once per session");
        // --- treated
        f=new Fixture(true); pw=f.Player.WatchedAttributes;
        pw.SetDouble(SeventhNightSystem.InfectionKey,0);pw.SetDouble(w0,0);pw.SetInt(SeventhNightSystem.CureDosesKey,2);
        pw.SetDouble(SeventhNightSystem.CureFirstDoseDayKey,.5);pw.SetDouble(SeventhNightSystem.CureLastDoseDayKey,1.5);
        f.Player.Attributes.SetDouble(SeventhNightSystem.InfectionLastSeenDayKey,2);
        f.Day=5;
        check(f.Core.ResumeInfectionClock(f.Player) && Math.Abs(pw.GetDouble(w0)-3)<1e-9 &&
            Math.Abs(pw.GetDouble(SeventhNightSystem.CureFirstDoseDayKey)-3.5)<1e-9 &&
            Math.Abs(pw.GetDouble(SeventhNightSystem.CureLastDoseDayKey)-4.5)<1e-9,"treated: infection, first and last dose days all shift");
        check(Math.Abs(pw.GetDouble(InfectionTrait.NextDoseDayKey)-5.5)<1e-9 && Math.Abs(pw.GetDouble(InfectionTrait.FatalDayKey)-10)<1e-9,
            "treated deadlines republished (next dose, fatal)");
        // --- disabled
        f=new Fixture(true); pw=f.Player.WatchedAttributes; f.Core.Settings.InfectionPauseWhileOffline=false;
        pw.SetDouble(SeventhNightSystem.InfectionKey,0);pw.SetDouble(w0,1);
        f.Player.Attributes.SetDouble(SeventhNightSystem.InfectionLastSeenDayKey,1.5);f.Day=4.5;
        check(!f.Core.ResumeInfectionClock(f.Player) && Math.Abs(pw.GetDouble(w0)-1)<1e-9 &&
            Math.Abs(f.Player.Attributes.GetDouble(SeventhNightSystem.InfectionLastSeenDayKey)-4.5)<1e-9,"disabled toggle: no shift, last-seen still recorded");
        // --- not infected: stale record removed
        f=new Fixture(true);
        f.Player.Attributes.SetDouble(SeventhNightSystem.InfectionLastSeenDayKey,1);
        check(!f.Core.ResumeInfectionClock(f.Player) && !f.Player.Attributes.HasAttribute(SeventhNightSystem.InfectionLastSeenDayKey),
            "healthy player: no shift, stale last-seen cleared");
        // --- infection records last-seen; cure clears it
        f=new Fixture(true); f.Day=2; f.Core.Settings.CurePsychedelicEnabled=false;
        for(int bite=0;bite<f.Core.Settings.NormalHitsToInfect;bite++){f.Now+=1000;f.Core.Hit(f.Player,false);}
        check(Math.Abs(f.Player.Attributes.GetDouble(SeventhNightSystem.InfectionLastSeenDayKey)-2)<1e-9,"new infection records last-seen");
        f.Core.Settings.CureDosesRequired=1;
        check(f.Core.TryTakeCureDose(f.Player) && !f.Player.Attributes.HasAttribute(SeventhNightSystem.InfectionLastSeenDayKey),
            "cure clears last-seen");

        // --- Screamer wind-up
        f=new Fixture();
        var screamer=f.Zombie("screamer");Set(screamer,"target",f.Target);
        check((bool)Call(screamer,"TickVariant",.5f) && screamer.Attributes.GetBool("lastwatch-scream-used") &&
            Math.Abs(screamer.Attributes.GetDouble(Zombie.ScreamWindupKey)-2)<1e-9 && screamer.Attributes.GetInt("lastwatch-scream-remaining")==0,
            "first sight starts a 2 s wind-up instead of arming summons");
        for(int i=0;i<3;i++){f.Now+=500;Call(screamer,"TickVariant",.5f);}
        check(screamer.Attributes.GetInt("lastwatch-scream-remaining")==0 && screamer.Attributes.GetDouble(Zombie.ScreamWindupKey)>0,
            "summons stay unarmed during the wind-up");
        f.Core.SetSpawnsPaused(true);
        double frozen=screamer.Attributes.GetDouble(Zombie.ScreamWindupKey);
        Call(screamer,"TickVariant",.5f);
        check(screamer.Attributes.GetDouble(Zombie.ScreamWindupKey)==frozen,"pause freezes the wind-up");
        f.Core.SetSpawnsPaused(false);
        f.Now+=500;Call(screamer,"TickVariant",.5f);
        check(screamer.Attributes.GetInt("lastwatch-scream-remaining")==10 && !screamer.Attributes.HasAttribute(Zombie.ScreamWindupKey),
            "surviving the wind-up arms ten summons");
        var interrupted=f.Zombie("screamer");Set(interrupted,"target",f.Target);
        Call(interrupted,"TickVariant",.5f);
        int spawnedBefore=f.Spawned.Count;
        interrupted.Alive=false;Call(interrupted,"OnVariantKilled");
        check(!interrupted.Attributes.HasAttribute(Zombie.ScreamWindupKey) && interrupted.Attributes.GetInt("lastwatch-scream-remaining")==0 &&
            f.Spawned.Count==spawnedBefore,"killing a Screamer mid wind-up arms zero summons");

        // --- Bloater reinforcement stripping
        f=new Fixture();
        var store=new FakeReinforcement();
        f.Core.Reinforcement=store;
        store.Put(1,64,0,50,"test",7);      // reduced to 20, owner + group kept
        store.Put(0,64,1,10,"test",0);      // cleared, block kept
        store.Put(-1,64,0,50,"ghost",0,true); // owner never seen, padlocked: worn in place, lock kept
        store.Put(0,64,-1,50,"test",0);     // claimed
        f.Claimed.Add((0,64,-1));
        store.Put(5,64,0,50,"test",0);      // outside radius 3
        var bloater=f.Zombie("bloater");bloater.Pos.SetPos(.5,65,.5);
        int stripped=(int)Call(bloater,"StripReinforcementAround");
        check(stripped==3,"bloater strips reinforcement on three eligible blocks");
        check(store.Strength(1,64,0)==20 && store.Owner(1,64,0)=="test" && store.Group(1,64,0)==7,"remaining strength keeps original owner and group");
        check(store.Strength(0,64,1)==0 && f.BrokenBlocks==0,"strength reaching zero clears reinforcement but never breaks the block");
        check(store.Strength(-1,64,0)==20 && store.Owner(-1,64,0)=="ghost" && store.Locked(-1,64,0),"unknown owner and padlock are preserved in place");
        check(store.Strength(0,64,-1)==50,"claimed blocks are protected");
        check(store.Strength(5,64,0)==50,"blocks outside the radius are untouched");
        store.Put(1,64,0,50,"test",7);
        f.Core.Settings.ProtectReinforcedBlocks=true;
        check((int)Call(bloater,"StripReinforcementAround")==0 && store.Strength(1,64,0)==50,"ProtectReinforcedBlocks stops stripping");
        f.Core.Settings.ProtectReinforcedBlocks=false;f.Core.Settings.BlockBreakingEnabled=false;
        check((int)Call(bloater,"StripReinforcementAround")==0 && store.Strength(1,64,0)==50,"BlockBreakingEnabled=false stops stripping");
        f.Core.Settings.BlockBreakingEnabled=true;f.Core.Settings.BloaterReinforcementDamage=0;
        check((int)Call(bloater,"StripReinforcementAround")==0,"zero damage disables stripping");
        f.Core.Settings.BloaterReinforcementDamage=30;
        var expired=f.Zombie("bloater");expired.Pos.SetPos(.5,65,.5);expired.Die(EnumDespawnReason.Expire);
        check(store.Strength(1,64,0)==50,"natural expiry never strips reinforcement");
        var killed=f.Zombie("bloater");killed.Pos.SetPos(.5,65,.5);killed.Alive=false;Call(killed,"OnVariantKilled");
        check(store.Strength(1,64,0)==20,"a real Bloater death strips reinforcement");
    }
    // 2.2: Bitter Poultice, temporal storm wakes and variant scaling through the real server code.
    public static void RunWeather(Action<bool,string> check)
    {
        var keyDay=SeventhNightSystem.InfectionStartDayKey;
        // --- Bitter Poultice
        var f=new Fixture(true); var w=f.Player.WatchedAttributes; f.Day=.5;
        check(!f.Core.TryUseStabilizer(f.Player) && !w.HasAttribute("intoxication"),"not infected: refused, nothing applied");
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);
        check(f.Core.TryUseStabilizer(f.Player),"untreated infection: stabilizer accepted (consumed)");
        check(Math.Abs(w.GetDouble(keyDay)-1.5)<1e-9 && Math.Abs(w.GetDouble(InfectionTrait.FatalDayKey)-8.5)<1e-9 &&
            Math.Abs(w.GetDouble(InfectionTrait.CureStartByDayKey)-3.5)<1e-9,"deadlines extended by 1.5 days and republished");
        var attrs=f.Player.Attributes;
        check(Math.Abs(w.GetFloat("intoxication")-.9f)<1e-6 && attrs.GetInt(SeventhNightSystem.StabilizerUsesKey)==1 &&
            Math.Abs(attrs.GetDouble(SeventhNightSystem.StabilizerLastDayKey)-.5)<1e-9,
            "vanilla intoxication applied; first stabilizer use and its time recorded");
        // 2.2.2: up to 3 uses per infection, at least 24 in-game hours apart.
        check(!f.Core.TryUseStabilizer(f.Player) && Math.Abs(w.GetDouble(keyDay)-1.5)<1e-9 && Math.Abs(w.GetFloat("intoxication")-.9f)<1e-6 &&
            attrs.GetInt(SeventhNightSystem.StabilizerUsesKey)==1,"second stabilizer straight away refused (24 h apart)");
        f.Day=1.49;
        check(!f.Core.TryUseStabilizer(f.Player) && Math.Abs(w.GetDouble(keyDay)-1.5)<1e-9,"second stabilizer 23.8 h later still refused");
        f.Day=1.5;
        check(f.Core.TryUseStabilizer(f.Player) && Math.Abs(w.GetDouble(keyDay)-3)<1e-9 && attrs.GetInt(SeventhNightSystem.StabilizerUsesKey)==2,
            "second stabilizer 24 h later accepted: another 1.5 days");
        f.Day=2.5;
        check(f.Core.TryUseStabilizer(f.Player) && Math.Abs(w.GetDouble(keyDay)-4.5)<1e-9 && attrs.GetInt(SeventhNightSystem.StabilizerUsesKey)==3 &&
            Math.Abs(w.GetDouble(InfectionTrait.FatalDayKey)-11.5)<1e-9,"third stabilizer accepted: death delayed 4.5 days in all and republished");
        f.Day=4;
        check(!f.Core.TryUseStabilizer(f.Player) && Math.Abs(w.GetDouble(keyDay)-4.5)<1e-9 && attrs.GetInt(SeventhNightSystem.StabilizerUsesKey)==3,
            "fourth stabilizer refused (3 per infection)");
        f.Core.Settings.CurePsychedelicEnabled=false;f.Core.Settings.CureDosesRequired=1;
        check(f.Core.TryTakeCureDose(f.Player) && !attrs.HasAttribute(SeventhNightSystem.StabilizerUsesKey) &&
            !attrs.HasAttribute(SeventhNightSystem.StabilizerLastDayKey) && !attrs.HasAttribute(SeventhNightSystem.StabilizerUsedKey),
            "cure clears the stabilizer count and time");
        // A pre-2.2.2 save's one-use flag counts as one use with no recorded time.
        f=new Fixture(true); w=f.Player.WatchedAttributes; attrs=f.Player.Attributes; f.Day=1;
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);attrs.SetBool(SeventhNightSystem.StabilizerUsedKey,true);
        check(SeventhNightSystem.StabilizerUses(f.Player)==1,"old one-use flag counts as one use");
        check(f.Core.TryUseStabilizer(f.Player) && attrs.GetInt(SeventhNightSystem.StabilizerUsesKey)==2 &&
            !attrs.HasAttribute(SeventhNightSystem.StabilizerUsedKey),"old save: next stabilizer allowed, counted as the second, old flag dropped");
        // Settings: fewer uses, no waiting.
        f=new Fixture(true); w=f.Player.WatchedAttributes; f.Day=1; f.Core.Settings.StabilizerMaxUses=1;
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);
        check(f.Core.TryUseStabilizer(f.Player),"StabilizerMaxUses=1: first use accepted");
        f.Day=3;
        check(!f.Core.TryUseStabilizer(f.Player),"StabilizerMaxUses=1: second use refused");
        f=new Fixture(true); w=f.Player.WatchedAttributes; f.Day=1; f.Core.Settings.StabilizerMinIntervalHours=0;
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);
        check(f.Core.TryUseStabilizer(f.Player) && f.Core.TryUseStabilizer(f.Player),"StabilizerMinIntervalHours=0: back-to-back uses allowed");
        var rc=new Config{StabilizerMinIntervalHours=24};
        check(Rules.StabilizerWaitDays(0,null,5,rc)==0 && Rules.StabilizerWaitDays(1,null,5,rc)==0 &&
            Math.Abs(Rules.StabilizerWaitDays(1,4.5,5,rc)-.5)<1e-9 && Rules.StabilizerWaitDays(2,3,5,rc)==0,"stabilizer wait-time rule");
        f=new Fixture(true); w=f.Player.WatchedAttributes; f.Day=1;
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);w.SetFloat("intoxication",.5f);
        check(f.Core.TryUseStabilizer(f.Player) && Math.Abs(w.GetFloat("intoxication")-1f)<1e-6,"intoxication clamped to 1.0");
        f=new Fixture(true); w=f.Player.WatchedAttributes; f.Day=1;
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);w.SetInt(SeventhNightSystem.CureDosesKey,1);
        w.SetDouble(SeventhNightSystem.CureLastDoseDayKey,.5);w.SetDouble(SeventhNightSystem.CureFirstDoseDayKey,.5);
        check(!f.Core.TryUseStabilizer(f.Player) && Math.Abs(w.GetDouble(keyDay))<1e-9 && !w.HasAttribute("intoxication"),
            "treatment already begun: refused");
        f=new Fixture(true); w=f.Player.WatchedAttributes; f.Day=7.5;
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);
        check(!f.Core.TryUseStabilizer(f.Player) && f.Player.Damage>=1000 && !f.Player.Attributes.HasAttribute(SeventhNightSystem.StabilizerUsesKey),
            "past the fatal deadline: the player turns, poultice not consumed");
        f=new Fixture(true); w=f.Player.WatchedAttributes; f.Day=.5;
        w.SetDouble(SeventhNightSystem.InfectionKey,0);w.SetDouble(keyDay,0);
        f.Core.TryUseStabilizer(f.Player);
        Call(f.Core,"OnRespawn",f.Player.Player);
        check(!f.Player.Attributes.HasAttribute(SeventhNightSystem.StabilizerUsesKey) && !f.Player.Attributes.HasAttribute(SeventhNightSystem.StabilizerLastDayKey) &&
            !w.HasAttribute(SeventhNightSystem.InfectionKey),"death/respawn clears the stabilizer count and time with the infection");

        // --- Temporal storm: detection and daytime dormant wakes
        f=new Fixture(); var env=new FakeEnvironment(); f.Core.Environment=env;
        var director=new LastWatchZones();
        typeof(LastWatchZones).GetField("core",Hidden)!.SetValue(director,f.Core);
        typeof(SeventhNightSystem).GetProperty("WorldDirector")!.SetValue(f.Core,director);
        f.Core.Settings.DormantWakeBeforeAmbient=true;
        check(f.Core.EffectiveDetectionRange(false,0,65,0)==32,"calm weather: base detection");
        env.Rain=.5; check(f.Core.EffectiveDetectionRange(false,0,65,0)==24,"rain at the zombie shortens detection");
        env.Rain=0; env.Storm=true; f.Core.RefreshTemporalStorm();
        check(f.Core.TemporalStormActive && f.Core.EffectiveDetectionRange(false,0,65,0)==48,"temporal storm extends detection (cached each tick)");
        f.Day=.5; // noon
        check(!f.Core.AutomaticSpawnWindowOpen() && f.Core.DormantWakeWindowOpen(),"storm opens the dormant window at noon");
        var pool=(ZombiePopulation)f.Core.Population;
        pool.AddPending(new Vec3d(20,65,20),0,false);pool.AddPending(new Vec3d(20,65,20),0,false);
        var zone=new WatchZone(0,0,0);
        check(pool.TryReactivateAtZone(zone,new Vec3d(20.5,65,20.5),0) && pool.DormantCount==1,"dormant zombie wakes at noon during a storm");
        f.Core.SetSpawnsPaused(true);
        check(!f.Core.DormantWakeWindowOpen() && !pool.TryReactivateAtZone(zone,new Vec3d(22.5,65,22.5),0) && pool.DormantCount==1,"pause still blocks storm wakes");
        f.Core.SetSpawnsPaused(false);
        f.Core.Settings.MaxActiveZombies=1;
        check(!pool.TryReactivateAtZone(zone,new Vec3d(22.5,65,22.5),0) && pool.DormantCount==1,"active cap still blocks storm wakes");
        f.Core.Settings.MaxActiveZombies=250;
        f.Core.Settings.TemporalStormWakesDormantAnytime=false;
        check(!f.Core.DormantWakeWindowOpen() && !pool.TryReactivateAtZone(zone,new Vec3d(22.5,65,22.5),0),"toggle off: no daytime storm wakes");
        f.Core.Settings.TemporalStormWakesDormantAnytime=true;
        env.Storm=false; f.Core.RefreshTemporalStorm();
        check(!f.Core.DormantWakeWindowOpen(),"storm over: daytime window closed again");

        // --- Temporal instability through Spawn (seeded RNG, 400 spawns each)
        int Grabbers(double stability)
        {
            var g=new Fixture(); var e=new FakeEnvironment{Stability=(x,y,z)=>stability}; g.Core.Environment=e;
            g.Core.Settings.GrabberSpawnChance=.3;g.Core.Settings.HiveSpawnChance=0;g.Core.Settings.ScreamerSpawnChance=0;g.Core.Settings.BloaterSpawnChance=0;
            g.Core.Settings.MaxActiveZombies=0;
            for(int i=0;i<400;i++) g.Core.Spawn(new Vec3d(20.5,65,20.5),0);
            return g.Spawned.OfType<Zombie>().Count(z=>z.VariantKind==ZombieVariant.Grabber);
        }
        int stableGrabbers=Grabbers(1.0), unstableGrabbers=Grabbers(0.8); // 0.8 = vanilla surface floor
        check(stableGrabbers is > 80 and < 160 && unstableGrabbers is > 260 and < 340,
            $"unstable ground raises special variants ×2.5 in Spawn (stable {stableGrabbers}/400, unstable {unstableGrabbers}/400)");
        var dim=new Fixture(); dim.Core.Environment=new FakeEnvironment{Stability=(x,y,z)=>0};
        check(dim.Core.SpawnVariantMultiplier(new Vec3d(0,65,0),1)==1 && dim.Core.SpawnVariantMultiplier(new Vec3d(0,65,0),0)==2.5,
            "variant scaling samples dimension 0 only");
    }
    sealed class SilentServerPlayer:Vintagestory.Server.ServerPlayer,IServerPlayer
    {
        public SilentServerPlayer():base(null,null){}
        public static readonly List<string> Messages=new();
        public new void SendMessage(int groupId,string message,EnumChatType chatType,string data=null){Messages.Add(message);}
    }
    sealed class TestPlayer:EntityPlayer
    {public float Damage,Healing; public override bool ReceiveDamage(DamageSource source,float damage){if(source.Type==EnumDamageType.Heal)Healing+=damage;else Damage+=damage;return true;}}
    sealed class TestBees:EntityAgent
    {public override void Die(EnumDespawnReason reason=EnumDespawnReason.Death,DamageSource source=null){Alive=false;}}
    sealed class Traverser:WaypointsTraverser
    {public Traverser(EntityAgent e):base(e){} public override void Stop(){Active=false;}}
    sealed class Fixture
    {
        public SeventhNightSystem Core;
        public ICoreServerAPI Api;
        public IServerWorldAccessor World;
        public long Now;
        public int Removed,BlockChecks,RotDropped,Terrain;
        public bool Blocked,LowCeiling;
        public double Day;
        public Dictionary<string,byte[]> Saved=new();
        public List<Action<float>> Callbacks=new();
        public List<Entity> Spawned=new();
        public List<(string Code,int Size)> Drops=new();
        public HashSet<(int,int,int)> Claimed=new();
        public int BrokenBlocks;
        public TestPlayer Player=new(){Alive=true};
        public Dictionary<int,Item> Items=new();
        public bool NoSurvivorGear, NoCalendar; public bool SpawnFails;
        public (int X,int Y)? Beam;
        public bool OpenDoor; // the block at Beam is an open door, against the side of its cell
        public float SnowTop; // a snow layer this high lies on the ground
        public bool Doorway; // a wall across x = 1 with an open, one block wide doorway at z = 0
        public bool StonePath; // the ground's top layer is 15/16 high
        public System.Collections.IDictionary Loaded;
        public EntityAgent Target=new(){Alive=true};
        long nextId=1000;
        public Fixture(bool cure=false)
        {
            var air=new Block{BlockId=0,CollisionBoxes=Array.Empty<Cuboidf>()};
            var ground=new Block{BlockId=1,CollisionBoxes=new[]{new Cuboidf(0,0,0,1,1,1)}};
            ground.SideSolid[BlockFacing.UP.Index]=true;
            var stonePath=new Block{BlockId=2,Code=new AssetLocation("game:stonepath-free"),CollisionBoxes=new[]{new Cuboidf(0,0,0,1,.9375f,1)}};
            var chunk=Fake.Make<IWorldChunk>((m,a)=>null);
            var blocks=Fake.Make<IBlockAccessor>((m,a)=>{
                if(m.Name=="GetBlock") {BlockChecks++; if(Doorway && a.Length==1 && ((BlockPos)a[0]).X==1 && ((BlockPos)a[0]).Y>64)return ((BlockPos)a[0]).Z==0?air:ground; if(OpenDoor && a.Length==1 && Beam==(((BlockPos)a[0]).X,((BlockPos)a[0]).Y))return new Block{BlockId=4,Code=new AssetLocation("game:door-open"),CollisionBoxes=new[]{new Cuboidf(0,0,0,1,1,.125f)}}; if(SnowTop>0 && a.Length==1 && ((BlockPos)a[0]).Y==65)return new Block{BlockId=3,Code=new AssetLocation("game:snowlayer-4"),BlockMaterial=EnumBlockMaterial.Snow,CollisionBoxes=new[]{new Cuboidf(0,0,0,1,SnowTop,1)}}; if(StonePath && a.Length==1 && ((BlockPos)a[0]).Y==64)return stonePath; return a.Length>1 && a[1] is int layer && layer==BlockLayersAccess.Fluid?air:Blocked || ((BlockPos)a[0]).Y<=64 || (LowCeiling && ((BlockPos)a[0]).Y>=67) || (Beam is var (bx,by) && ((BlockPos)a[0]).X==bx && ((BlockPos)a[0]).Y==by)?ground:air;}
                if(m.Name=="BreakBlock"){BrokenBlocks++;return null;}
                if(m.Name=="GetTerrainMapheightAt")return Terrain;
                return m.Name=="GetChunkAtBlockPos"?chunk:null;
            });
            var claims=Fake.Make<ILandClaimAPI>((m,a)=>m.Name!="Get"?null:
                a[0] is BlockPos cp && Claimed.Contains((cp.X,cp.Y,cp.Z))?new[]{new LandClaim()}:Array.Empty<LandClaim>());
            var save=Fake.Make<ISaveGame>((m,a)=>{
                if(m.Name=="StoreData"){Saved[(string)a[0]]=(byte[])a[1];return null;}
                if(m.Name=="GetData")return Saved.TryGetValue((string)a[0],out var bytes)?bytes:null;return null;
            });
            var manager=Fake.Make<IWorldManagerAPI>((m,a)=>m.Name=="get_SaveGame"?save:null);
            var events=Fake.Make<IServerEventAPI>((m,a)=>{
                if(m.Name=="RegisterCallback")Callbacks.Add((Action<float>)a[0]);return null;
            });
            var random=new Random(42);
            var loaded=Loaded=(System.Collections.IDictionary)Activator.CreateInstance(typeof(IServerWorldAccessor).GetProperty("LoadedEntities")!.PropertyType)!;
            IPlayer player=MakePlayer(Player,cure);
            var calendar=Fake.Make<IGameCalendar>((m,a)=>m.Name=="get_TotalDays"?Day:null);
            var registry=Fake.Make<IClassRegistryAPI>((m,a)=>{
                if(m.Name!="CreateEntity")return null;
                var props=(EntityProperties)a[0];
                if(props.Code.Path=="survivorzombie"){var s=Survivor(!NoSurvivorGear);s.Code=props.Code;typeof(Entity).GetProperty("Properties")!.SetValue(s,props);return s;}
                Entity e=props.Code.Path=="zombiebees"?new TestBees{Alive=true}:Zombie(props.Code.Path);
                e.World=World;e.Api=Api;e.Code=props.Code;e.EntityId=nextId++;
                typeof(Entity).GetProperty("Properties")!.SetValue(e,props);return e;
            });
            World=Fake.Make<IServerWorldAccessor>((m,a)=>{
                if(m.Name=="SpawnEntity"){Spawned.Add((Entity)a[0]);if(a[0] is SurvivorZombie sz)Loaded[sz.EntityId]=sz;if(SpawnFails)throw new InvalidOperationException("another mod");return null;}
                if(m.Name=="DespawnEntity"){Removed++;return null;}
                if(m.Name=="SpawnItemEntity"){var stack=(ItemStack)a[0];RotDropped+=stack.StackSize;Drops.Add((stack.Collectible?.Code?.ToString(),stack.StackSize));return null;}
                return m.Name switch {
                    "get_ElapsedMilliseconds"=>Now,"get_BlockAccessor"=>blocks,"get_Claims"=>claims,
                    "get_Calendar"=>NoCalendar?null:calendar,"get_Rand"=>random,"get_ClassRegistry"=>registry,"get_AllOnlinePlayers"=>new[]{player},
                    "PlayerByUid"=>(a[0] as string)=="test"?player:null,"get_LoadedEntities"=>loaded,"GetEntitiesAround"=>Array.Empty<Entity>(),
                    "GetItem"=>a[0] is int id?(Items.TryGetValue(id,out var known)?known:null):new Item{Code=(AssetLocation)a[0]},
                    "GetEntityType"=>new EntityProperties{Code=(AssetLocation)a[0]},_=>null};
            });
            var logger=Fake.Make<ILogger>((m,a)=>null);
            Api=Fake.Make<ICoreServerAPI>((m,a)=>m.Name switch {
                "get_World"=>World,"get_WorldManager"=>manager,"get_Event"=>events,"get_Side"=>EnumAppSide.Server,
                "get_Logger"=>logger,"get_ClassRegistry"=>registry,_=>null});
            Core=new SeventhNightSystem{Server=Api};typeof(SeventhNightSystem).GetProperty("Population")!.SetValue(Core,new ZombiePopulation(Core));
            Player.World=World;Player.WatchedAttributes.SetString("playerUID","test");Player.Pos.SetPos(1,65,0);
            Target.World=World;Kind(Target,"testnpc");Target.Pos.SetPos(5,65,0);
        }
        public SurvivorZombie Survivor(bool withGear=false)
        {
            var z=new SurvivorZombie{World=World,Api=Api,Alive=true,EntityId=nextId++,AnimManager=new NoAnimationManager()};Kind(z,"survivorzombie");z.Pos.SetPos(0,65,0);
            typeof(Zombie).GetField("system",Hidden)!.SetValue(z,Core);
            if(withGear)
            {
                // The real behaviour, minus the client/shape side the fake server lacks.
                var gear=new EntityBehaviorSurvivorInventory(z);
                ((InventoryBase)gear.Inventory).LateInitialize("survivorinv-"+z.EntityId,Api);
                typeof(SurvivorZombie).GetField("gear",Hidden)!.SetValue(z,gear);
            }
            typeof(Zombie).GetField("path",Hidden)!.SetValue(z,RuntimeHelpers.GetUninitializedObject(typeof(Traverser)));return z;
        }
        public Zombie Zombie(string code)
        {
            Zombie z=code=="horde"?new HordeZombie():code=="turnedplayer"?new TurnedZombie():new Zombie();
            z.World=World;z.Api=Api;z.Alive=true;z.EntityId=nextId++;Kind(z,code);z.Pos.SetPos(0,65,0);
            typeof(Zombie).GetField("system",Hidden)!.SetValue(z,Core);
            typeof(Zombie).GetField("path",Hidden)!.SetValue(z,RuntimeHelpers.GetUninitializedObject(typeof(Traverser)));return z;
        }
        static IPlayer MakePlayer(EntityPlayer entity,bool silent=false)
        {
            var assembly=typeof(Vintagestory.Server.ServerPlayer).Assembly;
            object Blank(Type t)=>RuntimeHelpers.GetUninitializedObject(t);
            void Field(object o,string name,object value)
            {
                for(var type=o.GetType();type!=null;type=type.BaseType)
                {var field=type.GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly);if(field!=null){field.SetValue(o,value);return;}}
                throw new Exception("Missing fixture field: "+name);
            }
            var player=(IServerPlayer)Blank(silent?typeof(SilentServerPlayer):typeof(Vintagestory.Server.ServerPlayer));
            var wd=Blank(assembly.GetType("Vintagestory.Server.ServerWorldPlayerData")!);
            var sd=Blank(assembly.GetType("Vintagestory.Server.ServerPlayerData")!);
            Field(wd,"GameMode",EnumGameMode.Survival);Field(wd,"connected",true);Field(wd,"Entityplayer",entity);
            Field(wd,"PlayerUID","test");Field(sd,"PlayerUID","test");Field(player,"worlddata",wd);Field(player,"serverdata",sd);
            return player;
        }
    }
}
