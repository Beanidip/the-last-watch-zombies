#!/usr/bin/env python3
"""Author the zombies' walk, attacks and death (shapes/entity/*.json).

  python3 -I scripts/build-zombie-animations.py [--check]

Writes these animations into zombie.json and the four special bodies
(grabber, hivezombie, screamer, bloater); "idle" is left as it is:

  walk         a limping shamble: the right leg steps, the left one drags
  attack       overhead chop, right arm
  attackleft   wide raking swipe, left arm
  attackgrab   both arms shoot out, clutch and drag back
  attackbite   arms clamp on and the head snaps forward
  die          knees give way, a moment kneeling, then face down

Run scripts/build-horde-model.py afterwards: the horde copies zombie.json.

Each body has its own proportions, so the poses are described once and fitted
to every skeleton: planted feet are solved with the two leg joints, and the
falling body is set down on whatever part is lowest. The matrices here are the
engine's (ShapeElement.GetLocalTransformMatrix, version 0): an element turns
about its rotationOrigin by Rx*Ry*Rz and its keyframe offset moves it along its
own turned axes.

The model faces -X, its right side is -Z and 16 units are one block. So +rotZ
pitches forward (and swings a hanging limb back), +rotX leans to the left and
+rotY turns to the left.
"""
import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SHAPES = ROOT / "assets/seventhnightzombies/shapes/entity"
BODY = ["LowerTorso", "UpperTorso", "UpperArmR", "LowerArmR", "UpperArmL", "LowerArmL",
        "Neck", "Head", "UpperFootL", "LowerFootL", "UpperFootR", "LowerFootR"]

# How each body carries itself: stoop = extra forward bend of the chest,
# roll = how far it rocks from side to side, loll = how far the head hangs,
# stride = length of a step, gape = how far the legs stay apart when it falls.
STYLE = {
    "zombie": dict(stoop=0, roll=1.0, loll=1.0, stride=1.0),
    "hivezombie": dict(stoop=-3, roll=1.1, loll=.6, stride=1.0),
    "screamer": dict(stoop=-5, roll=.9, loll=.7, stride=1.0),
    "grabber": dict(stoop=-10, roll=.8, loll=1.0, stride=1.1),
    "bloater": dict(stoop=-7, roll=1.5, loll=.8, stride=.75),
}


# ---------------------------------------------------------------- matrices
def rot(x, y, z):
    sx, cx = math.sin(math.radians(x)), math.cos(math.radians(x))
    sy, cy = math.sin(math.radians(y)), math.cos(math.radians(y))
    sz, cz = math.sin(math.radians(z)), math.cos(math.radians(z))
    return [[cy * cz, -cy * sz, sy],
            [sx * sy * cz + cx * sz, cx * cz - sx * sy * sz, -sx * cy],
            [sx * sz - cx * sy * cz, sx * cz + cx * sy * sz, cx * cy]]


def mul(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)] for i in range(3)]


def app(m, v):
    return [sum(m[i][k] * v[k] for k in range(3)) for i in range(3)]


