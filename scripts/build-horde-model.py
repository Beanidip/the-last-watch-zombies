#!/usr/bin/env python3
"""Build shapes/entity/horde.json from the zombie model (2.3 horde entity).

The horde is ONE creature drawn as a crowd of ten zombie bodies. This script
copies the visible body of assets/seventhnightzombies/shapes/entity/zombie.json
ten times into wrapper elements B01..B10 (B01 is the centre body and the last
to fall; higher numbers stand further out and fall first). Every element of
body N is renamed "BNN_<name>" so the engine can animate and remove bodies
independently.

To make one entity read as a shambling crowd:
  * idle and walk are lengthened to 100 frames (whole cycles repeated) and
    each body's keyframes are shifted by its own phase, so no two step in
    unison;
  * each wrapper gets a slow sway (small forward/back and sideways drift and
    a turn), a slightly different facing and a small lean;
  * only the front bodies (and B01) swing in the attack animations, each with
    a different one of the zombie's attacks;
  * die is unchanged (the last body standing is the corpse).

Creatures face -X in Vintage Story; offsets below are in model units (1/16
block) relative to the zombie's centre, negative X is the front.

Usage: python3 -I scripts/build-horde-model.py   (deterministic output)
"""
import copy
import json
import math
import random
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "assets/seventhnightzombies/shapes/entity/zombie.json"
OUT = ROOT / "assets/seventhnightzombies/shapes/entity/horde.json"

# (dx, dz) per body in model units, ordered centre-out: B01 falls last.
LAYOUT = [(0, 0), (12, 1), (-9, -9), (-8, 10), (7, -11), (6, 12),
          (-15, 1), (-1, -20), (1, 21), (17, -17)]
FRONT = [1, 3, 4, 7]            # bodies that swing when the horde attacks
CYCLE_FRAMES = 100              # idle and walk length after repeating cycles
SEED = 20261217


def enabled(element):
    return any(f.get("enabled", True) for f in element.get("faces", {}).values())


def visible_subtree(element):
    """Copy of the element without children that draw nothing (the 2.0.9
    model's hidden tools and attachment points)."""
    kids = [visible_subtree(c) for c in element.get("children", [])]
    kids = [k for k in kids if k is not None]
    if not enabled(element) and not kids:
        return None
    out = {k: copy.deepcopy(v) for k, v in element.items() if k != "children"}
    if kids:
        out["children"] = kids
    return out


def rename(element, prefix):
    element["name"] = prefix + element["name"]
    for c in element.get("children", []):
        rename(c, prefix)


def strip_attachments(element):
    """Attachment point codes (Eyes, Back, ...) must be unique in a shape, so
    only the centre body B01 keeps them; the engine warns about duplicates."""
    element.pop("attachmentpoints", None)
    element.pop("attachmentPoints", None)
    for c in element.get("children", []):
        strip_attachments(c)


def names(element):
    yield element["name"]
    for c in element.get("children", []):
        yield from names(c)


