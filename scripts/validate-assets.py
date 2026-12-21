#!/usr/bin/env python3
"""Static repository checks that need no Vintage Story installation.

- Every JSON asset, modinfo.json and DEFAULT-*.json parses as JSON.
- modinfo.json version matches <Version> in TheLastWatchZombies.csproj.
- modinfo.json targets the expected game version.
- Every lang key referenced as "seventhnightzombies:entity-<code>" for the six
  zombie codes exists in assets/seventhnightzombies/lang/en.json.

Run from the repository root:  python3 scripts/validate-assets.py
Exit status is non-zero when any check fails.
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
EXPECTED_GAME = "1.22.7"
ZOMBIE_CODES = ["zombie", "alphazombie", "grabber", "hivezombie", "screamer", "bloater", "survivorzombie"]

failures = []


def fail(msg):
    failures.append(msg)
    print("FAIL:", msg)


json_files = sorted(ROOT.glob("assets/**/*.json")) + [ROOT / "modinfo.json"] + sorted(ROOT.glob("DEFAULT-*.json"))
parsed = {}
for path in json_files:
    try:
        with open(path, encoding="utf-8-sig") as fh:
            parsed[path] = json.load(fh)
    except Exception as exc:  # noqa: BLE001 - report every parse problem
        fail(f"{path.relative_to(ROOT)} does not parse: {exc}")
print(f"Parsed {len(parsed)}/{len(json_files)} JSON files")

modinfo = parsed.get(ROOT / "modinfo.json", {})
csproj = (ROOT / "TheLastWatchZombies.csproj").read_text(encoding="utf-8")
match = re.search(r"<Version>([^<]+)</Version>", csproj)
if not match:
    fail("TheLastWatchZombies.csproj has no <Version>")
elif modinfo.get("version") != match.group(1):
    fail(f"modinfo.json version {modinfo.get('version')} != csproj Version {match.group(1)}")
else:
    print(f"Version {match.group(1)} consistent between modinfo.json and csproj")

game = (modinfo.get("dependencies") or {}).get("game")
if game != EXPECTED_GAME:
    fail(f"modinfo.json game dependency is {game!r}, expected {EXPECTED_GAME!r}")

lang = parsed.get(ROOT / "assets/seventhnightzombies/lang/en.json", {})
for code in ZOMBIE_CODES:
    if f"entity-{code}" not in lang:
        fail(f"lang/en.json lacks entity-{code}")
    if not (ROOT / f"assets/seventhnightzombies/entities/{code}.json").exists():
        fail(f"missing entity asset {code}.json")

# Mycobiotic Cure must be craftable with a clean bandage OR a horsetail poultice.
cure = parsed.get(ROOT / "assets/seventhnightzombies/recipes/grid/mycobioticcure.json")
cure = cure if isinstance(cure, list) else [cure] if cure else []
binders = sorted({ing.get("code") for r in cure for k, ing in r.get("ingredients", {}).items()
                  if ing.get("code") != "seventhnightzombies:mycobiotic"})
if binders != ["game:bandage-clean", "game:poultice-*-horsetail"]:
    fail(f"mycobioticcure recipes should accept bandage or horsetail poultice, found {binders}")
for r in cure:
    if r.get("output", {}).get("code") != "seventhnightzombies:mycobioticcure":
        fail("a mycobioticcure recipe has the wrong output")

# 2.1 hygiene: bell has its inspection class; no orphaned Alpha-mask strings;
# descriptions match the actual recipes.
bell = parsed.get(ROOT / "assets/seventhnightzombies/blocktypes/watchtowerbell.json", {})
if bell.get("code") != "watchtowerbell" or bell.get("class") != "SeventhNightWatchtowerBell":
    fail("watchtowerbell.json must keep code 'watchtowerbell' and use class SeventhNightWatchtowerBell")
for key in lang:
    if "alphafuneralmask" in key:
        fail(f"orphaned lang key {key} (the Alpha funeral mask item does not exist)")
if "Rot Concentrate" in lang.get("itemdesc-rotcoveredtunic", ""):
    fail("itemdesc-rotcoveredtunic must describe raw Rot, not Rot Concentrate")
tunic = parsed.get(ROOT / "assets/seventhnightzombies/recipes/grid/rotcoveredtunic.json", {})
rot_per_slot = (tunic.get("ingredients", {}).get("R") or {}).get("quantity")
rot_slots = (tunic.get("ingredientPattern") or "").count("R")
if rot_per_slot and f"{rot_per_slot * rot_slots} Rot" not in lang.get("itemdesc-rotcoveredtunic", ""):
    fail(f"itemdesc-rotcoveredtunic should state {rot_per_slot * rot_slots} Rot")
# 2.5: vanilla palisade stakes have four facings but no placement rule, so
# they always land facing west. The mod patches in HorizontalOrientable
# (faces the way the player looks; drops as the -west stack the recipe makes).
stake_patch = parsed.get(ROOT / "assets/seventhnightzombies/patches/palisadestakes-orientable.json")
ok = isinstance(stake_patch, list) and any(
    p.get("file") == "game:blocktypes/wood/palisadestakes.json" and p.get("op") == "add" and p.get("path") == "/behaviors"
    and any(b.get("name") == "HorizontalOrientable" and (b.get("properties") or {}).get("dropBlockFace") == "west"
            for b in (p.get("value") or []))
    for p in stake_patch)
if not ok:
    fail("palisadestakes-orientable.json must add HorizontalOrientable (dropBlockFace west) to game palisade stakes")
stake_recipe = parsed.get(ROOT / "assets/seventhnightzombies/recipes/grid/sharpenedstakes.json", {})
if (stake_recipe.get("output") or {}).get("code") != "game:palisadestakes-west":
    fail("sharpened stakes recipe must output game:palisadestakes-west (the orientable drop face)")
conc = parsed.get(ROOT / "assets/seventhnightzombies/recipes/cooking/rotconcentrate.json", {})
conc_rot = (conc.get("ingredients") or [{}])[0]
slots = conc_rot.get("minQuantity")
portion = conc_rot.get("portionSizeLitres") or 0
if slots and f"{slots * portion} Rot in total" not in lang.get("itemdesc-rotconcentrate", ""):
    fail(f"itemdesc-rotconcentrate should state that one concentrate needs {slots * portion} Rot in total")
# Vanilla Rot is pot-liquid (1 item per litre): the cooking pot needs
# portionSizeLitres Rot per slot per concentrate. The owner chose the original
# 2.0.9 cost (2.5): six Rot per slot, 24 per concentrate (never 0: divides by 0).
if conc_rot.get("portionSizeLitres") != 6:
    fail("rotconcentrate portionSizeLitres must be 6 (six Rot per pot slot, 24 per concentrate)")
# Death and damage messages name the killer through
# "<domain>:prefixandcreature-<entity code>"; without it vanilla says
# "a wild animal". Check every entity in both mod domains.
for domain in ("seventhnightzombies", "seventhnight"):
    domain_lang = parsed.get(ROOT / f"assets/{domain}/lang/en.json", {})
    for entity in sorted((ROOT / f"assets/{domain}/entities").glob("*.json")):
        code = parsed.get(entity, {}).get("code")
        if code and f"prefixandcreature-{code}" not in domain_lang:
            fail(f"{domain} lang is missing prefixandcreature-{code} (death messages would say 'a wild animal')")
# Pit bonfires must never drop the lit/loaded block (a permanent light item):
# BlockPitBonfire.GetDrops returns the unlit starter for all three variants.
for variant in ("pitbonfire", "pitbonfirelit", "pitbonfireloaded"):
    block = parsed.get(ROOT / f"assets/seventhnightzombies/blocktypes/{variant}.json", {})
    if block.get("class") != "SeventhNightPitBonfire":
        fail(f"{variant} must use class SeventhNightPitBonfire so it drops the unlit starter")
for code in ("watchtowerbell",):
    if f"blockdesc-{code}" not in lang:
        fail(f"lang/en.json lacks blockdesc-{code}")

# 2.2 Bitter Poultice: item class, lang, and both recipes (vanilla 1.22.7 codes;
# sulfur powder is game:powder-sulfur — game:powderedsulfur does not exist).
poultice = parsed.get(ROOT / "assets/seventhnightzombies/itemtypes/bitterpoultice.json", {})
if poultice.get("code") != "bitterpoultice" or poultice.get("class") != "SeventhNightBitterPoultice" or poultice.get("maxstacksize") != 16:
    fail("bitterpoultice.json must be code bitterpoultice, class SeventhNightBitterPoultice, maxstacksize 16")
for key in ("item-bitterpoultice", "itemdesc-bitterpoultice"):
    if key not in lang:
        fail(f"lang/en.json lacks {key}")
for tex in (poultice.get("textures") or {}).values():
    base = tex.get("base", "")
    if base.startswith("seventhnightzombies:"):
        if not (ROOT / "assets/seventhnightzombies/textures" / (base.split(":", 1)[1] + ".png")).exists():
            fail(f"bitterpoultice texture {base} missing")
bitter = parsed.get(ROOT / "assets/seventhnightzombies/recipes/grid/bitterpoultice.json")
bitter = bitter if isinstance(bitter, list) else [bitter] if bitter else []
combos = sorted(tuple(sorted(i.get("code") for i in r.get("ingredients", {}).values())) for r in bitter)
expected = sorted([tuple(sorted(["game:poultice-*-horsetail", "game:rot", "game:charcoal"])),
                   tuple(sorted(["game:poultice-*-horsetail", "game:rot", "game:powder-sulfur"]))])
if combos != expected or any(r.get("output", {}).get("code") != "seventhnightzombies:bitterpoultice" or not r.get("shapeless") for r in bitter):
    fail(f"bitterpoultice recipes should be shapeless horsetail poultice + rot + (charcoal | powder-sulfur), found {combos}")

# 2.6 players who turn: the creature the C# code spawns by this exact code and
# class, with a nametag, no vanilla "despawn" behaviour (it carries a player's
# belongings and must never vanish), a creative item and its texts.
turned = parsed.get(ROOT / "assets/seventhnightzombies/entities/turnedplayer.json", {})
if turned.get("code") != "turnedplayer" or turned.get("class") != "SeventhNightTurnedZombie":
    fail("turnedplayer.json must be code turnedplayer, class SeventhNightTurnedZombie")
for side in ("client", "server"):
    codes = [b.get("code") for b in (turned.get(side) or {}).get("behaviors", [])]
    if "nametag" not in codes:
        fail(f"turnedplayer {side} behaviors need nametag (the player's name above it)")
    if "despawn" in codes:
        fail(f"turnedplayer {side} must not have a despawn behaviour (it would delete a player's belongings)")
for key in ("entity-turnedplayer", "entity-turnedplayer-named", "item-creature-turnedplayer", "prefixandcreature-turnedplayer"):
    if key not in lang:
        fail(f"lang/en.json lacks {key}")
if "{0}" not in lang.get("entity-turnedplayer-named", ""):
    fail("entity-turnedplayer-named must contain {0} for the player's name")
creature = parsed.get(ROOT / "assets/seventhnightzombies/itemtypes/creature.json", {})
states = ((creature.get("variantgroups") or [{}])[0]).get("states", [])
if "turnedplayer" not in states:
    fail("creature.json lacks the turnedplayer creative spawn item")

if failures:
    print(f"{len(failures)} check(s) failed")
    sys.exit(1)
print("All static asset checks passed")
