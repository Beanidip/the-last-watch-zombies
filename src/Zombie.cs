using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.Essentials;
using Vintagestory.API.Config;

namespace SeventhNightZombies;

public partial class Zombie : EntityAgent
{
    // Three inexpensive choices: chase prey, follow an Alpha, or idle in the last direction.
    // Navigation uses Vintage Story's WaypointsTraverser; no custom player motion.
    protected SeventhNightSystem system;
    WaypointsTraverser path;
    Entity target;
    // What this zombie is hunting right now (null when it has no prey).
    internal Entity Prey => target;
    long nextNpcScanMs;
    Zombie alphaLeader;
    Vec3d idleDirection;
    Vec3d lastKnownPreyPosition;
    long lostPreyUntilMs, nextLostPreyRouteMs, nextPresenceCheckMs;
    bool nearbySurvivalPlayer;
    Vec3d lastProgressPosition;
    Vec3d lastChaseRouteDestination;
    long nextDirectSteerMs;
    bool directPursuitActive;
    long nextPreyScanMs, nextRouteMs, nextIdleRouteMs, nextFollowScanMs;
    float attack, moan, doorCooldown, hurtSoundCooldown;
    double stationarySeconds, progressSampleSeconds, breakTimer;
    double idleDespawnSeconds;
    // Timed, per-zombie NPC/trader attention budget. Tracking a PLAYER pauses it;
    // losing that player is the sole event that grants a fresh two minutes.
    const string NpcInterestStartedKey = "seventhnight-npc-interest-started";
    const string NpcInterestUsedKey = "seventhnight-npc-interest-used";
    const string NpcInterestExpiredKey = "seventhnight-npc-interest-expired";
    double npcInterestUsedSeconds;
    float npcInterestSaveSeconds;
    bool npcInterestStarted, npcInterestExpired;
    bool blockedRoute, walkingAnimation;
    bool routePending, roamPaused;
    long routeEpoch, pendingRouteSince, roamPhaseUntil;
    // Navigation callbacks belong to one request. A target/mode transition
    // cancels the traverser and invalidates that request's callbacks.
    void StopNavigation()
    {
        routeEpoch++;
        routePending = false;
        directPursuitActive = false;
        lastChaseRouteDestination = null;
        path?.Stop();
    }
    bool RequestRoute(Vec3d destination, float speed, float distance, bool siege, int depth)
    {
        long now = World.ElapsedMilliseconds;
        if (routePending && now - pendingRouteSince > 5000) StopNavigation();
        if (routePending) return false;
        // The engine's shared path queue runs searches on the MAIN thread when
        // more than one is waiting at its 20 ms check ("ai-pathfinding-overflow"),
        // so never add to a queue that is already backed up.
        if (system.PathQueueDepth() >= C.AiMaxQueuedPathSearches)
        { system.Profiler.Count("ai.routes.queueFull"); return false; }
        if (!system.AiBudget.TakeRoute(now, C.AiRouteRequestsPerSecond))
        { system.Profiler.Count("ai.routes.deferred"); return false; }
        long request = ++routeEpoch;
        routePending = true; pendingRouteSince = now;
        path.OnFoundPath = () => { if (routeEpoch == request) { routePending = false; blockedRoute = false; } };
        Action failed = () =>
        {
            if (routeEpoch != request) return;
            routePending = false;
            if (siege) blockedRoute = true;
        };
        Action arrived = () => { if (routeEpoch == request) routePending = false; };
        Action noPath = () =>
        {
            if (routeEpoch != request) return;
            failed();
            // The vanilla traverser supplies speed-scaled world-space movement,
            // turning, collision and stuck detection without another path search.
            if (siege) path.WalkTowards(destination, speed, distance, arrived, failed);
        };
        bool accepted = path.NavigateTo_Async(destination, speed, distance,
            arrived, failed, noPath, depth);
        if (!accepted && routeEpoch == request) routePending = false;
        system.Profiler.Count("ai.routes.requested");
        return accepted;
    }
    long RetryAt(long now) => now + 200 + World.Rand.Next(250);

    public const string CorpseAgeKey = "seventhnight-corpse-age";
    public const string LootDroppedKey = "seventhnight-loot-dropped";
    public bool IsDormant { get; set; }
    public bool IsAlpha => Properties?.Code?.Path == "alphazombie";
    // Slots this creature uses toward MaxActiveZombies, and stored zombies it
    // returns when it settles. A horde (2.3) counts its bodies still standing.
    public virtual int ActiveWeight => 1;
    public virtual int StoredCount => 1;
    // False for a creature that must stay a real entity: a turned player (2.6)
    // carries someone's belongings, so it never becomes a stored count, is
    // never removed by /zombiepause and never expires when idle.
    public virtual bool CanBeStored => true;
    // Whether an idle zombie expires (Die(Expire)). A survivor zombie expires
    // too, but into its own stored record (with its belongings), not a count.
    protected virtual bool IdleExpires => CanBeStored;
    // True skips this tick's AI; physics still runs (a survivor body lying down).
    protected virtual bool AiSuspended(float dt) => false;
    // Combat hooks; the horde entity scales them with its bodies left.
    protected virtual float MeleeDamage() => C.AttackDamage * (IsAlpha ? C.AlphaAttackDamageMultiplier : 1f);
    protected virtual double MeleeReachSquared => 2.4;
    protected virtual double StrikeChance => system.Horde ? C.HordeBlockBreakChance : C.BlockBreakChance;
    // Explicit display name avoids fallback to raw asset codes in hover info,
    // combat feedback, and entity selection. Both strings are localizable.
    public override string GetName()
    {
        string key = "seventhnightzombies:entity-" + ZombieVariantRules.Code(VariantKind);
        string localized = Lang.Get(key);
        // A server without this mod's locale should still display a friendly name.
        return localized == key ? ZombieVariantRules.Name(VariantKind) : localized;
    }
    // Play a short pain grunt only when damage actually reduces the zombie's HP.
    // Server-side playback ensures all nearby players hear the same sound.
    public override bool ReceiveDamage(DamageSource damageSource, float damage)
    {
        var health = GetBehavior<EntityBehaviorHealth>();
        float before = health?.Health ?? 0;
        bool received = base.ReceiveDamage(damageSource, damage);
        if (Api?.Side == EnumAppSide.Server && received && health != null &&
            health.Health < before && hurtSoundCooldown <= 0)
        {
            hurtSoundCooldown = C.ZombieHurtSoundCooldownSeconds;
            int soundIndex = 1 + World.Rand.Next(2);
            // Overload (location, entity, player, pitch, range, volume): the
            // setting is the VOLUME. Before 2.2.1 it was passed as the pitch.
            World.PlaySoundAt(new AssetLocation($"seventhnightzombies:sounds/hurt{soundIndex}"),
                this, null, HurtSoundPitch, 24, C.ZombieHurtSoundVolume);
        }
        return received;
    }

