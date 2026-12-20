#!/usr/bin/env python3
"""Regenerate the appendices of docs/DESIGN.md from the repository.

Everything from the line '# Appendices (generated from the repository)' to the
end of docs/DESIGN.md is rewritten from:
  docs/CONFIGURATION.md (generated), src/Config.cs (Validate ranges),
  src/AdminConfiguration.cs, assets/**, modinfo.json, config-dump/retired-keys.json

Usage: python3 scripts/gen-design-appendices.py [config-dump-dir] [--stdout]
Run via scripts/refresh-config-files.sh (which also checks drift in CI).
"""
import glob
import json
import os
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
ARGS = [a for a in sys.argv[1:] if not a.startswith("--")]
DUMP = pathlib.Path(ARGS[0]) if ARGS else ROOT / "config-dump"
MARK = "# Appendices (generated from the repository)"


def compact(obj):
    return json.dumps(obj, separators=(", ", ": "), ensure_ascii=False)


def ranges():
    src = (ROOT / "src/Config.cs").read_text()
    body = src[src.index("public void Validate()"):src.index("private static string[] NormalizeTargetPatterns")]
    out = {}
    for m in re.finditer(r"^\s*(\w+) = (?:\(\w+\))?(Math\.Clamp|Finite)\((\w+),\s*(.+?)\);\s*$", body, re.M):
        args = [a.strip() for a in m.group(4).split(",")]
        if m.group(2) == "Finite":
            args = args[1:]
        if len(args) >= 2:
            out[m.group(1)] = f"{args[0]} – {args[1]}"
    out["zombiepopdailyaddlimit"] = out.get("ZombiePopDailyAddLimit", "")
    out["TargetWhitelist"] = out["TargetBlacklist"] = "≤256 patterns, lower-cased"
    return out


def config_table():
    rng = ranges()
    lines, section, current = [], None, None
    for line in (ROOT / "docs/CONFIGURATION.md").read_text().splitlines():
        if line.startswith("## "):
            section = line[3:].strip()
        m = re.match(r"^\| `([^`]+)` \| (\w+) \| `(.*)` \| (\w) \| (.*) \|$", line.strip())
        if not m:
            continue
        key, file, default, _, desc = m.groups()
        valid = rng.get(key)
        if not valid:
            valid = "on/off" if default in ("true", "false") else ("list" if default.startswith("[") else "—")
        if section != current:
            lines += ["", f"#### {section}", "", "| Key | File | Default | Valid range | Meaning |", "|---|---|---|---|---|"]
            current = section
        lines.append(f"| `{key}` | {file} | `{default}` | {valid} | {desc} |")
    return "\n".join(lines).strip()


def json_blocks(pattern, strip_transforms=False):
    out = []
    for f in sorted(glob.glob(str(ROOT / pattern), recursive=True)):
        data = json.load(open(f, encoding="utf-8"))
        if strip_transforms and isinstance(data, dict):
            data = {k: v for k, v in data.items() if not k.lower().endswith("transform")}
        out.append(f"**`{os.path.relpath(f, ROOT / 'assets')}`**\n```json\n{compact(data)}\n```")
    return "\n\n".join(out)


def entities():
    base = json.load(open(ROOT / "assets/seventhnightzombies/entities/zombie.json"))
    out = [f"**`seventhnightzombies/entities/zombie.json`** (template for all variants)\n```json\n{compact(base)}\n```"]
    base_tex = {k: v["base"] for k, v in base["client"]["textures"].items()}
    for f in sorted(glob.glob(str(ROOT / "assets/seventhnightzombies/entities/*.json"))):
        d = json.load(open(f))
        if d["code"] == "zombie":
            continue
        if d["code"] in ("zombiebees", "survivorzombie"):
            # Not zombie-shape variants (the survivor renders the player's seraph model).
            out.append(f"**`seventhnightzombies/entities/{d['code']}.json`**\n```json\n{compact(d)}\n```")
            continue
        diff = {k: d.get(k) for k in ["weight", "eyeHeight", "collisionBoxSize", "selectionBoxSize"] if d.get(k) != base.get(k)}
        if d["attributes"] != base["attributes"]:
            diff["attributes"] = d["attributes"]
        diff["maxhealth"] = next(b["maxhealth"] for b in d["server"]["behaviors"] if b["code"] == "health")
        diff["shape"] = d["client"]["shape"]["base"]
        tex = {k: v["base"] for k, v in d["client"]["textures"].items()}
        if tex != base_tex:
            diff["textures"] = tex
        out.append(f"- `{d['code']}`: same as zombie except {compact(diff)}")
    return "\n\n".join(out)


def build():
    retired = json.load(open(DUMP / "retired-keys.json"))
    pairs = re.findall(r'\["([a-z]+)"\] = nameof\(Config\.([A-Za-z0-9]+)\)', (ROOT / "src/AdminConfiguration.cs").read_text())
    lang = json.load(open(ROOT / "assets/seventhnightzombies/lang/en.json", encoding="utf-8"))
    legacy = "\n".join(f"- `{os.path.relpath(f, ROOT / 'assets')}`" for f in sorted(glob.glob(str(ROOT / "assets/seventhnight/**/*.json"), recursive=True)))
    patch = compact(json.load(open(ROOT / "assets/seventhnightzombies/patches/rotbait-groundstorage.json")))
    parts = [
        MARK, "",
        "## Appendix A — Every configuration key", "",
        "`File` = which ModConfig file holds it. Ranges are the `Config.Validate()`",
        "clamps (expressions refer to other keys).", "",
        config_table(), "",
        "**Retired keys** (accepted when reading old files, removed on rewrite):",
        ", ".join(f"`{k}`" for k in retired), "",
        "## Appendix B — `/zombieconfig` short names", "",
        ", ".join(f"`{a}`→`{b}`" for a, b in pairs), "",
        "## Appendix C — Block and item definitions", "",
        "Transform (GUI/hand/ground) entries omitted.", "",
        json_blocks("assets/seventhnightzombies/blocktypes/*.json", True) + "\n\n" +
        json_blocks("assets/seventhnightzombies/itemtypes/*.json", True), "",
        "## Appendix D — Entity definitions", "",
        entities(), "",
        "## Appendix E — Recipes", "",
        json_blocks("assets/seventhnightzombies/recipes/**/*.json"), "",
        "## Appendix F — Lang (`assets/seventhnightzombies/lang/en.json`)", "",
        "```json\n" + json.dumps(lang, indent=1, ensure_ascii=False) + "\n```", "",
        "Legacy domain files:", legacy, "",
        "Ground-storage patch:", "```json\n" + patch + "\n```", "",
        "## Appendix G — `modinfo.json`", "",
        "```json\n" + (ROOT / "modinfo.json").read_text().strip() + "\n```",
    ]
    return "\n".join(parts) + "\n"


def main():
    design = (ROOT / "docs/DESIGN.md").read_text(encoding="utf-8")
    if MARK not in design:
        sys.exit("docs/DESIGN.md has no appendix marker line")
    result = design[:design.index(MARK)] + build()
    if "--stdout" in sys.argv:
        sys.stdout.write(result)
    else:
        (ROOT / "docs/DESIGN.md").write_text(result, encoding="utf-8")


if __name__ == "__main__":
    main()