def lengthen(anim):
    """Repeat a looping animation's whole cycles to CYCLE_FRAMES frames."""
    q = anim["quantityframes"]
    if CYCLE_FRAMES % q:
        raise SystemExit(f"{anim['code']}: {q} frames does not divide {CYCLE_FRAMES}")
    frames = []
    for rep in range(CYCLE_FRAMES // q):
        for kf in anim["keyframes"]:
            frames.append({"frame": kf["frame"] + rep * q, "elements": copy.deepcopy(kf["elements"])})
    return frames


def main():
    src = json.loads(SRC.read_text())
    rng = random.Random(SEED)
    top = src["elements"][0]
    body_roots = [visible_subtree(c) for c in top.get("children", [])]
    body_roots = [b for b in body_roots if b is not None]
    if len(body_roots) != 1 or body_roots[0]["name"] != "LowerTorso":
        raise SystemExit("expected the zombie model's single LowerTorso body under 'root'")
    body = body_roots[0]
    body_names = set(names(body))
    centre = [top["rotationOrigin"][0], 0, top["rotationOrigin"][2]]
    hidden_faces = copy.deepcopy(top["faces"])

    elements, params = [], []
    for i, (dx, dz) in enumerate(LAYOUT, start=1):
        tag = f"B{i:02d}"
        part = copy.deepcopy(body)
        rename(part, tag + "_")
        if i > 1:
            strip_attachments(part)
        yaw = 0 if i == 1 else rng.uniform(-18, 18)
        lean = 0 if i == 1 else rng.uniform(-2.5, 2.5)
        elements.append({
            "name": tag, "from": [dx, 0, dz], "to": [dx, 0, dz],
            "rotationOrigin": [centre[0] + dx, 0, centre[2] + dz],
            "rotationY": round(yaw, 2), "rotationZ": round(lean, 2),
            "faces": copy.deepcopy(hidden_faces), "children": [part]})
        params.append({
            "tag": tag, "walkShift": 0 if i == 1 else rng.randrange(25),
            "idleShift": 0 if i == 1 else rng.randrange(50),
            "sway": rng.uniform(0, 2 * math.pi), "swayX": rng.uniform(.6, 1.4),
            "swayZ": rng.uniform(.8, 1.8), "turn": rng.uniform(5, 12)})

    attacks = [a for a in src["animations"] if a["code"].startswith("attack")]
    attack_frames = max(a["quantityframes"] for a in attacks)
    anims = []
    for anim in src["animations"]:
        code = anim["code"]
        attacking = anim in attacks
        looping = code in ("idle", "walk")
        base = lengthen(anim) if looping else copy.deepcopy(anim["keyframes"])
        q = CYCLE_FRAMES if looping else attack_frames if attacking else anim["quantityframes"]
        merged = {}
        for i, p in enumerate(params, start=1):
            if attacking:
                if i not in FRONT:
                    continue
                own = attacks[(attacks.index(anim) + FRONT.index(i)) % len(attacks)]
                base = copy.deepcopy(own["keyframes"])
                # A shorter attack holds its last pose until the longest one ends.
                if base[-1]["frame"] < q - 1:
                    base.append({"frame": q - 1, "elements": copy.deepcopy(base[-1]["elements"])})
            shift = p["walkShift"] if code == "walk" else p["idleShift"] if code == "idle" else 0
            for kf in base:
                frame = (kf["frame"] + shift) % q
                slot = merged.setdefault(frame, {})
                for el, values in kf["elements"].items():
                    if el not in body_names:
                        raise SystemExit(f"{code}: keyframe element {el} is not part of the body")
                    slot[p["tag"] + "_" + el] = copy.deepcopy(values)
            if looping:
                # Slow sway of the whole body inside the crowd: one cycle per
                # 100 frames, sampled every 12.5 frames (8 keyframes).
                for k in range(8):
                    frame = int(round(k * q / 8)) % q
                    t = 2 * math.pi * k / 8 + p["sway"]
                    walking = code == "walk"
                    merged.setdefault(frame, {})[p["tag"]] = {
                        "offsetX": round(p["swayX"] * math.sin(t) * (1.4 if walking else .6), 3),
                        "offsetY": 0,
                        "offsetZ": round(p["swayZ"] * math.cos(t) * (1.0 if walking else .5), 3),
                        "rotationX": 0,
                        "rotationY": round(p["turn"] * math.sin(t + 1.3), 3),
                        "rotationZ": 0, "stretchX": 1, "stretchY": 1, "stretchZ": 1}
        keyframes = [{"frame": f, "elements": merged[f]} for f in sorted(merged)]
        out = {k: v for k, v in anim.items() if k != "keyframes"}
        out["quantityframes"] = q
        out["keyframes"] = keyframes
        anims.append(out)

    shape = {k: v for k, v in src.items() if k not in ("elements", "animations")}
    shape["elements"] = elements
    shape["animations"] = anims
    text = json.dumps(shape, separators=(",", ":"))
    if "--check" in sys.argv:
        if OUT.read_text() != text + "\n":
            raise SystemExit("horde.json is out of date: run python3 -I scripts/build-horde-model.py")
        print("horde.json is up to date")
        return
    OUT.write_text(text + "\n")
    joints = sum(1 for _ in names({"name": "x", "children": elements})) - 1
    print(f"wrote {OUT.relative_to(ROOT)}: {len(elements)} bodies, {joints} elements, "
          + ", ".join(f"{a['code']} {a["quantityframes"]}f/{len(a['keyframes'])}kf" for a in anims))


if __name__ == "__main__":
    main()