class Rig:
    """The body's parts, and where a pose puts them."""

    def __init__(self, shape):
        self.parts = {}
        self.visible = []
        self._add(shape["elements"], None)

    def _add(self, elements, parent):
        for e in elements:
            self.parts[e["name"]] = (e, parent)
            if any(f.get("enabled", True) is not False for f in e.get("faces", {}).values()):
                self.visible.append(e["name"])
            self._add(e.get("children", []), e["name"])

    def group(self, top, stop=()):
        """Visible parts at and below `top`, not entering `stop`."""
        out = []
        for name in self.visible:
            n = name
            while n is not None and n != top and n not in stop:
                n = self.parts[n][1]
            if n == top:
                out.append(name)
        return out

    def matrix(self, name, pose, cache):
        if name is None:
            return rot(0, 0, 0), [0, 0, 0]
        if name in cache:
            return cache[name]
        e, parent = self.parts[name]
        pr, pt = self.matrix(parent, pose, cache)
        k = pose.get(name, {})
        origin = e.get("rotationOrigin") or [0, 0, 0]
        r = rot(*(e.get("rotation" + a, 0) + k.get("r" + a, 0) for a in "XYZ"))
        shift = [e["from"][i] - origin[i] + k.get("o" + a, 0) for i, a in enumerate("XYZ")]
        local = app(r, shift)
        at = app(pr, [origin[i] + local[i] for i in range(3)])
        cache[name] = mul(pr, r), [pt[i] + at[i] for i in range(3)]
        return cache[name]

    def corners(self, name, pose, cache):
        r, t = self.matrix(name, pose, cache)
        e = self.parts[name][0]
        size = [e["to"][i] - e["from"][i] for i in range(3)]
        for cx in (0, size[0]):
            for cy in (0, size[1]):
                for cz in (0, size[2]):
                    p = app(r, [cx, cy, cz])
                    yield [p[i] + t[i] for i in range(3)]

    def lowest(self, names, pose):
        cache = {}
        return min(c[1] for n in names for c in self.corners(n, pose, cache))

    def sole(self, side, pose):
        """(x of the middle of the sole, height of its lowest corner)."""
        cache = {}
        name = "LowerFoot" + side
        r, t = self.matrix(name, pose, cache)
        e = self.parts[name][0]
        mid = app(r, [(e["to"][0] - e["from"][0]) / 2, 0, (e["to"][2] - e["from"][2]) / 2])
        return mid[0] + t[0], min(c[1] for c in self.corners(name, pose, cache))


def wrap(a, b, f):
    """Blend 0..1 with a smooth start and stop."""
    f = min(1, max(0, f))
    f = f * f * (3 - 2 * f)
    return a + (b - a) * f


def bisect(fn, lo, hi, steps=40):
    """Root of a function that grows from lo to hi; the nearer end if none."""
    for _ in range(steps):
        mid = (lo + hi) / 2
        if fn(mid) < 0:
            lo = mid
        else:
            hi = mid
    return (lo + hi) / 2


def add(pose, name, **values):
    k = pose.setdefault(name, {})
    for a, v in values.items():
        k[a] = k.get(a, 0) + v


def plant(rig, pose, side, x, lift):
    """Bend one leg so its sole is at x, `lift` above the ground."""
    thigh, shin = "UpperFoot" + side, "LowerFoot" + side
    # Undo the hips' lean so that the leg stays under the body.
    pose[thigh] = {"rX": -pose["LowerTorso"].get("rX", 0), "rZ": 0}
    pose[shin] = {"rZ": 0}

    def swing(angle):
        pose[thigh]["rZ"] = angle
        return rig.sole(side, pose)[0]

    def reach(knee):
        pose[shin]["rZ"] = knee
        swing(bisect(lambda a: swing(a) - x, -100, 70, 18))
        return rig.sole(side, pose)[1]
    off = reach(bisect(lambda k: reach(k) - lift, 0, 120, 16)) - lift
    if abs(off) > .25:
        raise SystemExit(f"{side} foot cannot reach x={x:.1f}: {off:.2f} off the ground")


def set_down(rig, pose, names, height=0.0):
    """Move the whole body straight up or down until `names` rest on the ground."""
    shift(rig, pose, 0, height - rig.lowest(names, pose), 0)


def shift(rig, pose, x, y, z):
    """Move the body in the world; keyframe offsets follow its own axes."""
    k = pose["LowerTorso"]
    e = rig.parts["LowerTorso"][0]
    r = rot(*(e.get("rotation" + a, 0) + k.get("r" + a, 0) for a in "XYZ"))
    for i, a in enumerate("XYZ"):
        k["o" + a] = k.get("o" + a, 0) + r[0][i] * x + r[1][i] * y + r[2][i] * z


def clear_ground(rig, pose, joint, names, way):
    """Turn `joint` just far enough that the parts hanging on it stay above ground.
    Always the same `way` (-1 up and forward, 1 back), so that neighbouring keyframes agree."""
    if rig.lowest(names, pose) >= 0:
        return
    start = pose.setdefault(joint, {}).get("rZ", 0)
    for degrees in range(1, 120):
        pose[joint]["rZ"] = start + way * degrees
        if rig.lowest(names, pose) >= 0:
            return
    raise SystemExit(f"{joint}: no way to keep it above ground")


# ---------------------------------------------------------------- walk
WALK_FRAMES = 25
WALK_KEYS = [0, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22]


def wave(p, peak):
    """+1 at phase `peak`, -1 half a cycle later."""
    return math.cos(2 * math.pi * (p - peak))


