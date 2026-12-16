#!/usr/bin/env python3
"""Build the shared zombie model and its per-variant textures.

Usage:
  python3 -I scripts/build-zombie-model.py [SOURCE_SHAPE.json]

With SOURCE_SHAPE (the hand-made shape from the asset bundle), the shape is
converted and written to assets/seventhnightzombies/shapes/entity/zombie.json.
Without it, only the textures are repainted from the shape already in the repo.

Conversion (why each step exists):
  * The source model faces -Z (beard and apron on the north side). Vintage Story
    entities face +X: the renderer turns the model by yaw + 90 degrees and
    creatures walk toward (-sin yaw, -cos yaw), which is the model's +X. The
    whole model is rotated -90 degrees about Y so the face points where the
    zombie walks.
  * The source is centred on x=0, z=0. Entity models are centred on 8, 8
    (the renderer translates by -0.5 block after rotating), so it is moved there.
  * The source's arm and torso pitch used the opposite sign to the engine
    (arms would reach backwards, away from the face); rotationX is negated.
  * Keyframes in the source are absolute angles, but the engine adds keyframe
    angles to the element's rest rotation (animation version 0); they are
    converted to offsets from the rest pose.
  * Rotations are re-expressed for the rotated model exactly (matrix
    conjugation and decomposition in the engine's RotateByXYZ order).
  * The source's cap is dropped (owner request) and ~40 small detail boxes are
    added as children of the animated parts (see DETAILS).
  * UVs are re-laid out without overlaps (left and right limbs get their own
    space) and the texture is painted at 4 pixels per UV unit.
"""
import copy, json, math, sys, zlib
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SHAPE_OUT = ROOT / "assets/seventhnightzombies/shapes/entity/zombie.json"
TEX_DIR = ROOT / "assets/seventhnightzombies/textures/entity"
TEX_KEY = "zombie"
ATLAS = 64          # UV units (shape textureWidth/Height)
PX = 4              # painted pixels per UV unit (256x256 PNG)
RENAME = {}
DROP = {"TraderHat"}   # owner asked for no hat: the source's cap is left out
# The source drops the corpse 9.5 units, which sinks it ~0.2 block into the
# ground once the drop is applied correctly; 6.3 rests it on the surface.
OFFSET_OVERRIDE = {("die", "LowerTorso", 20): [0.0, -6.3, 0.0]}

# ---------------------------------------------------------------- rotation maths
def rot_xyz(ax, ay, az):
    """Matrix of Mat4f.RotateByXYZ (degrees): Rx * Ry * Rz."""
    x, y, z = (math.radians(a) for a in (ax, ay, az))
    cx, sx, cy, sy, cz, sz = math.cos(x), math.sin(x), math.cos(y), math.sin(y), math.cos(z), math.sin(z)
    rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    return rx @ ry @ rz

def decompose(m, near):
    """Euler angles (degrees) for Rx*Ry*Rz, choosing the branch nearest `near`."""
    sy = max(-1.0, min(1.0, m[0, 2]))
    cands = []
    for ay in (math.asin(sy), math.pi - math.asin(sy)):
        cy = math.cos(ay)
        if abs(cy) < 1e-9:
            continue
        ax = math.atan2(-m[1, 2] / cy, m[2, 2] / cy)
        az = math.atan2(-m[0, 1] / cy, m[0, 0] / cy)
        cands.append(tuple(math.degrees(a) for a in (ax, ay, az)))
    def wrap(a, ref):
        while a - ref > 180: a -= 360
        while a - ref < -180: a += 360
        return a
    best = None
    for c in cands:
        c = tuple(wrap(a, r) for a, r in zip(c, near))
        d = sum((a - r) ** 2 for a, r in zip(c, near))
        if best is None or d < best[0]:
            best = (d, c)
    out = tuple(0.0 if abs(a) < 1e-6 else round(a, 3) for a in best[1])
    assert np.allclose(rot_xyz(*out), m, atol=1e-4), "decomposition failed"
    return out

Q = rot_xyz(0, -90, 0)            # model rotation: -Z (face) -> +X (VS forward)
assert np.allclose(Q @ [0, 0, -1], [1, 0, 0])

def qp(p):
    return [float(round(v, 4)) + 0.0 for v in (Q @ np.array(p, dtype=float))]

def convert_angles(rx, ry, rz):
    """Source absolute angles -> angles for the rotated model (sign fix + conjugation)."""
    m = Q @ rot_xyz(-rx, ry, rz) @ Q.T
    naive = (rz * -1.0, ry, -rx)   # mapping for single-axis rotations, used to pick the branch
    return decompose(m, naive)

FACE_MAP = {"north": "east", "east": "south", "south": "west", "west": "north", "up": "up", "down": "down"}

