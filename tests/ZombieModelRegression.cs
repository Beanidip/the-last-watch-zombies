using Newtonsoft.Json.Linq;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

// 2.2.2: shared zombie model (assets/seventhnightzombies/shapes/entity/zombie.json,
// built by scripts/build-zombie-model.py) and audible siege damage.
// The model is loaded and animated with the engine's own Shape and
// ServerAnimator code, the same path the game uses, so a broken shape or
// animation fails here instead of in game.
public static class ZombieModelRegression
{
    static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "modinfo.json"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    // Model-space point (block units) of an element-local point, from the animator's pose matrix.
    static Vec3d At(ElementPose pose, double x, double y, double z)
    {
        var m = pose.AnimModelMatrix;
        return new Vec3d(m[0] * x + m[4] * y + m[8] * z + m[12],
                         m[1] * x + m[5] * y + m[9] * z + m[13],
                         m[2] * x + m[6] * y + m[10] * z + m[14]);
    }

    // Minimal PNG reader (8-bit RGBA or RGB, non-interlaced): enough to look at
    // the painted zombie textures without an image library.
    static (int w, int h, byte[] rgba) ReadPng(string path)
    {
        var b = File.ReadAllBytes(path);
        int pos = 8, w = 0, h = 0, colorType = 6;
        var idat = new MemoryStream();
        while (pos < b.Length)
        {
            int len = (b[pos] << 24) | (b[pos + 1] << 16) | (b[pos + 2] << 8) | b[pos + 3];
            string type = System.Text.Encoding.ASCII.GetString(b, pos + 4, 4);
            if (type == "IHDR")
            {
                w = (b[pos + 8] << 24) | (b[pos + 9] << 16) | (b[pos + 10] << 8) | b[pos + 11];
                h = (b[pos + 12] << 24) | (b[pos + 13] << 16) | (b[pos + 14] << 8) | b[pos + 15];
                colorType = b[pos + 17];
            }
            if (type == "IDAT") idat.Write(b, pos + 8, len);
            pos += 12 + len;
        }
        int bpp = colorType == 2 ? 3 : 4, stride = w * bpp;
        idat.Position = 0;
        var raw = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(idat, System.IO.Compression.CompressionMode.Decompress)) z.CopyTo(raw);
        var d = raw.ToArray();
        var img = new byte[w * h * 4];
        var prev = new byte[stride]; var cur = new byte[stride];
        for (int y = 0; y < h; y++)
        {
            int f = d[y * (stride + 1)];
            for (int x = 0; x < stride; x++)
            {
                int a = x >= bpp ? cur[x - bpp] : 0, up = prev[x], c = x >= bpp ? prev[x - bpp] : 0;
                int v = d[y * (stride + 1) + 1 + x];
                int pr = f switch
                {
                    1 => a, 2 => up, 3 => (a + up) / 2,
                    4 => PaethSlow(a, up, c),
                    _ => 0,
                };
                cur[x] = (byte)(v + pr);
            }
            for (int x = 0; x < w; x++)
                for (int k = 0; k < 4; k++)
                    img[(y * w + x) * 4 + k] = k < bpp ? cur[x * bpp + k] : (byte)255;
            (prev, cur) = (cur, prev);
        }
        return (w, h, img);
    }

    static int PaethSlow(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    // Mean brightness of one face's UV rectangle (UV units -> texture pixels).
    static double FaceBrightness((int w, int h, byte[] rgba) tex, ShapeElementFace face, double atlas)
    {
        double sc = tex.w / atlas, sum = 0; int n = 0;
        int u0 = (int)Math.Round(face.Uv[0] * sc), v0 = (int)Math.Round(face.Uv[1] * sc);
        int u1 = (int)Math.Round(face.Uv[2] * sc), v1 = (int)Math.Round(face.Uv[3] * sc);
        for (int y = v0; y < v1; y++)
            for (int x = u0; x < u1; x++)
            {
                int i = (y * tex.w + x) * 4;
                sum += 0.299 * tex.rgba[i] + 0.587 * tex.rgba[i + 1] + 0.114 * tex.rgba[i + 2]; n++;
            }
        return n == 0 ? 0 : sum / n;
    }

    public static void Run(Action<bool, string> check)
    {
        string root = Root();
        string assets = Path.Combine(root, "assets");
        string shapePath = Path.Combine(assets, "seventhnightzombies/shapes/entity/zombie.json");
        string json = File.ReadAllText(shapePath);

        var warnings = new List<string>();
        var logger = Fake.Make<ILogger>((m, a) =>
        {
            if (m.Name is "Warning" or "Error") warnings.Add(m.Name + ": " + a[0]);
            return null;
        });

        // ---- the engine can load and prepare the shape
        Shape shape = null;
        try { shape = JsonUtil.FromString<Shape>(json); } catch (Exception e) { warnings.Add(e.Message); }
        check(shape?.Elements?.Length > 0 && shape.Animations?.Length == 7, "zombie model: shape deserializes with elements and 7 animations");
        shape.InitForAnimations(logger, "seventhnightzombies:entity/zombie");
        check(warnings.Count == 0, "zombie model: InitForAnimations reports no missing elements (" + string.Join("; ", warnings) + ")");

        var names = new HashSet<string>();
        void Collect(ShapeElement[] els) { foreach (var e in els ?? Array.Empty<ShapeElement>()) { names.Add(e.Name); Collect(e.Children); } }
        Collect(shape.Elements);
        check(!names.Any(n => n.Contains("trader", StringComparison.OrdinalIgnoreCase)) &&
              !json.Contains("trader", StringComparison.OrdinalIgnoreCase),
            "zombie model: no 'trader' anywhere (the mod treats trader-named shapes as prey)");
        foreach (var a in shape.Animations)
            foreach (var kf in a.KeyFrames)
                foreach (var el in kf.Elements.Keys)
                    check(names.Contains(el), $"zombie model: {a.Code} keyframe element {el} exists");

        // ---- 2.2.2: the owner kept the original 2.0.9 body (and, until 2.11, its animations) and
        // only took the new face and clothes texture. No hat, no beard.
        check(!names.Any(n => n.Contains("Hat", StringComparison.Ordinal)), "zombie model: no hat");
        check(!names.Any(n => n.Contains("Beard", StringComparison.Ordinal)) && !json.Contains("Beard", StringComparison.Ordinal),
            "zombie model: no beard");
        var allEls = new List<ShapeElement>();
        void All(ShapeElement[] els) { foreach (var e in els ?? Array.Empty<ShapeElement>()) { allEls.Add(e); All(e.Children); } }
        All(shape.Elements);
        static bool Visible(ShapeElement e) => e.FacesResolved?.Any(f => f != null && f.Enabled) == true;
        var visible = allEls.Where(Visible).Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var expected = new[] { "Head", "LowerArmL", "LowerArmR", "LowerFootL", "LowerFootR", "LowerTorso", "Neck",
                               "UpperArmL", "UpperArmR", "UpperFootL", "UpperFootR", "UpperTorso" }.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        check(visible.SequenceEqual(expected), "zombie model: the original 2.0.9 body, 12 visible parts (" + string.Join(",", visible) + ")");
        foreach (var prop in new[] { "Knife", "saw", "Shovel1", "ItemAnchor", "ItemAnchorL" })
            check(allEls.Any(e => e.Name == prop) && !Visible(allEls.First(e => e.Name == prop)), $"zombie model: hidden 2.0.9 prop {prop} stays invisible");
        // Size of a part in blocks, so the pose checks below sample real points
        // (face centre, hand tip, ...) whatever the proportions.
        double[] Sz(string name)
        {
            var e = allEls.First(x => x.Name == name);
            return new[] { (e.To[0] - e.From[0]) / 16, (e.To[1] - e.From[1]) / 16, (e.To[2] - e.From[2]) / 16 };
        }

        // ---- UVs inside the atlas, every face uses the one texture key
        var raw = JObject.Parse(json);
        int tw = (int)raw["textureWidth"], th = (int)raw["textureHeight"];
        bool uvOk = true, texOk = true;
        void Faces(JArray els)
        {
            foreach (JObject e in els)
            {
                foreach (var f in (JObject)e["faces"])
                {
                    if (f.Value["enabled"]?.Type == JTokenType.Boolean && !(bool)f.Value["enabled"]) continue;
                    var uv = f.Value["uv"].Select(t => (double)t).ToArray();
                    uvOk &= uv[0] >= 0 && uv[1] >= 0 && uv[2] <= tw && uv[3] <= th && uv[2] > uv[0] && uv[3] > uv[1];
                    texOk &= (string)f.Value["texture"] == "#zombie";
                }
                if (e["children"] is JArray c) Faces(c);
            }
        }
        Faces((JArray)raw["elements"]);
        check(uvOk, $"zombie model: every visible face UV is inside the {tw}x{th} atlas");
        check(texOk, "zombie model: every visible face uses texture #zombie");

        // ---- every zombie entity and spawn item uses the model and an existing texture
        // 2.3: the special zombies are back on their own 2.0.9 bodies
        // (checked in VariantModelRegression); normal and Alpha share this one.
        var codes = new[] { "zombie", "alphazombie" };
        foreach (var (domain, list) in new[] { ("seventhnightzombies", codes), ("seventhnight", new[] { "zombie", "alphazombie" }) })
            foreach (var code in list)
            {
                var ent = JObject.Parse(File.ReadAllText(Path.Combine(assets, domain, "entities", code + ".json")));
                var client = ent["client"];
                check((string)client["shape"]["base"] == "seventhnightzombies:entity/zombie", $"{domain}:{code} uses the shared zombie model");
                string tex = (string)client["textures"]?["zombie"]?["base"];
                check(tex != null && File.Exists(Path.Combine(assets, "seventhnightzombies/textures", tex.Split(':')[1] + ".png")),
                    $"{domain}:{code} has an existing #zombie texture ({tex})");
                foreach (JObject anim in (JArray)client["animations"])
                    check(shape.Animations.Any(a => a.Code == (string)anim["animation"]), $"{domain}:{code} animation {(string)anim["animation"]} exists in the model");
                check((double)ent["collisionBoxSize"]["y"] <= 1.85, $"{domain}:{code} still fits 2-high doorways");
            }
        check(File.ReadAllText(Path.Combine(assets, "seventhnightzombies/entities/alphazombie.json")).Contains("entity/zombie-alpha"),
            "alpha zombie uses the black texture");

        // ---- run every animation through the engine's animator: no exceptions, finite poses
        var animator = new ServerAnimator(() => 1.0, shape.Animations, shape.Elements, shape.JointsById, null, true);
        animator.CalculateMatrices = true;
        var metas = new Dictionary<string, AnimationMetaData>
        {
            ["idle"] = new AnimationMetaData { Code = "idle", Animation = "idle", BlendMode = EnumAnimationBlendMode.Average }.Init(),
            ["walk"] = new AnimationMetaData { Code = "walk", Animation = "walk", AnimationSpeed = 0.65f, BlendMode = EnumAnimationBlendMode.Average, Weight = 5 }.Init(),
            ["attack"] = new AnimationMetaData { Code = "attack", Animation = "attack", BlendMode = EnumAnimationBlendMode.Add, Weight = 8 }.Init(),
            ["die"] = new AnimationMetaData { Code = "die", Animation = "die", BlendMode = EnumAnimationBlendMode.Average, Weight = 10 }.Init(),
        };
        Exception animError = null;
        bool finite = true;
        void Frames(params string[] active)
        {
            var on = active.ToDictionary(k => k, k => metas[k]);
            try
            {
                // 180 frames: the death animation is 100 frames long and holds its last pose
                for (int i = 0; i < 180; i++) animator.OnFrame(on, 1 / 30f);
                foreach (var n in names)
                    finite &= animator.GetPosebyName(n)?.AnimModelMatrix?.All(float.IsFinite) == true;
            }
            catch (Exception e) { animError ??= e; }
        }

        // Which way do Vintage Story creatures face? Ask the game's own wolf: its
        // neck sits at lower X than its tail, so forward is -X. (2.2.2 first
        // shipped facing +X and walked backwards in game.)
        string vsPath = typeof(ZombieModelRegression).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(m => m.Key == "VintageStoryPath")?.Value ?? "";
        string wolfPath = Path.Combine(vsPath, "assets/survival/shapes/entity/animal/mammal/wolf/eurasian-adult.json");
        double? wolfNeckX = null, wolfTailX = null;
        if (File.Exists(wolfPath))
        {
            var wolf = JsonUtil.FromString<Shape>(File.ReadAllText(wolfPath));
            void Find(ShapeElement[] els, double ox)
            {
                foreach (var e in els ?? Array.Empty<ShapeElement>())
                {
                    double x = ox + e.From[0];
                    if (e.Name == "Neck") wolfNeckX = x;
                    if (e.Name == "Tail") wolfTailX = x;
                    Find(e.Children, x);
                }
            }
            Find(wolf.Elements, 0);
        }
        check(wolfNeckX < wolfTailX, $"vanilla convention: the 1.22.7 wolf faces -X (neck x {wolfNeckX}, tail x {wolfTailX}; {wolfPath})");

        // Rest (idle) pose: the face is in front (-X, the way Vintage Story
        // creatures walk; the owner confirmed in game that this body walks face-first).
        Frames("idle");
        var head = animator.GetPosebyName("Head");
        var torso = animator.GetPosebyName("UpperTorso");
        var hs = Sz("Head"); var ts = Sz("UpperTorso");
        var headCentre = At(head, hs[0] / 2, hs[1] / 2, hs[2] / 2);
        var chest = At(torso, ts[0] / 2, ts[1] / 2, ts[2] / 2);
        var face = At(head, 0, hs[1] / 2, hs[2] / 2);                 // centre of the painted face (west side)
        var backOfHead = At(head, hs[0], hs[1] / 2, hs[2] / 2);
        check(face.X < backOfHead.X - 0.2, $"facing: the face points forward (-X) ({face.X:0.00} < {backOfHead.X:0.00})");
        // The painted face (dark sockets and gaping mouth) must be on the head's
        // -X ("west") side, not the back of the head.
        var headEl = allEls.First(x => x.Name == "Head");
        var normalTex = ReadPng(Path.Combine(assets, "seventhnightzombies/textures/entity/zombie-normal.png"));
        double faceSide = FaceBrightness(normalTex, headEl.FacesResolved[BlockFacing.WEST.Index], shape.TextureWidth);
        double backSide = FaceBrightness(normalTex, headEl.FacesResolved[BlockFacing.EAST.Index], shape.TextureWidth);
        check(faceSide < backSide - 8, $"facing: the painted face is on the -X side of the head (brightness front {faceSide:0} vs back {backSide:0})");
        // The apron is painted on the front (-X) of the lower torso: lighter cloth than the trousers behind.
        var lowerEl = allEls.First(x => x.Name == "LowerTorso");
        double apronFront = FaceBrightness(normalTex, lowerEl.FacesResolved[BlockFacing.WEST.Index], shape.TextureWidth);
        double trouserBack = FaceBrightness(normalTex, lowerEl.FacesResolved[BlockFacing.EAST.Index], shape.TextureWidth);
        check(apronFront > trouserBack + 8, $"facing: the apron is painted on the front of the body (brightness front {apronFront:0} vs back {trouserBack:0})");
        check(Math.Abs(headCentre.Z - 0.5) < 0.1 && Math.Abs(chest.Z - 0.5) < 0.12, $"model is centred on the hitbox (head z {headCentre.Z:0.00}, chest z {chest.Z:0.00})");
        var shoulders = new Dictionary<string, Vec3d>();
        foreach (var arm in new[] { "L", "R" })
        {
            var us = Sz("UpperArm" + arm); var ls = Sz("LowerArm" + arm);
            var shoulder = At(animator.GetPosebyName("UpperArm" + arm), us[0] / 2, us[1], us[2] / 2);
            var hand = At(animator.GetPosebyName("LowerArm" + arm), ls[0] / 2, 0, ls[2] / 2);
            shoulders[arm] = shoulder;
            var torsoTop = At(torso, ts[0] / 2, ts[1], ts[2] / 2);
            check(shoulder.Y < torsoTop.Y + 0.1 && shoulder.Y > chest.Y - 0.1,
                $"arm {arm} hinges at the shoulder (shoulder y {shoulder.Y:0.00}, torso top {torsoTop.Y:0.00}, chest {chest.Y:0.00})");
            check(hand.Y < shoulder.Y - 0.3 && hand.Y > 0.3, $"arm {arm} hangs down from the shoulder (hand y {hand.Y:0.00})");
        }
        check((shoulders["L"].Z - chest.Z) * (shoulders["R"].Z - chest.Z) < 0, "the arms are on opposite sides of the torso");
        foreach (var leg in new[] { "L", "R" })
        {
            var lfs = Sz("LowerFoot" + leg);
            var foot = At(animator.GetPosebyName("LowerFoot" + leg), lfs[0] / 2, 0, lfs[2] / 2);
            check(Math.Abs(foot.Y) < 0.08, $"foot {leg} stands on the ground (y = {foot.Y:0.000})");
        }
        double LowestCorner()
        {
            double low = double.MaxValue;
            foreach (var e in allEls)
            {
                if (!Visible(e)) continue;                    // hidden tools hang off the hand
                var pose = animator.GetPosebyName(e.Name);
                if (pose?.AnimModelMatrix == null) continue;
                double sx = (e.To[0] - e.From[0]) / 16, sy = (e.To[1] - e.From[1]) / 16, sz = (e.To[2] - e.From[2]) / 16;
                foreach (var cx in new[] { 0, sx }) foreach (var cy in new[] { 0, sy }) foreach (var cz in new[] { 0, sz })
                    low = Math.Min(low, At(pose, cx, cy, cz).Y);
            }
            return low;
        }
        var idleLow = LowestCorner();
        check(idleLow > -0.03 && idleLow < 0.03, $"standing: shoes rest on the ground, nothing sinks in (lowest point {idleLow:0.000})");

        Frames("idle", "walk");
        // A third of a second in: the chop has come down in front.
        animator.OnFrame(new() { ["idle"] = metas["idle"], ["attack"] = metas["attack"] }, .3f);
        var hit = At(animator.GetPosebyName("LowerArmR"), Sz("LowerArmR")[0] / 2, 0, Sz("LowerArmR")[2] / 2);
        check(hit.X < shoulders["R"].X - 0.1, $"attack swings the right arm in front of the zombie (-X) (hand x {hit.X:0.00}, shoulder x {shoulders["R"].X:0.00})");
        Frames("die");
        var lying = At(animator.GetPosebyName("Head"), hs[0] / 2, hs[1] / 2, hs[2] / 2);
        check(lying.Y < 0.6, $"die animation lays the body down (head at y {lying.Y:0.00})");
        var deadLow = LowestCorner();
        check(deadLow > -0.12, $"die animation: the corpse lies on the ground, not sunk into it (lowest point {deadLow:0.000})");
        check(animError == null, "zombie model: idle/walk/attack/die run in the engine animator (" + animError?.Message + ")");
        check(finite, "zombie model: every animated pose matrix is finite");

        // ---- textures: one per variant, 3 px per UV unit of the shape's atlas
        foreach (var v in new[] { "normal", "alpha", "grabber", "hive", "screamer", "bloater" })
        {
            var bytes = File.ReadAllBytes(Path.Combine(assets, $"seventhnightzombies/textures/entity/zombie-{v}.png"));
            bool png = bytes.Length > 24 && bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G';
            int w = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            int h = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            check(png && w == shape.TextureWidth * 3 && h == shape.TextureHeight * 3, $"zombie-{v}.png is a {shape.TextureWidth * 3}x{shape.TextureHeight * 3} PNG ({w}x{h})");
        }

        // ---- audible siege damage
        check(SiegeSounds.ShouldPlay(ReinforcementWear.Result.Reduced), "siege sound: reinforcement worn down plays the break sound");
        check(SiegeSounds.ShouldPlay(ReinforcementWear.Result.Cleared), "siege sound: last reinforcement point removed plays the break sound");
        check(!SiegeSounds.ShouldPlay(ReinforcementWear.Result.NotReinforced), "siege sound: unreinforced blocks rely on vanilla's own break sound (no double sound)");
        check(!SiegeSounds.ShouldPlay(ReinforcementWear.Result.Failed), "siege sound: a failed wear plays nothing");
        var plank = new Block { Sounds = new BlockSounds { Break = new SoundAttributes(new AssetLocation("game:block/planks"), true) } };
        check(SiegeSounds.BreakSound(plank)?.Location?.ToString() == "game:block/planks", "siege sound: uses the block's own break sound");
        check(SiegeSounds.BreakSound(new Block { Sounds = null }) == null, "siege sound: a block without sounds is silent");
        check(SiegeSounds.BreakSound(new Block { Sounds = new BlockSounds() }) == null, "siege sound: a block without a break sound is silent");
        var bare = new Block { Sounds = new BlockSounds { Break = new SoundAttributes { Location = new AssetLocation("game:block/dirt") } } };
        var fixedUp = SiegeSounds.BreakSound(bare);
        check(fixedUp?.Pitch != null && fixedUp?.Volume != null, "siege sound: a sound with missing pitch/volume is rebuilt, never null");
        var bareDefault = new Block { Sounds = new BlockSounds { Break = default(SoundAttributes) with { Location = new AssetLocation("game:block/dirt") } } };
        var rebuilt = SiegeSounds.BreakSound(bareDefault);
        check(rebuilt?.Pitch != null && rebuilt?.Volume != null && rebuilt?.Location?.ToString() == "game:block/dirt",
            "siege sound: default() sound structs get pitch and volume curves");
        string zombieSrc = File.ReadAllText(Path.Combine(root, "src/Zombie.cs"));
        check(zombieSrc.Contains("SiegeSounds.ShouldPlay(wear)) SiegeSounds.PlayDamage(World, block, pos)"),
            "siege sound: wired into the zombie's wall strike");
    }
}
