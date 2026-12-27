using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeventhNightZombies;

// Horde entity (2.3): one creature drawn as a crowd of zombie bodies. The
// server runs one AI, one path and one health pool; players see up to ten
// shambling zombies. Every (max health / members) damage kills one body.
// See docs/HORDE_ENTITY_DESIGN.md.
public static class HordeEntityRules
{
    // Bodies in shapes/entity/horde.json: wrapper elements B01..B10, where B01
    // is the centre body (the last to fall) and B10 the outermost.
    public const int ModelBodies = 10;
    public const string EntityCode = "horde";
    // Collision half-width: 1.2 blocks wide, so 1-wide doors and tunnels stop
    // it (it sieges them) while 2-wide gaps let it through.
    public const double FitRadius = .6;
    public const float CollisionWidth = 1.2f, Height = 1.85f;
    // Reach from the creature's centre: the front bodies stand ~1 block ahead.
    public const double MeleeReach = 2.5;

    public static string BodyElement(int index) => "B" + index.ToString("00");

    // Bodies still standing for the given health. Each body holds an equal
    // share of the maximum; a partly hurt body still stands.
    public static int MembersAlive(double health, double maxHealth, int members)
    {
        if (members <= 0 || !(maxHealth > 0) || !double.IsFinite(health) || health <= 0) return 0;
        double share = maxHealth / members;
        int alive = (int)Math.Ceiling(health / share - 1e-6);
        return Math.Clamp(alive, 0, members);
    }

    // Damage per hit: per-body damage times the bodies left, never below an
    // ordinary zombie hit.
    public static float MeleeDamage(int alive, Config c) =>
        Math.Max(c.AttackDamage, c.HordeEntityDamagePerMember * Math.Max(0, alive));

    // Whether a zone's stored population is big enough to form a horde.
    public static bool ZoneCanForm(long storedInZone, long normalsInZone, Config c) =>
        c.HordeEntityEnabled && c.HordeEntityMaxActive > 0 &&
        storedInZone >= c.HordeEntityDormantThreshold && normalsInZone >= c.HordeEntityMembers;

    // Selection box width shrinks with the crowd so a lone survivor is
    // targeted like one zombie.
    public static float SelectionWidth(int alive) => alive >= 7 ? 2.8f : alive >= 4 ? 2.0f : 1.25f;

    // The parts of each body, named "<body>_<part>" in the model (B03_Head).
    public static readonly string[] BodyParts =
    {
        "LowerTorso", "UpperTorso", "UpperArmR", "LowerArmR", "UpperArmL", "LowerArmL",
        "Neck", "Head", "UpperFootL", "LowerFootL", "UpperFootR", "LowerFootR",
    };

    // Elements to remove from the model so `shown` bodies remain: each fallen
    // body's wrapper and every part in it. The parts are listed too because
    // the engine logs a warning for each animated element that is removed
    // without being named here.
    public static string[] HiddenBodyElements(int shown)
    {
        shown = Math.Clamp(shown, 1, ModelBodies);
        var hidden = new List<string>((ModelBodies - shown) * (BodyParts.Length + 1));
        for (int i = shown + 1; i <= ModelBodies; i++)
        {
            string body = BodyElement(i);
            hidden.Add(body);
            foreach (var part in BodyParts) hidden.Add(body + "_" + part);
        }
        return hidden.ToArray();
    }
}

public sealed class HordeZombie : Zombie
{
    public const string MembersKey = "lastwatch-horde-members";
    public const string AliveKey = "lastwatch-horde-alive";
    const string MaxHealthKey = "lastwatch-horde-maxhealth";
    const string HealthAppliedKey = "lastwatch-horde-health-applied";

    public int Members => Math.Clamp(WatchedAttributes.GetInt(MembersKey, HordeEntityRules.ModelBodies),
        1, HordeEntityRules.ModelBodies);
    public int MembersAlive => Math.Clamp(WatchedAttributes.GetInt(AliveKey, Members), 0, Members);
    public override int ActiveWeight => Math.Max(1, MembersAlive);
    public override int StoredCount => MembersAlive;

    // Called before SpawnEntity: the engine initializes behaviors during the
    // spawn, so the health pool is applied in OnEntitySpawn.
    public void PrepareMembers(int members, float maxHealth)
    {
        members = Math.Clamp(members, 1, HordeEntityRules.ModelBodies);
        WatchedAttributes.SetInt(MembersKey, members);
        WatchedAttributes.SetInt(AliveKey, members);
        WatchedAttributes.SetFloat(MaxHealthKey, maxHealth);
        StopHealing();
    }

    // The engine heals every creature a little (much faster while players sleep).
    // Fallen bodies do not come back, so the healed health would make the ones
    // still standing tougher than ten zombies ever were.
    void StopHealing() => WatchedAttributes.SetFloat("regenSpeed", 0);

