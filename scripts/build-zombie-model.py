#!/usr/bin/env python3
"""Paint the zombie textures onto the original Last Watch zombie model.

Usage:
  python3 -I scripts/build-zombie-model.py [--relayout]

The model is the mod's own 2.0.9 zombie shape (owner preference, after trying
a model converted from a supplied asset bundle; that version is in git history
before this script was rewritten). Its geometry and animations are kept exactly
as they were; this script only

  * points every face at one texture code, "zombie", with one non-overlapping
    UV layout (--relayout rewrites the UVs and textureWidth/Height of
    assets/seventhnightzombies/shapes/entity/zombie.json; run it once after
    replacing that file with the 2.0.9 original:
    git show v2.0.9:assets/seventhnightzombies/shapes/entity/zombie.json), and
  * paints one texture per variant (zombie-<variant>.png): the concept-art
    face (deep sockets, cloudy eyes, gaping mouth), grey skin, striped shirt,
    leather shoulders, a dirty apron down the front, torn trousers, big pale
    hands and pale shoes. Types differ only by colour; the Alpha is near-black
    with red eyes.

Vintage Story creatures face -X (the vanilla wolf's neck is at lower X than
its tail; the 2.0.9 zombie's attack swings its arm to -X), so the front of
every part is its "west" face. Faces the original turns off (the hidden knife,
saw and shovel props and the empty attachment points) stay off.
"""
import json, sys
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SHAPE_OUT = ROOT / "assets/seventhnightzombies/shapes/entity/zombie.json"
TEX_DIR = ROOT / "assets/seventhnightzombies/textures/entity"
TEX_KEY = "zombie"
PX = 3              # texture pixels per UV unit: the 5-unit head gets a 15x15 face
ATLAS_W = 32        # UV units across (96 px)
FRONT, BACK = "west", "east"   # the model faces -X

def walk(elements):
    for e in elements:
        yield e
        yield from walk(e.get("children", []))

def enabled(face):
    return face.get("enabled", True) is not False