def walk_pose(rig, style, p):
    s, roll, loll = style["stride"], style["roll"], style["loll"]
    weight_left = wave(p, .74)                     # +1: all weight on the bad left leg
    pose = {
        "LowerTorso": {"rX": 1.5 * roll + 4.5 * roll * weight_left, "rY": 5 * wave(p, .95),
                       "rZ": 3 + 2 * wave(p, .62)},
        "UpperTorso": {"rX": 2 * roll * wave(p, .80), "rY": -4 - 8 * wave(p, 1.0),
                       "rZ": 15 + style["stoop"] + 4 * wave(p, .68)},
        # The head hangs to one side and always arrives a little late.
        "Neck": {"rX": -5 * loll - 4 * loll * wave(p, .86), "rY": 3 * wave(p, .1), "rZ": 5 - .3 * style["stoop"] + 3 * wave(p, .78)},
        "Head": {"rX": -7 * loll - 4 * loll * wave(p, .92), "rY": 4, "rZ": -13 - .5 * style["stoop"] + 3 * wave(p, .85)},
        # Right arm half raised and groping, left arm dangling dead.
        "UpperArmR": {"rX": 3, "rZ": -50 + 6 * wave(p, .30)},
        "LowerArmR": {"rX": 6, "rZ": -24 + 7 * wave(p, .42)},
        "UpperArmL": {"rX": -3 * weight_left, "rZ": -17 - .6 * style["stoop"] + 13 * wave(p, .12)},
        "LowerArmL": {"rX": 0, "rZ": -13 + 8 * wave(p, .25)},
    }
    shift(rig, pose, .8 * wave(p, .45), -1.15 - .6 * weight_left - .25 * wave(2 * p, 0), .9 * roll * weight_left)

    # Right foot: on the ground for 56% of the cycle, then a quick low step.
    middle = 8.6                                    # under the hips (x 8), a little behind
    speed = 12 * s / .56                            # both soles pass the ground at one speed
    if p < .56:
        right, lift_r = middle - 6 * s + speed * p, 0
    else:
        f = (p - .56) / .44
        right, lift_r = wrap(middle + 6 * s, middle - 6 * s, f), 2.0 * math.sin(math.pi * f) ** 1.3
    # Left foot: carries weight only briefly, then is hauled along the ground.
    q = (p - .52) % 1
    if q < .42:
        left = middle - 2.7 * s + speed * q
    else:
        f = (q - .42) / .58
        left = wrap(middle - 2.7 * s + speed * .42, middle - 2.7 * s, f ** 1.25)
    plant(rig, pose, "R", right, lift_r)
    plant(rig, pose, "L", left, 0)
    add(pose, "UpperFootL", rY=6)                   # the dragged foot turns out
    return pose


# ---------------------------------------------------------------- attacks
def key(hip, chest, neck, head, r, rl, l, ll, step=(0, 0)):
    """One attack pose. hip = (forward, down, yaw, pitch); the others are
    (rX, rY, rZ); step = how far the right and left foot move forward."""
    return dict(hip=hip, chest=chest, neck=neck, head=head, r=r, rl=rl, l=l, ll=ll, step=step)


