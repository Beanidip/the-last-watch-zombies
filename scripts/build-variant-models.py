#!/usr/bin/env python3
"""Put the new zombie face and clothes on the special zombies' own bodies.

  python3 -I scripts/build-variant-models.py [--check] [--from-baseline]

Grabber, Hive Zombie, Screamer and Bloater keep their original 2.0.9 shapes
and animations (assets/seventhnightzombies/shapes/entity/<variant>.json):
the Grabber's long body and arms, the Hive Zombie's beehive (skep) head, the
Screamer's long neck and the Bloater's wide torso. Every body part that the
zombie model also has gets the zombie model's faces (texture "#zombie" and
its UVs), so the painted face, shirt, apron and trousers land on the same
parts. Parts the original left invisible stay invisible (the Hive Zombie's
head, which the beehive replaces). A part that is longer or wider than the zombie's stretches that
texture. Parts only the variant has (the skep) keep their own textures.
Each type's colour comes from its entity file (zombie-grabber.png, ...),
painted by scripts/build-zombie-model.py.

Geometry and animations are never changed, so running this again on its own
output gives the same files; --check fails if a file would change.
--from-baseline first restores each variant shape from the 2.0.9 baseline
commit (b1f4675) before rewriting its faces.
"""
import copy
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SHAPES = ROOT / "assets/seventhnightzombies/shapes/entity"
VARIANTS = ["grabber", "hivezombie", "screamer", "bloater"]
BASELINE = "b1f4675"

# Fixes to the original animations, as absolute values so re-running is a
# no-op. The 2.0.9 Bloater's wide torso sank about a third of a block into
# the ground once it had fallen; its final death pose is lifted straight up.
ANIMATION_FIXES = {
    "bloater": {"die": {105: {"LowerTorso": {"offsetX": -3.77, "offsetY": 5.39, "offsetZ": -2.99}},
                        119: {"LowerTorso": {"offsetX": -3.77, "offsetY": 5.39, "offsetZ": -2.99}}}},
}


def load(text):
    try:
        return json.loads(text)
    except json.JSONDecodeError:
        text = re.sub(r"//[^\n]*", "", text)
        text = re.sub(r",(\s*[}\]])", r"\1", text)
        return json.loads(text)


def walk(elements):
    for e in elements:
        yield e
        yield from walk(e.get("children", []))


def build(variant, source, zombie):
    faces = {e["name"]: e["faces"] for e in walk(zombie["elements"])}
    shape = copy.deepcopy(source)
    for e in walk(shape["elements"]):
        # A part the original drew no faces on stays invisible (the Hive
        # Zombie's head: the beehive is its head).
        if e["name"] in faces and e.get("faces"):
            e["faces"] = copy.deepcopy(faces[e["name"]])
    for anim in shape.get("animations", []):
        for frame, elements in ANIMATION_FIXES.get(variant, {}).get(anim.get("code"), {}).items():
            kf = next(k for k in anim["keyframes"] if k["frame"] == frame)
            for name, values in elements.items():
                kf["elements"][name].update(values)
    own = {}
    for e in walk(shape["elements"]):
        for f in e.get("faces", {}).values():
            t = f.get("texture", "")
            if t.startswith("#") and t != "#zombie":
                own[t[1:]] = True
    old_textures = source.get("textures", {})
    old_sizes = source.get("textureSizes", {})
    shape["textureWidth"] = zombie["textureWidth"]
    shape["textureHeight"] = zombie["textureHeight"]
    shape["textureSizes"] = dict(zombie["textureSizes"])
    shape["textures"] = dict(zombie["textures"])
    for key in sorted(own):
        if key not in old_textures:
            raise SystemExit(f"{variant}: texture #{key} is used but not defined")
        shape["textures"][key] = old_textures[key]
        shape["textureSizes"][key] = old_sizes.get(key, [source.get("textureWidth", 16), source.get("textureHeight", 16)])
    order = ["editor", "textureWidth", "textureHeight", "textureSizes", "textures", "elements", "animations"]
    out = {k: shape[k] for k in order if k in shape}
    out.update({k: v for k, v in shape.items() if k not in out})
    return json.dumps(out, indent=2) + "\n"


def main():
    args = sys.argv[1:]
    zombie = json.loads((SHAPES / "zombie.json").read_text())
    stale = []
    for v in VARIANTS:
        path = SHAPES / f"{v}.json"
        if "--from-baseline" in args or not path.exists():
            text = subprocess.run(["git", "-C", str(ROOT), "show", f"{BASELINE}:assets/seventhnightzombies/shapes/entity/{v}.json"],
                                  check=True, capture_output=True, text=True).stdout
        else:
            text = path.read_text()
        out = build(v, load(text), zombie)
        current = path.read_text() if path.exists() else None
        if "--check" in args:
            if current != out:
                stale.append(path.name)
        elif current != out:
            path.write_text(out)
            print(f"wrote {path.relative_to(ROOT)}")
    if "--check" in args:
        if stale:
            print("out of date (run scripts/build-variant-models.py): " + ", ".join(stale))
            sys.exit(1)
        print("variant models are up to date")


if __name__ == "__main__":
    main()
