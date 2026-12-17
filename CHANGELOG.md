# Changelog

All notable changes to The Last Watch Zombies. Gameplay versions follow
`modinfo.json`. Repository-only changes (docs, tooling, CI) are listed under
the version they were made against and do not change the packaged gameplay.

## [2.2.2] — unreleased (branch `feature/2.2.2-zombie-model`)

New zombie model, a siege sound and a reusable Bitter Poultice. Save format
and entity codes unchanged; existing zombies in a world simply render with the
new model. Two new settings (`StabilizerMaxUses`, `StabilizerMinIntervalHours`)
are added with their defaults to existing config files.

Visuals
- **New shared zombie model** for all six types (and the legacy
  `seventhnight:` types), converted from the author-supplied
  `traderzombie_bundle.zip` by the new `scripts/build-zombie-model.py`.
  The source shape could not be used as-is; the script fixes it:
  - re-oriented so the face, chest and arms point the way it walks. The
    first 2.2.2 builds turned it to face +X and it **walked backwards in game**
    (owner report): vanilla creatures face −X (the 1.22.7 wolf's neck is at
    lower X than its tail). The script now turns the finished model to −X,
    and a test checks both the wolf convention and that the painted face is
    on the head's −X side;
  - not centred on the entity position; now centred at (8, 0, 8);
  - keyframes were absolute angles (the engine adds them to the rest pose,
    which roughly doubled the arm swing); now relative;
  - the death pose's drop was applied after rotation, so corpses floated about
    0.7 block; now the corpse lies on the ground;
  - no texture and overlapping UVs; now a 64×64 non-overlapping atlas;
  - no "trader" in any element name or path (the mod treats shapes containing
    "trader" as prey).
- **Reshaped to match the concept art** (owner feedback, after a 72-part
  version with many small bone and finger boxes looked toy-like): the
  source's element names and animations are kept, but every part's size and
  rest pose is rebuilt by `scripts/build-zombie-model.py`: a big head tilted
  forward and to one side, a hunched torso, uneven arms (left reaching out,
  right bent across the belly), thick legs set apart, a long apron and a
  wide, shaggy beard (later removed, see below). Only a few chunky extras are
  added: big pale hands, heavy shoes and a ragged split apron hem. The
  skull and torn trousers are shown by shading, not by extra boxes. The
  death frame cancels the new hunch and raised arms so the corpse lies flat
  on the ground. The arms hinge at the shoulders, on the sides of the torso
  just below its top (owner feedback: they used to come out at head height).
- **No hat** (owner request): the source's cap is left out; the head has a
  balding, scabbed scalp with stringy hair instead.
- **No beard** (owner request): the source's beard and its strands are left
  out, so the gaping mouth and chin show (20 parts).
- **Per-type textures** (128×128, chunky pixels and a muddy palette like the
  concept art, painted by the same script: deep bruised eye sockets with
  cloudy, mismatched eyes, a rotted-out nose, a wide gaping mouth with gappy
  yellow teeth, a grimy off-white apron, dark trousers
  with grey-skinned rips, pale shoes): normal
  grey-green, Grabber cool green, Hive straw yellow, Screamer mauve, Bloater
  sickly olive, Alpha near-black with glowing red eyes. The old client-side
  `RenderColor` tint is removed.
- Removed the old per-type shapes (`alphazombie`, `grabber`, `hivezombie`,
  `screamer`, `bloater`) and textures (`afflicted*`, `skin`, `shirt`, `pants`,
  `face`, `alpha*`), which nothing else used.
- Grabber, Hive and Screamer selection box 1.25×2.4 and eye height 1.65, like
  the others. Spawn headroom is 1.85 for every type
  (`ZombieVariantRules.Height`), so special types no longer need a taller gap
  to spawn. The Bloater keeps its wider body.

Sound
- **Siege strikes on reinforced blocks** now play the block's normal break
  sound (new `SiegeSounds`). Blocks zombies fully break already played it
  through vanilla `BreakBlock`; strikes that only wore reinforcement were
  silent.