# ---------------------------------------------------------------- UV layout
# Laid out in whole texture pixels so every face starts and ends on a pixel.
def relayout(shape):
    blocks = []
    for e in walk(shape["elements"]):
        faces = e.get("faces", {})
        for fd in faces.values():
            fd["texture"] = "#" + TEX_KEY
            if enabled(fd):
                fd.pop("rotation", None)        # repainted, so no need to turn faces
        if not any(enabled(fd) for fd in faces.values()):
            for fd in faces.values():
                fd["uv"] = [0, 0, 0, 0]
            continue
        dx, dy, dz = (max(1, round((t - f) * PX)) for f, t in zip(e["from"], e["to"]))
        blocks.append((e, dx, dy, dz, 2 * dx + 2 * dz, dz + dy))
    blocks.sort(key=lambda b: (-b[5], b[0]["name"]))
    x = y = shelf = 0
    W = ATLAS_W * PX
    for e, dx, dy, dz, w, h in blocks:
        if x + w > W:
            x, y, shelf = 0, y + shelf + 1, 0
        f = e["faces"]
        def put(name, u, v, fw, fh):
            if name in f and enabled(f[name]):
                f[name]["uv"] = [u / PX, v / PX, (u + fw) / PX, (v + fh) / PX]
            elif name in f:
                f[name]["uv"] = [0, 0, 0, 0]
        put("up", x + dz, y, dx, dz)
        put("down", x + dz + dx, y, dx, dz)
        put(FRONT, x, y + dz, dz, dy)
        put("north", x + dz, y + dz, dx, dy)
        put(BACK, x + dz + dx, y + dz, dz, dy)
        put("south", x + 2 * dz + dx, y + dz, dx, dy)
        x += w + 1
        shelf = max(shelf, h)
    height = y + shelf
    height += (-height) % PX
    shape["textureWidth"], shape["textureHeight"] = ATLAS_W, height // PX
    shape["textures"] = {TEX_KEY: "seventhnightzombies:entity/zombie-normal"}
    shape["textureSizes"] = {TEX_KEY: [ATLAS_W, height // PX]}
    return shape

# ---------------------------------------------------------------- painting
# Chunky pixels and soft, muddy shading like the concept art. Detail (skull
# showing through, rips, grime, the apron, hands and shoes) is all paint.
BASE = dict(
    skin=(142, 148, 134), skin_dark=(96, 102, 92), skin_light=(170, 174, 160), rot=(104, 80, 62),
    bruise=(120, 106, 116), bone=(198, 192, 172), bone_dark=(132, 124, 106),
    socket=(44, 40, 40), eye=(206, 208, 196), mouth=(36, 22, 20), teeth=(186, 172, 120),
    blood=(104, 26, 22), blood_dark=(66, 18, 14),
    shirt=(98, 116, 126), stripe=(74, 90, 100), shirt_light=(124, 140, 148),
    leather=(98, 62, 46), leather_light=(122, 82, 62), stitch=(60, 38, 28),
    apron=(190, 184, 170), grime=(146, 138, 122), grime_dark=(98, 90, 78),
    trousers=(56, 42, 38), trousers_dark=(36, 28, 26), trousers_light=(82, 66, 58),
    boot=(140, 140, 136), boot_dark=(86, 86, 82), sole=(44, 42, 40),
    beard=(148, 144, 134), beard_dark=(98, 94, 86), hair=(78, 72, 64),
)

def tinted(base, rgb, amount):
    return tuple(round(c * (1 - amount) + t * amount) for c, t in zip(base, rgb))

CLOTH_KEYS = ("shirt", "stripe", "shirt_light", "leather", "leather_light", "apron", "grime", "grime_dark",
              "trousers", "trousers_dark", "trousers_light", "beard", "beard_dark", "hair", "boot", "boot_dark")

def variant_palette(skin, cloth_tint, amount=0.12, **extra):
    p = dict(BASE)
    p.update(skin=skin, skin_dark=tinted(skin, (0, 0, 0), 0.3), skin_light=tinted(skin, (255, 255, 255), 0.16))
    for k in CLOTH_KEYS:
        p[k] = tinted(p[k], cloth_tint, amount)
    p.update(extra)
    return p

PALETTES = {
    "normal": dict(BASE),
    "grabber": variant_palette((128, 160, 118), (90, 150, 90)),
    "hive": variant_palette((172, 158, 108), (200, 170, 80), rot=(146, 98, 34), bruise=(158, 116, 50)),
    "screamer": variant_palette((164, 140, 164), (150, 100, 150), bruise=(116, 78, 116)),
    "bloater": variant_palette((160, 164, 104), (150, 160, 80), bruise=(110, 80, 124), rot=(92, 106, 58)),
    "alpha": dict(
        skin=(30, 30, 32), skin_dark=(14, 14, 16), skin_light=(46, 46, 50), rot=(22, 16, 16), bruise=(24, 16, 22),
        bone=(80, 76, 70), bone_dark=(44, 42, 38),
        socket=(4, 4, 4), eye=(236, 46, 30), mouth=(6, 2, 2), teeth=(92, 86, 74),
        blood=(70, 6, 6), blood_dark=(40, 4, 4),
        shirt=(34, 36, 40), stripe=(22, 23, 27), shirt_light=(48, 50, 56),
        leather=(36, 26, 20), leather_light=(52, 40, 30), stitch=(18, 14, 12),
        apron=(48, 46, 44), grime=(32, 30, 28), grime_dark=(20, 18, 16),
        trousers=(22, 20, 20), trousers_dark=(10, 10, 10), trousers_light=(34, 30, 30),
        boot=(36, 36, 36), boot_dark=(18, 18, 18), sole=(8, 8, 8),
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

def grime(t, p, amount=0.35):
    """Darker toward the bottom of a face: dirt and shadow collect low down."""
    g = np.linspace(0, amount, t.h)[:, None, None]
    t.a = t.a * (1 - g) + np.array(p["grime_dark"], float) * g


def paint_head(t, p, face):
    front, back, side = face == FRONT, face == BACK, face in ("north", "south")
    W, H, R = t.w, t.h, t.rng
    t.base(p["skin"], 0.05, 0.18)
    t.spots(p["skin_dark"], 4, 1, 0.45); t.spots(p["bruise"], 2, 1, 0.4)
    if front:
        ey = H // 4 + 1                                                 # eye row, high on the face
        for i, ex in enumerate((1, W - 5)):                             # deep, bruised sockets
            t.rect(ex - (i == 0), ey - 1, ex + 4 + (i == 1), ey + 3, tinted(p["skin_dark"], p["bruise"], 0.3), 0.08)
            t.rect(ex, ey, ex + 4, ey + 3, p["socket"], 0.08)
            t.rect(ex + 1, ey, ex + 3, ey + 2, p["eye"], 0.08)          # cloudy, staring eyeball
            t.px(ex + 1 + i, ey + (1 - i), p["socket"], 0.9)            # mismatched pinprick pupils
            t.px(ex + 2 - i, ey + 1, p["blood"], 0.45)                  # bloodshot
            t.px(ex + int(R.integers(0, 4)), ey + 3, p["socket"], 0.8)  # ragged lower lid
        for x in range(W):                                              # heavy dark brow
            if R.random() < 0.8: t.px(x, ey - 2, p["skin_dark"], 0.8)
            if R.random() < 0.25: t.px(x, ey - 2, p["bone"], 0.5)       # skull showing through
        mid = W // 2
        t.px(mid - 1, ey + 3, p["socket"]); t.px(mid, ey + 3, p["socket"])          # rotted-out nose
        t.px(mid - 1, ey + 2, p["skin_dark"], 0.8); t.px(mid, ey + 2, p["skin_dark"], 0.8)
        for x in (0, 1, W - 2, W - 1):                                  # sunken cheeks over cheekbone
            t.px(x, ey + 4, p["skin_dark"], 0.7); t.px(x, ey + 3, p["bone"], 0.45)
        my = ey + 5
        t.rect(mid - 3, my, mid + 4, my + 4, p["mouth"], 0.06)          # wide gaping mouth
        for x in range(mid - 3, mid + 4):
            if (x - mid) % 2 == 0 or R.random() < 0.2:                  # gappy, crooked teeth
                t.px(x, my, p["teeth"])
                if R.random() < 0.3: t.px(x, my + 1, p["teeth"], 0.8)    # one hangs long
            if (x - mid) % 2 == 1 and R.random() < 0.6: t.px(x, my + 3, p["teeth"], 0.85)
        t.px(mid - 4, my + 1, p["blood"], 0.6); t.px(mid + 4, my + 2, p["blood"], 0.7)
        for y in range(my + 4, H):                                      # drool of blood to the chin
            t.px(mid + 3, y, p["blood_dark"], 0.6)
        t.rect(0, 0, 3, ey - 2, p["rot"], 0.12)                         # rot down one temple
        t.spots(p["grime_dark"], 3, 1, 0.35)
        for x in range(W):                                              # thin, receding hairline
            if R.random() < 0.4: t.px(x, 0, p["hair"], 0.8)
    elif face == "up":
        t.spots(p["hair"], 7, 1, 0.75); t.spots(p["bone"], 1, 1, 0.5); t.spots(p["rot"], 2, 1, 0.6)
    else:
        for x in range(W):                                              # stringy hair down the back and sides
            if R.random() < (0.7 if back else 0.4):
                for y in range(0, int(R.integers(2, H // 2 if back else H // 3))):
                    t.px(x, y, p["hair"], 0.8)
        if side:
            t.rect(W // 2 - 1, H // 2 - 1, W // 2 + 1, H // 2 + 2, p["skin_dark"], 0.06)   # ear
            t.px(W // 2 + 2, H // 4, p["bone"], 0.6)
    t.shade(0.12)

def u(n):
    return int(round(n * PX))

def paint_face(t, p, el, face):
    """Paint one face of one part of the 2.0.9 zombie (front = west, -X)."""
    n = el["name"]
    front, back, side = face == FRONT, face == BACK, face in ("north", "south")
    W, H, R = t.w, t.h, t.rng
    if n == "Head":
        paint_head(t, p, face)
    elif n == "Neck":
        t.base(p["skin"], 0.05, 0.18); t.spots(p["skin_dark"], 3, 1, 0.5)
        if front:
            for y in range(H // 2, H):                                      # blood run from the mouth
                t.px(W // 2 + 1, y, p["blood_dark"], 0.55)
        t.shade(0.16)
    elif n == "UpperTorso":
        t.base(p["shirt"], 0.05, 0.14); t.vstripes(p["stripe"], 2)
        grime(t, p, 0.2)
        if front:
            t.rect(W // 2 - 2, 0, W // 2 + 2, u(1.2), p["skin_dark"], 0.06)  # open collar
            t.rect(1, u(1.6), W - 1, H, p["apron"], 0.05)                    # apron bib
            t.spots(p["grime"], 4, 1, 0.55, (1, u(1.6), W - 1, H))
            t.spots(p["blood_dark"], 2, 1, 0.6, (1, u(1.6), W - 1, u(3.2)))
            for x in (1, W - 2):                                            # bib straps up to the shoulders
                for y in range(0, u(1.6)): t.px(x, y, p["apron"], 0.85)
        elif back:
            for y in range(H):                                              # apron straps crossing the back
                x = int(round((W - 1) * y / max(1, H - 1)))
                t.px(x, y, p["apron"], 0.8); t.px(W - 1 - x, y, p["apron"], 0.8)
        t.spots(p["grime_dark"], 3, 1, 0.5)
        t.shade(0.14)
    elif n == "LowerTorso":
        if front:
            t.base(p["apron"], 0.05, 0.16); grime(t, p, 0.35)
            t.spots(p["grime"], 4, 1, 0.55); t.spots(p["grime_dark"], 2, 1, 0.5)
        else:
            t.base(p["trousers"], 0.05, 0.14)
            if face not in ("up", "down"):
                t.rect(0, 0, W, u(0.8), p["leather"], 0.06)                 # belt
                if side: t.rect(0, u(0.8), 1, H, p["apron"], 0.05)          # apron edge
        t.shade(0.12)
    elif n.startswith("UpperArm"):
        t.base(p["shirt"], 0.05, 0.14); t.vstripes(p["stripe"], 2)
        t.spots(p["grime_dark"], 2, 1, 0.5)
        if face == "up":
            t.base(p["leather"], 0.05, 0.14)
        elif face != "down":
            t.rect(0, 0, W, u(1.8), p["leather"], 0.06)                     # leather shoulder pad
            t.rect(0, u(1.8) - 1, W, u(1.8), p["leather_light"], 0.05)
            if not side: t.px(W // 2, u(0.9), p["skin_light"], 0.7)         # rivet
        t.shade(0.14)
    elif n.startswith("LowerArm"):
        hand = u(2.6)
        if face == "down":
            t.base(p["skin"], 0.06, 0.2); t.spots(p["skin_dark"], 2, 1, 0.5)
            for x in range(1, W - 1, 2):                                    # fingertips
                for y in range(H): t.px(x, y, p["skin_dark"], 0.35)
        else:
            t.base(p["shirt"], 0.05, 0.14); t.vstripes(p["stripe"], 2)
            t.spots(p["grime_dark"], 2, 1, 0.5)
            if face != "up":
                cut = H - hand
                for x in range(W):                                          # ragged sleeve end
                    for y in range(cut - int(R.integers(0, 3)), H):
                        t.px(x, y, p["skin"], 1.0)
                hs = Tile(W, hand, R).base(p["skin"], 0.06, 0.2)            # big pale hand
                hs.spots(p["skin_dark"], 2, 1, 0.5); hs.spots(p["rot"], 1, 1, 0.5)
                t.a[cut:, :] = hs.a
                for x in range(1, W - 1, 2):                                # finger lines
                    for y in range(H - u(1.2), H): t.px(x, y, p["skin_dark"], 0.4)
        t.shade(0.14)
    elif n.startswith("UpperFoot"):                                         # thigh
        t.base(p["trousers"], 0.05, 0.18)
        t.spots(p["trousers_light"], 2, 1, 0.4); t.spots(p["trousers_dark"], 3, 1, 0.5)
        if front:
            hem = H - u(2.5)                                                # apron to just above the knee
            t.rect(0, 0, W, hem, p["apron"], 0.05); grime(t, p, 0.4)
            t.spots(p["grime"], 3, 1, 0.55, (0, 0, W, hem))
            for x in range(W):                                              # ragged split hem
                for y in range(hem - int(R.integers(0, 4)), hem):
                    t.px(x, y, p["grime_dark"], 0.85)
        elif face not in ("up", "down") and R.random() < 0.8:
            t.rip(p["skin_dark"], p["trousers_light"], 1, 3)
        t.shade(0.12)
    elif n.startswith("LowerFoot"):                                         # shin and shoe
        shoe = u(2.2)
        if face == "down":
            t.base(p["sole"], 0.05)
        elif face == "up":
            t.base(p["trousers"], 0.05, 0.14)
        else:
            t.base(p["trousers"], 0.05, 0.18)
            t.spots(p["trousers_light"], 2, 1, 0.4); t.spots(p["trousers_dark"], 3, 1, 0.5)
            if R.random() < 0.7:
                t.rip(p["skin_dark"], p["trousers_light"], 1, 3)            # grey skin through the rips
            grime(t, p, 0.35)
            cut = H - shoe
            st = Tile(W, shoe, R).base(p["boot"], 0.05, 0.16)
            st.spots(p["boot_dark"], 2, 1, 0.5)
            t.a[cut:, :] = st.a
            t.rect(0, H - 1, W, H, p["sole"], 0.05)
            t.rect(0, cut, W, cut + 1, p["boot_dark"], 0.06)                # worn shoe top
        t.shade(0.14)
    else:
        t.base(p["skin"]).shade()

def paint(shape, pal, seed):
    rng = np.random.default_rng(seed)
    tw, th = shape["textureWidth"] * PX, shape["textureHeight"] * PX
    img = np.zeros((th, tw, 4), dtype=np.uint8)
    img[..., :3] = 40; img[..., 3] = 255
    for e in walk(shape["elements"]):
        for face in sorted(e.get("faces", {})):
            fd = e["faces"][face]
            if not enabled(fd): continue
            u0, v0, u1, v1 = (int(round(c * PX)) for c in fd["uv"])
            w, h = u1 - u0, v1 - v0
            if w <= 0 or h <= 0: continue
            t = Tile(w, h, rng)
            paint_face(t, pal, e, face)
            img[v0:v1, u0:u1, :3] = np.clip(t.a, 0, 255).astype(np.uint8)
    return Image.fromarray(img, "RGBA")

# ---------------------------------------------------------------- main
def main():
    shape = json.loads(SHAPE_OUT.read_text())
    if "--relayout" in sys.argv[1:]:
        shape = relayout(shape)
        SHAPE_OUT.write_text(json.dumps(shape, indent=2) + "\n")
        print(f"wrote {SHAPE_OUT.relative_to(ROOT)} (UVs {shape['textureWidth']}x{shape['textureHeight']})")
    for variant, pal in PALETTES.items():
        img = paint(shape, pal, seed=1234)   # same seed: identical wear pattern, different colours
        out = TEX_DIR / f"zombie-{variant}.png"
        img.save(out, optimize=True)
        print(f"wrote {out.relative_to(ROOT)} {img.size}")

if __name__ == "__main__":
    main()