# ---------------------------------------------------------------- shape conversion
def convert_shape(src):
    rest = {}
    def conv_el(e, offset):
        e = copy.deepcopy(e)
        name = RENAME.get(e["name"], e["name"])
        e["name"] = name
        f_raw = np.array(qp(e["from"])) + offset
        t_raw = np.array(qp(e["to"])) + offset
        lo, hi = np.minimum(f_raw, t_raw), np.maximum(f_raw, t_raw)
        e["from"], e["to"] = [round(float(v), 4) for v in lo], [round(float(v), 4) for v in hi]
        if "rotationOrigin" in e:
            e["rotationOrigin"] = [round(float(v), 4) for v in (np.array(qp(e["rotationOrigin"])) + offset)]
        rx, ry, rz = (e.pop(k, 0) or 0 for k in ("rotationX", "rotationY", "rotationZ"))
        rest[e["name"]] = (rx, ry, rz)
        nx, ny, nz = convert_angles(rx, ry, rz)
        for k, v in (("rotationX", nx), ("rotationY", ny), ("rotationZ", nz)):
            if v: e[k] = v
        e["faces"] = {FACE_MAP[f]: {"texture": "#" + TEX_KEY, "uv": [0, 0, 0, 0]} for f in e["faces"]}
        child_offset = f_raw - lo
        e["children"] = [conv_el(c, child_offset) for c in e.get("children", []) if c["name"] not in DROP]
        if not e["children"]:
            del e["children"]
        # Show the whole face, as in the concept art: the beard hangs from the
        # chin instead of covering the mouth.
        dy = {"Beard": -1.0}.get(name, 0.0)
        if dy:
            for key in ("from", "to", "rotationOrigin"):
                e[key][1] = round(e[key][1] + dy, 4)
        return e

    out = {
        "editor": {"allAngles": False, "entityTextureMode": True},
        "textureWidth": ATLAS, "textureHeight": ATLAS,
        "textureSizes": {TEX_KEY: [ATLAS, ATLAS]},
        "textures": {TEX_KEY: "seventhnightzombies:entity/zombie-normal"},
        "elements": [conv_el(e, np.array([8.0, 0.0, 8.0])) for e in src["elements"] if e["name"] not in DROP],
        "animations": [],
    }
    for a in src["animations"]:
        na = {k: v for k, v in a.items() if k != "keyframes"}
        na["keyframes"] = []
        for kf in a["keyframes"]:
            els = {}
            for n, v in kf["elements"].items():
                if n in DROP:
                    continue
                name = RENAME.get(n, n)
                bx, by, bz = rest[name]
                ax = v.get("rotationX", bx); ay = v.get("rotationY", by); az = v.get("rotationZ", bz)
                rot = any(k in v for k in ("rotationX", "rotationY", "rotationZ"))
                nv = {}
                r1 = convert_angles(ax, ay, az)
                if rot:
                    r0 = convert_angles(bx, by, bz)
                    # Keep every keyframe on the same Euler branch as the rest pose.
                    r1 = decompose(rot_xyz(*r1), r0)
                    d = [round(b - a, 3) + 0.0 for a, b in zip(r0, r1)]
                    nv.update(rotationX=d[0], rotationY=d[1], rotationZ=d[2])
                if any(k in v for k in ("offsetX", "offsetY", "offsetZ")):
                    # The engine applies a keyframe offset inside the element's
                    # rotated frame (translate after rotate). The source meant a
                    # parent-space move (e.g. the corpse dropping 9.5 to the
                    # ground), so undo this keyframe's rotation first.
                    src_off = [v.get("offsetX", 0), v.get("offsetY", 0), v.get("offsetZ", 0)]
                    src_off = OFFSET_OVERRIDE.get((a["code"], name, kf["frame"]), src_off)
                    o = rot_xyz(*r1).T @ np.array(qp(src_off))
                    nv.update(offsetX=round(float(o[0]), 4) + 0.0, offsetY=round(float(o[1]), 4) + 0.0, offsetZ=round(float(o[2]), 4) + 0.0)
                els[name] = nv
            na["keyframes"].append({"frame": kf["frame"], "elements": els})
        out["animations"].append(na)
    return out

# ---------------------------------------------------------------- extra geometry
# The source model is a dozen plain boxes. These small child boxes add the
# shapes the concept art shows (brow, nose, ears, skull showing through the
# skin, wisps of hair, beard strands, collar, apron straps, pocket
# and ragged hem, belt, sleeve cuffs, chunky hands with clawed fingers, shoes).
# Coordinates are in the parent's local frame (relative to its "from"); the
# model faces +X. They are children, so every animation moves them with their
# parent; none needs keyframes of its own.
def _box(name, f, t, rot=None, origin=None):
    e = {"name": name, "from": [float(v) for v in f], "to": [float(v) for v in t],
         "faces": {k: {"texture": "#" + TEX_KEY, "uv": [0, 0, 0, 0]}
                   for k in ("north", "east", "south", "west", "up", "down")}}
    if rot:
        e["rotationOrigin"] = [float(v) for v in (origin or [(a + b) / 2 for a, b in zip(f, t)])]
        for k, v in zip(("rotationX", "rotationY", "rotationZ"), rot):
            if v: e[k] = float(v)
    return e