    public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource damageSourceForDeath = null)
    {
        // Start the 30-second countdown only on a real death. All other despawn reasons
        // (e.g. /entity remove) must never produce free loot.
        if (Alive && reason == EnumDespawnReason.Death && Api?.Side == EnumAppSide.Server)
        {
            WatchedAttributes.SetDouble(CorpseAgeKey, 0);
            WatchedAttributes.RemoveAttribute("seventhnight-sinking"); // old-save cleanup
        }
        bool burst = Alive && reason == EnumDespawnReason.Death && Api?.Side == EnumAppSide.Server;
        base.Die(reason, damageSourceForDeath);
        if (burst && !Alive)
        {
            try { OnVariantKilled(); }
            catch (Exception ex) { Api.Logger.Error("Last Watch: death ability failed: " + ex); }
        }
        // Keep the population cap exact without a global loaded-entity recount.
        if (reason == EnumDespawnReason.Death && Api?.Side == EnumAppSide.Server && !Alive)
        {
            var core = Api.ModLoader.GetModSystem<SeventhNightSystem>();
            core?.UntrackActiveZombie(this);
            core?.Population?.OnZombieDied(this);
            if (this is not HordeZombie) core?.NoteZombiePutDown(damageSourceForDeath, 1); // hordes count body by body
        }
    }
    void Drop(string code, int count)
    {
        if (count <= 0) return;
        var item = World.GetItem(new AssetLocation(code));
        if (item == null) { Api.Logger.Warning("Seventh Night Zombies: missing corpse loot item " + code); return; }
        // Drop just above the corpse's last ground position.
        World.SpawnItemEntity(new ItemStack(item, count), Pos.XYZ.AddCopy(0, .2, 0));
    }
    // The server owns both particle broadcast and item drops; the LootDroppedKey
    // guards against duplicate loot on retry / after a save/load.
    void PoofIntoDustAndDropLoot()
    {
        if (WatchedAttributes.GetBool(LootDroppedKey)) return;
        WatchedAttributes.SetBool(LootDroppedKey, true);
        try
        {
            // A short blood-red cubic dust cloud (RGBA color is swapped for
            // VS's BGRA particle byte order). Sent automatically to nearby clients.
            World.SpawnParticles(42f, ColorUtil.ColorFromRgba(30, 28, 170, 225),
                Pos.XYZ.AddCopy(-.35, .15, -.35), Pos.XYZ.AddCopy(.35, 1.65, .35),
                new Vec3f(-.12f, .04f, -.12f), new Vec3f(.12f, .24f, .12f),
                .85f, .12f, .32f, EnumParticleModel.Cube);
        }
        catch (Exception ex)
        {
            Api.Logger.Warning("Seventh Night Zombies: corpse particle effect failed; dropping loot anyway: " + ex.Message);
        }
        Drop("game:rot", C.CorpseRot);
        Drop("game:bone", C.CorpseBones);
        Drop("game:gear-rusty", C.CorpseRustyGears);
        if (IsAlpha)
        {
            if (World.Rand.Next(C.AlphaFuneralMaskChanceDenominator) == 0)
                DropAlphaFuneralMask();
        }
        (Api as Vintagestory.API.Server.ICoreServerAPI)?.World.DespawnEntity(this,
            new EntityDespawnData { Reason = EnumDespawnReason.Removed });
    }
    // Resolve masks by their exact vanilla item codes, not registry scans or
    // world-specific numeric IDs. Keep [] from older configs working by falling
    // back to the known eight game:clothes-face-funeralmask1..8 codes.
    // This is called only after the single 1-in-10 corpse-loot roll succeeds.
    void DropAlphaFuneralMask()
    {
        string[] codes = C.AlphaFuneralMaskItemCodes != null &&
                         C.AlphaFuneralMaskItemCodes.Any(code => !string.IsNullOrWhiteSpace(code))
            ? C.AlphaFuneralMaskItemCodes
            : Config.DefaultAlphaFuneralMaskItemCodes;

        var candidates = codes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .Select(code => World.GetItem(new AssetLocation(code.Contains(':') ? code : "game:" + code)))
            .Where(item => item != null)
            .GroupBy(item => item.Code.ToString())
            .Select(group => group.First())
            .ToArray();

        if (candidates.Length == 0)
        {
            Api.Logger.Warning("Seventh Night Zombies: Alpha mask drop rolled successfully, but none " +
                "of the configured funeral mask item codes exist. Verify game:clothes-face-funeralmask1..8 " +
                "and AlphaFuneralMaskItemCodes in ModConfig/thelastwatchzombiesconfigmain.json.");
            return;
        }

        // Pick exactly one valid mask; every registered variant has equal weight.
        var mask = candidates[World.Rand.Next(candidates.Length)];
        World.SpawnItemEntity(new ItemStack(mask, 1), Pos.XYZ.AddCopy(0, .2, 0));
    }
    // Called from the system server tick because dead EntityAgent ticks may stop.
    public void TickCorpse(float dt)
    {
        if (Alive || Api?.Side != EnumAppSide.Server || WatchedAttributes.GetBool(LootDroppedKey)) return;
        double age = WatchedAttributes.GetDouble(CorpseAgeKey) + dt;
        WatchedAttributes.SetDouble(CorpseAgeKey, age);
        if (age >= C.CorpseDelaySeconds) PoofIntoDustAndDropLoot();
    }
    // Defaults stand in if the mod system failed to start, so an entity load
    // never throws (the engine deletes entities whose Initialize throws).
    static readonly Config FallbackSettings = new();
    static bool missingSystemLogged;
    protected Config C => system?.Settings ?? FallbackSettings;
    public override void Initialize(EntityProperties properties, ICoreAPI api, long chunkIndex)
    {
        base.Initialize(properties, api, chunkIndex);
        if (api.Side != EnumAppSide.Server) return;
        system = api.ModLoader.GetModSystem<SeventhNightSystem>();
        if (system == null)
        {
            // Keep the entity saved in its chunk but inert (no AI: path stays
            // null) rather than throwing and losing it.
            if (!missingSystemLogged)
            {
                missingSystemLogged = true;
                api.Logger.Error("The Last Watch Zombies: mod system is not running (see earlier errors); zombies are kept but inactive.");
            }
            return;
        }
        path = new WaypointsTraverser(this);
        LoadPalisadeTrap();
        idleDirection = RandomHorizontalDirection();
        moan = RandomMoanDelay();
        lastProgressPosition = Pos.XYZ.Clone();
        breakTimer = C.BlockBreakIntervalSeconds;
        long now = World.ElapsedMilliseconds;
        nextPreyScanMs = now + World.Rand.Next(500);
        nextFollowScanMs = now + World.Rand.Next(1500);
        nextIdleRouteMs = now + World.Rand.Next(3000);
        nextPresenceCheckMs = now + World.Rand.Next(1000);
        // WatchedAttributes survive normal chunk unload and server saves.
        npcInterestStarted = WatchedAttributes.GetBool(NpcInterestStartedKey);
        npcInterestExpired = WatchedAttributes.GetBool(NpcInterestExpiredKey);
        npcInterestUsedSeconds = Math.Clamp(WatchedAttributes.GetDouble(NpcInterestUsedKey),
            0, C.NpcTraderInterestSeconds);
        if (npcInterestStarted && npcInterestUsedSeconds >= C.NpcTraderInterestSeconds)
            npcInterestExpired = true;
        npcInterestSaveSeconds = 10;
    }

    static bool IsNpcOrTrader(Entity candidate) =>
        candidate != null && candidate is not EntityPlayer && SeventhNightSystem.IsHumanoidPrey(candidate);

    void SaveNpcInterest()
    {
        WatchedAttributes.SetBool(NpcInterestStartedKey, npcInterestStarted);
        WatchedAttributes.SetBool(NpcInterestExpiredKey, npcInterestExpired);
        WatchedAttributes.SetDouble(NpcInterestUsedKey, npcInterestUsedSeconds);
    }

    void StartNpcInterest()
    {
        if (npcInterestStarted || npcInterestExpired) return;
        npcInterestStarted = true;
        npcInterestUsedSeconds = 0;
        npcInterestSaveSeconds = 10;
        SaveNpcInterest();
    }

    void ResetNpcInterestAfterPlayerLost()
    {
        npcInterestStarted = npcInterestExpired = false;
        npcInterestUsedSeconds = 0;
        npcInterestSaveSeconds = 10;
        SaveNpcInterest();
    }

    // Called even if an NPC steps out of range: leaving briefly must not renew
    // its two-minute attention window. One small update per entity tick; only
    // synchronize persistent state every ten seconds, not every tick.
    void TickNpcInterest(float dt)
    {
        if (!npcInterestStarted || npcInterestExpired || target is EntityPlayer) return;
        npcInterestUsedSeconds += Math.Max(0, dt);
        npcInterestSaveSeconds -= Math.Max(0, dt);
        if (npcInterestUsedSeconds >= C.NpcTraderInterestSeconds)
        {
            npcInterestUsedSeconds = C.NpcTraderInterestSeconds;
            npcInterestExpired = true;
            SaveNpcInterest();
            // Expired NPC interest means giving up the chase immediately, without
            // walking to the NPC's last location and without reacquiring another.
            if (IsNpcOrTrader(target))
            {
                target = null;
                lastKnownPreyPosition = null;
                lostPreyUntilMs = 0;
                StopNavigation();
                ResetProgress();
            }
        }
        else if (npcInterestSaveSeconds <= 0)
        {
            npcInterestSaveSeconds = 10;
            SaveNpcInterest();
        }
    }

    // Deliberately simple server-side decision loop. A normal VS waypoint
    // traverser handles walking; only one route request is issued per interval.
    public override void OnGameTick(float dt)
    {
        if (Api?.Side == EnumAppSide.Server && path != null && Alive && !IsDormant && AiSuspended(dt))
        {
            base.OnGameTick(dt);
            StopNavigation();
            SetWalking(false);
            return;
        }
        if (Api?.Side == EnumAppSide.Server && path != null && Alive && !IsDormant && TickPalisadeTrap(dt))
        {
            base.OnGameTick(dt);
            if (Alive) HoldPalisadeMovement();
            return;
        }
        base.OnGameTick(dt);
        if (Api?.Side != EnumAppSide.Server || path == null) return;
        // The engine already catches entity tick exceptions, but it logs a full
        // stack trace on every tick; one broken zombie would flood the log.
        try { TickBrain(dt); }
        catch (Exception e) { SafeCall.Report(Api.Logger, "zombie.ai", e); StopNavigation(); }
    }
    void TickBrain(float dt)
    {
        using var tickTiming = system.Profiler.Measure("ai.entityTick");
        if (!Alive || IsDormant) { StopNavigation(); return; }
        if (TickVariant(dt)) return;

        path.OnGameTick(dt);
        attack -= dt;
        moan -= dt;
        doorCooldown -= dt;
        hurtSoundCooldown = Math.Max(0, hurtSoundCooldown - dt);
        long now = World.ElapsedMilliseconds;
        TickNpcInterest(dt);
        if (TickRotBait(now)) return;

        // Scan about once a second rather than searching every tick. A zombie
        // refused by the shared budget comes back a random moment later, so on a
        // full server the same ones can never win every time (2.10).
        bool scanDue = now >= nextPreyScanMs;
        if (scanDue && !system.AiBudget.TakeScan(now, C.AiPreyScansPerSecond))
        {
            system.Profiler.Count("ai.preyScans.deferred");
            nextPreyScanMs = now + 50 + World.Rand.Next(200);
            scanDue = false;
        }
        if (scanDue)
        {
            system.Profiler.Count("ai.preyScans");
            nextPreyScanMs = now + (long)(system.PreyScanIntervalSeconds * 1000) + World.Rand.Next(250);
            Entity oldTarget = target;
            target = FindPrey();
            // A lost player (not a new NPC, not a different Alpha) is the only
            // reset event. If NPC interest was expired, reacquisition waits until
            // the next scheduled scan to avoid another expensive search now.
            if (oldTarget is EntityPlayer && target is not EntityPlayer)
                ResetNpcInterestAfterPlayerLost();
            if (IsNpcOrTrader(target)) StartNpcInterest();
            if (target != null)
            {
                alphaLeader = null;
                lostPreyUntilMs = 0;
                lastKnownPreyPosition = target.Pos.XYZ.Clone();
                idleDirection = HorizontalHeading(Pos.XYZ, target.Pos.XYZ, idleDirection);
                if (!ReferenceEquals(oldTarget, target))
                {
                    StopNavigation();
                    ResetProgress();
                    nextRouteMs = now + World.Rand.Next(250);
                    PlayMoan();
                    moan = RandomMoanDelay();
                }
            }
            else if (oldTarget != null)
            {
                RememberLostPrey(lastKnownPreyPosition ?? oldTarget.Pos.XYZ, now);
                StopNavigation();
                ResetProgress();
                nextFollowScanMs = nextIdleRouteMs = now + World.Rand.Next(250);
                roamPaused = false; roamPhaseUntil = 0;
            }
        }

        if (target != null && system.CanZombieTarget(target) && target.Pos.Dimension == Pos.Dimension)
        {
            AdvanceIdleTimer(dt, true);
            ChasePrey(dt, now);
            return;
        }
        if (target != null)
        {
            if (target is EntityPlayer) ResetNpcInterestAfterPlayerLost();
            RememberLostPrey(lastKnownPreyPosition ?? target.Pos.XYZ, now);
            StopNavigation();
            ResetProgress();
            roamPaused = false; roamPhaseUntil = 0;
        }
        target = null;
        // Standalone: keep idle zombies alive only near Survival players, NOT
        // because somebody occupies a 96x96 Last Watch zone. Player positions
        // are cached server-wide and checked at a configurable low frequency.
        if (C.ZombieStayActiveNearPlayers && now >= nextPresenceCheckMs)
        {
            nearbySurvivalPlayer = system.HasNearbySurvivalPlayer(new Vec3d(Pos.X, Pos.Y, Pos.Z),
                Pos.Dimension, SettlesNow ? system.DayKeepActiveRadius : C.ZombieKeepActiveRadiusBlocks);
            nextPresenceCheckMs = now + (long)(C.ZombiePresenceCheckSeconds * 1000);
        }
        if (AdvanceIdleTimer(dt, C.ZombieStayActiveNearPlayers && nearbySurvivalPlayer) && IdleExpires)
        {
            StopNavigation();
            Die(EnumDespawnReason.Expire);
            return;
        }
        if (FollowLastKnownPrey(now)) return;
        if (!FollowAlpha(now)) IdleWalk(now);
    }

    void RememberLostPrey(Vec3d lastPosition, long now)
    {
        lastKnownPreyPosition = lastPosition.Clone();
        idleDirection = HorizontalHeading(Pos.XYZ, lastPosition, idleDirection);
        lostPreyUntilMs = now + (long)(C.ZombieLostTargetPursuitSeconds * 1000);
        nextLostPreyRouteMs = now;
    }

    // A single bounded last-seen destination, not a breadcrumb graph.
    // Do not damage blocks when searching for prey that is no longer present.
    bool FollowLastKnownPrey(long now)
    {
        if (lastKnownPreyPosition == null || now >= lostPreyUntilMs ||
            Pos.SquareDistanceTo(lastKnownPreyPosition) <= 4)
        {
            if (lostPreyUntilMs != 0)
            {
                lostPreyUntilMs = 0;
                lastKnownPreyPosition = null;
                StopNavigation();
                nextFollowScanMs = nextIdleRouteMs = now;
            }
            return false;
        }
        // The one search was made and led nowhere, or the way got blocked: wander
        // on in that direction instead of standing still until the time is up.
        if (nextLostPreyRouteMs == lostPreyUntilMs && !routePending && !path.Active)
        {
            lostPreyUntilMs = 0;
            lastKnownPreyPosition = null;
            nextFollowScanMs = nextIdleRouteMs = now;
            return false;
        }
        if (now >= nextLostPreyRouteMs)
        {
            nextLostPreyRouteMs = RequestRoute(GroundAt(lastKnownPreyPosition, 0, 2) ?? lastKnownPreyPosition.Clone(),
                C.MoveSpeed * VariantSpeedMultiplier, 1.5f,
                false, 800)
                ? lostPreyUntilMs : RetryAt(now);
        }
        SetWalking(path.Active);
        return true;
    }

    bool AdvanceIdleTimer(float dt, bool hasTarget)
    {
        idleDespawnSeconds = hasTarget ? 0 : idleDespawnSeconds + Math.Max(0, dt);
        return !hasTarget && idleDespawnSeconds >= (SettlesNow
            ? Math.Min(C.DayIdleDespawnSeconds, C.ZombieIdleDespawnSeconds) : C.ZombieIdleDespawnSeconds);
    }
    // By day the dead go to ground (2.10): with no prey and nobody close, a
    // zombie settles back into storage much sooner than at night. A creature
    // carrying someone's belongings keeps the ordinary timing.
    bool SettlesNow => CanBeStored && system?.DeadSettleNow == true;

    Entity FindPrey()
    {
        // Rain shortens and temporal storms extend detection (sampled per scan).
        float range = system.EffectiveDetectionRange(IsAlpha, Pos.X, Pos.Y, Pos.Z);
        // Players first, from the short list of online Survival players: they
        // always have priority, and this avoids a world entity search whenever
        // one is found (2.10).
        var player = FindPlayerPrey(range);
        if (player != null) return player;
        // Traders, villagers and modded creatures: a world search, so less often.
        long now = World.ElapsedMilliseconds;
        if (target != null && target is not EntityPlayer && now < nextNpcScanMs &&
            target.Pos.Dimension == Pos.Dimension && system.CanZombieTarget(target) &&
            Pos.SquareDistanceTo(target.Pos.XYZ) <= range * range) return target;
        if (now < nextNpcScanMs) return null;
        nextNpcScanMs = now + NpcScanIntervalMs + World.Rand.Next(500);
        return World.GetNearestEntity(Pos.XYZ, range, range, e =>
            e != this && e is not EntityPlayer && system.CanZombieTarget(e) &&
            e.Pos.Dimension == Pos.Dimension &&
            Pos.SquareDistanceTo(e.Pos.XYZ) <= range * range &&
            (!npcInterestExpired || !IsNpcOrTrader(e)));
    }
    const int NpcScanIntervalMs = 2500;

    EntityPlayer FindPlayerPrey(float range)
    {
        double max = ZombieSenses.MaxRange(range, C);
        EntityPlayer best = null;
        double bestDistance = double.MaxValue;
        bool horde = system.Horde;
        foreach (var player in system.PreyPlayers())
        {
            if (player.Pos.Dimension != Pos.Dimension) continue;
            double distance = Pos.SquareDistanceTo(player.Pos.XYZ);
            if (distance > max * max || distance >= bestDistance || !system.CanZombieTarget(player)) continue;
            bool sneaking = IsCrouched(player), sprinting = player.Controls?.Sprint == true;
            double roll = World.Rand.NextDouble();
            bool chasing = ReferenceEquals(player, target);
            bool Notices(bool hidden) => chasing
                ? ZombieSenses.KeepsPrey(distance, range, sneaking, sprinting, hidden, horde, roll, C)
                : ZombieSenses.CanAcquire(distance, range, sneaking, sprinting, hidden, horde, roll, C);
            // The sight line is only traced when cover would change the answer.
            bool noticed = Notices(false);
            if (noticed && !Notices(true)) noticed = CanSee(player);
            if (!noticed) continue;
            best = player;
            bestDistance = distance;
        }
        return best;
    }

    // From this zombie's eyes to the player's: crouching lowers the line, so cover hides you sooner.
    bool CanSee(EntityPlayer player)
    {
        double eyes = IsCrouched(player) ? 1.3 : 1.6;
        return !SightLine.Hidden(World.BlockAccessor, new Vec3d(Pos.X, Pos.Y + 1.55, Pos.Z),
            new Vec3d(player.Pos.X, player.Pos.Y + eyes, player.Pos.Z), Pos.Dimension);
    }

    // A cheap, rate-limited direct walk follows moving prey in clear open space.
    // We only spend a full async A* search when a wall, elevation or distance
    // prevents direct pursuit. Never write to player controls or movement.
    bool CanDirectPursue(Vec3d destination)
    {
        double dx = destination.X - Pos.X, dz = destination.Z - Pos.Z;
        double range = C.PursuitDirectWalkRangeBlocks;
        double distanceSquared = dx * dx + dz * dz;
        if (distanceSquared > range * range || Math.Abs(destination.Y - Pos.InternalY) > 1.4)
            return false;
        double distance = Math.Sqrt(distanceSquared);
        int samples = (int)Math.Ceiling(distance / .7);
        // Check collision at both heights of the body, excluding the occupied
        // endpoints: a beam or half-open window at head height stops it too.
        for (int i = 1; i < samples; i++)
        {
            double t = (double)i / samples;
            var blockPos = new BlockPos(
                (int)Math.Floor(Pos.X + dx * t),
                (int)Math.Floor(Pos.Y + .9 + (destination.Y - Pos.InternalY) * t),
                (int)Math.Floor(Pos.Z + dz * t), Pos.Dimension);
            double feet = Pos.Y + (destination.Y - Pos.InternalY) * t;
            for (int height = 0; height <= 1; height++, blockPos.Y++)
                if (InTheWay(blockPos, World.BlockAccessor.GetBlock(blockPos), feet)) return false;
        }
        return true;
    }
    // After walking straight at prey got it stuck, a zombie leaves the way there
    // to the path search for this long instead of cancelling every route it finds.
    const long DirectPursuitPauseMs = 4000;
    // Every new heading restarts the engine's own stuck detection (it needs about
    // two seconds), so a zombie caught on a corner is noticed here instead: this
    // many headings in a row without getting anywhere.
    internal const int DirectStallLimit = 3;
    const double DirectStallBlocks = .08;
    Vec3d directSteerFrom;
    int directStalls;

    // Called at each new heading; true when straight on leads nowhere.
    bool DirectWalkStalled()
    {
        bool still = directPursuitActive && directSteerFrom != null &&
            Pos.SquareDistanceTo(directSteerFrom) < DirectStallBlocks * DirectStallBlocks;
        directStalls = still ? directStalls + 1 : 0;
        directSteerFrom = Pos.XYZ;
        if (directStalls < DirectStallLimit) return false;
        directStalls = 0;
        return true;
    }

    bool DirectPursuit(long now, Vec3d destination, float speed)
    {
        if (directPursuitActive && now < nextDirectSteerMs) return true;
        if (now < nextDirectSteerMs) return false;
        if (!CanDirectPursue(destination))
        {
            if (directPursuitActive) { StopNavigation(); nextRouteMs = now; }
            nextDirectSteerMs = now + (long)(C.PursuitSteerIntervalSeconds * 1000);
            return false;
        }
        if (DirectWalkStalled())
        {
            StopNavigation();
            blockedRoute = true;
            nextRouteMs = now;
            nextDirectSteerMs = now + DirectPursuitPauseMs;
            return false;
        }
        if (!directPursuitActive) StopNavigation(); // retire any old asynchronous route
        long request = ++routeEpoch;
        directPursuitActive = true;
        routePending = false;
        bool accepted = path.WalkTowards(destination, speed, 1.1f,
            () => { if (routeEpoch == request) directPursuitActive = false; },
            () => { if (routeEpoch == request) { directPursuitActive = false; blockedRoute = true; nextRouteMs = now;
                nextDirectSteerMs = World.ElapsedMilliseconds + DirectPursuitPauseMs; } });
        if (!accepted && routeEpoch == request) directPursuitActive = false;
        nextDirectSteerMs = now + (long)(C.PursuitSteerIntervalSeconds * 1000);
        return accepted;
    }

    internal static bool HasTargetMoved(Vec3d previous, Vec3d current, double threshold)
    {
        if (previous == null) return true;
        double dx = previous.X - current.X, dz = previous.Z - current.Z;
        return dx * dx + dz * dz >= threshold * threshold;
    }

    // Navigation and collision continue to be handled by the vanilla game.
    void ChasePrey(float dt, long now)
    {
        bool inMeleeReach = Pos.SquareDistanceTo(target.Pos.XYZ) < MeleeReachSquared && ClearAttackLine(target);
        float speed = C.MoveSpeed * VariantSpeedMultiplier;
        Vec3d destination = target.Pos.XYZ.Clone();
        bool direct = !inMeleeReach && DirectPursuit(now, destination, speed);
        if (!inMeleeReach && !direct && now >= nextRouteMs)
        {
            bool moved = HasTargetMoved(lastChaseRouteDestination, destination,
                C.PursuitRepathTargetMovementBlocks);
            // Stay on the existing waypoint route if prey hasn't changed direction.
            // A pending path is retired only when it is stale *and* prey has moved.
            if (routePending && moved && now - pendingRouteSince >= 1500) StopNavigation();
            if (!routePending && (moved || !path.Active || blockedRoute))
            {
                // A jumping or falling player: aim for the ground under them.
                bool requested = RequestRoute(GroundAt(destination, 0, 2) ?? destination, speed, 1.1f, true, 1500);
                nextRouteMs = requested
                    ? now + (long)(C.SiegeNavigationRefreshSeconds * 1000) + World.Rand.Next(250)
                    : RetryAt(now);
                if (requested) lastChaseRouteDestination = destination;
            }
            else nextRouteMs = now + (long)(C.SiegeNavigationRefreshSeconds * 1000);
        }

        // No breadcrumb memory, ladders, searching stages or custom route graphs.
        // Only check if the zombie has physically moved, and only sample every
        // few seconds. A stuck zombie may break a wall *between it and prey*.
        if (C.SiegeEnabled && C.BlockBreakingEnabled && !inMeleeReach &&
            target != null && target.Alive && (path.Active || blockedRoute || routePending))
        {
            progressSampleSeconds += dt;
            if (progressSampleSeconds >= C.SiegeProgressSampleSeconds)
            {
                double moved = lastProgressPosition == null ? double.MaxValue :
                    Math.Sqrt(Pos.SquareDistanceTo(lastProgressPosition));
                stationarySeconds = moved < C.SiegeMinimumTravelBlocks
                    ? stationarySeconds + progressSampleSeconds : 0;
                lastProgressPosition = Pos.XYZ.Clone();
                progressSampleSeconds = 0;
                if (moved >= C.SiegeMinimumTravelBlocks) blockedRoute = false;
            }
            if (stationarySeconds >= C.SiegeStuckSeconds ||
                (blockedRoute && stationarySeconds >= C.SiegeProgressSampleSeconds))
            {
                breakTimer -= dt;
                if (breakTimer <= 0)
                {
                    breakTimer = C.BlockBreakIntervalSeconds;
                    // The obstruction search checks the ray toward the target,
                    // block reach, land claims, tile entities and reinforcement.
                    if (World.Rand.NextDouble() < StrikeChance && TryBreakObstructingBlock())
                    {
                        nextRouteMs = now + World.Rand.Next(250);
                        ResetProgress();
                    }
                }
            }
        }

        if (moan <= 0) { PlayMoan(); moan = RandomMoanDelay(); }
        SetWalking(path.Active);
        if (inMeleeReach)
        {
            StopNavigation();
            SetWalking(false);
            if (attack <= 0)
            {
                attack = C.AttackCooldownSeconds;
                PlayAttack();
                var health = target.GetBehavior<EntityBehaviorHealth>();
                float before = health?.Health ?? 0;
                bool received = target.ReceiveDamage(new DamageSource {
                    Source = EnumDamageSource.Entity, SourceEntity = this,
                    Type = EnumDamageType.BluntAttack
                }, MeleeDamage());
                if (received && target is EntityPlayer playerTarget && playerTarget.Alive &&
                    health != null && health.Health < before)
                    system.Hit(playerTarget, IsAlpha);
            }
        }
        if (system.Horde && C.HordeOpensDoors && doorCooldown <= 0)
        {
            doorCooldown = C.HordeDoorAttemptCooldownSeconds;
            TryOpenDoorAhead();
        }
    }

    void ResetProgress()
    {
        lastProgressPosition = Pos.XYZ.Clone();
        stationarySeconds = progressSampleSeconds = 0;
        blockedRoute = false;
        breakTimer = C.BlockBreakIntervalSeconds;
    }

    // Never use an Alpha as an attack target. Its movement is only a waypoint.
    bool FollowAlpha(long now)
    {
        if (IsAlpha || !C.FollowAlphaEnabled) { alphaLeader = null; return false; }
        if (alphaLeader != null && (!alphaLeader.Alive || alphaLeader.IsDormant ||
            alphaLeader.State == EnumEntityState.Despawned ||
            alphaLeader.Pos.Dimension != Pos.Dimension ||
            Pos.SquareDistanceTo(alphaLeader.Pos.XYZ) > C.AlphaFollowRange * C.AlphaFollowRange))
        {
            alphaLeader = null;
            StopNavigation();
            nextIdleRouteMs = 0;
            roamPaused = false; roamPhaseUntil = 0;
        }
        if (now >= nextFollowScanMs)
        {
            nextFollowScanMs = now + (long)(C.AlphaFollowRefreshSeconds * 1000);
            if (alphaLeader == null && !system.AiBudget.TakeScan(now, C.AiPreyScansPerSecond))
            { nextFollowScanMs = RetryAt(now); return false; }
            alphaLeader ??= World.GetNearestEntity(Pos.XYZ, C.AlphaFollowRange, C.AlphaFollowRange,
                e => e is Zombie z && z.IsAlpha && z.Alive && !z.IsDormant &&
                z.Pos.Dimension == Pos.Dimension) as Zombie;
            if (alphaLeader != null)
            {
                idleDirection = HorizontalHeading(Pos.XYZ, alphaLeader.Pos.XYZ, idleDirection);
                if (Pos.SquareDistanceTo(alphaLeader.Pos.XYZ) >
                    C.AlphaFollowStopDistance * C.AlphaFollowStopDistance)
                {
                    // As for prey: an Alpha in mid-step or on a block's edge has no
                    // ground right under its middle, and the search would fail.
                    var beside = alphaLeader.Pos.XYZ;
                    if (!RequestRoute(GroundAt(beside, 0, 2) ?? beside, C.MoveSpeed,
                        C.AlphaFollowStopDistance, false, 1500)) nextFollowScanMs = RetryAt(now);
                }
                else StopNavigation();
            }
        }
        if (alphaLeader == null) return false;
        SetWalking(path.Active);
        return true;
    }

    // Slow forward idle walk, favoring the heading of the previous target.
    // If this zombie has never seen prey, its first heading is random.
    void IdleWalk(long now)
    {
        if (!C.RoamEnabled) { StopNavigation(); SetWalking(false); return; }
        if (roamPhaseUntil == 0) roamPhaseUntil = now + (long)(C.RoamWalkSeconds * 1000);
        if (now >= roamPhaseUntil)
        {
            roamPaused = !roamPaused;
            roamPhaseUntil = now + (long)((roamPaused ? C.RoamPauseSeconds : C.RoamWalkSeconds) * 1000);
            StopNavigation();
            if (!roamPaused) { idleDirection = RandomHorizontalDirection(); nextIdleRouteMs = now; }
        }
        if (roamPaused) { SetWalking(false); return; }
        if (now >= nextIdleRouteMs)
        {
            idleDirection ??= RandomHorizontalDirection();
            // The ground six blocks on is rarely at exactly this height, and the
            // engine's search only succeeds on the exact block to stand on.
            Vec3d destination = GroundAt(Pos.XYZ.AddCopy(idleDirection.X * 6, 0, idleDirection.Z * 6), 4, 4);
            if (destination == null)
            {
                // A cliff, a wall or unloaded land that way: turn elsewhere.
                idleDirection = RandomHorizontalDirection();
                nextIdleRouteMs = RetryAt(now);
                SetWalking(path.Active);
                return;
            }
            nextIdleRouteMs = RequestRoute(destination,
                C.MoveSpeed * VariantSpeedMultiplier * C.RoamSpeedMultiplier,
                1.1f, false, 1200)
                ? now + (long)(C.RoamRouteRefreshSeconds * 1000) + World.Rand.Next(500)
                : RetryAt(now);
        }
        SetWalking(path.Active);
    }

    // The place to stand nearest to `goal` in its own column, at most `up`/`down`
    // blocks away; null when there is none. Positions use the engine's internal Y.
    Vec3d GroundAt(Vec3d goal, int up, int down)
    {
        double offset = Pos.InternalY - Pos.Y;
        int x = (int)Math.Floor(goal.X), y = (int)Math.Floor(goal.Y - offset), z = (int)Math.Floor(goal.Z);
        if (StandingRoom.Find(World.BlockAccessor, x, y, z, Pos.Dimension, up, down) is not int found) return null;
        return found == y ? goal.Clone() : new Vec3d(goal.X, found + offset, goal.Z);
    }

    string lastAttack;

    // A different blow from the last one. Bodies without the extra attacks (a
    // survivor zombie wears the game's own player model) keep their single one.
    internal void PlayAttack()
    {
        var defined = Properties.Client.AnimationsByMetaCode;
        lastAttack = ZombieAttacks.Pick(defined.ContainsKey, code => AnimManager.IsAnimationActive(code), lastAttack, World.Rand);
        AnimManager.StartAnimation(lastAttack);
    }

    void SetWalking(bool walking)
    {
        if (walkingAnimation == walking) return;
        walkingAnimation = walking;
        if (walking) AnimManager.StartAnimation("walk");
        else AnimManager.StopAnimation("walk");
    }

    static Vec3d HorizontalHeading(Vec3d from, Vec3d toward, Vec3d fallback)
    {
        double x = toward.X - from.X, z = toward.Z - from.Z;
        double distance = Math.Sqrt(x * x + z * z);
        return distance < .1 ? fallback : new Vec3d(x / distance, 0, z / distance);
    }

    Vec3d RandomHorizontalDirection()
    {
        double angle = World.Rand.NextDouble() * Math.PI * 2;
        return new Vec3d(Math.Cos(angle), 0, Math.Sin(angle));
    }

    static bool IsCrouched(EntityPlayer player) => player.Controls?.Sneak == true;

    // Chest height to chest height, against the real collision boxes: an open
    // door or a ladder no longer shields a player, a wall always does.
    bool ClearAttackLine(Entity p) => SightLine.Clear(World.BlockAccessor,
        new Vec3d(Pos.X, Pos.Y + .9, Pos.Z), new Vec3d(p.Pos.X, p.Pos.Y + .9, p.Pos.Z), Pos.Dimension);
    float RandomMoanDelay() => C.MoanMinSeconds +
        (float)World.Rand.NextDouble() * (C.MoanMaxSeconds - C.MoanMinSeconds);

    protected void PlayMoan()
    {
        if (!Alive || Api?.Side != EnumAppSide.Server) return;
        World.PlaySoundAt(new AssetLocation("seventhnightzombies:sounds/moan" + (1 + World.Rand.Next(3))),
            this, null, MoanPitch, 28, C.ZombieMoanVolume);
    }
    // The pitch players have heard since 2.0 (the old default "volumes").
    internal const float MoanPitch = 0.9f, HurtSoundPitch = 0.85f;

    // The system calls this once when a timed or manual horde starts. Zombies then
    // stay quiet unless they acquire a player or remain actively engaged.
    public void OnHordeStarted()
    {
        if (!Alive || Api?.Side != EnumAppSide.Server) return;
        PlayMoan();
        moan = RandomMoanDelay();
    }

    // The body of every zombie type, and the step the engine lets it climb.
    const double BodyHeight = 1.85, StepHeight = .6, BodyRadius = .3;

    // Does this block stop a zombie whose feet are at this height? Snow, slabs
    // and other blocks it simply steps onto do not. With x and z, only what touches
    // the body at that spot counts: an open door is folded away to the side.
    bool InTheWay(BlockPos pos, Block block, double feet, double? x = null, double? z = null)
    {
        if (block.Id == 0) return false;
        foreach (var box in block.GetCollisionBoxes(World.BlockAccessor, pos) ?? [])
            if (box != null && pos.Y + box.Y2 > feet + StepHeight &&
                Touches(x - pos.X, box.X1, box.X2) && Touches(z - pos.Z, box.Z1, box.Z2)) return true;
        return false;
    }
    static bool Touches(double? centre, float from, float to) =>
        centre is not double c || (c + BodyRadius > from && c - BodyRadius < to);

    // How far to each side of the way ahead a siege looks. An ordinary zombie fits
    // wherever its middle does; a crowd also needs the sides of a doorway gone.
    static readonly double[] MiddleLane = [0];
    protected virtual double[] SiegeLanes => MiddleLane;

    // Probe the first obstruction along a HORIZONTAL approach at torso height.
    // Unlike the old ray toward a high target, this cannot dig through ceilings/floors.
    BlockPos FindSiegeObstruction()
    {
        if (target == null || !system.CanZombieTarget(target) || target.Pos.Dimension != Pos.Dimension) return null;
        var from = Pos.XYZ.AddCopy(0, .9, 0);
        var to = new Vec3d(target.Pos.X, from.Y, target.Pos.Z);
        double dx = to.X - from.X, dz = to.Z - from.Z;
        double distance = Math.Sqrt(dx * dx + dz * dz);
        if (distance <= 1.1) return null;
        double end = Math.Min(C.BlockBreakReach, distance - .3);
        for (double travel = .4; travel <= end; travel += .2)
        {
            foreach (double side in SiegeLanes)
            {
                double x = from.X + (dx * travel - dz * side) / distance, z = from.Z + (dz * travel + dx * side) / distance;
                // Openings as high as the body: break the feet-level obstruction
                // first, then the ones above it on later strikes if necessary.
                // Stone paths, farmland and slabs are lower than a full block, so
                // the feet of whoever stands on them are inside that very block.
                for (int y = (int)Math.Floor(Pos.Y + .5); y < Pos.Y + BodyHeight; y++)
                {
                    var pos = new BlockPos((int)Math.Floor(x), y, (int)Math.Floor(z), Pos.Dimension);
                    if (World.BlockAccessor.GetChunkAtBlockPos(pos) == null) return null;
                    var block = World.BlockAccessor.GetBlock(pos);
                    if (!InTheWay(pos, block, Pos.Y, x, z)) continue;
                    if (IsSafeToSiege(pos, block)) return pos;
                    // A protected block stops the siege attempt. Never break through
                    // another player's land claim or a block entity behind a wall.
                    // At the side the way ahead is open: the other side may give.
                    if (side == 0) return null;
                }
            }
        }
        return null;
    }

    // Land claims stop zombies from breaking walls and opening doors. With
    // HordeSiegesClaims on, that shield drops while a horde is running.
    bool ClaimShields(BlockPos pos) => C.ProtectClaims && !(C.HordeSiegesClaims && system.Horde) &&
        (World.Claims.Get(pos)?.Length ?? 0) > 0;

    bool IsSafeToSiege(BlockPos pos, Block block)
    {
        if (ClaimShields(pos)) return false;
        if (World.BlockAccessor.GetBlockEntity(pos) != null) return false;
        // The extra cells of 2-wide gates, trunks and other multiblocks are
        // BlockMultiblock parts with no block entity of their own; breaking one
        // breaks the whole structure (and spills a trunk). Never siege them.
        if (block is BlockMultiblock) return false;
        string code = block.Code?.Path?.ToLowerInvariant() ?? "";
        if (code.Contains("bedrock") || code.Contains("mantle") || code.Contains("barrier") ||
            code.Contains("admin") || code.Contains("creative") || code.Contains("unbreakable") ||
            code.Contains("reinforcement") || code.Contains("portal")) return false;
        return block.Replaceable <= 2000;
    }

    // Returns true only when this attack fully removed a block, permitting a re-path.
    bool TryBreakObstructingBlock()
    {
        var pos = FindSiegeObstruction();
        if (pos == null) return false;
        return TryDamageWallBlock(pos, World.BlockAccessor.GetBlock(pos));
    }

    bool TryDamageWallBlock(BlockPos pos, Block block)
    {
        // Never damage claimed land, unbreakable/admin blocks, or blocks with
        // block entities (inventories, doors, machinery and other stored data).
        if (!IsSafeToSiege(pos, block)) return false;

        // This switch consistently protects reinforced walls AND doors.
        // Test here before any reinforcement mutation or block damage.
        var reinforcement = system.Reinforcement;
        if (C.ProtectReinforcedBlocks && reinforcement?.IsReinforced(pos) == true)
            return false;
        // Reinforced: wear strength under the original owner/group (outside and
        // during hordes use independent damage settings). The final point is
        // removed without breaking; a later strike can break the block.
        if (reinforcement != null)
        {
            var wear = ReinforcementWear.Wear(reinforcement, pos,
                system.Horde ? C.HordeBlockReinforcementDamage : C.NonHordeBlockReinforcementDamage,
                Api.Logger);
            if (wear != ReinforcementWear.Result.NotReinforced)
            {
                // The block took damage but still stands: let players hear it.
                if (SiegeSounds.ShouldPlay(wear)) SiegeSounds.PlayDamage(World, block, pos);
                return false;
            }
        }
        // Vanilla BreakBlock applies ordinary block drops/neighbor updates and
        // plays the block's break sound (Block.OnBlockBroken).
        World.BlockAccessor.BreakBlock(pos, null);
        // No player break event fires for a zombie strike: tell the zone
        // controller so stronghold/bell/path records do not outlive the block.
        (system.WorldDirector as LastWatchZones)?.ForgetBlock(pos, block);
        return true;
    }

    // Horde-only, server-side opening; never destroys or replaces blocks.
    void TryOpenDoorAhead()
    {
        if (target == null || !target.Alive) return;
        // Hordes open doors only while hunting a player (unchanged rule).
        if (target is not EntityPlayer playerTarget || playerTarget.Player == null) return;
        var origin = Pos.AsBlockPos;
        // Scan adjacent door cells, prioritizing cells in the direction of the target.
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                if (dx * (target.Pos.X - Pos.X) + dz * (target.Pos.Z - Pos.Z) <= 0) continue;
                for (int height = 0; height <= 1; height++)
                {
                    var pos = new BlockPos(origin.X + dx, origin.Y + height, origin.Z + dz, Pos.Dimension);
                    if (World.BlockAccessor.GetChunkAtBlockPos(pos) == null) continue;
                    if (ClaimShields(pos)) continue;
                    var door = World.BlockAccessor.GetBlock(pos).GetBEBehavior<BEBehaviorDoor>(pos);
                    if (door == null || door.Opened) continue;
                    // Locks are enforced by vanilla only on player interaction,
                    // which ToggleDoorState skips; check them here, at the
                    // door's own (origin) position.
                    var doorPos = door.Pos ?? pos;
                    var reinforcement = system.Reinforcement?.Get(doorPos);
                    if (C.ProtectReinforcedBlocks && reinforcement != null) continue;
                    if (ClaimShields(doorPos)) continue;
                    if (DoorLockedAgainstZombies(door.StoryLockedCode, door.doorBh?.handopenable ?? true,
                        door.Blockentity?.GetBehavior<BEBehaviorDoorBarLock>()?.IsLocked == true, reinforcement)) continue;
                    // Open as nobody, so the door sound reaches everyone,
                    // including the hunted player. Doors that can break when
                    // used need a player for vanilla's game-mode check.
                    bool fragile = door.Block?.Attributes?["breakOnTriggerChance"].AsFloat(0) > 0;
                    door.ToggleDoorState(fragile ? playerTarget.Player : null, true);
                    nextRouteMs = 0;
                    return;
                }
            }
    }

    // A horde zombie never opens a story-locked, bar-locked or padlocked door,
    // nor one that cannot be opened by hand (vanilla's own interaction rules).
    internal static bool DoorLockedAgainstZombies(string storyLockedCode, bool handOpenable, bool barLocked,
        BlockReinforcement reinforcement) =>
        storyLockedCode != null || !handOpenable || barLocked || reinforcement?.Locked == true;

    public override void OnEntityDespawn(EntityDespawnData reason)
    {
        path?.Stop();
        if (Api?.Side == EnumAppSide.Server)
        {
            system?.UntrackActiveZombie(this);
            system?.Population?.OnDespawn(this, reason);
        }
        base.OnEntityDespawn(reason);
    }
}