    public override void OnEntitySpawn()
    {
        base.OnEntitySpawn();
        if (Api?.Side != EnumAppSide.Server || WatchedAttributes.GetBool(HealthAppliedKey)) return;
        var health = GetBehavior<EntityBehaviorHealth>();
        float max = WatchedAttributes.GetFloat(MaxHealthKey, 0);
        if (health != null && max > 0)
        {
            health.BaseMaxHealth = max;
            health.UpdateMaxHealth();
            health.Health = health.MaxHealth;
        }
        WatchedAttributes.SetBool(HealthAppliedKey, true);
        ApplySelectionBox();
    }

    public override void Initialize(EntityProperties properties, ICoreAPI api, long chunkIndex)
    {
        base.Initialize(properties, api, chunkIndex);
        if (api.Side != EnumAppSide.Server) return;
        // Spawned without SpawnHorde (creative spawn item, /entity spawnat):
        // take the size and health from the settings. Saved hordes already
        // carry their members and are left alone.
        if (!WatchedAttributes.HasAttribute(MembersKey)) PrepareMembers(C.HordeEntityMembers, C.HordeEntityHealth);
        else StopHealing(); // saved before 2.10.1
        ApplySelectionBox();
    }

    void ApplySelectionBox()
    {
        float width = HordeEntityRules.SelectionWidth(Math.Max(1, MembersAlive));
        SetSelectionBox(width, 2.4f);
    }

    protected override float VariantSpeedMultiplier => C.HordeEntitySpeedMultiplier;
    protected override float MeleeDamage() => HordeEntityRules.MeleeDamage(MembersAlive, C);
    protected override double MeleeReachSquared => HordeEntityRules.MeleeReach * HordeEntityRules.MeleeReach;
    // Middle first, then just inside its own shoulders: it widens doorways and
    // tunnels it does not fit through.
    static readonly double[] CrowdLanes = [0, -(HordeEntityRules.FitRadius - .05), HordeEntityRules.FitRadius - .05];
    protected override double[] SiegeLanes => CrowdLanes;
    // It always presses like a horde-night zombie (owner decision).
    protected override double StrikeChance => C.HordeBlockBreakChance;

    public override string GetName()
    {
        const string key = "seventhnightzombies:entity-horde";
        string localized = Lang.Get(key);
        return localized == key ? "Zombie Horde" : localized;
    }

    public override bool ReceiveDamage(DamageSource damageSource, float damage)
    {
        bool received = base.ReceiveDamage(damageSource, damage);
        if (Api?.Side == EnumAppSide.Server && received) system?.NoteZombiePutDown(damageSource, UpdateMembersFromHealth());
        return received;
    }

    // Server: bodies fall as health drops. Health never rises for zombies,
    // so the count only goes down; dropping to zero is the engine's death.
    internal int UpdateMembersFromHealth()
    {
        var health = GetBehavior<EntityBehaviorHealth>();
        return health == null ? 0 : ApplyHealth(health.Health, health.MaxHealth);
    }

    // Returns how many bodies fell. Separate from the health behavior so the
    // rule is testable without a running engine.
    internal int ApplyHealth(double health, double maxHealth)
    {
        int before = MembersAlive;
        int now = HordeEntityRules.MembersAlive(health, maxHealth, Members);
        if (now >= before) return 0;
        WatchedAttributes.SetInt(AliveKey, now);
        ApplySelectionBox();
        system?.RefreshActiveWeight(this);
        if (now > 0 && World != null)
            for (int i = 0; i < before - now; i++) BodyFallsEffect();
        return before - now;
    }

    // A small blood puff and a grunt where one body drops out of the crowd.
    void BodyFallsEffect()
    {
        try
        {
            double angle = World.Rand.NextDouble() * Math.PI * 2, r = .4 + World.Rand.NextDouble() * .8;
            var at = new Vec3d(Pos.X + Math.Cos(angle) * r, Pos.Y, Pos.Z + Math.Sin(angle) * r);
            World.SpawnParticles(14f, ColorUtil.ColorFromRgba(30, 28, 170, 225),
                at.AddCopy(-.25, .1, -.25), at.AddCopy(.25, 1.2, .25),
                new Vec3f(-.1f, .04f, -.1f), new Vec3f(.1f, .2f, .1f),
                .7f, .12f, .3f, EnumParticleModel.Cube);
            World.PlaySoundAt(new AssetLocation($"seventhnightzombies:sounds/hurt{1 + World.Rand.Next(2)}"),
                at.X, at.Y, at.Z, null, .7f, 24, C.ZombieHurtSoundVolume);
        }
        catch (Exception ex) { Api.Logger.Warning("Last Watch: horde body effect failed: " + ex.Message); }
    }
}

// Client only: removes fallen bodies from the model. Uses the engine's own
// willDeleteElements list (the mechanism behind "disableElements" and
// clothing) and asks for a re-tesselation when the server's count changes.
public sealed class HordeBodiesBehavior : EntityBehavior
{
    int shown = -1;
    public HordeBodiesBehavior(Entity entity) : base(entity) { }
    public override string PropertyName() => "lastwatchhordebodies";