Gameplay
- **Bitter Poultice can be used up to 3 times per infection**, at least 24
  in-game hours apart (owner request; was once per infection). Each use still
  pushes the infection day 1.5 days later, so three uses delay death (and the
  cure start window) by 4.5 days. Too soon: *"Your body is still reeling from
  the last stabilizer. Wait about N more in-game hour(s)."*; after the last:
  the old "cannot take another" message. Still refused once the cure has
  begun. New settings `StabilizerMaxUses` (3, 1–10, main config,
  `/zombieconfig stabilizeruses`) and `StabilizerMinIntervalHours` (24, 0–168,
  advanced). New server-only player attributes `seventhnight-stabilizer-uses`
  (int) and `seventhnight-stabilizer-last-day` (double), cleared on cure,
  respawn and new infection; the old `seventhnight-stabilizer-used` flag from
  2.2–2.2.1 saves counts as one use with no wait and is dropped on the next use.

Verification
- Build 0 warnings; 2,272 regression assertions (new `ZombieModelRegression`:
  shape loads in the engine's `Shape` loader without warnings, the engine's
  `ServerAnimator` poses every animation, face/arms/apron point −X while
  walking, feet on the ground, corpse lies down, UVs in range, all entities
  reference existing textures/animations, siege sound rules).
- Headless 1.22.7 dedicated server with the mod ZIP: every type spawned with
  `/entity spawnat`, clean save and shutdown, 0 exceptions. Client rendering
  not yet seen in game.

## [2.2.1] — unreleased (branch `fix/2.2.1-release-blockers`)

Release blockers from `docs/REVIEW_2026-12.md` §9. Save format unchanged
(the dormant-pool snapshot gains an optional `EventSeeded` field; older
builds ignore it). No new commands.

Data safety
- **Shutdown save:** `SeventhNightSystem.Dispose` and `LastWatchZones.Dispose`
  now store the dormant pool, stake timers and zone records themselves. The
  engine disposes mods before its final shutdown save, so the `GameWorldSave`
  handlers never ran at shutdown: every clean stop or single-player quit lost
  up to 5 minutes of mod state and could duplicate woken zombies. Unloaded
  (failed) state is still never saved.
- **Broken config files:** a main/advanced config that cannot be parsed, or
  holds a value of the wrong type, is skipped (defaults used for that file),
  logged by name and **not rewritten**. Previously the exception stopped the
  mod system, every zombie entity then failed to initialize and the engine
  deleted it from its chunk. `Zombie.Initialize` also tolerates a missing mod
  system (entity kept, AI inactive).

Gameplay fixes
- **Sieges never break multiblocks:** the extra cells of 2-wide gates, trunks
  and other multiblocks (`BlockMultiblock`) are skipped; breaking one used to
  break the whole structure and spill trunks.
