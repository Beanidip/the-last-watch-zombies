using Newtonsoft.Json.Linq;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

// 2.11: the limping walk, four attacks and the new death
// (scripts/build-zombie-animations.py), played by the engine's own animator at
// the speed of the game on every body, and the rule that picks an attack.
public static class ZombieAnimationRegression
{
    public static void Run(Action<bool, string> check)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "modinfo.json"))) dir = dir.Parent;
        string assets = Path.Combine(dir!.FullName, "assets");
        Picker(check);
        Wiring(check);

        // ---- every entity that wears one of these bodies has all four attacks
        foreach (var path in new[] { "seventhnight", "seventhnightzombies" }.SelectMany(d => Directory.GetFiles(Path.Combine(assets, d, "entities"), "*.json")))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var client = JObject.Parse(File.ReadAllText(path))["client"];
            if (((string)client["shape"]["base"]).StartsWith("game:")) continue;
            var metas = ((JArray)client["animations"]).ToDictionary(a => (string)a["code"]);
            check(ZombieAttacks.Codes.All(c => metas.ContainsKey(c) && (string)metas[c]["animation"] == c && (string)metas[c]["blendMode"] == "Add"),
                $"animations: {name} has every attack, each under its own animation code");
        }

        foreach (var body in new[] { "zombie", "grabber", "hivezombie", "screamer", "bloater" })
        {
            var rig = new Rig(Path.Combine(assets, "seventhnightzombies/shapes/entity", body + ".json"));

            // ---- the shamble: one leg steps, the other never leaves the ground
            var walk = rig.Play("walk", .65f, 5, EnumAnimationBlendMode.Average, 120).Skip(40).ToList();
            double liftR = walk.Max(f => f.FootR), liftL = walk.Max(f => f.FootL);
            check(liftR > .07 && liftL < .03, $"{body} walk: the right foot steps ({liftR:0.00}) and the left one drags ({liftL:0.00})");
            check(walk.Min(f => f.Lowest) > -.05, $"{body} walk: nothing sinks into the ground ({walk.Min(f => f.Lowest):0.000})");
            check(walk.All(f => Math.Min(f.FootL, f.FootR) < .03), $"{body} walk: a foot is always on the ground");
            double jump = walk.Zip(walk.Skip(1), (a, b) => a.Head.DistanceTo(b.Head)).Max();
            check(jump < .06, $"{body} walk: no jerk, also where the loop closes (head moves at most {jump:0.000} a frame)");

            // ---- the attacks: early, in front, feet planted, and not alike
            var strikes = new Dictionary<string, Vec3d[]>();
            foreach (var code in ZombieAttacks.Codes)
            {
                var hit = rig.Play(code, 1, 8, EnumAnimationBlendMode.Add, 60);
                var early = hit.Take(11).ToList();
                double reach = early.Max(f => f.ChestX - Math.Min(f.HandL.X, f.HandR.X));
                check(reach > .45, $"{body} {code}: a hand is out in front within a third of a second ({reach:0.00} blocks)");
                check(hit.Min(f => f.Lowest) > -.05 && hit.Max(f => Math.Max(f.FootL, f.FootR)) < .04, $"{body} {code}: both feet stay on the ground");
                strikes[code] = new[] { early[^1].HandL, early[^1].HandR, early[^1].Head };
                check(!rig.Running(code), $"{body} {code}: is over within two seconds, before the next blow (2.5 s)");
            }
            double alike = strikes.Keys.SelectMany(a => strikes.Keys.Where(b => string.CompareOrdinal(a, b) < 0)
                .Select(b => strikes[a].Zip(strikes[b], (p, q) => (double)p.DistanceTo(q)).Max())).Min();
            check(alike > .15, $"{body}: no two attacks look alike (closest pair differs by {alike:0.00} blocks)");

            // ---- the death: standing, on its knees, flat on the ground
            var die = rig.Play("die", 1, 10, EnumAnimationBlendMode.Average, 170);
            double stand = die[0].Head.Y, kneel = die[33].Head.Y, dead = die[^1].Head.Y;
            check(kneel < stand - .35 && kneel > dead + .35, $"{body} die: goes down on its knees first (head {stand:0.00}, {kneel:0.00}, {dead:0.00})");
            check(die[^1].ChestTop < .75 && die[^1].Hips < .5, $"{body} die: ends flat on the ground");
            check(die.Min(f => f.Lowest) > -.06 && die.Max(f => f.Lowest) < .06,
                $"{body} die: touches the ground all the way, never sinks or floats ({die.Min(f => f.Lowest):0.000}..{die.Max(f => f.Lowest):0.000})");
            check(die[120].Head.DistanceTo(die[^1].Head) < .005, $"{body} die: the corpse lies still");
            check(rig.Warnings.Count == 0, $"{body}: the engine has nothing to say about the animations ({string.Join("; ", rig.Warnings)})");
        }
    }

    // A real zombie striking: starts one of its entity file's attacks each time.
    static void Wiring(Action<bool, string> check)
    {
        var started = new List<string>();
        Zombie Body(params string[] codes)
        {
            var client = new EntityClientProperties(Array.Empty<Vintagestory.API.Datastructures.JsonObject>(), null);
            foreach (var c in codes) client.AnimationsByMetaCode[c] = new AnimationMetaData { Code = c, Animation = c }.Init();
            var random = new Random(3);
            var z = new Zombie { World = Fake.Make<IWorldAccessor>((m, a) => m.Name == "get_Rand" ? random : null) };
            typeof(Entity).GetProperty("Properties")!.SetValue(z, new EntityProperties { Client = client });
            z.AnimManager = Fake.Make<IAnimationManager>((m, a) => { if (m.Name == "StartAnimation") started.Add(a[0] as string); return m.ReturnType == typeof(bool) ? false : null; });
            return z;
        }
        var full = Body(ZombieAttacks.Codes);
        for (int i = 0; i < 40; i++) full.PlayAttack();
        check(started.Count == 40 && started.Distinct().Count() == 4 && started.Zip(started.Skip(1)).All(p => p.First != p.Second),
            "attack: a zombie varies its blows (" + string.Join(",", started.Distinct()) + ")");
        started.Clear();
        var survivor = Body("attack");
        survivor.PlayAttack(); survivor.PlayAttack();
        check(started.SequenceEqual(new[] { "attack", "attack" }), "attack: a body with only the plain attack plays it every time");
    }

    static void Picker(Action<bool, string> check)
    {
        var rand = new Random(7);
        var seen = new HashSet<string>();
        string last = null; bool repeated = false;
        for (int i = 0; i < 400; i++)
        {
            string next = ZombieAttacks.Pick(_ => true, _ => false, last, rand);
            repeated |= next == last;
            seen.Add(last = next);
        }
        check(seen.SetEquals(ZombieAttacks.Codes) && !repeated, "attack pick: uses all four and never the same one twice running");
        bool busy = Enumerable.Range(0, 100).Any(_ => ZombieAttacks.Pick(_ => true, c => c == ZombieAttacks.Bite, "attack", rand) == ZombieAttacks.Bite);
        check(!busy, "attack pick: never one that is still playing (the engine would ignore it)");
        check(Enumerable.Range(0, 20).All(_ => ZombieAttacks.Pick(c => c == "attack", _ => false, "attack", rand) == "attack"),
            "attack pick: a body with one attack (survivor zombies) keeps using it");
        check(ZombieAttacks.Pick(_ => true, _ => true, "attack", rand) == ZombieAttacks.Default, "attack pick: falls back to the plain attack");
    }

    record Frame(double Lowest, double FootL, double FootR, Vec3d HandL, Vec3d HandR, Vec3d Head, double ChestX, double ChestTop, double Hips);

    class Rig
    {
        readonly Shape shape;
        readonly List<ShapeElement> shown = new();
        ServerAnimator animator;
        public readonly List<string> Warnings = new();

        public Rig(string path)
        {
            shape = JsonUtil.FromString<Shape>(File.ReadAllText(path));
            var logger = Fake.Make<ILogger>((m, a) => { if (m.Name is "Warning" or "Error") Warnings.Add(a[0]?.ToString()); return null; });
            shape.InitForAnimations(logger, path, "head");
            void Collect(ShapeElement[] els)
            {
                foreach (var e in els ?? Array.Empty<ShapeElement>())
                {
                    if (e.FacesResolved?.Any(f => f != null && f.Enabled) == true) shown.Add(e);
                    Collect(e.Children);
                }
            }
            Collect(shape.Elements);
        }

        public bool Running(string code) => animator.GetAnimationState(code).Running;

        // Plays one animation over idle from the start, 30 frames a second.
        public List<Frame> Play(string code, float speed, float weight, EnumAnimationBlendMode blend, int frames)
        {
            animator = new ServerAnimator(() => 1.0, shape.Animations, shape.Elements, shape.JointsById, null, true) { CalculateMatrices = true };
            var active = new Dictionary<string, AnimationMetaData>
            {
                [code] = new AnimationMetaData { Code = code, Animation = code, AnimationSpeed = speed, Weight = weight, BlendMode = blend }.Init(),
            };
            if (blend == EnumAnimationBlendMode.Add)
                active["idle"] = new AnimationMetaData { Code = "idle", Animation = "idle", BlendMode = EnumAnimationBlendMode.Average }.Init();
            var list = new List<Frame>();
            for (int i = 0; i < frames; i++)
            {
                animator.OnFrame(active, 1 / 30f);
                list.Add(Read());
            }
            return list;
        }

        Frame Read()
        {
            double Low(string n) => Corners(n).Min(c => c.Y);
            return new Frame(shown.Min(e => Low(e.Name)), Low("LowerFootL"), Low("LowerFootR"), Hand("L"), Hand("R"), Middle("Head"),
                Middle("UpperTorso").X, Corners("UpperTorso").Max(c => c.Y), Middle("LowerTorso").Y);
        }

        ShapeElement Part(string name) => shape.GetElementByName(name);
        Vec3d Middle(string n) { var c = Corners(n); return new Vec3d(c.Average(p => p.X), c.Average(p => p.Y), c.Average(p => p.Z)); }
        Vec3d Hand(string side) { var e = Part("LowerArm" + side); return At("LowerArm" + side, (e.To[0] - e.From[0]) / 2, 0, (e.To[2] - e.From[2]) / 2); }

        List<Vec3d> Corners(string name)
        {
            var e = Part(name);
            var list = new List<Vec3d>();
            foreach (var x in new[] { 0, e.To[0] - e.From[0] }) foreach (var y in new[] { 0, e.To[1] - e.From[1] }) foreach (var z in new[] { 0, e.To[2] - e.From[2] })
                list.Add(At(name, x, y, z));
            return list;
        }

        Vec3d At(string name, double x, double y, double z)
        {
            var m = animator.GetPosebyName(name).AnimModelMatrix;
            x /= 16; y /= 16; z /= 16;
            return new Vec3d(m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13], m[2] * x + m[6] * y + m[10] * z + m[14]);
        }
    }
}
