using Newtonsoft.Json.Linq;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

// 2.3: the horde creature's model (assets/seventhnightzombies/shapes/entity/horde.json,
// built by scripts/build-horde-model.py from the zombie model). Ten zombie
// bodies B01..B10 in one shape; fallen bodies are removed per creature on the
// client. Loaded and animated with the engine's own Shape and ServerAnimator
// code, including the element removal path the client uses when bodies fall.
public static class HordeModelRegression
{
    static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "modinfo.json"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    static Vec3d At(ElementPose pose, double x, double y, double z)
    {
        var m = pose.AnimModelMatrix;
        return new Vec3d(m[0] * x + m[4] * y + m[8] * z + m[12],
                         m[1] * x + m[5] * y + m[9] * z + m[13],
                         m[2] * x + m[6] * y + m[10] * z + m[14]);
    }

    public static void Run(Action<bool, string> check)
    {
        string root = Root();
        string assets = Path.Combine(root, "assets");
        string json = File.ReadAllText(Path.Combine(assets, "seventhnightzombies/shapes/entity/horde.json"));
        const string shapeName = "seventhnightzombies:entity/horde";

        var warnings = new List<string>();
        var logger = Fake.Make<ILogger>((m, a) =>
        {
            if (m.Name is "Warning" or "Error") warnings.Add(m.Name + ": " + a[0] + " " + string.Join(",", ((a.Length > 1 ? a[1] as object[] : null) ?? Array.Empty<object>()).Select(x => x?.ToString())));
            return null;
        });

        Shape Load()
        {
            try { return JsonUtil.FromString<Shape>(json); } catch (Exception e) { warnings.Add(e.Message); return null; }
        }

        // ---- loads, and every keyframe element exists
        var shape = Load();
        check(shape?.Elements?.Length == HordeEntityRules.ModelBodies && shape.Animations?.Length == 7,
            "horde model: shape deserializes with 10 root bodies and 7 animations");
        shape.InitForAnimations(logger, shapeName, "head");
        check(warnings.Count == 0, "horde model: InitForAnimations reports nothing missing (" + string.Join("; ", warnings) + ")");
        check(!json.Contains("trader", StringComparison.OrdinalIgnoreCase), "horde model: no 'trader' anywhere (trader-named shapes are prey)");

        var all = new List<ShapeElement>();
        void Collect(ShapeElement[] els) { foreach (var e in els ?? Array.Empty<ShapeElement>()) { all.Add(e); Collect(e.Children); } }
        Collect(shape.Elements);
        static bool Visible(ShapeElement e) => e.FacesResolved?.Any(f => f != null && f.Enabled) == true;

        // ---- ten bodies, each the 12-part zombie body, wrappers invisible
        var rootNames = shape.Elements.Select(e => e.Name).ToArray();
        check(rootNames.SequenceEqual(Enumerable.Range(1, 10).Select(HordeEntityRules.BodyElement)), "horde model: roots are B01..B10 in order");
        foreach (var body in shape.Elements)
        {
            var parts = new List<ShapeElement>();
            void P(ShapeElement[] els) { foreach (var e in els ?? Array.Empty<ShapeElement>()) { parts.Add(e); P(e.Children); } }
            P(body.Children);
            var vis = parts.Where(Visible).Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var want = HordeEntityRules.BodyParts.Select(p => body.Name + "_" + p).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            check(!Visible(body) && vis.SequenceEqual(want) && parts.Count == want.Length,
                $"horde model: {body.Name} is an invisible wrapper around exactly the 12 zombie parts ({vis.Length} visible, {parts.Count} total)");
        }
        foreach (JObject e in JObject.Parse(json)["elements"])
        {
            bool texOk = true;
            void F(JObject el)
            {
                foreach (var f in (JObject)el["faces"])
                    if (!(f.Value["enabled"]?.Type == JTokenType.Boolean && !(bool)f.Value["enabled"]))
                        texOk &= (string)f.Value["texture"] == "#zombie";
                if (el["children"] is JArray c) foreach (JObject ch in c) F(ch);
            }
            F(e);
            check(texOk, $"horde model: {(string)e["name"]} uses the zombie texture");
        }

        // ---- the engine's joint cap (230 by default): every animated element is a joint
        check(shape.JointsById.Count is > 100 and < 230,
            $"horde model: {shape.JointsById.Count} animation joints, under the engine cap of {GlobalConstants.MaxAnimatedElements}");

        // ---- the bodies don't move in lockstep, and only the front ones attack
        var walk = shape.Animations.First(a => a.Code == "walk");
        var phases = shape.Elements.Select(b => string.Join(",", walk.KeyFrames.Where(k => k.Elements.ContainsKey(b.Name + "_UpperFootL")).Select(k => k.Frame)))
                                   .Distinct().Count();
        check(phases >= 6, $"horde model: bodies walk out of step ({phases} different walk timings)");
        var attackers = shape.Animations.First(a => a.Code == "attack").KeyFrames
            .SelectMany(k => k.Elements.Keys).Select(n => n.Split('_')[0]).Distinct().OrderBy(n => n).ToArray();
        check(attackers.Length is >= 2 and <= 4 && attackers.Contains("B01"),
            "horde model: only a few front bodies swing when it attacks (" + string.Join(",", attackers) + ")");
        foreach (var code in ZombieAttacks.Codes)
        {
            var strike = shape.Animations.First(a => a.Code == code);
            var poses = attackers.Select(b => string.Join("|", strike.KeyFrames.Where(k => k.Elements.ContainsKey(b + "_UpperArmR"))
                .Select(k => k.Frame + ":" + k.Elements[b + "_UpperArmR"].RotationZ))).Distinct().Count();
            check(poses == attackers.Length && strike.KeyFrames[^1].Frame == strike.QuantityFrames - 1,
                $"horde model: in {code} every front body strikes its own way ({poses})");
        }

        // ---- animate everything in the engine's animator
        var metas = new Dictionary<string, AnimationMetaData>
        {
            ["idle"] = new AnimationMetaData { Code = "idle", Animation = "idle", BlendMode = EnumAnimationBlendMode.Average }.Init(),
            ["walk"] = new AnimationMetaData { Code = "walk", Animation = "walk", AnimationSpeed = 0.55f, BlendMode = EnumAnimationBlendMode.Average, Weight = 5 }.Init(),
            ["attack"] = new AnimationMetaData { Code = "attack", Animation = "attack", BlendMode = EnumAnimationBlendMode.Add, Weight = 8 }.Init(),
            ["die"] = new AnimationMetaData { Code = "die", Animation = "die", BlendMode = EnumAnimationBlendMode.Average, Weight = 10 }.Init(),
        };
        (Exception err, bool finite) Animate(ServerAnimator animator, IEnumerable<ShapeElement> els, int frames, params string[] active)
        {
            var on = active.ToDictionary(k => k, k => metas[k]);
            try
            {
                for (int i = 0; i < frames; i++) animator.OnFrame(on, 1 / 30f);
                return (null, els.All(e => animator.GetPosebyName(e.Name)?.AnimModelMatrix?.All(float.IsFinite) == true));
            }
            catch (Exception e) { return (e, false); }
        }
        double[] Sz(ShapeElement e) => new[] { (e.To[0] - e.From[0]) / 16, (e.To[1] - e.From[1]) / 16, (e.To[2] - e.From[2]) / 16 };
        double Lowest(ServerAnimator animator, IEnumerable<ShapeElement> els)
        {
            double low = double.MaxValue;
            foreach (var e in els.Where(Visible))
            {
                var pose = animator.GetPosebyName(e.Name);
                if (pose?.AnimModelMatrix == null) continue;
                var s = Sz(e);
                foreach (var cx in new[] { 0, s[0] }) foreach (var cy in new[] { 0, s[1] }) foreach (var cz in new[] { 0, s[2] })
                    low = Math.Min(low, At(pose, cx, cy, cz).Y);
            }
            return low;
        }

        var anim = new ServerAnimator(() => 1.0, shape.Animations, shape.Elements, shape.JointsById, null, true);
        anim.CalculateMatrices = true;
        var r = Animate(anim, all, 120, "idle");
        check(r.err == null && r.finite, "horde model: idle runs in the engine animator (" + r.err?.Message + ")");
        double idleLow = Lowest(anim, all);
        check(idleLow > -0.04 && idleLow < 0.06, $"horde model: standing bodies rest on the ground (lowest point {idleLow:0.000})");

        // Every body faces -X (forward, the way the creature walks) and the
        // crowd is spread out around the centre body.
        var heads = new List<Vec3d>();
        foreach (var body in shape.Elements)
        {
            var head = all.First(e => e.Name == body.Name + "_Head");
            var hs = Sz(head);
            var pose = anim.GetPosebyName(head.Name);
            var face = At(pose, 0, hs[1] / 2, hs[2] / 2);
            var back = At(pose, hs[0], hs[1] / 2, hs[2] / 2);
            check(face.X < back.X - 0.2, $"horde model: {body.Name} faces forward (-X) ({face.X:0.00} < {back.X:0.00})");
            heads.Add(At(pose, hs[0] / 2, hs[1] / 2, hs[2] / 2));
        }
        double spread = heads.Max(h => Math.Sqrt((h.X - heads[0].X) * (h.X - heads[0].X) + (h.Z - heads[0].Z) * (h.Z - heads[0].Z)));
        bool apart = heads.Select((h, i) => heads.Skip(i + 1).All(o => Math.Abs(o.X - h.X) + Math.Abs(o.Z - h.Z) > 0.3)).All(x => x);
        check(spread is > 0.8 and < 2.2 && apart, $"horde model: bodies stand apart in a crowd about {spread:0.0} blocks across");

        r = Animate(anim, all, 120, "idle", "walk");
        check(r.err == null && r.finite, "horde model: walk runs in the engine animator (" + r.err?.Message + ")");
        double walkLow = Lowest(anim, all);
        check(walkLow > -0.08, $"horde model: walking bodies don't sink into the ground (lowest point {walkLow:0.000})");
        r = Animate(anim, all, 60, "idle", "walk", "attack");
        check(r.err == null && r.finite, "horde model: attack runs in the engine animator (" + r.err?.Message + ")");
        r = Animate(anim, all, 180, "die");
        check(r.err == null && r.finite, "horde model: die runs in the engine animator (" + r.err?.Message + ")");
        var b1Head = all.First(e => e.Name == "B01_Head");
        var lying = At(anim.GetPosebyName("B01_Head"), Sz(b1Head)[0] / 2, Sz(b1Head)[1] / 2, Sz(b1Head)[2] / 2);
        check(lying.Y < 0.6, $"horde model: the last body lies down when the horde dies (head y {lying.Y:0.00})");
        check(Lowest(anim, all) > -0.12, "horde model: the corpse lies on the ground, not sunk into it");

        // ---- the client path when bodies fall: remove them, re-init, animate.
        foreach (int shown in new[] { 9, 5, 1 })
        {
            warnings.Clear();
            var cut = Load();
            var hidden = HordeEntityRules.HiddenBodyElements(shown);
            cut.RemoveElements(hidden);
            cut.InitForAnimations(logger, shapeName, hidden, "head");
            var left = new List<ShapeElement>();
            void L(ShapeElement[] els) { foreach (var e in els ?? Array.Empty<ShapeElement>()) { left.Add(e); L(e.Children); } }
            L(cut.Elements);
            check(cut.Elements.Select(e => e.Name).SequenceEqual(Enumerable.Range(1, shown).Select(HordeEntityRules.BodyElement)) &&
                  left.Count(Visible) == shown * 12,
                $"horde model: with {shown} standing, exactly B01..B{shown:00} remain ({left.Count(Visible)} visible parts)");
            check(warnings.Count == 0, $"horde model: removing fallen bodies logs no engine warnings at {shown} standing (" + string.Join("; ", warnings.Take(2)) + ")");
            check(cut.JointsById.Count < shape.JointsById.Count, $"horde model: fewer joints with {shown} standing ({cut.JointsById.Count})");
            var a2 = new ServerAnimator(() => 1.0, cut.Animations, cut.Elements, cut.JointsById, null, true) { CalculateMatrices = true };
            var r2 = Animate(a2, left, 60, "idle", "walk", "attack");
            var r3 = Animate(a2, left, 150, "die");
            check(r2.err == null && r2.finite && r3.err == null && r3.finite,
                $"horde model: the {shown}-body remnant animates in the engine animator (" + (r2.err ?? r3.err)?.Message + ")");
        }

        // ---- the entity definition
        var ent = JObject.Parse(File.ReadAllText(Path.Combine(assets, "seventhnightzombies/entities/horde.json")));
        check((string)ent["code"] == HordeEntityRules.EntityCode && (string)ent["class"] == "SeventhNightHorde", "horde entity: code horde, class SeventhNightHorde");
        var client = ent["client"];
        check((string)client["shape"]["base"] == shapeName, "horde entity: uses the horde model");
        string tex = (string)client["textures"]?["zombie"]?["base"];
        check(tex != null && File.Exists(Path.Combine(assets, "seventhnightzombies/textures", tex.Split(':')[1] + ".png")), $"horde entity: texture exists ({tex})");
        check(((JArray)client["behaviors"]).Any(b => (string)b["code"] == "lastwatchhordebodies"), "horde entity: client hides fallen bodies (lastwatchhordebodies)");
        foreach (JObject a in (JArray)client["animations"])
            check(shape.Animations.Any(x => x.Code == (string)a["animation"]), $"horde entity: animation {(string)a["animation"]} exists in the model");
        var health = ((JArray)ent["server"]["behaviors"]).FirstOrDefault(b => (string)b["code"] == "health");
        check(health != null && (float)health["maxhealth"] == 200f, "horde entity: 200 health in the asset (the config applies its own value at spawn)");
        check(Math.Abs((double)ent["collisionBoxSize"]["x"] - HordeEntityRules.CollisionWidth) < 1e-4 &&
              Math.Abs((double)ent["collisionBoxSize"]["y"] - HordeEntityRules.Height) < 1e-4,
            "horde entity: collision box matches the code's fit check");
        check(File.ReadAllText(Path.Combine(assets, "seventhnightzombies/lang/en.json")).Contains("\"entity-horde\""), "horde entity: has a display name");
    }
}
