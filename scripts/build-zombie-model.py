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
  * UVs are re-laid out without overlaps (left and right limbs get their own
    space) and the texture is painted at 2 pixels per UV unit.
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
RENAME = {"TraderHat": "Hat"}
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
        e["children"] = [conv_el(c, child_offset) for c in e.get("children", [])]
        if not e["children"]:
            del e["children"]
        # Show the whole face, as in the concept art: the beard hangs from the
        # chin instead of covering the mouth, and the hat sits a little higher.
        dy = {"Beard": -1.0, "Hat": 0.5}.get(name, 0.0)
        if dy:
            for key in ("from", "to", "rotationOrigin"):
                e[key][1] = round(e[key][1] + dy, 4)
        return e

    out = {
        "editor": {"allAngles": False, "entityTextureMode": True},
        "textureWidth": ATLAS, "textureHeight": ATLAS,
        "textureSizes": {TEX_KEY: [ATLAS, ATLAS]},
        "textures": {TEX_KEY: "seventhnightzombies:entity/zombie-normal"},
        "elements": [conv_el(e, np.array([8.0, 0.0, 8.0])) for e in src["elements"]],
        "animations": [],
    }
    for a in src["animations"]:
        na = {k: v for k, v in a.items() if k != "keyframes"}
        na["keyframes"] = []
        for kf in a["keyframes"]:
            els = {}
            for n, v in kf["elements"].items():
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
    skin=(178, 184, 172), skin_dark=(126, 134, 122), skin_light=(204, 208, 198), rot=(122, 94, 74),
    bruise=(132, 116, 124), socket=(62, 58, 56), eye=(226, 226, 214), pupil=(96, 96, 92),
    mouth=(40, 26, 24), gum=(84, 44, 40), teeth=(196, 182, 130), blood=(112, 24, 20), blood_dark=(72, 18, 14),
    shirt=(108, 134, 150), stripe=(80, 102, 118), shirt_light=(140, 162, 176),
    leather=(118, 70, 48), leather_light=(150, 98, 70), stitch=(70, 42, 28), rivet=(214, 208, 190),
    apron=(212, 208, 196), grime=(160, 152, 136), grime_dark=(108, 100, 88),
    trousers=(58, 44, 40), trousers_dark=(36, 28, 26), trousers_light=(86, 70, 62), buckle=(170, 160, 120),
    boot=(164, 164, 160), boot_dark=(104, 104, 100), sole=(52, 50, 48),
    hat=(222, 220, 210), band_a=(150, 20, 24), band_b=(234, 230, 222),
    beard=(176, 172, 160), beard_dark=(118, 114, 104), hair=(92, 84, 74),
)

def tinted(base, rgb, amount):
    return tuple(round(c * (1 - amount) + t * amount) for c, t in zip(base, rgb))

CLOTH_KEYS = ("shirt", "stripe", "shirt_light", "leather", "leather_light", "apron", "grime", "grime_dark",
              "trousers", "trousers_dark", "trousers_light", "hat", "band_b", "beard", "beard_dark", "hair",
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
        hat=(42, 42, 42), band_a=(92, 10, 12), band_b=(26, 26, 26),
        beard=(34, 34, 34), beard_dark=(16, 16, 16), hair=(14, 14, 14),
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
            for x in range(x0, min(self.w, x0 + int(self.rng.integers(3, self.w + 1)))):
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

    def shade(self, edge=0.14, top_light=0.08):
        g = np.linspace(1 + top_light, 1 - top_light, self.h)[:, None, None]
        self.a *= g
        if self.w > 2 and self.h > 2:
            self.a[0, :] *= 1 - edge; self.a[-1, :] *= 1 - edge
            self.a[:, 0] *= 1 - edge; self.a[:, -1] *= 1 - edge
        return self

def paint_face(t, p, el, face):
    """Paint one element face. Front is 'east' (+X), back is 'west'."""
    n, front, back, side = el["name"], face == "east", face == "west", face in ("north", "south")
    W, H, R = t.w, t.h, t.rng
    if n == "Head":
        t.base(p["skin"], blotch=0.14)
        t.spots(p["skin_dark"], 10, 2, 0.5); t.spots(p["rot"], 4, 1, 0.6); t.spots(p["bruise"], 3, 2, 0.4)
        if front:
            # Hat covers about the top 3 px, the beard the bottom 2 px.
            t.rect(0, 3, W, 5, p["skin_dark"], 0.08)                       # shadow under the hat brim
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
            for x in range(W):                                              # stringy hair under the hat
                if R.random() < (0.75 if back else 0.55):
                    for y in range(0, int(R.integers(4, 9 if back else 7))):
                        t.px(x, y, p["hair"], 0.85)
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
        if front:
            t.drips(p["blood_dark"], 1, 2, 6, (2, 4))
        t.shade(0.10)
    elif n == "Hat":
        t.base(p["hat"], 0.04, 0.08)
        if face not in ("up", "down"):
            for y in range(2, min(H, 8)):                                   # band: three rows of small checks
                for x in range(W):
                    t.px(x, y, p["band_a"] if ((x // 2) + ((y - 2) // 2)) % 2 == 0 else p["band_b"], 0.95)
            t.rect(0, 8, W, H, tinted(p["hat"], (0, 0, 0), 0.06), 0.04)     # folded rim
            t.spots(p["grime"], 4, 1, 0.6); t.spots(p["blood"], 1, 1, 0.7)
        else:
            t.spots(p["grime"], 8, 2, 0.5); t.folds(tinted(p["hat"], (0, 0, 0), 0.15), 2)
        t.shade(0.12)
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
            t.tear(p["skin"], p["trousers_light"], w=6, h=4)
        t.shade(0.12)
    elif "LowerLeg" in n:
        t.base(p["trousers"], 0.05, 0.14)
        if face == "down":
            t.base(p["sole"], 0.05)
        elif face != "up":
            top = H * 9 // 20
            t.spots(p["trousers_dark"], 4, 2, 0.5)
            if R.random() < 0.7: t.tear(p["skin"], p["trousers_light"], cy=1, w=6, h=4)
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
        shape = layout_uvs(convert_shape(src))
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