REST = key((0, 0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0))
# Damage lands when the animation starts, so every blow strikes within about a
# quarter of a second and spends the rest of its time on the follow-through.
ATTACKS = {
    "attack": ("Attack", 26, [
        (0, key((-.5, .2, -5, -2), (-4, -14, -6), (0, 6, -2), (0, 4, 0), (-14, 0, -165), (0, 0, -55), (0, 0, -18), (0, 0, -30))),
        (3, key((-.5, .3, -5, -2), (-4, -15, -8), (0, 6, -2), (0, 4, 0), (-14, 0, -172), (0, 0, -62), (0, 0, -14), (0, 0, -34))),
        (7, key((2.2, 1.3, 6, 4), (3, 16, 20), (0, -6, 2), (-4, -6, -12), (4, 0, -68), (0, 0, -12), (0, 0, 12), (0, 0, -30), (3, 0))),
        (10, key((2.5, 1.6, 7, 5), (4, 20, 26), (0, -8, 2), (-6, -6, -14), (10, 0, -30), (0, 0, -14), (0, 0, 16), (0, 0, -24), (3, 0))),
        (16, key((1.8, 1.3, 5, 4), (3, 14, 20), (0, -5, 4), (-8, -3, -6), (8, 0, -22), (0, 0, -22), (0, 0, 2), (0, 0, -18), (3, 0))),
        (25, key((0, .2, 0, 0), (0, 2, 5), (0, 0, 2), (-4, 0, -4), (2, 0, -12), (0, 0, -10), (0, 0, -4), (0, 0, -8)))]),
    "attackleft": ("Attack left", 26, [
        (0, key((0, .2, 8, 0), (4, 20, 2), (0, -10, 0), (4, -8, 0), (0, 0, -20), (0, 0, -30), (-64, 0, -70), (0, 0, -40))),
        (3, key((0, .3, 9, 0), (5, 24, 2), (0, -12, 0), (4, -8, 0), (0, 0, -18), (0, 0, -34), (-70, 0, -74), (0, 0, -46))),
        (7, key((1.6, 1.0, -8, 4), (-3, -16, 13), (0, 8, 0), (-4, 6, -8), (0, 0, 8), (0, 0, -32), (6, 0, -84), (0, 0, -10), (0, 2.5))),
        (10, key((1.8, 1.2, -11, 5), (-6, -26, 16), (0, 13, 0), (-8, 8, -8), (0, 0, 16), (0, 0, -26), (34, 0, -70), (10, 0, -24), (0, 2.5))),
        (16, key((1.4, 1.0, -8, 4), (-5, -20, 14), (0, 9, 2), (-9, 5, -4), (0, 0, 6), (0, 0, -18), (26, 0, -42), (8, 0, -32), (0, 2.5))),
        (25, key((0, .2, 0, 0), (0, -3, 5), (0, 2, 2), (-4, 0, -4), (0, 0, -6), (0, 0, -8), (2, 0, -12), (0, 0, -10)))]),
    "attackgrab": ("Attack grab", 30, [
        (0, key((-.3, .6, 0, 2), (0, 0, 4), (0, 0, 4), (0, 0, -4), (-10, 0, -48), (0, 0, -75), (10, 0, -48), (0, 0, -75))),
        (3, key((0, .9, 0, 3), (0, -3, 6), (0, 0, 4), (0, 0, -6), (-12, 0, -58), (0, 0, -78), (12, 0, -54), (0, 0, -74))),
        (7, key((3.0, 1.5, 3, 6), (0, 4, 18), (0, -2, -2), (5, 0, -16), (-8, 0, -104), (0, 0, -4), (8, 0, -98), (0, 0, -8), (4, 0))),
        (11, key((3.2, 1.6, 3, 6), (0, 4, 20), (0, -2, 0), (7, 0, -14), (10, 0, -100), (6, 0, -18), (-10, 0, -96), (-6, 0, -20), (4, 0))),
        (18, key((.8, 1.2, -4, 2), (0, -7, 10), (0, 3, 6), (9, 2, -4), (12, 0, -62), (8, 0, -70), (-12, 0, -60), (-8, 0, -66), (4, 0))),
        (29, key((0, .2, 0, 0), (0, 0, 4), (0, 0, 2), (3, 0, -4), (2, 0, -16), (0, 0, -16), (-2, 0, -16), (0, 0, -16)))]),
    "attackbite": ("Attack bite", 28, [
        (0, key((-.4, .4, 0, -1), (0, 4, -2), (0, 0, -14), (0, 0, -12), (-6, 0, -60), (0, 0, -40), (6, 0, -64), (0, 0, -40))),
        (3, key((0, .7, 0, 0), (0, 5, 0), (0, 0, -18), (4, 0, -16), (-4, 0, -72), (0, 0, -34), (4, 0, -76), (0, 0, -34))),
        (7, key((2.6, 1.8, 2, 8), (0, 3, 24), (0, 0, 20), (10, -4, -20), (8, 0, -88), (0, 0, -36), (-8, 0, -90), (0, 0, -38), (0, 3.5))),
        (10, key((2.8, 2.0, 2, 8), (0, 3, 26), (-4, 0, 26), (-12, 6, -4), (10, 0, -84), (0, 0, -46), (-10, 0, -86), (0, 0, -48), (0, 3.5))),
        (13, key((2.5, 1.9, 2, 7), (0, 0, 23), (6, 0, 20), (16, -8, -8), (10, 0, -80), (0, 0, -50), (-10, 0, -82), (0, 0, -52), (0, 3.5))),
        (17, key((1.4, 1.4, 0, 3), (0, -4, 12), (0, 0, 2), (-10, 6, -14), (8, 0, -60), (0, 0, -52), (-8, 0, -62), (0, 0, -52), (0, 3.5))),
        (27, key((0, .2, 0, 0), (0, 0, 4), (0, 0, 2), (-3, 0, -4), (0, 0, -16), (0, 0, -14), (0, 0, -16), (0, 0, -14)))]),
}