DETAILS = {
    "Head": [
        _box("BrowRidge", [4.95, 3.95, 0.4], [5.4, 4.4, 4.6]),
        _box("Nose", [5.0, 2.0, 2.15], [5.5, 2.9, 2.85], rot=(0, 0, -8), origin=[5.0, 2.9, 2.5]),
        _box("LeftEar", [2.0, 2.0, -0.3], [3.0, 3.3, 0.0]),
        _box("RightEar", [2.0, 2.0, 5.0], [3.0, 3.3, 5.3]),
        # skull showing through torn skin: cheekbones, jaw, a row of teeth, bare bone on temple and crown
        _box("LeftCheekbone", [4.85, 1.8, 0.3], [5.5, 2.3, 1.75], rot=(0, 0, -6), origin=[5.0, 2.05, 1.0]),
        _box("RightCheekbone", [4.85, 1.8, 3.25], [5.5, 2.3, 4.7], rot=(0, 0, -6), origin=[5.0, 2.05, 4.0]),
        _box("UpperTeeth", [4.95, 1.45, 1.35], [5.3, 1.8, 3.65]),
        _box("Jawbone", [4.6, 0.1, 1.0], [5.4, 0.7, 4.0], rot=(0, 0, -10), origin=[4.6, 0.7, 2.5]),
        _box("SkullPatch1", [0.7, 3.0, -0.2], [2.7, 4.7, 0.0]),
        _box("SkullPatch2", [0.9, 5.5, 2.7], [2.5, 5.75, 4.3]),
        _box("SkullPatch3", [3.2, 3.4, 4.95], [4.4, 4.6, 5.15]),
        _box("HairTuft1", [0.6, 5.5, 0.7], [2.2, 5.9, 1.9], rot=(0, 15, 0)),
        _box("HairTuft2", [2.6, 5.5, 2.9], [3.9, 5.8, 4.4], rot=(0, -20, 0)),
        _box("HairTuft3", [-0.15, 3.6, 0.8], [0.25, 5.5, 4.2]),
    ],
    "Beard": [
        _box("BeardStrand1", [0.1, -1.2, 0.3], [0.8, 0.0, 1.1], rot=(0, 0, 6), origin=[0.45, 0.0, 0.7]),
        _box("BeardStrand2", [0.15, -0.7, 1.4], [0.85, 0.0, 2.2]),
        _box("BeardStrand3", [0.1, -1.6, 2.4], [0.8, 0.0, 3.1], rot=(0, 0, -5), origin=[0.45, 0.0, 2.75]),
        _box("BeardStrand4", [0.15, -0.9, 3.3], [0.8, 0.0, 3.9]),
    ],
    "UpperTorso": [
        _box("LeftCollar", [4.3, 6.7, 0.5], [4.85, 7.6, 1.9], rot=(-12, 0, 0)),
        _box("RightCollar", [4.3, 6.7, 3.6], [4.85, 7.6, 5.0], rot=(12, 0, 0)),
        _box("LeftApronStrap", [4.45, 4.3, 1.0], [4.8, 7.5, 1.5]),
        _box("RightApronStrap", [4.45, 4.3, 4.0], [4.8, 7.5, 4.5]),
    ],
    "Apron": [
        _box("ApronPocket", [0.45, 2.4, 1.0], [0.8, 4.2, 4.0]),
        _box("ApronFlap1", [0.0, -1.0, 0.2], [0.5, 0.0, 1.5], rot=(0, 0, 4), origin=[0.25, 0.0, 0.85]),
        _box("ApronFlap2", [0.0, -0.6, 2.2], [0.5, 0.0, 3.2]),
        _box("ApronFlap3", [0.0, -1.4, 3.7], [0.5, 0.0, 4.8], rot=(0, 0, -5), origin=[0.25, 0.0, 4.25]),
    ],
    "LowerTorso": [
        _box("Belt", [-0.15, 3.0, -0.15], [4.15, 3.8, 5.15]),
    ],
}
for side in ("Left", "Right"):
    DETAILS[side + "UpperArm"] = [_box(side + "SleeveCuff", [-0.2, 0.0, -0.2], [2.7, 0.9, 2.7])]
    DETAILS[side + "LowerArm"] = [
        _box(side + "Hand", [-0.15, -0.3, -0.15], [2.45, 1.4, 2.45]),
        _box(side + "Finger1", [-0.05, -1.4, 0.0], [0.6, -0.4, 0.6], rot=(0, 0, -25), origin=[0.3, -0.4, 0.3]),
        _box(side + "Finger2", [-0.05, -1.6, 0.85], [0.6, -0.4, 1.45], rot=(0, 0, -20), origin=[0.3, -0.4, 1.15]),
        _box(side + "Finger3", [-0.05, -1.3, 1.7], [0.6, -0.4, 2.3], rot=(0, 0, -28), origin=[0.3, -0.4, 2.0]),
        _box(side + "Thumb", [1.3, -1.0, 0.75], [1.9, -0.4, 1.35], rot=(0, 0, 18), origin=[1.6, -0.4, 1.05]),
    ]
    DETAILS[side + "UpperLeg"] = [
        _box(side + "KneeCap", [2.7, -0.2, 0.45], [3.15, 1.1, 1.95]),                  # knee through a torn trouser leg
        _box(side + "TrouserFlap1", [2.75, 1.1, 0.2], [3.0, 2.0, 0.9], rot=(0, 0, 12), origin=[2.75, 2.0, 0.55]),
        _box(side + "TrouserFlap2", [-0.2, 0.6, 0.6], [0.05, 2.6, 1.8]),
    ]
    DETAILS[side + "LowerLeg"] = [
        _box(side + "ShinBone", [2.55, 2.3, 0.7], [2.9, 4.4, 1.45]),                    # shin bone in a rip
        _box(side + "TrouserCuff", [-0.2, 1.4, -0.2], [2.8, 2.3, 2.4]),                 # ragged, rolled hem
        _box(side + "TrouserFlap3", [2.6, 0.9, 1.5], [2.85, 1.9, 2.1], rot=(0, 0, 10), origin=[2.6, 1.9, 1.8]),
        _box(side + "Shoe", [-0.15, 0.0, -0.15], [2.75, 1.4, 2.35]),
        _box(side + "BootWrap", [-0.22, 0.85, -0.22], [2.82, 1.2, 2.42]),
        _box(side + "ShoeToe", [2.75, 0.0, 0.05], [3.45, 1.0, 2.15]),
    ]

def add_details(shape):
    by_name = {e["name"]: e for e in walk(shape["elements"])}
    for parent, kids in DETAILS.items():
        if parent not in by_name:
            raise SystemExit(f"detail parent {parent} missing from the source shape")
        by_name[parent].setdefault("children", []).extend(copy.deepcopy(kids))
    return shape

# ---------------------------------------------------------------- UV layout
def half(v):
    return max(0.5, round(v * 2) / 2)

def walk(elements):
    for e in elements:
        yield e
        yield from walk(e.get("children", []))

