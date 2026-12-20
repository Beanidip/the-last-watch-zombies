using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

// 2.3: Grabber, Hive Zombie, Screamer and Bloater are back on their own 2.0.9
// bodies and animations, wearing the new zombie face and clothes in their own
// colours (scripts/build-variant-models.py). Loaded and animated with the
// engine's own Shape and ServerAnimator code.
public static class VariantModelRegression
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

    static IEnumerable<JObject> Walk(JArray els)
    {
        foreach (JObject e in els)
        {
            yield return e;
            if (e["children"] is JArray c) foreach (var x in Walk(c)) yield return x;
        }
    }

    static bool Visible(JObject e) =>
        e["faces"] is JObject f && f.Properties().Any(p => !(p.Value["enabled"]?.Type == JTokenType.Boolean && !(bool)p.Value["enabled"]));

    public static void Run(Action<bool, string> check)
    {
        string root = Root();
        string assets = Path.Combine(root, "assets");
        string shapes = Path.Combine(assets, "seventhnightzombies/shapes/entity");
        var zombie = JObject.Parse(File.ReadAllText(Path.Combine(shapes, "zombie.json")));
        var zombieFaces = Walk((JArray)zombie["elements"]).ToDictionary(e => (string)e["name"], e => (JObject)e["faces"]);
        var bodyParts = Walk((JArray)zombie["elements"]).Where(Visible).Select(e => (string)e["name"]).ToHashSet();
        check(bodyParts.Count == 12, "variant models: the zombie body has 12 visible parts to copy from");

        var variants = new (string code, string colour, string look)[]
        {
            ("grabber", "zombie-grabber", "long body and arms"),
            ("hivezombie", "zombie-hive", "beehive head"),
            ("screamer", "zombie-screamer", "long neck"),
            ("bloater", "zombie-bloater", "wide torso"),
        };
        var metas = new Dictionary<string, AnimationMetaData>
        {
            ["idle"] = new AnimationMetaData { Code = "idle", Animation = "idle", BlendMode = EnumAnimationBlendMode.Average }.Init(),
            ["walk"] = new AnimationMetaData { Code = "walk", Animation = "walk", AnimationSpeed = 0.65f, BlendMode = EnumAnimationBlendMode.Average, Weight = 5 }.Init(),
            ["attack"] = new AnimationMetaData { Code = "attack", Animation = "attack", BlendMode = EnumAnimationBlendMode.Add, Weight = 8 }.Init(),
            ["die"] = new AnimationMetaData { Code = "die", Animation = "die", BlendMode = EnumAnimationBlendMode.Average, Weight = 10 }.Init(),
        };
        var sizes = new Dictionary<string, double>();

        foreach (var (code, colour, look) in variants)
        {
            string path = Path.Combine(shapes, code + ".json");
            check(File.Exists(path), $"{code}: has its own model again ({look})");
            if (!File.Exists(path)) continue;
            string json = File.ReadAllText(path);
            var raw = JObject.Parse(json);

            // ---- the original 2.0.9 geometry and animations (build-variant-models.py --check guards them)
            var els = Walk((JArray)raw["elements"]).ToList();
            var names = els.Select(e => (string)e["name"]).ToHashSet();
            check(bodyParts.All(names.Contains), $"{code}: keeps every zombie body part");
            check(!json.Contains("trader", StringComparison.OrdinalIgnoreCase), $"{code}: no 'trader' anywhere");

            // ---- the zombie's face and clothes on every shared part
            bool sameFaces = true; int painted = 0;
            foreach (var e in els)
            {
                string n = (string)e["name"];
                if (!zombieFaces.ContainsKey(n) || !Visible(e)) continue;
                sameFaces &= JToken.DeepEquals(e["faces"], zombieFaces[n]);
                if (bodyParts.Contains(n)) painted++;
            }
            check(sameFaces, $"{code}: shared parts use the zombie model's faces (texture and UVs)");
            int expectPainted = code == "hivezombie" ? 11 : 12;     // the beehive replaces the Hive Zombie's head
            check(painted == expectPainted, $"{code}: {painted} body parts painted with the zombie texture (want {expectPainted})");
            var textures = (JObject)raw["textures"];
            var used = els.Where(Visible).SelectMany(e => ((JObject)e["faces"]).Properties()
                .Where(p => !(p.Value["enabled"]?.Type == JTokenType.Boolean && !(bool)p.Value["enabled"]))
                .Select(p => ((string)p.Value["texture"]).TrimStart('#'))).ToHashSet();
            check(used.All(t => textures[t] != null && raw["textureSizes"]?[t] != null), $"{code}: every texture it uses is defined with a size ({string.Join(",", used)})");
            check(code == "hivezombie" ? used.SetEquals(new[] { "zombie", "skep-floor", "skep-hive", "skep-wild" }) : used.SetEquals(new[] { "zombie" }),
                $"{code}: only the zombie texture{(code == "hivezombie" ? " and the beehive" : "")}");
            if (code == "hivezombie")
                check(!Visible(els.First(e => (string)e["name"] == "Head")) && names.Contains("Skep_floor"), "hivezombie: the beehive is its head, as in 2.0.9");
            foreach (var prop in new[] { "Knife", "saw", "Shovel1" })
                check(names.Contains(prop) && !Visible(els.First(e => (string)e["name"] == prop)), $"{code}: hidden prop {prop} stays invisible");

            // ---- the entity and its spawn item
            var ent = JObject.Parse(File.ReadAllText(Path.Combine(assets, "seventhnightzombies/entities", code + ".json")));
            check((string)ent["client"]["shape"]["base"] == "seventhnightzombies:entity/" + code, $"{code}: entity uses its own model");
            var entTex = (JObject)ent["client"]["textures"];
            check((string)entTex["zombie"]?["base"] == "seventhnightzombies:entity/" + colour &&
                  File.Exists(Path.Combine(assets, "seventhnightzombies/textures/entity", colour + ".png")),
                $"{code}: keeps its own colour ({colour})");
            check(used.All(t => entTex[t] != null), $"{code}: entity defines every texture the model uses");
            check((double)ent["collisionBoxSize"]["y"] <= 1.85, $"{code}: still fits 2-high doorways (collision 1.85)");
            foreach (JObject anim in (JArray)ent["client"]["animations"])
                check(((JArray)raw["animations"]).Any(a => (string)a["code"] == (string)anim["animation"]), $"{code}: animation {(string)anim["animation"]} exists in its model");

            // ---- the engine loads and animates it
            var warnings = new List<string>();
            var logger = Fake.Make<ILogger>((m, a) => { if (m.Name is "Warning" or "Error") warnings.Add(m.Name + ": " + a[0]); return null; });
            Shape shape = null;
            try { shape = JsonUtil.FromString<Shape>(json); } catch (Exception e) { warnings.Add(e.Message); }
            check(shape?.Animations?.Length == 4, $"{code}: model deserializes with 4 animations");
            if (shape == null) continue;
            shape.InitForAnimations(logger, "seventhnightzombies:entity/" + code, "head");
            check(warnings.Count == 0, $"{code}: engine loads it without warnings ({string.Join("; ", warnings)})");
            var all = new List<ShapeElement>();
            void C(ShapeElement[] es) { foreach (var e in es ?? Array.Empty<ShapeElement>()) { all.Add(e); C(e.Children); } }
            C(shape.Elements);
            double[] Sz(ShapeElement e) => new[] { (e.To[0] - e.From[0]) / 16, (e.To[1] - e.From[1]) / 16, (e.To[2] - e.From[2]) / 16 };
            bool Shown(ShapeElement e) => e.FacesResolved?.Any(f => f != null && f.Enabled) == true;
            var animator = new ServerAnimator(() => 1.0, shape.Animations, shape.Elements, shape.JointsById, null, true) { CalculateMatrices = true };
            Exception err = null; bool finite = true;
            void Frames(int n, params string[] active)
            {
                var on = active.ToDictionary(k => k, k => metas[k]);
                try
                {
                    for (int i = 0; i < n; i++) animator.OnFrame(on, 1 / 30f);
                    finite &= all.All(e => animator.GetPosebyName(e.Name)?.AnimModelMatrix?.All(float.IsFinite) != false);
                }
                catch (Exception e) { err ??= e; }
            }
            double Lowest()
            {
                double low = double.MaxValue;
                foreach (var e in all.Where(Shown))
                {
                    var pose = animator.GetPosebyName(e.Name);
                    if (pose?.AnimModelMatrix == null) continue;
                    var s = Sz(e);
                    foreach (var cx in new[] { 0, s[0] }) foreach (var cy in new[] { 0, s[1] }) foreach (var cz in new[] { 0, s[2] })
                        low = Math.Min(low, At(pose, cx, cy, cz).Y);
                }
                return low;
            }
            double Highest()
            {
                double high = double.MinValue;
                foreach (var e in all.Where(Shown))
                {
                    var pose = animator.GetPosebyName(e.Name);
                    if (pose?.AnimModelMatrix == null) continue;
                    var s = Sz(e);
                    foreach (var cx in new[] { 0, s[0] }) foreach (var cy in new[] { 0, s[1] }) foreach (var cz in new[] { 0, s[2] })
                        high = Math.Max(high, At(pose, cx, cy, cz).Y);
                }
                return high;
            }

            Frames(120, "idle");
            double low = Lowest();
            check(low > -0.06 && low < 0.08, $"{code}: stands on the ground (lowest point {low:0.000})");
            sizes[code] = Highest();
            // Facing: the chest (and the painted face, except under the beehive) is on the -X side.
            var torso = all.First(e => e.Name == "UpperTorso");
            var ts = Sz(torso); var tp = animator.GetPosebyName("UpperTorso");
            var chestFront = At(tp, 0, ts[1] / 2, ts[2] / 2); var chestBack = At(tp, ts[0], ts[1] / 2, ts[2] / 2);
            check(chestFront.X < chestBack.X - 0.1, $"{code}: the apron side of the chest faces forward (-X)");
            if (code != "hivezombie")
            {
                var head = all.First(e => e.Name == "Head"); var hs = Sz(head); var hp = animator.GetPosebyName("Head");
                var face = At(hp, 0, hs[1] / 2, hs[2] / 2); var back = At(hp, hs[0], hs[1] / 2, hs[2] / 2);
                check(face.X < back.X - 0.2, $"{code}: the painted face points forward (-X) ({face.X:0.00} < {back.X:0.00})");
            }
            Frames(90, "idle", "walk");
            Frames(30, "idle", "walk", "attack");
            Frames(180, "die");
            check(err == null && finite, $"{code}: idle, walk, attack and die run in the engine animator ({err?.Message})");
            { double dead = Lowest(); check(dead > -0.15 && dead < 0.2, $"{code}: the corpse lies on the ground, not sunk into it or floating (lowest {dead:0.000})"); }
        }

        // The originals' look: Grabber and Screamer stand taller than the Bloater and Hive Zombie's body.
        if (sizes.Count == 4)
            check(sizes["grabber"] > 2.0 && sizes["screamer"] > 2.0, $"grabber and screamer are tall again ({sizes["grabber"]:0.00}, {sizes["screamer"]:0.00} blocks)");

        // ---- creative-menu spawn items for every creature, including the horde
        var item = JObject.Parse(File.ReadAllText(Path.Combine(assets, "seventhnightzombies/itemtypes/creature.json")));
        var states = item["variantgroups"][0]["states"].Select(t => (string)t).ToArray();
        var lang = JObject.Parse(File.ReadAllText(Path.Combine(assets, "seventhnightzombies/lang/en.json")));
        foreach (var ent in Directory.GetFiles(Path.Combine(assets, "seventhnightzombies/entities"), "*.json"))
        {
            string c = Path.GetFileNameWithoutExtension(ent);
            // Survivors copy a real player's look and gear: /zombiesurvivortest spawns one, not a creative item.
            if (c == "zombiebees" || c == "survivorzombie") continue;
            check(states.Contains(c), $"creative menu: has a spawn item for {c}");
            var shapeBase = (string)item["shapeByType"]?["*-" + c]?["base"];
            check(shapeBase != null && File.Exists(Path.Combine(assets, "seventhnightzombies/shapes", shapeBase.Split(':')[1] + ".json")), $"creative menu: {c} spawn item has a model");
            var tex = (string)item["texturesByType"]?["*-" + c]?["zombie"]?["base"];
            check(tex != null && File.Exists(Path.Combine(assets, "seventhnightzombies/textures", tex.Split(':')[1] + ".png")), $"creative menu: {c} spawn item has its colour");
            check(lang["item-creature-" + c] != null, $"creative menu: {c} spawn item has a name");
        }
        check(item["texturesByType"]?["*-hivezombie"]?["skep-hive"] != null, "creative menu: the Hive Zombie item has its beehive textures");
    }
}