def attack_pose(rig, k):
    def turn(v):
        return {"rX": v[0], "rY": v[1], "rZ": v[2]}
    forward, down, yaw, pitch = k["hip"]
    feet = {side: rig.sole(side, {}) for side in "RL"}
    pose = {"LowerTorso": {"rY": yaw, "rZ": pitch}, "UpperTorso": turn(k["chest"]), "Neck": turn(k["neck"]),
            "Head": turn(k["head"]), "UpperArmR": turn(k["r"]), "LowerArmR": turn(k["rl"]),
            "UpperArmL": turn(k["l"]), "LowerArmL": turn(k["ll"])}
    shift(rig, pose, -forward, -.6 * down, 0)
    for side, step in zip("RL", k["step"]):
        plant(rig, pose, side, feet[side][0] - step, feet[side][1])
    return pose


# ---------------------------------------------------------------- death
DIE_FRAMES = 100
# frame: pitch/roll/yaw of the hips, x of the hips, thigh and knee angles
# (right, left), then the joints that go limp above them.
DEATH = {
    0:  dict(hip=(0, 0, 0), x=0, thigh=(0, 0), knee=(0, 0), chest=(0, 0, 0), neck=(0, 0, 0), head=(0, 0, 0), r=(0, 0, 0), rl=(0, 0, 0), l=(0, 0, 0), ll=(0, 0, 0)),
    # the killing blow: chest thrown back, arms flung loose
    5:  dict(hip=(-4, -3, -5), x=1.2, thigh=(-5, 3), knee=(10, 4), chest=(-3, -10, -14), neck=(0, 4, -12), head=(-6, 6, -14), r=(-14, 0, -24), rl=(0, 0, -30), l=(22, 0, -14), ll=(0, 0, -34)),
    11: dict(hip=(2, -4, -6), x=1.0, thigh=(-20, -10), knee=(34, 22), chest=(-3, -8, 2), neck=(0, 4, 2), head=(-10, 6, -4), r=(-8, 0, -30), rl=(0, 0, -34), l=(12, 0, -24), ll=(0, 0, -30)),
    # the knees give, the right one first
    17: dict(hip=(6, -7, -8), x=.5, thigh=(-34, -32), knee=(78, 66), chest=(-3, -5, 14), neck=(0, 3, 10), head=(-12, 5, 4), r=(-4, 0, -26), rl=(0, 0, -24), l=(6, 0, -28), ll=(0, 0, -20)),
    23: dict(hip=(2, -5, -8), x=.5, thigh=(-14, -18), knee=(104, 106), chest=(-2, -4, 16), neck=(0, 2, 14), head=(-12, 4, 8), r=(-2, 0, -8), rl=(0, 0, -10), l=(3, 0, -10), ll=(0, 0, -8)),
    # kneeling: it jolts, sags and sways
    27: dict(hip=(5, -4, -8), x=.3, thigh=(-20, -24), knee=(112, 114), chest=(-2, -4, 24), neck=(0, 2, 20), head=(-14, 4, 12), r=(0, 0, -24), rl=(0, 0, -16), l=(0, 0, -26), ll=(0, 0, -14)),
    33: dict(hip=(2, -1, -7), x=.5, thigh=(-16, -20), knee=(108, 110), chest=(0, -2, 20), neck=(3, 1, 18), head=(-6, 3, 12), r=(0, 0, -18), rl=(0, 0, -14), l=(0, 0, -20), ll=(0, 0, -12)),
    41: dict(hip=(6, 4, -6), x=.3, thigh=(-16, -18), knee=(106, 110), chest=(3, 0, 24), neck=(5, 0, 18), head=(6, 2, 12), r=(4, 0, -26), rl=(0, 0, -14), l=(-4, 0, -28), ll=(0, 0, -12)),
    # and topples on its face, quicker and quicker
    47: dict(hip=(20, 6, -5), x=1.5, thigh=(-12, -14), knee=(98, 102), chest=(3, 2, 20), neck=(5, 0, 14), head=(8, 0, 8), r=(4, 0, -36), rl=(0, 0, -16), l=(-4, 0, -40), ll=(0, 0, -14)),
    52: dict(hip=(46, 7, -4), x=1.5, thigh=(-8, -10), knee=(74, 78), chest=(2, 4, 12), neck=(4, 0, 4), head=(8, -6, 2), r=(-20, 0, -118), rl=(0, 0, -20), l=(0, 0, -26), ll=(0, 0, -6)),
    56: dict(hip=(80, 6, -3), x=1, thigh=(-3, -5), knee=(30, 36), chest=(0, 4, 4), neck=(0, 0, -6), head=(4, -22, -6), r=(-14, 0, -150), rl=(0, 0, -14), l=(8, 0, 0), ll=(0, 0, 0)),
    # the bounce, then it settles
    60: dict(hip=(85, 5, -3), x=1, thigh=(2, -2), knee=(12, 26), chest=(0, 4, -5), neck=(0, 0, -12), head=(4, -32, -10), r=(-16, 0, -158), rl=(0, 0, -22), l=(14, 0, 16), ll=(0, 0, 6)),
    65: dict(hip=(87, 4, -3), x=1, thigh=(2, 0), knee=(2, 12), chest=(0, 4, 2), neck=(0, 0, -6), head=(4, -40, -4), r=(-18, 0, -158), rl=(0, 0, -10), l=(12, 0, 6), ll=(0, 0, 2)),
    72: dict(hip=(87, 4, -3), x=1, thigh=(2, 0), knee=(0, 8), chest=(0, 4, 2), neck=(0, 0, -5), head=(4, -42, -3), r=(-18, 0, -158), rl=(0, 0, -8), l=(12, 0, 5), ll=(0, 0, 1)),
    # one last twitch
    80: dict(hip=(87, 4, -3), x=1, thigh=(2, 0), knee=(0, 8), chest=(0, 4, 1), neck=(0, 0, -8), head=(4, -38, -6), r=(-18, 0, -155), rl=(0, 0, -26), l=(12, 0, 5), ll=(0, 0, 1)),
    84: dict(hip=(87, 4, -3), x=1, thigh=(2, 0), knee=(0, 16), chest=(0, 4, 2), neck=(0, 0, -5), head=(4, -42, -3), r=(-18, 0, -158), rl=(0, 0, -8), l=(12, 0, 5), ll=(0, 0, 1)),
    92: dict(hip=(87, 4, -3), x=1, thigh=(2, 0), knee=(0, 6), chest=(0, 4, 2), neck=(0, 0, -5), head=(4, -43, -3), r=(-18, 0, -158), rl=(0, 0, -8), l=(12, 0, 5), ll=(0, 0, 1)),
    99: dict(hip=(87, 4, -3), x=1, thigh=(2, 0), knee=(0, 6), chest=(0, 4, 2), neck=(0, 0, -5), head=(4, -43, -3), r=(-18, 0, -158), rl=(0, 0, -8), l=(12, 0, 5), ll=(0, 0, 1)),
}
DIE_KEYS = [0, 3, 5, 8, 11, 14, 17, 20, 23, 27, 33, 41, 44, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 58, 60, 65, 72, 80, 84, 92, 99]