    int Visible()
    {
        int members = Math.Clamp(entity.WatchedAttributes.GetInt(HordeZombie.MembersKey, HordeEntityRules.ModelBodies),
            1, HordeEntityRules.ModelBodies);
        // A dead horde keeps its last body as the corpse.
        return Math.Clamp(entity.WatchedAttributes.GetInt(HordeZombie.AliveKey, members), 1, members);
    }

    public override void Initialize(EntityProperties properties, JsonObject attributes)
    {
        base.Initialize(properties, attributes);
        entity.WatchedAttributes.RegisterModifiedListener(HordeZombie.AliveKey, OnCountChanged);
        entity.WatchedAttributes.RegisterModifiedListener(HordeZombie.MembersKey, OnCountChanged);
        entity.SetSelectionBox(HordeEntityRules.SelectionWidth(Visible()), 2.4f);
    }

    void OnCountChanged()
    {
        int visible = Visible();
        entity.SetSelectionBox(HordeEntityRules.SelectionWidth(visible), 2.4f);
        if (visible != shown) entity.MarkShapeModified();
    }

    public override void OnTesselation(ref Shape entityShape, string shapePathForLogging, ref bool shapeIsCloned,
        ref string[] willDeleteElements)
    {
        shown = Visible();
        var hidden = HordeEntityRules.HiddenBodyElements(shown);
        if (hidden.Length == 0) return;
        willDeleteElements = willDeleteElements == null || willDeleteElements.Length == 0
            ? hidden : willDeleteElements.Concat(hidden).ToArray();
    }
}

public partial class SeventhNightSystem
{
    // Why a horde can't form in this zone right now (null = it can). Only
    // looks at the few loaded hordes, never scans the world.
    internal string HordeBlockedReason(WatchZone zone, int members)
    {
        if (!Settings.HordeEntityEnabled) return "horde entity disabled";
        if (SpawnsPaused) return "spawns paused";
        if (ActiveHordeCount >= Settings.HordeEntityMaxActive) return "horde limit reached";
        if (!ActiveZombieRoomFor(members)) return "active cap";
        // A per-zone daily wake limit must have room for every body.
        if (Settings.DormantReactivationPerZonePerDay > 0 && WorldDirector is LastWatchZones zones &&
            zones.ReactivatedToday(zone) + members > Settings.DormantReactivationPerZonePerDay)
            return "zone's daily wake limit";
        foreach (var horde in ActiveHordes())
            if (WatchZone.FromBlock((int)Math.Floor(horde.Pos.X), (int)Math.Floor(horde.Pos.Z), horde.Pos.Dimension) == zone)
                return "zone already has a horde";
        return null;
    }

    // Creates a horde of `members` bodies. Never touches the stored count; the
    // caller debits storage only after this returns true.
    public bool SpawnHorde(Vec3d pos, int dimension, int members)
    {
        members = Math.Clamp(members, 1, HordeEntityRules.ModelBodies);
        if (SpawnsPaused || !ActiveZombieRoomFor(members) ||
            !CanFitVariant(pos, dimension, HordeEntityRules.FitRadius, HordeEntityRules.Height)) return false;
        var type = Server.World.GetEntityType(new AssetLocation("seventhnightzombies:" + HordeEntityRules.EntityCode));
        if (type == null) { Server.Logger.Error("The Last Watch Zombies: horde entity type is missing."); return false; }
        if (Server.World.ClassRegistry.CreateEntity(type) is not HordeZombie horde) return false;
        horde.Pos.SetPos(pos);
        horde.Pos.Dimension = dimension;
        horde.Pos.Yaw = (float)(Server.World.Rand.NextDouble() * Math.PI * 2);
        horde.PrepareMembers(members, Settings.HordeEntityHealth);
        Server.World.SpawnEntity(horde);
        if (horde.EntityId > 0 && horde.Alive && !horde.IsDormant) SetActiveWeight(horde);
        Profiler.Count("spawn.hordeEntity");
        return true;
    }

    // /zombiespawn horde: a test horde a few blocks from the admin (not taken
    // from storage).
    bool TrySpawnHordeNear(Vec3d origin, int dimension)
    {
        var world = Server.World;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            double angle = world.Rand.NextDouble() * Math.PI * 2;
            double range = 5 + world.Rand.NextDouble() * 6;
            int x = (int)Math.Floor(origin.X + Math.Cos(angle) * range);
            int z = (int)Math.Floor(origin.Z + Math.Sin(angle) * range);
            for (int dy = 2; dy >= -3; dy--)
            {
                var feet = new BlockPos(x, (int)Math.Floor(origin.Y) + dy, z, dimension);
                if (world.BlockAccessor.GetChunkAtBlockPos(feet.DownCopy()) == null ||
                    !world.BlockAccessor.GetBlock(feet.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                var point = new Vec3d(x + .5, feet.Y + (GroundCover(feet) ?? 0), z + .5);
                if (Settings.ProtectClaims && (world.Claims.Get(feet)?.Length ?? 0) > 0) continue;
                if (SpawnHorde(point, dimension, Settings.HordeEntityMembers)) return true;
            }
        }
        return false;
    }
}