- **Horde doors respect locks:** padlocked (reinforcement lock), story-locked,
  bar-locked and not-hand-openable doors stay shut; doors are opened as nobody
  so the hunted player hears them (fragile doors still use the player for
  vanilla's break check). Still only while hunting a player.
- **Reinforcement wear keeps padlocks:** siege and Bloater wear now use vanilla
  `ConsumeStrength`, editing the record in place (owner, group, lock kept; no
  owner lookup). The clear-and-re-apply approach dropped padlocks. The
  "owner unknown" fail-closed path is gone because nothing needs the owner.
- **Tall variants fit doorways:** Grabber, Screamer and Hive Zombie collision
  height 2.25/2.2/2.15 → 1.85 (eye height 1.75). Looks unchanged; they no
  longer get stuck at 2-high doors and tunnels.
- **Pit bonfires drop the unlit starter:** all three bonfire blocks drop
  `pitbonfire` (plus loaded firewood when not burning). A broken burning
  bonfire used to drop itself: a carryable light 21 that never went out.
- **Rot Concentrate recipe:** `portionSizeLitres` 6 → 1. Vanilla Rot is a pot
  liquid (1 item per litre), so the recipe really needed 6 Rot per slot (24)
  per concentrate; now 1 Rot per slot (4) makes one and up to 6 per slot
  makes six, as the description says. **Correction:** the 2.1 entry below
  wrongly said `portionSizeLitres` had no effect on Rot.
- **Temporal instability recalibrated (2.2 was nearly inert):** vanilla surface
  stability outside storms never drops below 0.8, so the rift leak (threshold
  0.7) never fired and variant odds rose ~1.09× at most. New
  `UnstableZoneStabilityFloor` (0.8, advanced): the multiplier now rises from
  1 at `UnstableZoneStabilityThreshold` (0.85 → **1.0**) to the maximum at the
  floor. Rift leak threshold 0.7 → **0.9**, plus a world-wide
  `UnstableZoneRiftLeakPerSunsetCap` (20, advanced). Config files written by
  2.2.0 that still hold the old defaults are migrated once; custom values are
  kept.
- **Zombieween no longer disables storage:** event-seeded dormant zombies are
  counted separately (`EventSeeded` in the pool snapshot) and sit outside
  `DormantPopulationCap`; natural storage, death-Alpha fallbacks and the rift
  leak use the natural count. Wakes draw from the event share first. Older
  saves count any excess over the cap as event-seeded. `/lastwatch` shows both.
  Discarded natural returns are counted (`dormant.capDiscarded` in
  `/zombieperf`).
- **Sound settings:** `ZombieMoanVolume`/`ZombieHurtSoundVolume` were passed as
  the *pitch*; they now set volume (pitch fixed at the old 0.9/0.85). Moans and
  grunts are louder than before at the default settings.
- **Eye bandage** also mutes vanilla's `smallhurt` (light hits, all poison).
- **Death messages:** added `prefixandcreature-*` names for every zombie type
  and the bees (both domains), so deaths no longer say "a wild animal"; added
  `item-creature-zombiebees`.

Tooling and docs
- `validate-assets.py` checks the Rot Concentrate portion, death names for
  every entity, and the bonfire class.
- 40 new regression assertions (`tests/ReleaseBlockerRegression.cs`); 2.2
  instability and wear tests updated to the new calibration.
- Corrected docs listed in `docs/REVIEW_2026-12.md` §8 (FEATURES, DESIGN,
  KNOWN_ISSUES, playtest guide, mod guide).

## [2.2.0] — unreleased (branch `feature/2.2-weather-instability`)

Engine APIs verified against the 1.22.7 assemblies (decompiled): vanilla
`WatchedAttributes` float `intoxication` (vanilla adds with `Math.Min(1.1f, …)`,
decays in `EntityBehaviorHunger`); `WeatherSystemBase.GetPrecipitation(double,
double, double)` (= max(0, rain cloudness − 0.5)); `SystemTemporalStability.
GetTemporalStability(double, double, double)` (includes storm glitch) and
`StormData.nowStormActive`. All lookups go through `IEnvironmentProbe`
(`VanillaEnvironmentProbe`; fallback dry / stability 1.0 / no storm).

Gameplay
- **Bitter Poultice** (`seventhnightzombies:bitterpoultice`, class
  `SeventhNightBitterPoultice`): shapeless horsetail poultice + rot + charcoal
  **or `game:powder-sulfur`** (the requested `game:powderedsulfur` does not exist
  in 1.22.7). Once per untreated infection: +`StabilizerExtensionDays` (1.5, main,
  `/zombieconfig stabilizerdays`) to the infection day, +`StabilizerIntoxicationAmount`
  (0.9, advanced) vanilla intoxication clamped to 1.0, Traits republished.
  Refused (not consumed) when not infected, already treated or already used;
  past the deadline the player turns. Server-only flag
  `seventhnight-stabilizer-used`, cleared on cure, respawn and new infection.
  Uses the vanilla reed-poultice shape with the mod's own textures.
- **Rain:** detection ×`RainDetectionRangeMultiplier` (0.75, main,
  `raindetection`) at precipitation ≥ `RainPrecipitationThreshold` (0.2,
  advanced), sampled in prey scans; zone noise ×`RainNoiseMultiplier` (0.5,
  advanced) at the sunset roll when raining at the zone centre.
- **Temporal storms:** storm state cached once per core tick; detection
  +`TemporalStormDetectionBonus` (16, main, `stormdetection`); with
  `TemporalStormWakesDormantAnytime` (on, main, `stormwakesdormant`) dormant
  zombies may wake at any hour ignoring sunlight (pause, claims, active cap and
  wake budgets still apply).
- **Temporal instability:** special-variant chances ×up to
  `UnstableZoneMaxVariantMultiplier` (2.5, main, `unstablevariantmult`) below
  `UnstableZoneStabilityThreshold` (0.85, advanced), normalized above 1; sunset
  **rift leak** (`UnstableZoneRiftLeakEnabled`, main, `riftleak`): +1 dormant
  normal per explored zone with cached centre stability <
  `UnstableZoneRiftLeakThreshold` (0.7) while under `UnstableZoneRiftLeakZoneCap`
  (10) and `DormantPopulationCap`. Stability is never cached during storms.

Internals
- `KillFromInfection` reads current health from the watched `health` tree
  (same value as `EntityBehaviorHealth.Health`) instead of requiring the
  behaviour instance; lethal damage unchanged.
- `ZombiePopulation.AddZoneCenterDormant` (cap-respecting); `ZombieVariantRules.
  ScaledChances/Roll(roll, config, multiplier)`.
- `validate-assets.py` checks the Bitter Poultice item, lang, textures and both
  recipes.
- 2,056 regression assertions (64 new: `tests/WeatherRegression.cs`,
  `VariantRegression.RunWeather`); 11 feature mutations each caught.

Not verified in a running game.

## [2.1.0] — unreleased (branch `feature/2.1-counterplay-ecology`)

Gameplay / counterplay
- **Offline infection grace** (`InfectionPauseWhileOffline`, on, main,
  `/zombieconfig infectionpauseoffline`): server-only player attribute
  `seventhnight-infection-last-seen-day` updated each infection tick and on
  disconnect; on login the infection, first-dose and last-dose days shift by the
  time spent offline and the Traits-tab deadlines are republished immediately.
  Cleared on cure and respawn.
- **Horde twilight fix** (`HordeSpawnIgnoreSunLight`, on, main,
  `/zombieconfig hordeignoresunlight`): horde waves check block light only, so
  the 17:55 opening wave is no longer blocked by twilight; torches still protect.
- **Dormant-first wakes** (`DormantWakeBeforeAmbient`, on, main,
  `/zombieconfig dormantfirst`): zones wake stored zombies before creating new
  ambient ones. Off restores ambient-first.
- **Screamer wind-up** (`ScreamerWindupSeconds` 2, advanced): the Screamer
  stands still after its scream; killing it during the wind-up cancels all 10
  summons. 0 = instant.
- **Bloater reinforcement strip** (`BloaterReinforcementDamage` 30, main,
  `/zombieconfig bloaterreinforcementdamage`; `BloaterReinforcementRadius` 3,
  advanced): a Bloater's real death removes reinforcement strength in a sphere,
  preserving owners/groups, never breaking blocks, respecting claims,
  block entities and `ProtectReinforcedBlocks`.
- **Zone noise** (`ZoneMaxNoiseScore` 0.35, `ZoneNoiseDecayMultiplier` 0.5,
  advanced): player block placing/breaking and bell rings raise a zone's
  attraction at the next sunset roll, then decay. `LastWatchSave` v9 adds
  `NoiseScore` (v1–9 load; unknown versions still fail closed).
- **Alpha-led migration packs** (`AlphaMigrationPackSize` 5, advanced): a
  migrating dormant Alpha takes up to 5 dormant normals from its zone along the
  same step. Same atomic transaction and conservation checks.
- **Bell inspection:** right-click a watchtower bell for a qualitative reading
  of the dead nearby and the direction of the heaviest adjacent zone (new block
  class `SeventhNightWatchtowerBell`; block code unchanged).

Assets / lang
- Removed the orphaned Alpha funeral mask lang entries (the item does not exist).
- Rot Covered Tunic description now says it is made with 16 raw Rot.
- (Corrected in 2.2.1: this description only became true when 2.2.1 set
  `portionSizeLitres` to 1.) Rot Concentrate description now matches the recipe: all four pot slots with
  equal Rot; 1 Rot per slot (4 total) per concentrate (6 per slot brews 6).
  (`portionSizeLitres` only applies to liquids and has no effect on Rot.)
- New `blockdesc-watchtowerbell`.

Internals / tooling
- `ReinforcementWear` + `IReinforcementAccess`: one owner-preserving wear rule for
  sieges and Bloaters (siege behaviour unchanged).
- `scripts/gen-design-appendices.py` regenerates `docs/DESIGN.md` appendices;
  part of `scripts/refresh-config-files.sh` and its CI drift check.
- `validate-assets.py` checks the bell class, orphaned mask keys and the
  tunic/concentrate descriptions against their recipes.
- 1,992 regression assertions (89 new: `tests/EcologyRegression.cs`,
  `VariantRegression.RunCounterplay`); new tests mutation-checked.

Not verified in a running game or dedicated server.

## [2.0.10] — unreleased (branch `fix/2.0.10-stability`)

Gameplay
- Corpses drop 1 `game:gear-rusty` instead of 1 `game:hide-raw-small`. Config
  `CorpseSmallHides` → `CorpseRustyGears` (a saved hide count is carried over
  once; the old key is retired). `/zombieconfig rustygears`.
- Infection: new `CureStartWindowDays` (default 2): the first Mycobiotic Cure
  dose must be taken within 2 in-game days of infection, otherwise it is refused
  and not consumed (window ignored when `InfectionFatalEnabled=false`). While
  treated the fatal deadline is `max(infection + InfectionFatalDays,
  firstDose + CureDosesRequired × CureDoseIntervalDays)`, so a timely course
  always completes. New player attribute `seventhnight-first-cure-dose-day`
  (estimated for saves from 2.0.9). `/zombieinfection` shows the start window.
  `/zombieconfig curestartwindow`. (#6)
- Infection chat is reduced to one line when infection lands ("You have
  acquired the trait: Zombie infection. See Character > Traits."); the
  per-bite "Zombie wound: n/4" counter messages were removed. Lang key
  `infected-acquired` (English fallback built in).
- `/zombieconfig` changes now apply to the running server immediately (still
  saved to the config file); dependent settings are re-validated together.
  `/zombiediagnostics` toggles the profiler live. Hand edits to the JSON files
  still need a restart.
- New `/zombieconfig` names: `protectclaims`, `normalhits`, `alphahits`,
  `curedoses`, `doseinterval`, `attackdamage`, `detectionrange`,
  `hordeblockbreakchance`, `deathalpha` (60 in total).
- New `QUICKSTART.md`, shipped in the mod ZIP: first start, how to change
  settings, the most useful settings with defaults and short names, all
  commands. Generated from source by `scripts/refresh-config-files.sh`
  (CI-checked).
- Mycobiotic Cure can also be crafted with a horsetail poultice (reed or
  linen, `game:poultice-*-horsetail`) instead of a clean bandage.
- Infection now appears in the character dialog's **Traits** tab ("Zombie
  infection": start window or treatment progress, next dose, fatal countdown).
  Harmony postfix on `CharacterSystem.getClassTraitText`; the server publishes
  deadlines in watched attributes `seventhnight-infection-fatal-day`,
  `-cure-start-by-day`, `-cure-next-dose-day`, `-cure-doses-required`.

Fixes
- Stronghold/bell/bonfire records are validated against the world and blocks
  broken by zombies are forgotten immediately: no more "ghost" strongholds
  attracting zombies and reinforcing new blocks. (#7)
- Zombies give up on an unreachable rot-concentrate pile after 15 s without
  progress and ignore it for 60 s. (#12)
- Migration conservation check now compares recomputed stored counts and
  repairs counter drift. (#3)
- Bell overrun message uses `ZoneBellOverrunThreshold`; NaN fallbacks for
  `ZoneBaseDailyMigrationChance`/`ZoneStrongholdBonus` match their defaults.

Performance (#5, #9)
- Bait index is event-driven (`SlotModified`) instead of a 2 s timer on every
  ground-storage pile.
- Sunset industry scan enumerates loaded block entities instead of ~304k block
  reads per zone. Finished charcoal piles no longer count; active pits do.

Cleanup (#10)
- Removed never-called dormant wake code and the never-set `AwaitDeparture`
  flag; removed 34 inert settings/markers and 10 never-called config upgrade
  routines (old values are ignored and dropped on the next config rewrite).
- `DEFAULT-*.json`, `CONFIG-REFERENCE.md`, `docs/CONFIGURATION.md` regenerated
  from source by `scripts/refresh-config-files.sh`; CI fails on drift.
- 60 new regression assertions (`tests/StabilityRegression.cs`,
  `VariantRegression.RunStability`); 1903 total. `validate-assets.py` checks
  the cure recipe accepts both binders.

Not verified in a running game or dedicated server.

## Repository onboarding — 2026-11-23 (no gameplay changes)

### Repository
- Imported the v2.0.9 stable source unmodified as the baseline
  (archive SHA-256 `8c43186e…6ad062`, branch `baseline/v2.0.9`, tag `v2.0.9`
  pending — see `docs/AGENT_HANDOFF.md`).
- Added `.gitignore`, `scripts/fetch-vs-server.sh`, `scripts/validate-assets.py`,
  `scripts/gen-config-doc.py`, `tools/ConfigDump`, GitHub Actions CI.
- Added documentation under `docs/` (architecture, features, population,
  migration, configuration, commands, testing, known issues, roadmap, handoff).
- Rewrote `README.md` as a repository overview. The original README text is
  preserved verbatim in `docs/history/README-v2.0.9-original.md` and at the
  baseline commit. Note that `README.md` is copied into the packaged mod ZIP.

## [2.0.9] — stable

From `UPDATE-NOTES.md` / `CHANGELOG-v2.0.1.md` (author's notes, unverified by
this audit beyond code reading):

- Admin-only `/zombieween`: +5 dormant normals per recorded generated/loaded
  zone (bypasses `DormantPopulationCap`), +2 Mycobiotic Cure per online player.
- World-saved explored-zone ledger (includes old saved activity and dormant zones).
- Windows packaging derives the ZIP name from the version and backs up older
  mod ZIPs outside `Mods` before installing.
- Gameplay identical to 2.0.9-rc.2.

## [2.0.9-rc.1]
- Restored vanilla ground-pile placement of Rot Concentrate and the 32-block
  lure (one concentrate eaten per pile every 2 s).

## [2.0.8-rc.1]
- Sharpened wooden stakes: catch zombies within 2 blocks for 3–20 s, 5 damage,
  30 s persisted countdown, then become a loose stick.

## [2.0.5-rc.1]
- `/zombiepause` / `/zombieunpause` (persisted). Rare variants: Grabber 4%,
  Hive 2%, Screamer 1%, Bloater 3%. Tinted taller variants, crate strongholds,
  20 HP per accepted cure dose, consumed bonfire starters.
- Seventh Night Zombies and The Last Watch merged into one mod (mod ID
  `seventhnightzombies` kept).

## [2.0.1]
- `SpawnMaxLightLevel` default 10 → 12 (inclusive) for ambient, dormant and
  death-Alpha placement.

Earlier history is summarised in `docs/history/README-v2.0.9-original.md`.