def layout_uvs(shape):
    blocks = []
    for e in walk(shape["elements"]):
        dx, dy, dz = (half(t - f) for f, t in zip(e["from"], e["to"]))
        blocks.append((e, dx, dy, dz, 2 * dx + 2 * dz, dz + dy))
    blocks.sort(key=lambda b: -b[5])
    x = y = shelf = 0.0
    pad = 0.5
    for e, dx, dy, dz, w, h in blocks:
        if x + w > ATLAS:
            x, y, shelf = 0.0, y + shelf + pad, 0.0
        if y + h > ATLAS:
            raise SystemExit("UV atlas overflow")
        f = e["faces"]
        def put(name, u, v, fw, fh):
            if name in f:
                f[name]["uv"] = [u, v, u + fw, v + fh]
        put("up", x + dz, y, dx, dz)
        put("down", x + dz + dx, y, dx, dz)
        put("east", x, y + dz, dz, dy)                 # front
        put("north", x + dz, y + dz, dx, dy)
        put("west", x + dz + dx, y + dz, dz, dy)       # back
        put("south", x + 2 * dz + dx, y + dz, dx, dy)
        x += w + pad
        shelf = max(shelf, h)
    return shape

# ---------------------------------------------------------------- painting
# Painted at PX pixels per UV unit (4 -> a 256x256 PNG for the 64x64 UV atlas;
# the engine scales by the shape's textureWidth, so higher-res art is fine).
BASE = dict(
    skin=(166, 172, 160), skin_dark=(118, 126, 114), skin_light=(190, 195, 184), rot=(122, 94, 74),
    bruise=(132, 116, 124), socket=(62, 58, 56), eye=(226, 226, 214), pupil=(96, 96, 92),
    mouth=(40, 26, 24), gum=(84, 44, 40), teeth=(196, 182, 130), blood=(112, 24, 20), blood_dark=(72, 18, 14),
    shirt=(108, 134, 150), stripe=(80, 102, 118), shirt_light=(140, 162, 176),
    leather=(118, 70, 48), leather_light=(150, 98, 70), stitch=(70, 42, 28), rivet=(214, 208, 190),
    apron=(212, 208, 196), grime=(160, 152, 136), grime_dark=(108, 100, 88),
    trousers=(58, 44, 40), trousers_dark=(36, 28, 26), trousers_light=(86, 70, 62), buckle=(170, 160, 120),
    boot=(164, 164, 160), boot_dark=(104, 104, 100), sole=(52, 50, 48),
    beard=(150, 147, 138), beard_dark=(98, 95, 88), hair=(92, 84, 74),
    bone=(214, 206, 182), bone_dark=(150, 140, 116),
)

def tinted(base, rgb, amount):
    return tuple(round(c * (1 - amount) + t * amount) for c, t in zip(base, rgb))

CLOTH_KEYS = ("shirt", "stripe", "shirt_light", "leather", "leather_light", "apron", "grime", "grime_dark",
              "trousers", "trousers_dark", "trousers_light", "beard", "beard_dark", "hair",
              "boot", "boot_dark")

def variant_palette(skin, cloth_tint, amount=0.12, **extra):
    p = dict(BASE)
    p.update(skin=skin, skin_dark=tinted(skin, (0, 0, 0), 0.28), skin_light=tinted(skin, (255, 255, 255), 0.18))
    for k in CLOTH_KEYS:
        p[k] = tinted(p[k], cloth_tint, amount)
    p.update(extra)
    return p

PALETTES = {
    "normal": dict(BASE),
    "grabber": variant_palette((140, 172, 128), (90, 150, 90)),
    "hive": variant_palette((184, 170, 118), (200, 170, 80), rot=(150, 100, 34), bruise=(166, 120, 50)),
    "screamer": variant_palette((176, 150, 176), (150, 100, 150), bruise=(120, 80, 120)),
    "bloater": variant_palette((174, 176, 114), (150, 160, 80), bruise=(116, 82, 130), rot=(96, 110, 60)),
    "alpha": dict(
        skin=(28, 28, 30), skin_dark=(12, 12, 14), skin_light=(44, 44, 48), rot=(20, 16, 16), bruise=(22, 16, 22),
        socket=(4, 4, 4), eye=(236, 46, 30), pupil=(255, 150, 70),
        mouth=(4, 2, 2), gum=(40, 6, 8), teeth=(92, 86, 74), blood=(70, 6, 6), blood_dark=(40, 4, 4),
        shirt=(34, 36, 40), stripe=(22, 23, 27), shirt_light=(48, 50, 56),
        leather=(38, 28, 22), leather_light=(56, 42, 32), stitch=(18, 14, 12), rivet=(90, 86, 80),
        apron=(48, 46, 44), grime=(32, 30, 28), grime_dark=(20, 18, 16),
        trousers=(22, 20, 20), trousers_dark=(10, 10, 10), trousers_light=(34, 30, 30), buckle=(70, 66, 56),
        boot=(36, 36, 36), boot_dark=(18, 18, 18), sole=(8, 8, 8),
        beard=(34, 34, 34), beard_dark=(16, 16, 16), hair=(14, 14, 14),
        bone=(84, 80, 72), bone_dark=(46, 44, 40),
    ),
}