def death_at(frame):
    """The pose between two entries of DEATH, blended straight."""
    before = max(f for f in DEATH if f <= frame)
    after = min(f for f in DEATH if f >= frame)
    if before == after:
        return DEATH[before]
    t = (frame - before) / (after - before)

    def mix(a, b):
        return tuple(x + (y - x) * t for x, y in zip(a, b)) if isinstance(a, tuple) else a + (b - a) * t
    return {k: mix(DEATH[before][k], DEATH[after][k]) for k in DEATH[before]}


def die_pose(rig, frame):
    d = death_at(frame)

    def turn(v):
        return {"rX": v[0], "rY": v[1], "rZ": v[2]}
    pitch, roll, yaw = d["hip"]
    pose = {"LowerTorso": {"rX": roll, "rY": yaw, "rZ": pitch}, "UpperTorso": turn(d["chest"]),
            "Neck": turn(d["neck"]), "Head": turn(d["head"]), "UpperArmR": turn(d["r"]), "LowerArmR": turn(d["rl"]),
            "UpperArmL": turn(d["l"]), "LowerArmL": turn(d["ll"])}
    for i, side in enumerate("RL"):
        pose["UpperFoot" + side] = {"rX": 0, "rY": 0, "rZ": d["thigh"][i]}
        pose["LowerFoot" + side] = {"rX": 0, "rY": 0, "rZ": d["knee"][i]}
    # A body that is built stooped (the Grabber) straightens out as it goes flat.
    bent = rig.parts["UpperTorso"][0].get("rotationZ", 0) + 6
    pose["UpperTorso"]["rZ"] -= bent * max(0, pitch) / 87
    if frame:
        shift(rig, pose, d["x"], 0, 0)
        set_down(rig, pose, rig.group("LowerTorso", ("Neck", "UpperArmR", "UpperArmL")))
        clear_ground(rig, pose, "Neck", rig.group("Neck"), -1)
        clear_ground(rig, pose, "UpperArmR", rig.group("UpperArmR"), -1)
        clear_ground(rig, pose, "UpperArmL", rig.group("UpperArmL"), 1)
    return pose