class Tile:
    """One face's pixels (h, w, 3), painted with a seeded RNG."""
    def __init__(self, w, h, rng):
        self.w, self.h, self.rng = w, h, rng
        self.a = np.zeros((h, w, 3))

    def base(self, color, noise=0.06, blotch=0.10):
        lo = self.rng.random((self.h // 3 + 2, self.w // 3 + 2))
        lo = np.array(Image.fromarray((lo * 255).astype(np.uint8)).resize((self.w, self.h), Image.BILINEAR)) / 255.0
        f = 1 + (lo - 0.5) * 2 * blotch + self.rng.normal(0, noise, (self.h, self.w))
        self.a = np.array(color, float) * f[..., None]
        return self

    def px(self, x, y, color, mix=1.0):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.a[y, x] = self.a[y, x] * (1 - mix) + np.array(color, float) * mix

    def rect(self, x0, y0, x1, y1, color, noise=0.05):
        for y in range(max(0, y0), min(self.h, y1)):
            for x in range(max(0, x0), min(self.w, x1)):
                self.px(x, y, np.array(color, float) * (1 + self.rng.normal(0, noise)))

    def spots(self, color, count, rmax=2, mix=0.85, area=None):
        x0, y0, x1, y1 = area or (0, 0, self.w, self.h)
        if x1 <= x0 or y1 <= y0: return
        for _ in range(count):
            cx, cy = self.rng.integers(x0, x1), self.rng.integers(y0, y1)
            r = self.rng.integers(1, rmax + 1)
            for y in range(cy - r, cy + r + 1):
                for x in range(cx - r, cx + r + 1):
                    if (x - cx) ** 2 + (y - cy) ** 2 <= r * r + self.rng.integers(0, 2):
                        self.px(x, y, color, mix)

    def vstripes(self, color, every=3, width=1):
        for x in range(1, self.w, every):
            for k in range(width):
                if x + k < self.w:
                    for y in range(self.h):
                        self.px(x + k, y, np.array(color, float) * (1 + self.rng.normal(0, 0.05)), 0.9)

    def drips(self, color, count, top=0, bottom=None, length=(2, 7)):
        bottom = bottom if bottom is not None else self.h
        for _ in range(count):
            x = int(self.rng.integers(0, self.w)); y = int(self.rng.integers(top, max(top + 1, bottom)))
            for k in range(int(self.rng.integers(*length))):
                self.px(x, y + k, color, 0.9)
                if k == 0: self.px(x + 1, y, color, 0.7)

    def folds(self, color, count):
        for _ in range(count):
            y = int(self.rng.integers(1, max(2, self.h - 1)))
            x0 = int(self.rng.integers(0, max(1, self.w // 2)))
            for x in range(x0, min(self.w, x0 + int(self.rng.integers(min(3, self.w), self.w + 1)))):
                self.px(x, y, color, 0.6)

    def tear(self, under, edge, cx=None, cy=None, w=4, h=3):
        cx = int(self.rng.integers(1, max(2, self.w - w))) if cx is None else cx
        cy = int(self.rng.integers(1, max(2, self.h - h))) if cy is None else cy
        for y in range(cy, cy + h):
            for x in range(cx, cx + w):
                inside = (x - cx - w / 2 + 0.5) ** 2 / (w / 2) ** 2 + (y - cy - h / 2 + 0.5) ** 2 / (h / 2) ** 2
                if inside <= 1.0:
                    self.px(x, y, under)
                elif inside <= 1.6:
                    self.px(x, y, edge, 0.8)

    def rip(self, under, edge, count=1, size=3):
        """Irregular torn patch: a cluster of small blobs with a frayed rim."""
        for _ in range(count):
            cx = int(self.rng.integers(1, max(2, self.w - 1))); cy = int(self.rng.integers(1, max(2, self.h - 1)))
            for _ in range(size + 1):
                x = cx + int(self.rng.integers(-size // 2, size // 2 + 1)); y = cy + int(self.rng.integers(-1, 2))
                self.px(x, y, edge, 0.8); self.px(x + 1, y, edge, 0.6); self.px(x, y + 1, edge, 0.5)
            for _ in range(size):
                x = cx + int(self.rng.integers(-size // 3, size // 3 + 1)); y = cy + int(self.rng.integers(0, 2))
                self.px(x, y, under, 0.9)

    def shade(self, edge=0.14, top_light=0.08):
        g = np.linspace(1 + top_light, 1 - top_light, self.h)[:, None, None]
        self.a *= g
        if self.w > 2 and self.h > 2:
            self.a[0, :] *= 1 - edge; self.a[-1, :] *= 1 - edge
            self.a[:, 0] *= 1 - edge; self.a[:, -1] *= 1 - edge
        return self

def detail_kind(name):
    base = name.removeprefix("Left").removeprefix("Right").rstrip("0123456789")
    return base if base in DETAIL_KINDS else None

DETAIL_KINDS = {"BrowRidge", "Nose", "Ear", "Mustache", "BeardStrand", "HairTuft", "Collar",
                "Cheekbone", "UpperTeeth", "Jawbone", "SkullPatch", "KneeCap", "ShinBone",
                "TrouserFlap", "TrouserCuff", "BootWrap",
                "ApronStrap", "ApronPocket", "ApronFlap", "Belt", "SleeveCuff", "Hand", "Finger",
                "Thumb", "Shoe", "ShoeToe"}

def paint_detail(t, p, kind, face):
    W, H, R = t.w, t.h, t.rng
    if kind in ("Nose", "Ear"):
        t.base(p["skin"], 0.06, 0.14); t.spots(p["skin_dark"], 3, 1, 0.5)
        if kind == "Nose" and face == "down": t.base(p["socket"], 0.05)
        if kind == "Ear": t.spots(p["rot"], 1, 1, 0.6)
        t.shade(0.16)
    elif kind in ("Mustache", "BeardStrand"):
        t.base(p["beard"], 0.08, 0.12)
        for x in range(0, W, 2):
            for y in range(H):
                t.px(x, y, p["beard_dark"], 0.45)
        t.rect(0, H - 1, W, H, tinted(p["beard_dark"], (0, 0, 0), 0.3), 0.05)
        t.shade(0.12)
    elif kind in ("BrowRidge", "Cheekbone", "Jawbone", "SkullPatch", "KneeCap", "ShinBone"):
        t.base(p["bone"], 0.05, 0.12)
        t.spots(p["bone_dark"], 3, 1, 0.55)
        for _ in range(2):                                                  # hairline cracks
            x, y = int(R.integers(0, W)), int(R.integers(0, H))
            for k in range(int(R.integers(2, 6))):
                t.px(x + k // 2, y + k, p["bone_dark"], 0.8)
        for x in range(W):                                                  # torn skin clinging to the edges
            for y in range(H):
                if (x in (0, W - 1) or y in (0, H - 1)) and R.random() < 0.3:
                    t.px(x, y, p["skin_dark"] if kind != "KneeCap" else p["skin"], 0.8)
        if kind == "Jawbone" and face == "east":
            for x in range(1, W - 1):                                       # lower teeth along the top edge
                if R.random() < 0.65: t.px(x, 0, p["teeth"]); t.px(x, 1, p["teeth"], 0.7)
        t.shade(0.16)
    elif kind == "UpperTeeth":
        t.base(p["teeth"], 0.06, 0.1)
        for x in range(0, W, 2):
            t.px(x, H - 1, p["mouth"], 0.8)                                 # gaps between teeth
            if R.random() < 0.3:
                for y in range(H): t.px(x + 1, y, p["mouth"], 0.85)         # a missing tooth
        t.shade(0.1)
    elif kind in ("TrouserFlap", "TrouserCuff"):
        t.base(p["trousers"], 0.06, 0.14); t.spots(p["trousers_dark"], 3, 1, 0.5)
        t.folds(p["trousers_light"], 2)
        for x in range(W):                                                  # frayed lower edge
            for y in range(H - int(R.integers(0, 3)), H):
                t.px(x, y, p["trousers_dark"], 0.85)
        t.shade(0.16)
    elif kind == "BootWrap":
        t.base(p["boot_dark"], 0.06, 0.1)
        for x in range(0, W, 3):
            t.px(x, H // 2, p["sole"], 0.6)
        t.shade(0.14)
    elif kind == "HairTuft":
        t.base(p["hair"], 0.08, 0.14)
        for x in range(0, W, 2):
            for y in range(H):
                t.px(x, y, tinted(p["hair"], (0, 0, 0), 0.35), 0.5)
        t.shade(0.12)
    elif kind in ("Collar", "SleeveCuff"):
        t.base(p["shirt_light"], 0.05, 0.1); t.vstripes(p["stripe"], 3)
        if kind == "SleeveCuff":
            for x in range(W):                                              # ragged edge
                for y in range(H - int(R.integers(0, 3)), H):
                    t.px(x, y, p["stripe"], 0.8)
        t.shade(0.16)
    elif kind in ("ApronStrap", "ApronPocket", "ApronFlap"):
        t.base(p["apron"], 0.05, 0.12)
        if kind == "ApronFlap":
            g = np.linspace(0.3, 0.7, H)[:, None, None]
            t.a = t.a * (1 - g) + np.array(p["grime"], float) * g
            t.spots(p["grime_dark"], 3, 1, 0.6)
        elif kind == "ApronPocket":
            t.rect(0, 0, W, 1, p["grime_dark"], 0.05); t.spots(p["grime"], 3, 1, 0.5)
        else:
            t.spots(p["grime"], 2, 1, 0.5)
        t.shade(0.18)
    elif kind == "Belt":
        t.base(p["leather"], 0.05, 0.1)
        for x in range(1, W, 4):
            t.px(x, H // 2, p["stitch"], 0.7)
        if face == "east": t.rect(W // 2 - 2, 0, W // 2 + 2, H, p["buckle"], 0.05)
        t.shade(0.16)
    elif kind in ("Hand", "Finger", "Thumb"):
        t.base(p["skin"], 0.07, 0.16); t.spots(p["skin_dark"], 4, 1, 0.5); t.spots(p["rot"], 1, 1, 0.5)
        if kind != "Hand" and face == "down":
            t.base(tinted(p["socket"], p["skin_dark"], 0.4), 0.06)            # dark, broken nails
        t.shade(0.16)
    elif kind in ("Shoe", "ShoeToe"):
        t.base(p["boot"], 0.05, 0.12); t.spots(p["boot_dark"], 3, 1, 0.5)
        if face == "down": t.base(p["sole"], 0.05)
        elif face != "up": t.rect(0, H - 2, W, H, p["sole"], 0.05)
        t.shade(0.16)

def paint_face(t, p, el, face):
    """Paint one element face. Front is 'east' (+X), back is 'west'."""
    n, front, back, side = el["name"], face == "east", face == "west", face in ("north", "south")
    W, H, R = t.w, t.h, t.rng
    kind = detail_kind(n)
    if kind:
        paint_detail(t, p, kind, face)
        return
    if n == "Head":
        t.base(p["skin"], blotch=0.14)
        t.spots(p["skin_dark"], 10, 2, 0.5); t.spots(p["rot"], 4, 1, 0.6); t.spots(p["bruise"], 3, 2, 0.4)
        if front:
            # The beard covers the bottom 2 px. A receding, patchy hairline on top.
            for x in range(W):
                if R.random() < 0.55:
                    for y in range(0, int(R.integers(1, 4))):
                        t.px(x, y, p["hair"], 0.8)
            for x in range(1, W - 1):                                       # heavy brow
                t.px(x, 5, p["skin_dark"], 0.7)
            for ex in (2, W - 9):                                           # wide, staring eyes in dark sockets
                for y in range(6, 14):
                    for x in range(ex, ex + 7):
                        dx, dy = (x - ex - 3) / 3.7, (y - 9.5) / 3.6
                        d = dx * dx + dy * dy
                        if d <= 1.0:
                            t.px(x, y, tinted(p["socket"], p["skin_dark"], min(1.0, d * 0.8)), 0.95)
                for y in range(7, 12):
                    for x in range(ex + 1, ex + 6):
                        dx, dy = (x - ex - 3) / 2.3, (y - 9.3) / 2.2
                        if dx * dx + dy * dy <= 1.0:
                            t.px(x, y, p["eye"], 0.95)                      # big pale, clouded eye
                for y in range(6, 14):                                      # bone showing at the socket rim
                    for x in range(ex, ex + 7):
                        dx, dy = (x - ex - 3) / 3.7, (y - 9.5) / 3.6
                        if 0.75 < dx * dx + dy * dy <= 1.2 and R.random() < 0.75:
                            t.px(x, y, p["bone"], 0.8)
                t.px(ex + 3, 9, p["pupil"], 0.8); t.px(ex + 3, 10, p["pupil"], 0.5)
                t.px(ex + 3, 13, p["skin_dark"], 0.6)
            mid = W // 2
            t.rect(mid - 1, 11, mid + 1, 14, p["skin_dark"], 0.05)          # nose bridge shadow
            t.px(mid - 2, 14, p["socket"]); t.px(mid + 1, 14, p["socket"])  # nostril holes
            t.rect(5, 15, W - 5, 20, p["mouth"], 0.08)                      # gaping mouth
            t.rect(6, 17, W - 6, 19, p["gum"], 0.12)
            for x in range(5, W - 5):                                       # crooked, yellowed teeth
                if R.random() < 0.6:
                    t.px(x, 15, p["teeth"]); t.px(x, 16, p["teeth"], 0.85)
                if R.random() < 0.35:
                    t.px(x, 19, p["teeth"], 0.9)
            for x in range(3, W - 3):                                       # straggly mustache
                if x < 5 or x >= W - 5 or R.random() < 0.3:
                    for y in range(14, 16 + int(R.integers(0, 4))):
                        t.px(x, y, p["beard"], 0.8)
            t.spots(p["blood"], 1, 1, 0.6, (W - 6, 18, W - 4, 20))
            t.rect(1, 3, 3, 8, p["rot"], 0.12)                              # rotten patch at the temple
        else:
            if face == "up":                                                # balding, scabbed scalp
                t.spots(p["hair"], 9, 2, 0.75); t.spots(p["skin_dark"], 4, 2, 0.5)
                t.spots(p["rot"], 2, 2, 0.6); t.spots(p["blood_dark"], 1, 1, 0.5)
            else:
                for x in range(W):                                          # thin, stringy hair down the back and sides
                    if R.random() < (0.7 if back else 0.45):
                        for y in range(0, int(R.integers(3, 12 if back else 7))):
                            t.px(x, y, p["hair"], 0.8)
            if side:
                t.rect(W // 2 - 1, 8, W // 2 + 2, 12, p["skin_dark"], 0.08)  # ear
                t.spots(p["blood"], 1, 1, 0.7, (0, 10, W, H))
        t.shade(0.10)
    elif n == "Beard":
        t.base(p["beard"], 0.08, 0.12)
        gap = tinted(p["beard_dark"], (0, 0, 0), 0.45)
        x = 0
        while x < W:                                                        # matted strands of varying width
            sw = int(R.integers(1, 3))
            tone = [p["beard"], tinted(p["beard"], (255, 255, 255), 0.22), p["beard"], p["beard_dark"]][int(R.integers(0, 4))]
            end = H - int(R.integers(0, 10))
            for xx in range(x, min(W, x + sw)):
                for y in range(H):
                    if y < end:
                        t.px(xx, y, np.array(tone, float) * (1 + R.normal(0, 0.07)), 0.75)
                    else:
                        t.px(xx, y, gap, 0.9)                               # ragged ends
            if x + sw < W and R.random() < 0.5:
                for y in range(int(R.integers(2, 6)), H):
                    t.px(x + sw, y, gap, 0.55)                              # parting between strands
            x += sw + (1 if R.random() < 0.4 else 0)
        t.shade(0.10)
    elif n == "UpperTorso":
        t.base(p["shirt"], 0.05, 0.10)
        t.vstripes(p["stripe"], 3); t.folds(p["stripe"], 4)
        if front:
            mid = W // 2
            for y in range(0, 8):                                           # open collar
                for x in range(mid - 4 + y // 2, mid + 4 - y // 2):
                    t.px(x, y, p["skin"])
            t.spots(p["blood_dark"], 2, 1, 0.55, (mid - 4, 3, mid + 4, 9)); t.drips(p["blood"], 1, 4, 8, (2, 4))
            t.tear(p["skin"], p["shirt_light"])
        else:
            t.tear(p["skin"], p["shirt_light"]); t.spots(p["grime_dark"], 6, 2, 0.4)
        t.shade(0.14)
    elif n == "Apron":
        t.base(p["apron"], 0.05, 0.12)
        g = np.linspace(0, 0.55, H)[:, None, None]                          # dirtier toward the hem
        t.a = t.a * (1 - g) + np.array(p["grime"], float) * g
        t.spots(p["grime_dark"], 10, 2, 0.45)
        if front:
            t.spots(p["grime_dark"], 6, 2, 0.5, (0, H // 3, W, H)); t.spots(p["blood_dark"], 1, 1, 0.5, (0, 0, W, H // 4))
            for x in range(3, W - 3):                                       # pocket seam
                t.px(x, H // 2, p["grime_dark"], 0.5)
        for x in range(W):                                                  # tattered hem
            for y in range(H - int(R.integers(1, 5)), H):
                t.px(x, y, p["grime_dark"], 0.8)
        t.shade(0.10)
    elif "ShoulderPad" in n:
        t.base(p["leather"], 0.05, 0.12)
        t.rect(0, 0, W, 2, p["leather_light"], 0.06)
        for x in range(1, W, 2):
            t.px(x, H - 2, p["stitch"])
        if face not in ("up", "down"):
            t.px(W // 2, H // 2, p["rivet"]); t.px(W // 2 + 1, H // 2, p["rivet"], 0.6)
        t.shade(0.18)
    elif "UpperArm" in n:
        t.base(p["shirt"], 0.05, 0.10)
        t.vstripes(p["stripe"], 3); t.folds(p["stripe"], 3)
        if R.random() < 0.6: t.tear(p["skin"], p["shirt_light"], w=3, h=3)
        t.shade(0.14)
    elif "LowerArm" in n:
        t.base(p["skin"], 0.06, 0.16)
        t.spots(p["skin_dark"], 6, 2, 0.5); t.spots(p["rot"], 2, 1, 0.6); t.spots(p["bruise"], 2, 2, 0.4)
        if face != "down":
            t.rect(0, 0, W, 3, p["shirt_light"], 0.06)                      # rolled cuff
            t.rect(0, 3, W, 4, p["stripe"], 0.06)
            t.rect(0, H - 5, W, H, p["skin_light"], 0.07)                   # big pale hand
            if front or face == "up":
                for x in range(2, W - 1, 3):
                    t.px(x, H - 3, p["skin_dark"], 0.7); t.px(x, H - 2, p["skin_dark"], 0.7)
            t.spots(p["grime_dark"], 2, 1, 0.5, (0, H - 6, W, H))
        else:                                                               # end of the hand (faces forward when reaching)
            t.base(p["skin_light"], 0.06, 0.12); t.spots(p["skin_dark"], 3, 1, 0.5)
            for x in range(2, W - 1, 3):
                for y in range(1, H - 1):
                    t.px(x, y, p["skin_dark"], 0.45)                        # finger gaps
        t.shade(0.12)
    elif n == "LowerTorso":
        t.base(p["trousers"], 0.05, 0.10)
        if face not in ("up", "down"):
            t.rect(0, 0, W, 3, p["leather"], 0.06); t.rect(0, 3, W, 4, p["trousers_dark"], 0.05)
            if front:
                t.rect(W // 2 - 2, 0, W // 2 + 2, 3, p["buckle"], 0.05); t.rect(W // 2 - 1, 1, W // 2 + 1, 2, p["leather"])
        t.shade(0.12)
    elif "UpperLeg" in n:
        t.base(p["trousers"], 0.05, 0.14)
        t.spots(p["trousers_light"], 4, 2, 0.4); t.spots(p["trousers_dark"], 5, 2, 0.5)
        if face not in ("up", "down") and R.random() < 0.5:
            t.rip(p["skin_dark"], p["trousers_light"], 2, 4)
        t.shade(0.12)
    elif "LowerLeg" in n:
        t.base(p["trousers"], 0.05, 0.14)
        if face == "down":
            t.base(p["sole"], 0.05)
        elif face != "up":
            top = H * 9 // 20
            t.spots(p["trousers_dark"], 4, 2, 0.5)
            if R.random() < 0.7: t.rip(p["skin_dark"], p["trousers_light"], 1, 4)
            boot = Tile(W, H - top, R).base(p["boot"], 0.05, 0.12)
            boot.spots(p["boot_dark"], 4, 1, 0.5)
            boot.rect(0, 0, W, 1, p["boot_dark"], 0.05)
            boot.rect(0, 4, W, 6, p["boot_dark"], 0.06)                     # one strap
            boot.rect(0, boot.h - 2, W, boot.h, p["sole"], 0.05)
            t.a[top:] = boot.a
        t.shade(0.12)
    else:
        t.base(p["skin"]).shade()

def paint(shape, pal, seed):
    rng = np.random.default_rng(seed)
    img = np.zeros((ATLAS * PX, ATLAS * PX, 4), dtype=np.uint8)
    for e in walk(shape["elements"]):
        for face in sorted(e["faces"]):
            u0, v0, u1, v1 = (int(round(c * PX)) for c in e["faces"][face]["uv"])
            w, h = max(1, u1 - u0), max(1, v1 - v0)
            t = Tile(w, h, rng)
            paint_face(t, pal, e, face)
            img[v0:v0 + h, u0:u0 + w, :3] = np.clip(t.a, 0, 255).astype(np.uint8)
            img[v0:v0 + h, u0:u0 + w, 3] = 255
    return Image.fromarray(img, "RGBA")

# ---------------------------------------------------------------- main
def main():
    if len(sys.argv) > 1:
        src = json.loads(Path(sys.argv[1]).read_text())
        shape = layout_uvs(add_details(convert_shape(src)))
        SHAPE_OUT.write_text(json.dumps(shape, indent=2) + "\n")
        print(f"wrote {SHAPE_OUT.relative_to(ROOT)}")
    shape = json.loads(SHAPE_OUT.read_text())
    for i, (variant, pal) in enumerate(PALETTES.items()):
        img = paint(shape, pal, seed=1234)   # same seed: identical wear pattern, different colours
        out = TEX_DIR / f"zombie-{variant}.png"
        img.save(out, optimize=True)
        print(f"wrote {out.relative_to(ROOT)} {img.size}")

if __name__ == "__main__":
    main()