# ---------------------------------------------------------------- output
def keyframe(frame, pose):
    elements = {}
    for name in BODY:
        k = pose.get(name, {})
        out = {}
        if name == "LowerTorso":                    # only the hips ever shift
            out.update({"offset" + a: round(k.get("o" + a, 0), 2) + 0.0 for a in "XYZ"})
        out.update({"rotation" + a: round(k.get("r" + a, 0), 1) + 0.0 for a in "XYZ"})
        elements[name] = out
    return {"frame": frame, "elements": elements}


def animation(name, code, frames, stopped, end, keyframes):
    return {"name": name, "code": code, "quantityframes": frames, "onActivityStopped": stopped,
            "onAnimationEnd": end, "keyframes": keyframes}


def animations(shape, style):
    rig = Rig(shape)
    out = [animation("Walk", "walk", WALK_FRAMES, "EaseOut", "Repeat",
                     [keyframe(f, walk_pose(rig, style, f / WALK_FRAMES)) for f in WALK_KEYS])]
    for code, (name, frames, keys) in ATTACKS.items():
        out.append(animation(name, code, frames, "PlayTillEnd", "EaseOut",
                             [keyframe(f, attack_pose(rig, k)) for f, k in keys]))
    out.append(animation("Die", "die", DIE_FRAMES, "Stop", "Hold",
                         [keyframe(f, die_pose(rig, f)) for f in DIE_KEYS]))
    return out


def same(a, b):
    """Equal but for the last digit, which another machine may round differently."""
    if isinstance(a, dict) and isinstance(b, dict):
        return a.keys() == b.keys() and all(same(a[k], b[k]) for k in a)
    if isinstance(a, list) and isinstance(b, list):
        return len(a) == len(b) and all(map(same, a, b))
    if isinstance(a, float) or isinstance(b, float):
        return abs(a - b) < .15
    return a == b


def build(path, style):
    shape = json.loads(path.read_text())
    idle = [a for a in shape["animations"] if a["code"] == "idle"]
    shape["animations"] = idle + animations(shape, style)
    return json.dumps(shape, indent=2) + "\n"


def main():
    stale = []
    for name, style in STYLE.items():
        path = SHAPES / f"{name}.json"
        text = build(path, style)
        if text == path.read_text() or "--check" in sys.argv[1:] and same(json.loads(text), json.loads(path.read_text())):
            continue
        if "--check" in sys.argv[1:]:
            stale.append(path.name)
        else:
            path.write_text(text)
            print(f"wrote {path.relative_to(ROOT)}")
    if stale:
        raise SystemExit("out of date (run scripts/build-zombie-animations.py): " + ", ".join(stale))
    if "--check" in sys.argv[1:]:
        print("zombie animations are up to date")


if __name__ == "__main__":
    main()
