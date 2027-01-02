# The Last Watch Zombies — Complete Design Document

> **Audience:** another AI (or developer) who has never seen this project and
> must be able to (a) brainstorm new features with full understanding, and (b)
> rebuild the mod from scratch if the source were lost. Every rule, number,
> algorithm, save format and asset definition needed for that is in this file.
> Numeric defaults and asset definitions in the appendices are generated from
> the repository; the narrative was written from the source code.
>
> **Snapshot:** version **2.2.0** (unreleased) on branch
> `feature/2.2-weather-instability` (built on `feature/2.1-counterplay-ecology`,
> itself on `fix/2.0.10-stability`) of
> https://github.com/Beanidip/the-last-watch-zombies (2026-12). `main` still
> carries 2.0.9 gameplay. 2.1 additions (offline infection grace, horde
> block-light rule, dormant-first wakes, Screamer wind-up, Bloater reinforcement
> strip, zone noise, Alpha-led packs, bell inspection) and 2.2 additions (Bitter
> Poultice, rain and temporal-storm modifiers, temporal-instability variant
> scaling and rift leak) are verified by tests only, not yet in game. Author: **Beani**. License: MIT.
> The author has confirmed in game: rusty-gear loot, the 2-day cure window,
> horsetail-poultice recipe, Traits-tab display and the single infection
> message. Everything else is verified by code reading and 2,056 automated
> assertions, not by long multiplayer play.

---

## 0. How to use this document

* §1–§2: what the mod is and what it is trying to feel like.
* §3: the world model (zones, active vs dormant zombies) — read this before any system.
* §4: every gameplay system, each with **rules → numbers → algorithm → state → edge cases**.
* §5–§7: code architecture, persistence formats, configuration.
* §8–§9: commands and content (blocks, items, entities, recipes, lang).
* §10–§11: build/test tooling and a step-by-step **rebuild plan**.
* §12–§13: known issues, design tensions, brainstorming seeds.
* Appendices: exhaustive generated reference (every config key with range,
  every recipe, block/item/entity JSON, lang strings, `/zombieconfig` names).

Conventions: "in-game day" = Vintage Story calendar day (default 24 in-game
hours ≈ 48 real minutes). "Real seconds" = wall-clock server time.
"Zone" always means the mod's 96×96-block zone (§3.1). Default values are given
in parentheses, e.g. `MaxActiveZombies` (250).

---

## 1. Identity and hard constraints

| Item | Value | Why it matters |
|---|---|---|
| Game | Vintage Story **1.22.7** (stable), .NET **10** | API surface; the csproj targets `net10.0` |
| Mod type | `code` mod, `side: Universal`, required on client **and** server | Clients need assets, entity class, Traits-tab hook |
| Mod ID | `seventhnightzombies` | **Never change**: saved item/entity/block codes in player worlds use this domain |
| Display name | The Last Watch Zombies | |
| C# namespace | `SeventhNightZombies` | |
| Assembly | `TheLastWatchZombies.dll` | |
| Package | `thelastwatchzombies_<version>.zip` | Built by an MSBuild target |
| Asset domains | `seventhnightzombies` (everything), `seventhnight` (legacy codes from the original "Seventh Night Zombies" mod so very old worlds still load) | |
| Dependencies | `game` 1.22.7, `survival` | Uses VSSurvivalMod types (reinforcement, ground storage, doors, character system) |
| History | 2.0.x merged two older mods — **Seventh Night Zombies** (zombies, hordes, infection) and **The Last Watch** (zones, dormant population, migration) — into one | Explains naming: `SeventhNight*` = combat/horde/infection side, `LastWatch*` = population/world side |

Non-negotiable engineering rules (carry these into any rebuild or extension):

1. **Save compatibility.** Keep the mod ID, every entity/item/block code, every
   SaveGame key and every JSON field name listed in §6. If a format must change,
   bump its `Version` and migrate old data on load.
2. **Persistent population is the defining feature.** Zombies are a conserved
   resource that sleeps, travels and returns — not disposable spawns.
3. **Never destroy saves.** A corrupt save blob must stop the server, never be
   overwritten with empty data.
4. **Performance on long-running multiplayer servers.** Every expensive
   operation is budgeted, staggered or event-driven; no per-tick world scans.
5. **Server authority.** All gameplay state lives on the server; clients only
   render and read synchronized ("watched") attributes.
6. **Config changes never silently overwrite an admin's values** without an
   explicit, versioned migration.
7. **Land claims are sacred** by default: no spawning inside claims, no block
   damage or door opening in claims.

---

## 2. Vision, pillars and player experience

**Fantasy:** a believable, slow-burning zombie apocalypse inside Vintage Story.
The dead are a *population* that lives in the world: they wander, sleep,
migrate toward signs of life, mass around settlements, and come back to places
you thought you had cleared. Every seventh night, they come in force.

**Pillars**

1. *Persistence over spawning* — the world remembers how many zombies are where.
2. *Your actions draw them* — roads, forges, livestock, strongholds and your own
   presence make a place louder; zombies drift toward noise over sunsets.
3. *Defend what you build* — sieges chew through walls; reinforcement, claims,
   strongholds, stakes, bait and bonfires are your tools.
4. *Consequences* — bites infect; infection is a race against a calendar that
   requires crafting and discipline to survive.
5. *Readable systems* — bells, the admin map, chat cues, the Traits tab and
   status commands tell players what the simulation is doing.
6. *Configurable* — every number is a setting; admins tune difficulty live.

**Core loops**

| Time scale | Loop |
|---|---|
| Seconds | Zombie notices you (32 blocks), pursues, bites; you fight, sneak or flee. Stuck zombies batter walls. |
| One night | Each occupied zone first wakes its stored (dormant) zombies in small batches, then — once none are waiting — spawns up to 5 fresh zombies in the dark (light ≤ 12). |
| Each sunset (18:00) | Migration roll: stored zombies drift between zones toward attraction; bells ring; daily quotas reset. |
| Every 7th night | Horde: raven cry at 17:55, 10 real minutes of waves scaled to player count; zombies hit harder at walls and open doors. |
| Days | Infection clock (paused while you are offline): 2 days to start the cure, 7 days until death if untreated, 6 daily doses to cure. |
| Weeks | Settlements grow louder (paths, strongholds, industry); populations concentrate around them; bonfires and masks become strategic. |

---

## 3. World model

### 3.1 Zones

* A **zone** is 3×3 chunk columns = **96×96 blocks**, all heights, per dimension:
  `WatchZone(Dimension, X, Z)` with `X = floor(blockX / 96)`, `Z = floor(blockZ / 96)`
  (floor division, so negative coordinates work). From chunk coords:
  `floor(chunkX / 3)`.
* Zone distance is **Chebyshev** (ring) distance; different dimensions are
  infinitely far apart.
* Zones carry persistent state only when there is something worth saving
  (`WatchZoneState`, §6.2): ambient/dormant counters for the current cycle,
  per-player spawn statistics, player deaths this cycle, stone-path count,
  permanent-settlement flag, trader-seeded flag, bell/stronghold/bonfire
  records and bonfire day records.
* An **explored-zone ledger** records every zone whose chunk column was ever
  loaded or generated (dimension 0), for the `/zombieween` event.

### 3.2 Active vs dormant zombies

| | Active | Dormant |
|---|---|---|
| What | A real `Zombie` entity with full AI | A **count** in the dormant pool |
| Granularity | One entity | Per chunk (dimension, chunkX, chunkY band, chunkZ): `Normal` and `Alpha` counts |
| Persists via | The engine's normal chunk save | SaveGame JSON blob |
| Keeps variant/HP/cooldowns | Yes | **No** (only Normal vs Alpha) |
| Counts against | `MaxActiveZombies` (250) | `DormantPopulationCap` (250) for natural additions |
| Moves | By AI | By the sunset migration only |

Key consequences:

* A zombie in a chunk that unloads stays an **entity** in that chunk (frozen);
  it does not become dormant and does not migrate.
* An active zombie becomes dormant only through **idle expiry**: no prey and no
  Survival player within 64 blocks (±32 Y) for 300 s → it "expires" and its
  count is added to the pool at its current chunk (if the pool is under its cap;
  otherwise it simply vanishes).
* Dormant zombies leave the pool only by **reactivation** near a Survival
  player in their zone, at night. By default (`DormantWakeBeforeAmbient`)
  they wake **before** any fresh ambient zombies are created in that zone.

### 3.3 Population flow

```
          (night, dark, unclaimed, ≤5/zone/cycle)
 world ──── ambient spawn ─────────────┐
 horde waves / admin spawns / screamer ┤
 death Alpha (after respawn) ──────────┤
                                       ▼
                               ACTIVE ZOMBIES ──── killed ──► corpse (30 s) ► loot, gone
                                  │    ▲
           idle 300 s, no player  │    │ reactivation (night, before ambient by default,
           within 64 blocks       ▼    │  3/zone & 8 global per 5 s, same placement rules)
                               DORMANT POOL ◄── trader seed (10, once/zone)
                                  │    ▲   ◄── /snseed, /zombieween, death-Alpha fallback
                     sunset       │    │
                     migration ───┘────┘ (counts move ≤1 zone, 2 during hordes; Alphas lead packs)
```

---

## 4. Gameplay systems

### 4.1 Zombie types

One entity class (`SeventhNightZombie` → C# `Zombie : EntityAgent`) serves six
entity codes; the variant is derived from the entity code.

| Variant | Code | HP | Speed × | Collision box (w×h) | Texture (2.2.2) | Special |
|---|---|---|---|---|---|---|
| Zombie | `zombie` | 20 | 1.0 | 0.65×1.85 | `zombie-normal` grey-green | baseline |
| Alpha | `alphazombie` | 44 | `AlphaSpeedMultiplier` 1.65 | 0.65×1.85 | `zombie-alpha` near-black, red eyes | ×1.25 damage, +32 detection, 2 bites infect, led pack, death spawn, 1/10 mask drop |
| Grabber | `grabber` | 24 | 1.15 | 0.65×1.85 | `zombie-grabber` cool green | leap |
| Hive Zombie | `hivezombie` | 28 | 0.9 | 0.65×1.85 | `zombie-hive` straw yellow | bee swarm |
| Screamer | `screamer` | 18 | 1.0 | 0.65×1.85 | `zombie-screamer` mauve | scream summons 10 |
| Bloater | `bloater` | 40 | 0.7 | 0.95×1.85 | `zombie-bloater` sickly olive | poison burst on death, +32 rot |

Base movement speed `MoveSpeed` (0.018, traverser units) × variant multiplier.
All share: eye height 1.65–2.0, knockback resistance 0.3 (Alpha 0.5),
`isMechanical: true` (in 1.22 its only effect is that mechanical-damage bonuses such as the Clockmaker's apply to zombies), step height
1.05, can climb ladders (climb up 0.028 / down 0.02), `deaddecay` 10000 h (the
mod handles corpses itself), no JSON drops (loot is code-driven).

**Temporal instability (2.2):** before the roll, `Spawn` samples vanilla
temporal stability at the spawn site (dimension 0 only;
`SystemTemporalStability.GetTemporalStability`, which already includes any
storm's glitch). Vanilla surface stability outside storms lies in 0.8–1.5,
and players start losing stability below 1.0. Below
`UnstableZoneStabilityThreshold` (1.0) the four special chances are multiplied
by `1 + t × (UnstableZoneMaxVariantMultiplier − 1)` with
`t = clamp((threshold − stability) / (threshold − UnstableZoneStabilityFloor))`
(floor 0.8, so the full 2.5× applies on vanilla's least stable surface ground and
during storms), then normalized if they exceed 1. Since 2.9.1 this includes `AlphaSpawnChance`.
(2.2.0 used `t = (threshold − stability) / threshold` with threshold 0.85, which
surface ground could barely reach: at most ~1.09×.)

**Variant roll** (every natural spawn not already an Alpha: ambient, horde, dormant
reactivation, `/snspawn`): one random number `r∈[0,1)`; Grabber if `r<0.04`,
Hive if `<0.06`, Screamer if `<0.07`, Bloater if `<0.10`, Alpha if `<0.11`
(2.9.1, `AlphaSpawnChance`), else Zombie. Chances are config; if they sum above
1 they are normalized.
Special variants must fit their body (§4.3 `CanFitVariant`: 1.85 high for every
type since 2.2.2; the Bloater is wider) or the spawn fails (the slot/count is
not consumed).

**Model (2.3):** the Grabber, Hive Zombie, Screamer and Bloater are back on
their own 2.0.9 shapes (`shapes/entity/<type>.json`: the
Grabber's long body and arms, the Hive Zombie's beehive head, which uses the
vanilla skep textures and replaces its head, the Screamer's long neck, the
Bloater's wide torso). `scripts/build-variant-models.py` gives every part
they share with the zombie model that model's faces, so the same face and
clothes land on them (stretched on longer or wider parts). Collision boxes stay 1.85 high (2.2.1), so the taller
bodies still pass 2-high doors. Normal and Alpha zombies share the original
2.0.9 zombie shape,
`shapes/entity/zombie.json` (texture code `zombie`, 32×77 UV atlas, 12 visible
parts, hidden knife/saw/shovel props, `idle` unchanged from 2.0.9, facing −X like every vanilla creature), and every type
has its own colour texture `textures/entity/zombie-<type>.png` (96×231, 3 px per shape
unit). `scripts/build-zombie-model.py` paints the textures procedurally (face,
apron and shirt front on each part's −X "west" side; vanilla creatures face
−X: the 1.22.7 wolf's neck is at lower X than its tail) and, with
`--relayout`, re-packs the shape's UVs so every visible face points at the one
`#zombie` texture. A reworked model built from the author-supplied
`traderzombie_bundle.zip` was tried earlier in 2.2.2 and retired at the
owner's request (git history up to `8403c9d`). There is no runtime tint any
more.

**Animations (2.11):** `scripts/build-zombie-animations.py` writes `walk`, `attack`,
`attackleft`, `attackgrab`, `attackbite` and `die` into the zombie and the four special
shapes, fitted to each body: the feet are solved onto the ground and the falling body
rests on its lowest part. `walk` is a limp (right leg steps, left leg drags). Each blow
picks an attack at random, never the last one and never one still playing
(`ZombieAttacks.Pick`); looks only, damage falls when the animation starts. Eating
bait plays `attackbite`. Survivor zombies use the vanilla seraph shape and keep its `hit`.

**Abilities** (checked every 0.5 s, only with a valid target in the same dimension):

* **Grabber leap** — target 2–7 blocks away (squared distance 4–49), on
  ground, not swimming, <3 blocks height difference, clear torso line:
  set motion to a horizontal unit vector ×0.22 plus 0.18 up (physics, no
  teleport), skip AI for up to 1.4 s until landed, cooldown
  `GrabberLeapCooldownSeconds` (8).
* **Hive bees** — target within 16 blocks with clear line, cooldown
  `HiveBeeCooldownSeconds` (30, set even if release fails). Spawns one
  `seventhnightzombies:zombiebees` swarm 1 block above the zombie if clear, max
  3 swarms within 16 blocks, global budget 2 releases/s. Swarm = vanilla bee mob
  (melee 0.25 dmg every 1.5 s, seek players within 15) that dies after 20
  simulated seconds (`lastwatchtemporaryswarm` behavior). Zombies never target bees.
* **Screamer** — on first clear sight of a target within 16 blocks, plays a
  scream (48-block range) and stands still for a **wind-up** of
  `ScreamerWindupSeconds` (2; ticked every 0.5 s, frozen while spawns are
  paused; saved as `lastwatch-scream-windup-remaining`). Killing it during the
  wind-up arms **no** summons. If it survives, it arms **10** summons with a
  60 s retry window (0 s wind-up = the pre-2.1 instant behaviour).
  Each 0.5 s step tries one summon: an ordinary zombie (never a special, so no
  chains) 4–10 blocks away, needs solid ground, room, unclaimed land, no living
  agent in the spot, active cap free, global budget 4/s. Summons ignore
  time/light/quotas. Pause freezes the countdown. Death cancels the rest.
* **Bloater burst** — only on a *real death* (never expiry/removal), once:
  drops `BloaterRotDrop` (32) extra rot immediately, then every Survival player
  within `BloaterBurstRadius` (4) with a clear line takes `BloaterBurstDamage`
  (4) poison damage and gets "rot poison" for `BloaterPoisonSeconds` (10) at
  `BloaterPoisonDamagePerSecond` (0.5). Rot poison is separate from infection
  and is cleared on respawn. **Reinforcement strip (2.1):** every reinforced
  block within a sphere of `BloaterReinforcementRadius` (3) loses
  `BloaterReinforcementDamage` (30) strength, re-applied under the original
  owner and group (unknown owner → unchanged); at 0 only the reinforcement is
  cleared — blocks are never broken. Skipped entirely if
  `ProtectReinforcedBlocks`, `!BlockBreakingEnabled` or damage 0; per block it
  uses the siege protection filter (claims, block entities, protected codes).

### 4.2 AI (per zombie, server side)

Decision order every entity tick (`Zombie.OnGameTick`):

1. **Stake trap** — if caught, freeze horizontal motion and skip everything.
2. Dead or dormant → stop.
3. **Variant ability** (above); a Grabber mid-leap skips the rest.
4. Advance pathfinder, cooldowns, NPC-interest budget.
5. **Rot bait** (§4.9.5) — overrides everything while pursued.
6. **Prey scan** every `AiPreyScanIntervalSeconds` (0.85) + 0–250 ms jitter, if
   the shared scan budget allows (`AiPreyScansPerSecond` 160 across the server).
7. **Chase** a valid target, else lost-target walk, else follow an Alpha, else roam.

**Who can be targeted** (`CanZombieTarget`, re-checked continuously):
alive `EntityAgent`, not a zombie, not the mod's bees, not a "mechanical/rust"
creature (code or class name containing locust, bell, drifter, shiver, bowtorn,
rust, mechanical, clockwork). Players only in **Survival** mode, and not while
protected by a crouched funeral mask or a worn rot tunic. Default prey =
players, humanoid NPCs/traders (code/class/shape contains trader, villager,
npc, humanoid, seraph, player), and any non-`game:` (modded) creature; vanilla
animals are ignored (`IgnoreVanillaAnimals`). `TargetWhitelist` /
`TargetBlacklist` patterns (`domain:path`, trailing `*` = prefix, no domain =
any domain) adjust this; blacklist wins; neither overrides game-mode protection.

**Detection** (`FindPrey`): nearest eligible entity within `DetectionRange`
(32; `HordeDetectionRange` 80 during hordes; +`AlphaDetectionRangeBonus` 32 for
Alphas). **No line-of-sight check.** A sneaking player is only acquired within
40% of the range and with 25% chance per scan, and is always detected within 4
blocks; once acquired, sneaking does not shake a zombie. If an NPC is nearer
than a detected player, a second query prefers the player.

**Weather (2.2):** each prey scan samples vanilla precipitation at the zombie
(`WeatherSystemBase.GetPrecipitation`). At or above
`RainPrecipitationThreshold` (0.2) the range is ×`RainDetectionRangeMultiplier`
(0.75). While a temporal storm is active (cached once per core tick from
`SystemTemporalStability.StormData.nowStormActive`) `TemporalStormDetectionBonus`
(16) is added after the rain multiplier.

**NPC interest:** a zombie may chase traders/NPCs for `NpcTraderInterestSeconds`
(120) per encounter window; the window is renewed only after it loses a player
target. Expiry drops the NPC immediately.

**Chase** (`ChasePrey`):
* Melee when squared distance < 2.4 and a clear torso-height line: every
  `AttackCooldownSeconds` (2.5) deal `AttackDamage` (2) ×1.25 for Alphas as
  blunt damage; if a player actually lost HP → infection hit counter (§4.7).
* Movement: in open terrain within `PursuitDirectWalkRangeBlocks` (10) and
  ≤1.4 blocks height difference, steer directly every
  `PursuitSteerIntervalSeconds` (0.55) (sampled collision ray every 0.7 blocks).
  Otherwise request an async A* path (budget `AiRouteRequestsPerSecond` 60/s,
  one pending request per zombie, stale after 5 s), re-path every
  `SiegeNavigationRefreshSeconds` (2) only if prey moved ≥1.5 blocks or the path
  ended/failed.
* **Siege** (§4.8) when stuck.
* During hordes, try to open a door ahead every 2 s.
* Random moan every 1–30 s (28-block range); hurt grunt on HP loss (0.65 s cooldown).

**After losing a target:** walk to the last seen position for
`ZombieLostTargetPursuitSeconds` (25), no block breaking.

**Alpha following:** a non-Alpha with nothing to do follows the nearest Alpha
within `AlphaFollowRange` (32), stopping at 3 blocks, re-routing every 3 s.

**Roaming:** walk 30 s / pause 10 s cycles toward a random heading in 6-block
legs at 55% speed, re-routing every 4 s.

**Idle expiry → dormancy:** idle timer resets while chasing or while any
Survival player is within `ZombieKeepActiveRadiusBlocks` (64, ±32 Y), checked
every `ZombiePresenceCheckSeconds` (10) against a server-wide player snapshot
refreshed every 5 s. At `ZombieIdleDespawnSeconds` (300) the zombie calls
`Die(Expire)` → dormant pool (§4.4).

### 4.3 Natural (ambient) spawning

Runs in the core 1 s tick when the **automatic spawn window** is open: not
paused; if `ZombieSpawnNightOnly` (on) only between `NightStartsAtHour` (18) and
`NightEndsAtHour` (6); if `ZombieSpawnHordeNightOnly` (off) only on horde
nights; plus `AmbientSpawnRequiresNight` (on) for new ambient zombies.

Algorithm per tick:
1. Collect online Survival players in **dimension 0**; group them by zone.
2. If below the active cap: for each occupied zone (random order) that is not
   waiting for dormant wakes (dormant-first, §4.4) and still has ambient slots (`zombiepopdailyaddlimit` 5 per zone per sunset cycle, shared
   by everyone in the zone) and is not in placement backoff: roll
   `p = 1 − (1 − AmbientSpawnChancePerSecond)^dt` (0.30/s). On success pick a
   random player in the zone and run **placement** (below). A successful spawn
   spends one slot (credited to that player in statistics). Failures never
   spend slots.
3. Placement failures feed `SpawnRetryBackoff`: after 3 consecutive failures in
   a zone wait 15 s, then 30 s, then 60 s max; success or leaving the zone clears it.

**Placement** (`TrySpawnNear`, shared by ambient spawns and dormant wakes):
up to `SpawnPositionAttempts` (64) random columns **inside the player's zone**,
between `SpawnMinDistance` (20) and `SpawnMaxDistance` (48) blocks horizontally
from the player (75% of attempts sample within min+20). For each column, start
at the terrain heightmap + 1 and test ±`SpawnSurfaceVerticalTolerance` (5)
heights (±8 for hordes), within 32 blocks of the player's Y:
* chunk loaded for feet, head and ground;
* feet and head have no collision boxes and no liquid; ground top face solid.
  Snow up to .25 high at the feet is allowed: the zombie stands on it;
* not inside a land claim (`ProtectClaims`), unless horde + `HordeSpawnsInClaims`;
* light at feet and head (`MaxTimeOfDayLight`, i.e. sun-adjusted + block light)
  ≤ `SpawnMaxLightLevel` (12), unless horde + `HordeSpawnIgnoreLightLevel`;
* no living zombie within 1 block horizontally / 2 vertically;
* every online player ≥ `SpawnMinimumOtherPlayerDistance` (12) away.

Light rule (`Rules.GetSpawnLightMode`): ambient spawns and dormant wakes check
`MaxTimeOfDayLight`; horde waves check **only block light** when
`HordeSpawnIgnoreSunLight` (on), so twilight at 17:55 never blocks a wave while
torch-lit areas still do; `HordeSpawnIgnoreLightLevel` ignores light entirely.

**Spawn** (`Spawn`): refuse if paused or at `MaxActiveZombies` (250, 0 =
unlimited; "active" = alive and loaded, tracked by an O(1) ID set maintained by
spawn/load/death/despawn events). Roll variant, check the body fits
(`CanFitVariant`: radius 0.33, Bloater 0.48; height per variant), create entity
`seventhnightzombies:<code>` with random yaw, mark horde spawns with watched
bool `seventhnight-horde-spawn`.

### 4.4 Dormant population

**Entries**

| Source | Rule | Cap |
|---|---|---|
| Idle expiry | Despawn reason `Expire` or `OutOfRange` of a live, non-corpse zombie; counted at its current chunk; Alpha stays Alpha | `DormantPopulationCap` (250, natural count only): at cap the zombie is lost (counted as `dormant.capDiscarded`) |
| Trader seed | First time a trader entity is seen (spawn or load) in a zone: +`ZoneTraderDormantSeed` (10) normals, once per zone ever | cap |
| Death Alpha fallback | No safe spot after the death respawn → +1 dormant Alpha at the death chunk | cap |
| `/snseed`, `/snseedneighbor` | +10 normals in your zone / the zone east | cap |
| `/zombieween` | +5 normals per recorded zone | outside the cap (tracked as `EventSeeded`) |
| Migration | Moves existing counts | n/a |

**Duplication guard:** before adding, the entity gets `IsDormant = true` and
watched bool `seventhnight-dormant-counted`. If such an entity is ever loaded
again, it is removed (reason `Removed`) without adding a count. `Unload`
despawns are ignored (the entity stays in its chunk save).

**Reactivation** (core tick, every `DormantWakeIntervalSeconds` 5 s, only if
below the active cap): for each zone with an online Survival player (dimension
0, random order) that has dormant counts, an unspent daily wake limit (`DormantReactivationPerZonePerDay`, 0 = unlimited)
and no backoff: try up to `DormantWakeBatchSize` (3) wakes, bounded globally by
`DormantMaxTotalWakesPerPass` (8) per pass, failures included; stop the zone on
the first failure. Each try uses the same placement as ambient spawning; on a
valid site take one count from the first non-empty chunk of that zone (Alpha
first), `Spawn` it (variant re-rolled; Alpha stays Alpha), and **only after a
successful spawn** decrement the count and record the wake.

**Temporal storms (2.2):** while a storm is active and
`TemporalStormWakesDormantAnytime` (on), the dormant pass also runs outside the
night schedule (`DormantWakeWindowOpen`) and its placement ignores sunlight
(block light still protects). Pause, claims, the active cap and the wake
budgets still apply; ambient spawning stays on its normal schedule.

**Ordering:** with `DormantWakeBeforeAmbient` (on, 2.1 default) a zone wakes
dormant zombies without waiting for its ambient quota, and creates **no new
ambient zombies while it still has dormant ones to wake** (unless its daily
wake cap is hit). Off = legacy ambient-first: wakes start only after the zone's
5 ambient slots are spent.

**Invariants:** counts never negative (validated on load, decremented only
after success); failed wakes never lose population; the running total
(`DormantCount`) is verified against the stored counts after every migration and
repaired if it drifted.

### 4.5 Migration and settlement ecology

**When:** `LastWatchZones` 5 s tick; when the calendar hour ≥
`ZoneMigrationHour` (18) on a day number greater than the last roll. One roll
per in-game day; skipped days (sleep, offline) are not replayed. Just before
the roll, a due seventh-night horde is started (so horde nights migrate 2 steps).

**Before scoring:** validate every building record against the world (§4.9.1).

**Attraction score** for each candidate target zone (zones with paths, deaths,
strongholds, settlement, a Survival player at sunset, industry, or livestock):

| Source | Score |
|---|---|
| Stone paths (placed blocks whose code contains `stonepath`/`stone-path`, max 300 counted) | ×0.002 each |
| Player deaths this cycle | ×0.075 each |
| Any stronghold | +0.40 |
| Permanent settlement (≥25 paths and a stronghold, set at placement, never cleared) | +0.30; since 2.8 full for 3 sunsets with no stronghold and no player, then fading to 0 over 7 (`ZoneSettlementFadeStartDays`, `ZoneSettlementFadeDays`, 0 = never); a stronghold or player at sunset restores it |
| Each Survival player present at sunset **not** wearing a usable funeral mask | +0.10, max +0.30 per zone (2.8, `ZonePlayerPresenceMaxBonus`) |
| More than 10 loaded **domesticated** farm animals (code contains sheep, bighorn, goat, pig, chicken, hen, rooster, cow, bull, calf; since 2.8 only `generation` > 0 or `ownedby` set) | +0.12 |
| Forge block entity near the surface (8 below to 24 above heightmap) in loaded chunks | +0.08 |
| Active charcoal pit block entity | +0.10 |
| Anvil block entity | +0.06 |
| Each fire still burning (2.7): any `IHeatSource` block entity giving heat ≥ 1 that is not a forge (fire pit/campfire, clay oven, bloomery, pit kiln, coal pile, modded) | +0.05 each, max +0.15 (`ZoneFireActivityBonus`, `ZoneFireActivityMaxBonus`) |
| Zone noise (2.1, event-driven, max `ZoneMaxNoiseScore` 0.35) | +0.002 per block a Survival player places, +0.003 per block a Survival player breaks (2.8: not Creative/spectator), +0.01 per animal a player kills (2.7; 2.8: not drifters, locusts, mechanical creatures, wolves, hyenas, bees, traders, villagers), +0.08 once per zone per roll when its bells give a 1- or 2-ring warning (2.8; none for the overrun ring); added to the score at the roll, then ×`ZoneNoiseDecayMultiplier` (0.5), <0.01 → 0 |

Industry and fires are only scanned in zones with a Survival player, a
stronghold or (2.7) noise (the 32 noisiest), by enumerating the block entities
of the zone's loaded chunks. A heat source that throws is skipped. Ground
piles are only checked while burning. Since 2.8 this scan is sliced:
`BeginSunset` snapshots players, livestock and the zones to scan;
`SunsetSliceTick` (every 200 ms) scans `MigrationScanZonesPerTick` (8) zones;
scoring, planning and the atomic apply run in one tick once the scan is done.
`/zombiecycle` scans everything at once. The rift leak samples at most 256 new
zones' stability per sunset.

**Radius tier:** score ≥0.90 → 10 rings, ≥0.65 → 8, ≥0.40 → 6, ≥0.20 → 4, else 2.

**Bonfires** (independent lure, §4.9.3): a zone whose bonfire booked ≥3 fuel
stacks for today has **no outbound migration**; 6/9/12 stacks lure from 1/2/3 rings.

**Per origin zone** (cached): weights
* stay: `ZoneBaseDailyMigrationChance (0.02) × ZoneStayWeight (0.35)`;
* each of 8 neighbours: `0.02 × ZoneRandomNeighborWeight (0.65) / 8`;
* each attraction target at ring distance `d ≤ radius`: `min(0.85, 0.02 + score) / √d`;
* each bonfire lure in range: `min(0.85, 0.02 + 0.70) / √d`.
`chanceToMove = min(0.85, max(0.02, strongest single influence))`.

**Per dormant individual** (planned per origin zone by
`LastWatchZones.PlanZoneMigration`): with probability `chanceToMove`, pick a
goal by weight; "stay" does nothing; otherwise move **one zone step** toward the
goal (**two** if a horde is active), landing in a random chunk column of the
destination zone, same height band. **Alphas roll first:** each Alpha that
moves pulls up to `AlphaMigrationPackSize` (5) dormant normals from its zone
(its own chunk first) to the same landing chunk; the remaining normals then
roll independently. All moves form one atomic transaction (validated before
any debit; conservation checked after).

**Bells** (after a committed migration, loaded bells only): 3 rings if the
bell's zone holds more than `ZoneBellOverrunThreshold` (30) dormant, 2 if
migrants arrived in the bell's zone, 1 if they arrived in an adjacent zone.
Players within `ZoneBellRangeZones` (1) rings hear `watchbell` (one ring per
1.1 s) and get a chat line. If `ZoneMigrationChatAnnouncement` (on), everyone
gets "[The Last Watch] The undead are migrating! N dormant zombie(s) moved into
M zone(s)…".

**Weather and instability at the roll (2.2):** a zone's noise contribution is
×`RainNoiseMultiplier` (0.5) when it rains at the zone centre (sampled only for
zones with noise). After the bells, if `UnstableZoneRiftLeakEnabled` (on), every
explored dimension-0 zone whose centre stability is below
`UnstableZoneRiftLeakThreshold` (0.9; 0.7 in 2.2.0, which surface ground
never reached) gains **one dormant normal** at its centre chunk while it holds
fewer than `UnstableZoneRiftLeakZoneCap` (10), the natural pool is under
`DormantPopulationCap`, and fewer than `UnstableZoneRiftLeakPerSunsetCap` (20)
have leaked world-wide this sunset. Zone-centre stability is sampled lazily once
per zone and cached in memory; never sampled while a storm is active. Daily
roll only (not `/zombiecycle`).

**Daily reset at the roll:** ambient and dormant counters, per-player stats,
player deaths, used bonfire records. Paths, settlement, buildings and trader
flags persist. `/zombiecycle` runs a roll without the reset.

Worked example: one player alone, dormant zombies one zone away → each zombie
has ≈10% chance per sunset to step toward the player. A fortified settlement
(stronghold + 100 paths + settlement + 1 player = 1.0) pulls from 10 rings;
a zone 5 rings out sends roughly a third of its dormant zombies one step closer
each night.

### 4.5a Admin zone pins (2.5)
`/zombiepin` places named pins (max 100, save v10 `Pins`) on a square of zones
(Chebyshev radius 0–10). `ZonePins.Evaluate` combines every pin covering a
zone: any **Safe** pin wins (spawn multiplier 0, no Alpha, specials 1×,
blocks migration if any covering Safe pin has `BlockMigration`); otherwise the
maximum of each Threat/Epicenter value. Epicenter values fall off linearly,
`falloff = 1 − d/(radius+1)`. Effects: ambient quota `round(limit × spawns)`
(halves up; Safe 0), wake batch `round(batch × spawns)` clamped 1…per-pass
total, natural Alpha promotion `rand < alphaChance` then special odds ×
`specials` (stacked with temporal instability, normalised above 100%) for
rolled spawns only. Safe blocks ambient spawns, wakes (including horde
creatures) and horde-night wave placement; death Alphas and Screamer summons
are unaffected. Migration is clipped step by step at blocking Safe zones. The
rift leak skips Safe zones; Epicenters feed `EpicenterSunsetFeed` stored
normals at their centre chunk at the real daily sunset only, within
`DormantPopulationCap` and not under a Safe pin.

### 4.6 Seventh-night hordes

**Calendar:** `OutbreakDays = TotalDays − dayOrigin`, where `dayOrigin =
floor(TotalDays)` the first time it is needed (saved). Night *N* = day *N*
(1-based); a scheduled horde happens when `N % HordeEveryDays (7) == 0`, at
`HordeStartHour (18) − HordeMinutesBeforeStartHour (5) min` = **17:55**,
5 in-game minutes before the migration roll.

**Start conditions:** not paused, no horde running, that night not already
done, hour in [17:55, 18:00) (or at the migration roll as a fallback after time
jumps), and at least one Survival player in dimension 0 online. The night
number is saved as done (`seventhnight-last-natural-horde-night`). No scheduled
horde comes inside the world's monster grace timer.
`/zombiehordestart` starts one any time; if it is already a horde night, that
night counts as done.

**Running a horde** (`BeginHorde`), duration `HordeDurationSeconds` (600 real s):
* Chat: "A raven cries overhead. A 10-minute horde is approaching!"; per
  eligible player a raven caw plus 3 moans (400 ms + 550 ms apart, range 38).
* Opening wave: per Survival player in dimension 0, random
  `HordeInitialMinZombiesPerPlayer (3) … HordeWaveMaxZombiesPerPlayer (5)` fresh
  zombies, 20–48 blocks away (golden-angle radial search, not clipped to zones,
  ±8 heights), obeying active cap, **block light only** by default (sun and
  twilight ignored, §4.3) and claims (unless overridden), **not** spending ambient quotas. Shortfalls are retried every
  `HordeInitialRetrySeconds` (10) for up to 120 s.
* Existing zombies within 28 blocks of a player moan once.
* Waves every `HordeWaveIntervalSeconds` (180): `HordeWaveMin (1) … Max (5)` per player.
* While active: detection 80, siege strike chance 0.90, reinforcement damage 2
  per strike, door opening, migration double steps.
* End: "The horde has ended, but its dead remain." Spawned zombies persist.
* A restart resumes a running horde: its remaining time, next wave and score (defenders,
  fallen, kills) are saved (`seventhnight-horde-remaining`, `seventhnight-horde-record`).
* Starting another horde while one runs prolongs it and keeps the score.

### 4.6a The horde creature (2.3)

Not part of horde nights. One creature (`seventhnightzombies:horde`, class
`SeventhNightHorde`, `HordeZombie : Zombie` in `src/HordeEntity.cs`) drawn as
a crowd of ten zombie bodies. Full design and owner decisions:
`docs/HORDE_ENTITY_DESIGN.md`.

* **Forming:** in the dormant wake pass (`TryReactivateAtZone`), before single
  zombies wake, a zone holding `HordeEntityDormantThreshold` (15) or more
  stored zombies, at least `HordeEntityMembers` (10) of them normal, wakes 10
  normals as one horde. Same wake rules as single zombies; also blocked when
  disabled, paused, `HordeEntityMaxActive` (4) hordes exist, the active cap
  lacks room for 10, the zone's daily wake limit would be exceeded (each
  member counts) or the zone already has a horde. Storage is debited only
  after the spawn succeeds. Alphas never join. `/zombiespawn horde` spawns one
  without touching storage.
* **Health and bodies:** `HordeEntityHealth` (200) split evenly over the
  members; bodies standing = ceil(health ÷ share). Each loss plays a grunt
  (pitch 0.7) and a blood puff, lowers `lastwatch-horde-alive` and shrinks
  the selection box (2.8 / 2.0 / 1.25 wide at 7+ / 4+ / fewer). Bodies never
  come back.
* **Combat:** damage `max(AttackDamage, HordeEntityDamagePerMember (0.4) ×
  standing)`; reach 2.5 blocks; siege strike chance = `HordeBlockBreakChance`;
  speed × `HordeEntitySpeedMultiplier` (0.8); every hit is one infection bite.
  Collision box 1.2 × 1.85.
* **Population:** counts its standing bodies toward `MaxActiveZombies`;
  settling (idle expiry) stores its standing bodies once; death stores
  nothing and leaves one normal corpse with normal loot.
* **Look:** `shapes/entity/horde.json` (generated by
  `scripts/build-horde-model.py` from `zombie.json`): wrappers `B01`–`B10`,
  each around a full 12-part body (`B03_Head`, …), walk and idle out of step,
  wrappers sway; only B01/B03/B04/B07 attack, each with a different attack. The client behavior
  `lastwatchhordebodies` removes fallen bodies (wrapper plus parts) through
  the engine's `willDeleteElements` and `MarkShapeModified()`; B10 falls
  first, B01 last. 130 animation joints (engine cap 230).

### 4.7 Infection and the Mycobiotic Cure

**Getting infected:** each *damaging* zombie melee hit on a Survival player is
recorded in a per-player queue (separately for regular and Alpha attackers);
hits older than `HitWindowSeconds` (60 real s) are dropped. At
`NormalHitsToInfect` (4) regular or `AlphaHitsToInfect` (2) Alpha hits the
player becomes infected: start day recorded, doses reset, the player gets one
chat line — "You have acquired the trait: Zombie infection. See Character >
Traits." Bites before infection are silent; bites while infected do nothing more.

**While infected:** poison damage `InfectionDamagePerTick` (0.2) every
`InfectionTickSeconds` (10 real s) untreated, every
`TreatedInfectionTickSeconds` (20) once treatment has started (catch-up after
server stalls capped at 10 ticks).

**Deadlines:**
* **Start window:** the first dose must be taken within `CureStartWindowDays`
  (2) in-game days of infection; afterwards it is refused ("Too late…") and the
  item is not consumed. (Ignored when `InfectionFatalEnabled` is off, so nobody
  can be stuck infected forever.)
* **Fatal deadline:** untreated `infection + InfectionFatalDays (7)`; while
  treated `max(infection + 7, firstDose + CureDosesRequired × CureDoseIntervalDays)`
  — so any course started inside the window can always be finished on schedule
  with one interval of slack. Reaching it kills the player ("turned"). If
  `InfectionFatalEnabled` is off, infection never kills.

**Offline grace (2.1, `InfectionPauseWhileOffline` on):** while infected, the
server-only attribute `seventhnight-infection-last-seen-day` is updated every
1 s tick and on disconnect. On login (`PlayerReady`, or the first infection tick
of the session if that comes first) the offline time `now − lastSeen` is added
to the infection day, first-dose day and last-dose day, `lastSeen` becomes
`now`, and the Traits-tab deadlines are republished at once. Applied once per
session. Cleared on cure and respawn. Off = the calendar keeps running while
players are away.

**Taking the cure** (right-click Mycobiotic Cure; server decides): not infected
→ message, not consumed; past fatal deadline → dies; first dose after the start
window → refused; a later dose less than `CureDoseIntervalDays` (1) after the
previous → refused ("Too soon…"), not consumed. An accepted dose consumes one
item, **heals 20 HP**, records the dose (first dose day stored), and after
`CureDosesRequired` (6) doses removes all infection state ("The Mycobiotic
Cure has worked…"). Optional psychedelic visuals (`CurePsychedelicEnabled`):
watched float `psychedelic` stepping through 0.4, 0.6, 0.8, 1.0, 1.4, 2.0 over
the course (mapped proportionally for other dose counts).

**Bitter Poultice (2.2 emergency stabilizer; reusable since 2.2.2):** shapeless
grid recipe horsetail poultice (`game:poultice-*-horsetail`) + `game:rot` +
`game:charcoal` or `game:powder-sulfur`. Right-click (server decides): not
infected → refused; past the fatal deadline → turns; treatment already begun
(doses > 0) → refused; `StabilizerMaxUses` (3) already used on this infection
(server-only int `seventhnight-stabilizer-uses`; a 2.2–2.2.1 bool
`seventhnight-stabilizer-used` counts as one) → refused; less than
`StabilizerMinIntervalHours` (24) in-game hours since the last use (server-only
double `seventhnight-stabilizer-last-day`; none recorded → no wait) → refused
with the hours left. Otherwise: consumes one, moves the infection day forward
by `StabilizerExtensionDays` (1.5 per use, so 4.5 for three; extends both the
start window and the fatal deadline), records the use count and day, adds `StabilizerIntoxicationAmount` (0.9) to the
vanilla watched float `intoxication` (clamped to 1.0; vanilla clamps drinks at
1.1 and decays it in `EntityBehaviorHunger`), republishes the Traits deadlines
and confirms in chat with the uses so far. The count and day are cleared on
cure, respawn and new infection.

**Crafting chain:** six rot in each of the four cooking-pot slots, 24 in total (recipe `minQuantity` 4, `portionSizeLitres` 6: vanilla Rot is a pot liquid at 1 item per litre) → **Rot Concentrate**; concentrate + one
poisonous mushroom (bitterbolete, deathcap, devilbolete, devilstooth, earthball,
elfinsaddle, flyagaric, funeralbell, golddropmilkcap, jackolantern, pinkbonnet)
(cooking pot) → **Mycobiotic**; Mycobiotic + **clean bandage or horsetail
poultice** (reed or linen) (shapeless grid) → **Mycobiotic Cure** (stack 16).

**Death and respawn:** dying clears infection, tunic sickness, rot poison, hit
counters. Death messages broadcast: "<name> was eaten." (killed by a zombie) or
"<name> was turned." (infected, killed by poison).

**Display:** the server publishes `seventhnight-infection-fatal-day`,
`-cure-start-by-day`, `-cure-next-dose-day`, `-cure-doses-required` (watched,
written only when changed); the client appends a red **"Zombie infection"** line
to the character dialog's **Traits** tab (start window or doses/next dose, fatal
countdown, compact "1d 4h" durations). `/zombieinfection` prints the same in chat.

### 4.8 Siege and block destruction

Only while chasing a living target with a path/route active or failed, and only
if `SiegeEnabled` and `BlockBreakingEnabled`:
* Every `SiegeProgressSampleSeconds` (2.5) measure movement; < 0.4 blocks counts
  as stationary. Stuck when stationary ≥ `SiegeStuckSeconds` (5), or the route
  failed and stationary ≥ one sample.
* Then every `BlockBreakIntervalSeconds` (2.5), with chance `BlockBreakChance`
  (0.65; `HordeBlockBreakChance` 0.90 in hordes), strike the **first collidable
  block on a horizontal torso-height ray toward the target**, within
  `BlockBreakReach` (2.2) blocks — feet level first, then head level (it cannot
  dig through floors/ceilings). Blocks it can step onto (up to .6 above its
  feet: snow, slabs, the path or farmland it stands on) and open doors folded
  to the side are passed over.
* Never strike: claimed blocks (`ProtectClaims`), blocks with block entities
  (chests, doors, machines, bonfires), codes containing bedrock, mantle,
  barrier, admin, creative, unbreakable, reinforcement, portal, or
  `Replaceable > 2000`. A protected block stops that siege attempt.
* Reinforced blocks: if `ProtectReinforcedBlocks` (off) they are immune;
  otherwise each strike removes `NonHordeBlockReinforcementDamage` (1) /
  `HordeBlockReinforcementDamage` (2) strength, re-applying the reinforcement
  under the **original owner and group** (fail closed if the owner is
  unknown); the last point is removed without breaking; a later strike breaks.
* Unreinforced blocks break via vanilla `BreakBlock` (normal drops). The zone
  controller is told immediately so building/path records stay accurate.
* Horde door opening: adjacent unclaimed doors in the direction of the target
  are opened as if by the target player (every 2 s), respecting
  `ProtectReinforcedBlocks`.

### 4.9 Defensive structures and traps

#### 4.9.1 Strongholds (zone fortification)

| Block | Recipe | Reinforcement strength |
|---|---|---|
| Wooden Stronghold `strongholdwood` | 6 sticks + 2 rope + axe (tool, 1 durability) | 5 |
| Copper Stronghold `stronghold` | 5 copper ingots | 50 |
| Iron Stronghold `strongholdiron` | 5 iron ingots | 300 |

* Placing one records it in its zone (+0.40 attraction; with ≥25 paths the zone
  becomes a permanent settlement).
* Any other block a player places in a stronghold zone is reinforced via the
  vanilla reinforcement system at the **strongest** stronghold tier present (not
  summed), owned by the placing player. Bells and bonfires are excluded.
* Convenience: in a stronghold zone, a player with build access breaking *their
  own* (non-group) reinforced block has the reinforcement cleared first (no
  plumb-and-square step).
* Records are validated against the world (loaded chunks only) before
  reinforcement, on player breaks there, before each migration and for
  `/lastwatch`; destroyed strongholds are forgotten and tiers corrected.
* Plain blocks (no block entity), so zombies can break unclaimed ones.

#### 4.9.2 Watchtower bell

`watchtowerbell` (3 copper ingots + 2 sticks), class `SeventhNightWatchtowerBell`.
Records its position; rings after migrations (§4.5), each ring adding zone
noise. **Right-click** (2 s per-player cooldown) gives a diegetic reading read
straight from the dormant pool (`DormantInZone`, no world scan): own zone
quiet / restless / gathering (≥ threshold/3) / overrun (≥
`ZoneBellOverrunThreshold`), plus the compass direction and level of the
heaviest adjacent zone — never raw numbers.

#### 4.9.3 Pit bonfire

States `pitbonfire` (starter) → `pitbonfireloaded` → `pitbonfirelit`, one block
entity class throughout (block swapped with `ExchangeBlock`).
1. Craft the starter (3 resin + 1 cattail tops), place it on top of firewood
   ground-storage piles.
2. Right-click with firewood 4 times (consumed) → "loaded".
3. Ignite (vanilla igniter, >2 s) if at least one **full 32-firewood ground
   pile** is connected below: flood fill over full firewood piles starting under
   the bonfire, within ±7 blocks horizontally, up to 7 below, same zone, max 128 piles.
4. Burning 9 in-game hours; light and flame/smoke particles on every pile
   (client, rotating 32 per 550 ms). If any pile is removed → extinguished.
5. Finished: every pile is removed and yields charcoal alternating 1,2 per
   pile (1.5 average); the starter is consumed.
Migration effect: at ignition the fuel stack count is booked for the upcoming
migration day (and again if still burning at sunset, for the next day): ≥3
stacks pins the zone's population; 6/9/12 lure from 1/2/3 rings.

#### 4.9.4 Sharpened stakes (traps)

Crafted via the mod's recipe into the **vanilla** block `game:palisadestakes-west`
(2 sticks + knife + 2 firewood + rope). Any zombie whose feet are within 2
blocks of any of the four directional palisade-stake blocks (checked every 1 s,
budget 64 checks/s) is **caught**: held 3–20 s (random), takes 5 piercing
damage, Grabber leap cancelled. The first catch starts a **30 s** countdown on
that stake (saved); others may be caught meanwhile; afterwards the stake turns
into a `game:loosestick-free` block. A released zombie can be caught again.

#### 4.9.5 Rot Concentrate bait

Sneak + right-click a solid floor with Rot Concentrate → vanilla ground-storage
pile (`GroundStorable`, layout Messy12). Zombies in the same dimension within
**32 blocks** (spherical) of a loaded pile drop their target and go to the
nearest pile; at the pile (≤1.4 blocks horizontal, ≤1.5 vertical, clear bite
line) they eat **one concentrate per pile every 2 s** (shared by all zombies),
then return to normal behaviour when the pile is empty or gone (unrelated items
in the pile stay). **Give-up rule:** a zombie that neither gets ≥1 block closer
nor stands at the pile for 15 s ignores that pile for 60 s and hunts normally (all bait, after a second such pile).
Index is event-driven (ground-storage inventory changes) plus a 10 s sweep of
indexed bait piles.

### 4.10 Stealth equipment

* **Funeral masks** (vanilla `game:clothes-face-funeralmask1..8`): worn in a
  character/equipment/wearable slot with durability left **and crouching** →
  zombies cannot target you (and drop pursuit). Durability drains 1 per
  `MaskDrainSeconds` (1) of crouching. Max durability is overridden on the
  vanilla items: mask 1 = `FuneralMask1Durability` (200), others
  `OtherFuneralMaskDurability` (50). Wearing a usable mask (crouch not needed)
  also removes your +0.10 migration presence at sunset.
* **Rot Covered Tunic** (`rotcoveredtunic`: 8×2 rot around a grass shirt):
  upper-body wearable, durability 20, −30% walk speed (item stat). While worn
  with durability → **untargetable**, any stance. Drains 1 durability per
  `RotTunicDrainSeconds` (1) worn (fraction carried on the item). First wear of
  each tunic item: `RotTunicFirstWearDamage` (3) HP sickness at 0.5 HP/s. Visual:
  at asset finalize it copies the vanilla grass shirt's shape/attachment data
  and replaces cloth textures with `rotcoveredtunic-reference`.
* **Eye bandage/eyepatch** (codes containing face-bandage, eyepatch,
  eye-bandage, …): worn → the player's pain vocalizations are muted (Harmony
  prefix on `EntityPlayer.PlayEntitySound`; watched bool `seventhnight-quiet-bandage`).

### 4.11 Corpses and loot

A real death sets `seventhnight-corpse-age` = 0. The core tick ages registered
corpses (dead entities may stop ticking) while loaded; at
`CorpseDelaySeconds` (30 real s): red dust particle puff, drop `CorpseRot` (3)
`game:rot`, `CorpseBones` (2) `game:bone`, `CorpseRustyGears` (1)
`game:gear-rusty`; Alphas also have a 1/`AlphaFuneralMaskChanceDenominator`
(1/10) chance to drop one random mask from `AlphaFuneralMaskItemCodes`; then
despawn (`Removed`). Watched bool `seventhnight-loot-dropped` prevents
duplicates. Expiry, admin removal and dormancy never drop loot.

### 4.12 Death Alpha

When a player dies (and `SpawnAlphaOnPlayerDeath` is on and the automatic
window is open) the death position is remembered (once per player). After the
player **respawns**, wait `AlphaDeathSpawnDelayMilliseconds` (1200) and place an
Alpha 12–16 blocks from the death site (16 fixed offsets, ±3 heights): clear
2-block space, solid ground, light ≤ limit, no player within 12 blocks. If no
spot → one dormant Alpha at that chunk. Never touches the dying player.

### 4.12a Players who turn (2.6)

A Survival player who dies while infected, however they die (2.6.1; 2.6.0
turned only the infection's own damage), rises as a `turnedplayer` zombie
(`TurnedZombie : Zombie`) where they died, facing the same way, named after
them (vanilla `nametag` behaviour). The infection's own damage always counts
too: both infection damage paths go through `InfectionBlow`, which marks the
entity while `ReceiveDamage` runs (the engine calls `Die` synchronously inside
it). Safety net: if `OnEntityDeath` never reached the mod, the later
`PlayerDeath` event calls `TryTurn(fallback: true)`, taking whatever is still
in the slots. Every infected death is logged with the outcome.

- **Belongings:** taken in the server `OnEntityDeath` event, which
  `Entity.Die` fires *before* behaviours run; the player inventory behaviour
  only enqueues its drop, so it later finds empty slots (no duplicates).
  Inventories: `hotbar`, `backpack` (bag slots only; contents live in the bag
  stacks), `craftinggrid`, `mouse`, and `character` (worn gear) when
  `TurnedPlayerTakesWornGear`. A world with the keep-inventory death rule
  (server attribute `keepContents`) keeps everything; the zombie still rises.
- **Storage:** the stacks sit in the entity's server-only `Attributes`
  (`lastwatch-turned-belongings`), saved with its chunk and never sent to
  clients. `CanBeStored` is false: no idle expiry, no dormancy, not removed by
  `/zombiepause`.
- **Release:** any despawn except `Unload` (death, `/entity remove`, chunk
  deletion, corpse dust) drops every stack once, with vanilla's death-drop
  lifetime. Items whose id no longer resolves are skipped and logged.
- **Death message and Alpha:** a turned death gets its own broadcast and no
  death Alpha; on respawn the player is told to hunt their body down.
- **Fallback:** if the zombie cannot be created, the stacks drop at the death
  position.
- **Admin list:** `/zombieturned`, saved as JSON under `lastwatch-turned`
  (informational; unreadable → starts empty, items unaffected).

### 4.13 Zombieween (admin apocalypse event)

`/zombieween`: target zones = saved zone states ∪ zones holding dormant counts ∪
explored-zone ledger ∪ zones of online players. Add **5 dormant normals** to each
(chunk `(zone.X·3+1, SeaLevel/32, zone.Z·3+1)`), outside the dormant cap (2.2.1:
counted separately as `EventSeeded`, so natural storage keeps its full cap; wakes
draw from the event share first); save
immediately; give every online player **2 Mycobiotic Cure** (drop at feet if the
inventory refuses). Nothing spawns immediately; zombies return through normal
reactivation. Repeatable.

### 4.14 Spawn pause

`/zombiepause` (saved in world data) blocks **all new** zombies: ambient,
dormant wakes, hordes, death Alphas, screamer summons, bee swarms, admin
spawns, and even creative spawn items or other mods (new zombie entities are
immediately removed). Existing zombies keep acting; loading saved zombies is
allowed. `/zombieunpause` resumes.

### 4.15 Admin map overlay

A vanilla world-map layer (`lastwatch`, requires `controlserver`). `/zombiemap`
opts the admin in for the session. The server sends a snapshot when it is switched
on, when the map opens, and at most every 10 s while the view moves (2.10.1): up to 10,000 interesting zones (active, dormant, paths, deaths,
bells, strongholds, burning bonfires, ambient spawns, settlement). Client draws
a zone grid when ≤1,800 cells are visible: white dashed border = empty, orange
dashed = dormant zombies present, solid blue rim = stronghold, inner red line =
live loaded zombies.

---

## 5. Architecture

### 5.1 Mod systems

| System | ExecuteOrder | Role |
|---|---|---|
| `SeventhNightSystem` (`SeventhNightSystem.cs` + partials `VariantSpawning.cs`, `StakeTimers.cs`) | 0.2 | Registers classes; loads/saves config; owns `ZombiePopulation`, active-ID ledger, AI budgets, profiler; 1 s tick (stakes, corpses, hordes, per-player effects, infection, ambient spawning, dormant wakes); death Alpha; most commands |
| `LastWatchZones` (`LastWatchZones.cs`) | 0.3 | `IZombieWorldDirector`: zone states, quotas, buildings, reinforcement, explored ledger, 5 s tick (trader scan, sunset migration, bells), `/lastwatch`, `/zombieween`, `/zombiecycle`, `/snseed*`, `/zombiemap` |
| `RotBaitSystem` (`RotBait.cs`) | default | Bait pile index |
| `LastWatchMapRegistrar` (`LastWatchMap.cs`) | default | Registers the map layer |

The two main systems hard-require each other (startup throws otherwise).

Supporting classes: `ZombiePopulation` (dormant pool, corpses, migration
transaction), `Zombie` (+ partials `ZombieVariants.cs`, `ZombiePalisadeTrap.cs`,
`RotBait.cs`), `Config`/`Rules` (settings, validation, pure rules),
`StandaloneConfigStorage` (file split/migration), `AdminConfiguration`
(`/zombieconfig`, live apply), `WorkBudget`/`WorkProfiler`, `SpawnRetryBackoff`,
`WatchZone`, `ZombieMaskService`, `RotCoveredTunicService`, `RotTunicVisuals`,
`BlockPitBonfire`/`BlockEntityPitBonfire`, `ItemInfectionCure`,
`TemporaryZombieSwarm`, `CompatibilityHooks` (Harmony), `InfectionTrait`,
`PopulationContracts` (interfaces), `ReinforcementWear` (+ `IReinforcementAccess`,
shared owner-preserving wear for sieges and Bloaters), `BlockWatchtowerBell` /
`BellReport` (bell inspection), `IEnvironmentProbe` / `VanillaEnvironmentProbe` /
`NeutralEnvironment` (weather and temporal stability with safe fallbacks: dry,
stable, no storm), `ItemBitterPoultice`. ~6,900 lines of C# in 28 files.

Registered classes: entity `SeventhNightZombie`; entity behavior
`lastwatchtemporaryswarm`; items `SeventhNightInfectionCure`, `SeventhNightBitterPoultice`; block
`SeventhNightPitBonfire`, `SeventhNightWatchtowerBell`; block entity `SeventhNightPitBonfireBE`; BE behavior
`LastWatchRotBait` (attached to vanilla ground storage by a JSON patch).

### 5.2 Timers and event hooks

| Timer | Interval | Work |
|---|---|---|
| Core tick | 1000 ms | see 5.1 |
| Zones tick | 5000 ms | migration check |
| Bait sweep | 10000 ms | prune bait index |
| Bonfire BE (server) | 2000 ms | fuel check / finish |
| Bonfire BE (client) | 550 ms | particles |
| Zombie | every entity tick | AI |

Server events used: `SaveGameLoaded` (load population/zones/stakes, rebuild
active ledger), `GameWorldSave` (save), `OnEntityLoaded`/`OnEntitySpawn`
(active ledger, dormant duplicate guard, pause enforcement, trader seed),
`PlayerDeath`, `PlayerRespawn`, `PlayerDisconnect`, `PlayerReady` (horde status
message), `DidPlaceBlock`, `DidBreakBlock`, `BreakBlock`, `ChunkColumnLoaded`
(explored ledger, may be off-thread → lock).

Harmony (`beani.seventhnight.compatibility`): prefix
`EntityPlayer.PlayEntitySound(string, IPlayer)` (mute pain sounds), postfix
`CharacterSystem.getClassTraitText()` (client, append infection line).

Engine pieces relied on: `WaypointsTraverser` (pathing), `ModSystemBlockReinforcement`,
`BlockEntityGroundStorage`, `BEBehaviorDoor`, `WorldMapManager`/`MapLayer`,
`EntityBehaviorHealth`, `CharacterSystem`, land-claim API, calendar.

### 5.3 Performance budgets

Prey/Alpha scans 160/s and path requests 60/s server-wide (`WorkBudget`,
1-second windows); special abilities 4 summons/s and 2 bee releases/s; stake
checks 64/s; dormant wakes 3/zone and 8 global per 5 s; ambient ≤1 attempt per
zone per second with backoff; industry scan = block-entity enumeration once per
sunset; bait = events; active cap is O(1).

---

## 6. Persistence formats

### 6.1 World SaveGame keys

| Key | Format |
|---|---|
| `seventhnightzombies-dormant-population-v1` | UTF-8 JSON `{"Version":2,"Chunks":[{"Dimension":0,"X":cx,"Y":cy,"Z":cz,"Normal":n,"Alpha":n}]}` (older snapshots may also carry `"AwaitDeparture":false`, ignored). Load accepts Version 1–2; rejects null, negative or duplicate chunks (throws → server shuts down, no save). |
| `seventhnightzombies-lastwatch-zones-v1` | UTF-8 JSON `LastWatchSave` (6.2), written with `DefaultValueHandling.IgnoreAndPopulate`; **Version 12** written, 1–12 accepted (v<4 bonfire migration, v<5 roll-schedule migration, v9 adds `NoiseScore`, v10 `Pins`, v11 `SettlementIdleDays`). Unknown versions fail closed. |
| `thelastwatch-stake-timers` | JSON list `[{"X","Y","Z","Dimension","Code","Remaining"}]` (Remaining clamped 0–30) |
| `seventhnight-day-origin` | 8 bytes, little-endian double |
| `seventhnight-last-natural-horde-night` | 8 bytes, long |
| `lastwatch-zombie-spawns-paused` | 1 byte (1 = paused) |

### 6.2 `LastWatchSave` JSON

```json
{ "Version": 11, "LastDailyRoll": 123,
  "Zones": [ { "Dimension": 0, "X": 1, "Z": -2,
      "AmbientPopulationAddedToday": 0, "DormantReactivatedToday": 0,
      "AmbientPopulationAddedByPlayer": { "<playerUid>": 2 },
      "PlayerDeaths": 0, "StonePaths": 40, "PermanentSettlement": true,
      "TraderPopulationSeeded": false, "NoiseScore": 0.12, "SettlementIdleDays": 4,
      "Bells":      [ { "X": 0, "Y": 0, "Z": 0, "Dimension": 0 } ],
      "Strongholds":[ { "X": 0, "Y": 0, "Z": 0, "Dimension": 0, "StrongholdStrength": 300 } ],
      "Bonfires":   [ { "X": 0, "Y": 0, "Z": 0, "Dimension": 0, "BonfireBurnUntilHours": 0.0, "BonfireFuelStacks": 0 } ],
      "BonfireDailyRecords": [ { "Day": 41, "PeakFuelStacks": 9 } ] } ],
  "ExploredPacked": "<base64: 32×32-zone regions, 140 bytes each>" }
```
Empty collections, a zero `NoiseScore` and zero `SettlementIdleDays` are omitted. Zones are pruned unless they hold something
worth saving. Strongholds saved without strength load as copper (50).

### 6.3 Entity / player attributes

| Key | Where | Type | Meaning |
|---|---|---|---|
| `seventhnight-infection-seconds` | player watched | double | infection marker (+ legacy poison clock checkpoint) |
| `seventhnight-infection-clock-server` | player server-only | double | seconds since last poison tick |
| `seventhnight-infected-at-day` | watched | double | infection calendar day |
| `seventhnight-cure-doses` | watched | int | doses taken |
| `seventhnight-last-cure-dose-day` | watched | double | last dose day |
| `seventhnight-first-cure-dose-day` | watched | double | first dose day (estimated for old saves from last dose − (doses−1)·interval) |
| `seventhnight-infection-fatal-day`, `-cure-start-by-day`, `-cure-next-dose-day`, `-cure-doses-required` | watched | double/int | Traits-tab display (−1 = n/a) |
| `seventhnight-stabilizer-uses` | player server-only | int | Bitter Poultices used on the current infection (2.2.2) |
| `seventhnight-stabilizer-last-day` | player server-only | double | calendar day of the last Bitter Poultice (2.2.2) |
| `seventhnight-stabilizer-used` | player server-only | bool | 2.2–2.2.1 one-use flag; read as one use, dropped on the next use or when the infection ends |
| `intoxication` | player watched (vanilla) | float | vanilla drunkenness channel used by the Bitter Poultice |
| `seventhnight-infection-last-seen-day` | player server-only | double | last calendar day the infected player was online (offline grace) |
| `seventhnight-quiet-bandage` | watched | bool | mute pain sounds |
| `seventhnightzombies-active-mask-tier` | watched | int | 1 while mask camouflage active |
| `seventhnightzombies-rot-tunic-damage-remaining` / `-damage-timer` | server-only | float/double | tunic sickness |
| `seventhnightzombies-rot-tunic-first-wear`, `-wear-elapsed` | on the tunic **item stack** | bool/double | per-item first wear; fractional drain |
| `lastwatch-rot-poison-seconds` | player server-only | double | bloater poison remaining |
| `seventhnight-honeysulfur-slowed`, `seventhnight-sinking` | legacy | — | removed when seen |
| `seventhnight-corpse-age`, `seventhnight-loot-dropped` | zombie watched | double/bool | corpse timer, loot guard |
| `seventhnight-dormant-counted` | zombie watched | bool | duplication guard |
| `seventhnight-horde-spawn` | zombie watched | bool | spawned by a horde |
| `lastwatch-horde-members`, `lastwatch-horde-alive` | horde creature watched | int | bodies at spawn / bodies still standing (2.3) |
| `lastwatch-horde-maxhealth`, `lastwatch-horde-health-applied` | horde creature watched | float/bool | configured health, applied once at spawn (2.3) |
| `seventhnight-npc-interest-started/-used/-expired` | zombie watched | bool/double/bool | NPC attention window |
| `thelastwatch-palisade-trap-seconds` | zombie server-only | double | stake hold remaining |
| `lastwatch-ability-cooldown`, `lastwatch-scream-used/-remaining/-retry-seconds/-windup-remaining`, `lastwatch-burst-used` | zombie | mixed | variant abilities |
| `lastwatch-swarm-age` | bee entity | double | swarm lifetime |
| `psychedelic` | player watched | float | vanilla mushroom visual channel |

Pit bonfire block entity tree: `kindling` int, `burning` bool, `fuelStacks`
int, `litAtHours` double, `fuelCoords` string `"x,y,z;x,y,z"`.

**Not persisted (by design or known gap):** spawn backoff, AI budgets, map opt-ins, mask wear
accumulators, death Alphas of players still on the death screen when the server stops, infection hit queues, bait give-up memory.

---

## 7. Configuration

* Files: `VintagestoryData/ModConfig/thelastwatchzombiesconfigmain.json`
  (101 gameplay keys) and `…configadvanced.json` (60 tuning keys). A key goes to
  `main` if listed in `StandaloneConfigStorage.MainKeys`/`LastWatchMainKeyOrder`
  (or `zombiepopdailyaddlimit`), else `advanced`.
* Load: built-in defaults ← advanced ← main (JSON populate) → one-time
  migrations (`CorpseSmallHides` → `CorpseRustyGears` if the new key is absent;
  `ZombieLostTargetPursuitSeconds` 10 → 25 once via `LastSeenPursuitTuningVersion`)
  → `Validate()` clamps every value into its range (NaN → default) → the server
  **rewrites both files** (normalised, retired keys dropped). `LastWatchEnabled`
  is forced on.
* `/zombieconfig <name> <value>`: validate on a copy, save to the owning file,
  then **apply live** (set the field, re-run `Validate()` so dependent pairs stay
  consistent, sync the profiler switch). Chat commands run on the main thread
  between ticks and all exposed settings are read at use time.
* Clients read no config. Funeral-mask durability reaches them with the item types
  the server sends.
* Generated artifacts: `DEFAULT-*.json`, `CONFIG-REFERENCE.md`, `QUICKSTART.md`,
  `docs/CONFIGURATION.md` — regenerated by `scripts/refresh-config-files.sh`,
  CI fails on drift.

Full key list with defaults, ranges and meanings: **Appendix A**. Short names
for `/zombieconfig`: **Appendix B**.

---

## 8. Commands

| Command | Privilege | Behaviour |
|---|---|---|
| `/zombiehorde` | chat | Next scheduled horde (in-game night/time and countdown), frequency, active/cap. Also sent on join. |
| `/zombieinfection` | chat | Infection status, poison rate, doses, start window / next dose, fatal countdown |
| `/zombiehordestart` | controlserver | Start a horde now (needs a Survival player in dim 0; refused while paused) |
| `/zombiepause`, `/zombieunpause` | controlserver | §4.14 |
| `/zombiespawn <normal\|alpha\|grabber\|hive\|screamer\|bloater>` | controlserver | Spawn that variant 4–10 blocks away (respects pause, room, claims, cap; ignores time/light/quotas) |
| `/snspawn` | controlserver | Spawn one random-variant zombie 3 blocks east (ignores quotas/time/light; respects pause/cap) |
| `/snambienttest` | controlserver | One genuine ambient attempt for your zone with all rules; on failure reports counts per rejection reason (zone/quota, unloaded chunk, ground/clearance, light, claims, nearby players, cap). Success spends a slot. |
| `/snambientreset` | controlserver | Reset your zone's ambient counter (testing) |
| `/snspawnstatus` | controlserver | Pause, Survival eligibility, clock, schedule window, active/cap, zone allowance, light limit, spawn ring, chance |
| `/lastwatch` | controlserver | Your zone: active, dormant (zone/global/cap), ambient used/limit, wakes today, your contribution, spawn status, settlement, paths, deaths, strongholds, bells, bonfire state, migration hour |
| `/zombiemap` | controlserver | Toggle the overlay for this session (§4.15) |
| `/zombiecycle` | controlserver | Run a migration roll now (no daily reset), then save |
| `/snseed`, `/snseedneighbor` | controlserver | +10 dormant normals in your zone / the zone east (cap applies) |
| `/zombieween` | controlserver | §4.13 |
| `/zombieconfig list \| <name> \| <name> <value>` | controlserver | List names; show running vs saved; validate, save and apply live |
| `/zombiediagnostics on\|off` | controlserver | Toggle profiler (live) |
| `/zombieperf` | controlserver | Profiler counters (`system.tick`, `ai.entityTick`, `ai.preyScans`, `ai.routes.*`, `spawn.*`, `migration.*`, `population.*`, `map.snapshot`) |

---

## 9. Content and assets

### 9.1 Inventory

| Kind | Files |
|---|---|
| Entities | `entities/{zombie,alphazombie,grabber,hivezombie,screamer,bloater,zombiebees}.json` (Appendix D) |
| Entity shape | `shapes/entity/zombie.json` (one shared humanoid model; regenerate with `scripts/build-zombie-model.py`) |
| Entity textures | `textures/entity/zombie-{normal,alpha,grabber,hive,screamer,bloater}.png` (128×128, painted by the same script) |
| Blocks | `blocktypes/{stronghold, strongholdiron, strongholdwood, watchtowerbell, pitbonfire, pitbonfireloaded, pitbonfirelit}.json` (Appendix C) |
| Block shapes / textures | `shapes/block/{strongholdcrate, watchtowerbell}.json`, `shapes/block/pitbonfire/{empty,loaded,burning}.json`; `textures/block/{stronghold, watchtowerbell}.png`, `textures/block/pitbonfire/{ash,char,embers,woodend,woodside}.png` |
| Items | `itemtypes/{rotconcentrate, mycobiotic, mycobioticcure, rotcoveredtunic, creature}.json` (creature = creative spawn eggs for all six variants) |
| Item textures | `textures/item/{rotconcentrate, mycobiotic, mycobioticcure, rotcoveredtunic, rotcoveredtunic-reference, rotcoveredtunic-rotlayer}.png` |
| Sounds | `sounds/{moan1,moan2,moan3,hurt1,hurt2,ravencaw,screamer,watchbell}.ogg` |
| Recipes | cooking `rotconcentrate`, `mycobiotic`; grid `mycobioticcure` (2 recipes), `rotcoveredtunic`, `pitbonfire`, `watchtowerbell`, `stronghold`, `strongholdiron`, `strongholdwood`, `sharpenedstakes` (Appendix E) |
| Patch | `patches/rotbait-groundstorage.json` adds the `LastWatchRotBait` BE behavior to `game:blocktypes/groundstorage.json` |
| Lang | `lang/en.json` (Appendix F) |
| Legacy domain | `assets/seventhnight/`: `entities/zombie.json`, `entities/alphazombie.json` (old codes `seventhnight:zombie/alphazombie`, `canClimb:false`), `itemtypes/creature.json`, `lang/en.json` |
| Root | `modinfo.json`, `modicon.png`, `LICENSE`, `README.md`, release notes, `QUICKSTART.md`, `CONFIG-REFERENCE.md`, `DEFAULT-*.json` |

Binary art (PNG, OGG, shape JSON geometry) cannot be reproduced from text; a
rebuild needs the originals or replacements with the same file names/texture keys.

### 9.2 Packaging

`TheLastWatchZombies.csproj`: `net10.0`, `EnableDefaultCompileItems=false`,
compiles `src/**/*.cs`; references `VintagestoryAPI.dll`,
`Mods/VSEssentials.dll`, `Mods/VSSurvivalMod.dll`, `Lib/0Harmony.dll`,
`Lib/Newtonsoft.Json.dll` from `$(VintageStoryPath)` with `Private=false`; a
`CheckGamePath` target errors if the API DLL is missing; the `PackageMod`
target (after Build) stages `assets/**`, the DLL, `modinfo.json`,
`modicon.png`, `LICENSE`, `README.md`, `UPDATE-NOTES.md`, `RELEASE-REVIEW.md`,
`RELEASE-PLAYTEST.md`, `CONFIG-REFERENCE.md`, `QUICKSTART.md` and zips them to
`dist/thelastwatchzombies_<Version>.zip`. `modinfo.json` version must equal the
csproj `<Version>`.

---

## 10. Build, test and tooling

* Linux/CI references: `scripts/fetch-vs-server.sh 1.22.7 vs-server`
  downloads the official dedicated server (SHA-256 pinned) — never commit game
  assemblies. Windows: `BUILD-WINDOWS.ps1` / `TEST-WINDOWS.ps1` against a game install.
* Tests: `tests/Regression.csproj` console program compiling `src/**` directly;
  2,056 assertions. Pure rules are tested directly; server paths through a
  `DispatchProxy` fake server API (`Fake.Make<T>`, `Fixture` in
  `tests/VariantRegression.cs`, zombies built with `GetUninitializedObject`).
  Not covered: real pathfinding, chunk loading, networking, rendering, full
  migration/horde end-to-end.
* `scripts/validate-assets.py`: all JSON parses, version consistency, lang and
  entity files for every variant, cure recipe binders.
* `tools/ConfigDump` + `scripts/gen-config-doc.py` + `scripts/refresh-config-files.sh`:
  config artifacts from source (`--check` in CI).
* GitHub Actions: static checks → build → package audit (no game DLLs) → tests →
  config drift check. No release publishing.

---

## 11. Rebuilding from scratch — ordered plan

Each step lists what must exist and how to verify it. Keep codes/keys exactly as
in this document.

1. **Project skeleton** — csproj (§9.2), `modinfo.json` (Appendix G), namespace,
   `assets/seventhnightzombies/` tree. *Check:* builds; the empty mod loads.
2. **Content JSON** — blocks, items, recipes, lang, patch, legacy domain
   (Appendices C–F); placeholder art if originals are lost. *Check:*
   `validate-assets.py` passes; items appear in the handbook.
3. **Config** — `Config` with every key/default/range (Appendix A), `Validate()`,
   two-file split, load order, migrations, rewrite on start; `Rules` helpers
   (night, horde calendar, light, target patterns, infection deadlines).
   *Check:* generated files match Appendix A.
4. **Zombie entity** — class registration, six entity JSONs (Appendix D),
   variant derivation, per-type texture, speeds, sounds, `GetName` via lang. *Check:*
   `/zombiespawn <type>` spawns each with correct HP.
5. **Core system skeleton** — active-ID ledger, 1 s tick, pause, spawn
   function, `CanFitVariant`. *Check:* cap enforcement.
6. **AI** — §4.2 in that order, budgets, siege (§4.8), doors, idle expiry.
7. **Zones + ambient spawning** — `WatchZone`, zone states, quotas, placement
   (§4.3), backoff, `/snambienttest`, `/snspawnstatus`, `/lastwatch`.
8. **Dormant pool** — entries, duplication guard, reactivation, save/load with
   corruption policy (§4.4, §6). *Check:* expiry → count; reload no duplicates.
9. **Migration** — scoring, weights, transaction, bells, daily reset, industry
   scan, livestock, trader seed, `/zombiecycle` (§4.5).
10. **Hordes** — calendar, start conditions, waves, retries, cues (§4.6).
11. **Infection & cure** — hit queues, poison, deadlines, cure item class,
    psychedelic, death/respawn cleanup, Traits-tab hook + published deadlines (§4.7).
12. **Structures** — strongholds + reinforcement + validation, bells, bonfire
    block/BE, stakes + timers, bait system with give-up (§4.9).
13. **Equipment** — masks, tunic + visuals, eye-bandage Harmony hook (§4.10).
14. **Corpses, death Alpha, variants' abilities, bees** (§4.1, §4.11, §4.12).
15. **Admin** — remaining commands, `/zombieconfig` live apply, profiler, map
    layer, `/zombieween` (§4.13–4.15, §8).
16. **Tooling** — tests, config generators, CI, quick start.

---

## 12. Known issues, tensions and open questions

**Open issues (not yet fixed):**
1. *(Fixed: a horde resumes after a restart since 2.7.0, with its score since 2.10.1.)*
2. `/zombieween` loses the second cure if a player's inventory accepts only one
   (vanilla `TryGiveItemstack` returns true on a partial insert).
3. A scheduled horde is skipped if no Survival player is online between 17:55
   and 18:00 (late joiners get none that week).
4. Large explored worlds: the explored-zone ledger is unbounded and
   `/zombieween` can create a very large dormant pool; `/lastwatch` and map
   snapshots copy the whole pool.
5. (Resolved in 2.1 by `HordeSpawnIgnoreSunLight`: horde waves ignore sun/twilight.)
6. Detection ignores walls; the sneak roll repeats every scan, even for the
   current target, so a sneaking player more than 4 blocks away drops in and out
   of pursuit.
7. *(Fixed 2.10.1: clients show the server's mask durability.)*
8. `DetectionRange` cannot be configured below 32.
9. Static Harmony instance shared by client and server in single player.

**Design tensions worth discussing:**
* Ambient-first ordering means dormant zombies only return after 5 fresh spawns
  per zone per night — good for pacing, but in dark, quota-limited areas the
  dormant pool can feel inert.
* Zombies in unloaded chunks are frozen entities, not population — far-away
  zombies never migrate unless they expired while loaded.
* Strongholds both attract (+0.40) and protect (auto-reinforce) — a deliberate
  risk/reward, but iron (300) can make bases near-immune outside hordes.
* Bonfires are the only player tool to *move* hordes; masks are the only way to
  hide presence at sunset.
* Infection deadlines pause offline (2.1), which removes log-off deaths but
  also lets a player "freeze" an infection by logging out; admins can turn
  `InfectionPauseWhileOffline` off for hardcore servers.
* Dormant-first wakes make a zone's population return before any new zombies
  appear, so heavily migrated-to settlements feel busy quickly; ambient-first
  can be restored with `/zombieconfig dormantfirst off`.
* Variant identity is lost in dormancy (a stored Grabber may return as a Zombie).

---

## 13. Brainstorming seeds

* Noise model: gunshots, smithing, bells, doors as transient attraction instead
  of (or on top of) daily scores; line-of-sight + hearing detection.
* Horde catch-up for late joiners.
* Zone "threat level" HUD or bell variants; a craftable lookout tower that
  reveals nearby dormant counts.
* Dormant variant memory (new save version) and "zone ecology" (e.g. bloaters
  accumulate in swamps).
* Infection progression stages (symptoms, visuals, slowed healing) instead of a
  single deadline; a rarer one-dose emergency cure.
* Settlement defenses that scale: barricades zombies prefer to attack, decoy
  totems, alarm tripwires feeding into the bell system.
* Trader interactions: refugees, trader caravans that attract or repel hordes.
* Seasonal/temporal events (temporal storms boosting hordes) beyond `/zombieween`.
* Server tooling: live population graphs, per-zone admin edits, export.

---

## 14. Glossary

* **Active zombie** — a loaded, living zombie entity.
* **Dormant zombie** — a stored count in the pool, not an entity.
* **Zone** — 96×96-block area (3×3 chunks).
* **Ambient spawn / quota** — a fresh natural zombie; 5 per zone per sunset cycle.
* **Reactivation / wake** — turning a dormant count back into an entity.
* **Sunset roll / migration** — daily movement of dormant counts at 18:00.
* **Attraction** — score that draws migration toward a zone.
* **Horde** — the seventh-night event.
* **Siege** — stuck zombies damaging blocks.
* **Automatic spawn window** — pause/night/horde-night rules for natural spawns.
* **Watched attribute** — entity data synchronized to clients.

---

# Appendices (generated from the repository)

## Appendix A — Every configuration key

`File` = which ModConfig file holds it. Ranges are the `Config.Validate()`
clamps (expressions refer to other keys).

#### Special variants

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `GrabberSpawnChance` | main | `0.04` | 0 – 1 | Chance a non-Alpha ambient/horde/reactivated spawn is a Grabber. Variant chances are normalized if they sum above 1. |
| `HiveSpawnChance` | main | `0.02` | 0 – 1 | Chance of a Hive Zombie. |
| `ScreamerSpawnChance` | main | `0.01` | 0 – 1 | Chance of a Screamer. |
| `BloaterSpawnChance` | main | `0.03` | 0 – 1 | Chance of a Bloater. |
| `AlphaSpawnChance` | main | `0.01` | 0 – 1 | Chance that a rolled spawn (ambient, horde, dormant wake) is an Alpha zombie. Part of the special pool: scaled by unstable zones and normalized with the other chances. |
| `GrabberLeapCooldownSeconds` | main | `8.0` | 3 – 120 | Seconds between Grabber leaps (leap at prey 2–7 blocks away, clear line, <3 blocks height difference). Range 3–120. |
| `HiveBeeCooldownSeconds` | main | `30.0` | 20 – 300 | Seconds between Hive bee releases (≤3 swarms within 16 blocks; swarms live 20 s). Range 20–300. |
| `BloaterBurstRadius` | main | `4.0` | 1 – 8 | Death-burst radius in blocks (Survival players with a clear line). Range 1–8. |
| `BloaterBurstDamage` | main | `4.0` | 0 – 30 | Instant poison damage from the burst. Range 0–30. |
| `BloaterRotDrop` | main | `32` | 1 – 64 | Extra rot dropped when a Bloater dies (on top of normal corpse loot). Range 1–64. |
| `BloaterPoisonSeconds` | main | `10.0` | 0 – 60 | Duration of the lingering rot poison (cleared on respawn). Range 0–60. |
| `BloaterPoisonDamagePerSecond` | main | `0.5` | 0 – 5 | Lingering poison damage per real second. Range 0–5. |
| `BloaterReinforcementDamage` | main | `30` | 0 – 300 | Reinforcement strength a Bloater's real death removes from each reinforced block within BloaterReinforcementRadius (owner/group kept; at 0 strength only the reinforcement is cleared — blocks are never broken). Respects claims, block entities, ProtectReinforcedBlocks and BlockBreakingEnabled. 0 disables. |
| `BloaterReinforcementRadius` | advanced | `3` | 1 – 8 | Sphere radius (blocks) of the Bloater reinforcement strip. |
| `ScreamerWindupSeconds` | advanced | `2.0` | 0 – 10 | Seconds a Screamer stands still telegraphing after its scream before the 10 summons arm; killing it during the wind-up cancels them. 0 = instant (pre-2.1). |
| `UnstableZoneStabilityThreshold` | advanced | `1.0` | 0 – 1.5 | Temporal stability at a spawn site below which special-variant chances start to rise (0 disables). Vanilla drains player stability below 1.0. |
| `UnstableZoneStabilityFloor` | advanced | `0.8` | 0 – 1.5 | Stability at which instability is complete (the full multiplier applies). Vanilla surface ground never drops below 0.8 outside storms. Ignored (treated as 0) if not below the threshold. |
| `UnstableZoneMaxVariantMultiplier` | main | `2.5` | 1 – 10 | Special-variant chance multiplier at the stability floor (linear from 1 at the threshold); normalized if chances exceed 1. Scales `AlphaSpawnChance` too (2.9.1). |
| `UnstableZoneRiftLeakEnabled` | main | `true` | on/off | Each sunset, explored dimension-0 zones with centre stability below UnstableZoneRiftLeakThreshold gain one dormant zombie (zone and global caps apply). |
| `UnstableZoneRiftLeakThreshold` | advanced | `0.9` | 0 – 1.5 | Zone-centre stability below which the sunset rift leak applies (cached per zone, never sampled during storms). |
| `UnstableZoneRiftLeakZoneCap` | advanced | `10` | 0 – 100 | A zone stops receiving rift-leak zombies once it holds this many dormant zombies. |
| `UnstableZoneRiftLeakPerSunsetCap` | advanced | `20` | 0 – 1000 | Most rift-leak zombies added across the whole world per sunset (0 = none). |

#### Spawning, light and time

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `MaxActiveZombies` | main | `250` | 0 – 100000 | Global cap on alive, loaded zombies for every spawn source (0 = unlimited). |
| `ZombieSpawnNightOnly` | main | `true` | on/off | Strict: ambient spawns, dormant wakes and death Alphas only between NightStartsAtHour and NightEndsAtHour. |
| `ZombieSpawnHordeNightOnly` | main | `false` | on/off | Restrict automatic spawns/wakes to scheduled horde nights. |
| `AmbientSpawnRequiresNight` | main | `true` | on/off | Additional night requirement for NEW ambient zombies only. |
| `NightStartsAtHour` | main | `18.0` | 12 – 23.9 | Start of night (12–23.9). |
| `NightEndsAtHour` | main | `6.0` | 0 – 11.9 | End of night (0–11.9). |
| `AmbientSpawnChancePerSecond` | main | `0.3` | 0 – 1 | Per occupied zone, chance per second of one NEW ambient spawn attempt. |
| `zombiepopdailyaddlimit` | main | `5` | 0 – 1000 | NEW ambient zombies per zone per sunset cycle, shared by all players in the zone. Dormant wakes in a zone start only once this is spent. 0 disables ambient creation. |
| `SpawnMaxLightLevel` | main | `12` | 0 – 31 | Max MaxTimeOfDayLight (sun+block light) at feet and head, inclusive, for ambient/dormant/death-Alpha placement. 0–31. |
| `SpawnMinDistance` | main | `20` | 20 – 96 | Minimum horizontal distance from the player a spawn or dormant wake is centred on (20–96). Other players only need SpawnMinimumOtherPlayerDistance. |
| `SpawnMaxDistance` | main | `48` | SpawnMinDistance + 1 – 128 | Maximum horizontal spawn distance (clipped to the player's zone). |
| `SpawnMinimumOtherPlayerDistance` | advanced | `12` | 2 – 64 | Spawns keep at least this distance from every other online player. 2–64. |
| `SpawnPositionAttempts` | advanced | `64` | 8 – 256 | Candidate columns per placement attempt (8–256). |
| `AmbientSpawnSurfaceOnly` | advanced | `true` | on/off | Limit ambient vertical search to ±SpawnSurfaceVerticalTolerance around the heightmap (else ±8). |
| `SpawnSurfaceVerticalTolerance` | advanced | `5` | 0 – 8 | Vertical search half-range around the terrain heightmap (0–8). |
| `SpawnAlphaOnPlayerDeath` | main | `true` | on/off | Spawn an Alpha 12–16 blocks from a player's death site after they respawn (falls back to a dormant Alpha). |
| `AlphaDeathSpawnDelayMilliseconds` | advanced | `1200` | 250 – 10000 | Delay after respawn before the death Alpha is placed. |
| `SpawnDebugLogging` | advanced | `true` | on/off | Log (≤1/min) why an ambient attempt failed. |
| `RespectWorldMonsterSettings` | main | `true` | on/off | Follow the world's own settings: no dead before the world's monster grace timer ends (hordes included), and zombies leave players alone in worlds where creatures are never hostile. Admin commands still work. |
| `SleepDangerBlocks` | main | `24` | 0 – 64 | A player cannot stay in bed during a horde, or while a zombie within this many blocks is hunting them. 0 = off. Range 0–64. |
| `ActiveZombiesPerExtraPlayer` | main | `0` | 0 – 20 | Room added to MaxActiveZombies for each Survival player online beyond 50, up to ActiveZombieCeiling. Walking zombies cost server time, so watch /zombieperf when raising it. 0 = fixed cap (default). |
| `ActiveZombieCeiling` | main | `400` | 0 – 5000 | Highest active cap that extra players can bring (never lowers MaxActiveZombies). |

#### Active lifetime and dormancy

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `ZombieIdleDespawnSeconds` | main | `300.0` | 30 – 3600 | Seconds without prey (and without a Survival player within the keep-active radius) before a zombie expires into the dormant pool. Range 30–3600. |
| `ZombieStayActiveNearPlayers` | main | `true` | on/off | Reset the idle timer while a Survival player is within ZombieKeepActiveRadiusBlocks (±32 Y). |
| `ZombieKeepActiveRadiusBlocks` | main | `64` | 16 – 256 | Horizontal radius for the keep-active check. Range 16–256. |
| `ZombiePresenceCheckSeconds` | main | `10.0` | 2 – 60 | How often each idle zombie re-checks nearby players (shared 5 s snapshot). Range 2–60. |
| `DormantPopulationCap` | main | `250` | 0 – 1000000 | Global cap on stored dormant zombies for natural additions (expiry, seeds, death-Alpha fallback). /zombieween bypasses it. |
| `DormantReactivationPerZonePerDay` | main | `0` | 0 – 10000 | Max dormant wakes per zone per cycle (0 = unlimited). |
| `DormantWakeBeforeAmbient` | main | `true` | on/off | Dormant-first: an occupied zone wakes its stored zombies before creating new ambient ones (no new ambient spawns there while dormant zombies wait, unless the daily wake cap is hit). Off = legacy ambient-first order. |
| `DormantWakeBatchSize` | main | `3` | 1 – 16 | Max wake attempts per zone per pass (failures count). 1–16. |
| `DormantWakeIntervalSeconds` | main | `5.0` | 1 – 60 | Seconds between wake passes. 1–60. |
| `DormantMaxTotalWakesPerPass` | advanced | `8` | 1 – 32 | Max wake attempts per pass across all zones. 1–32. |
| `StoredZombiesPerExtraPlayer` | main | `25` | 0 – 1000 | Room added to DormantPopulationCap for each player beyond 10 who has ever joined the server. 0 = fixed cap. |
| `DeadSettleByDay` | main | `true` | on/off | By day, outside storms and hordes, idle zombies return to storage after DayIdleDespawnSeconds, and only a player within DayKeepActiveRadiusBlocks keeps them up. Has no effect when ZombieSpawnNightOnly is off. |
| `DayIdleDespawnSeconds` | advanced | `45.0` | 10 – 3600 | Seconds without prey before a zombie settles by day. Range 10–3600. |
| `DayKeepActiveRadiusBlocks` | advanced | `24` | 8 – 256 | Radius within which a player keeps an idle zombie up by day (never above ZombieKeepActiveRadiusBlocks). Range 8–256. |
| `HeldGroundEnabled` | main | `true` | on/off | Held ground: each sunset a zone with a living Survival player, no deaths and no dead left (stored or walking) counts one held night, and one new zombie fewer rises there per night. A death takes two nights back, an empty zone loses one per sunset. |
| `HeldGroundMinimum` | main | `1` | 0 – 100 | New zombies per night that held ground never drops below. |

#### Migration and settlements

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `ZoneMigrationHour` | main | `18.0` | 0 – 23.99 | In-game hour of the daily migration roll. |
| `ZoneBaseDailyMigrationChance` | main | `0.02` | 0 – 1 | Base per-zombie daily move chance; also scales stay/neighbour drift weights. |
| `ZoneMaxDailyMigrationChance` | main | `0.85` | 0 – 1 | Cap on per-zombie daily move chance and on each attraction influence. |
| `ZoneStayWeight` | advanced | `0.35` | .01 – 10 | Relative weight of the random 'stay' outcome. |
| `ZoneRandomNeighborWeight` | advanced | `0.65` | .01 – 10 | Relative weight of random drift to the 8 neighbours. |
| `ZonePlayerPresenceBonus` | main | `0.1` | 0 – 1 | Attraction per unmasked Survival player present at sunset. |
| `ZoneSettlementBonus` | main | `0.3` | 0 – 1 | Attraction for a permanent settlement (≥25 paths + stronghold). |
| `ZoneStrongholdBonus` | main | `0.4` | 0 – 1 | Attraction if the zone has any stronghold. |
| `ZoneStonePathBonusPerBlock` | main | `0.002` | 0 – 1 | Attraction per counted stone-path block. |
| `ZoneMaxPathsCounted` | advanced | `300` | 1 – 100000 | Cap on counted stone-path blocks per zone. |
| `ZoneDeathBonusPerDeath` | main | `0.075` | 0 – 1 | Attraction per player death this cycle. |
| `ZoneBonfireAttractionBonus` | main | `0.7` | 0 – 1 | Bonfire lure strength (6/9/12 stacks → 1/2/3 rings). |
| `ZoneFarmAnimalThreshold` | main | `10` | 0 – 1000 | Loaded farm animals in a zone above which it gains livestock attraction. |
| `ZoneFarmAnimalAttractionBonus` | main | `0.12` | 0 – 1 | Livestock attraction bonus. |
| `ZoneForgeActivityBonus` | advanced | `0.08` | 0 – 1 | Attraction for a forge found by the sunset scan of loaded block entities. |
| `ZoneCharcoalActivityBonus` | advanced | `0.1` | 0 – 1 | Attraction for an active charcoal pit (block entity). Finished charcoal piles no longer count (2.0.10). |
| `ZoneAnvilActivityBonus` | advanced | `0.06` | 0 – 1 | Attraction for an anvil. |
| `ZoneFireActivityBonus` | main | `0.05` | 0 – 1 | Attraction for each fire still burning at sunset: campfire (fire pit), clay oven, bloomery, pit kiln, burning coal pile or modded heat source (forges count as industry). 0 turns fire attraction off. |
| `ZoneFireActivityMaxBonus` | advanced | `0.15` | 0 – 1 | Cap on the total fire attraction per zone (0.15 = three fires). |
| `ZoneHuntNoise` | advanced | `0.01` | 0 – 1 | Zone noise added each time a player kills an animal there (animals only: not players, zombies, drifters, locusts, wolves, hyenas, bees or traders). |
| `ZonePlayerPresenceMaxBonus` | advanced | `0.3` | 0 – 5 | Cap on the attraction from players standing in one zone at sunset (0.30 = three players; more players add nothing). |
| `ZoneSettlementFadeStartDays` | advanced | `3` | 0 – 365 | Sunsets a settlement can sit with no stronghold and no player before its pull starts to fade. |
| `ZoneSettlementFadeDays` | advanced | `7` | 0 – 365 | Sunsets over which an abandoned settlement's pull then fades to nothing (0 = never fades). A stronghold or a player at sunset restores it in full. |
| `MigrationScanZonesPerTick` | advanced | `8` | 1 – 100 | Zones scanned for fires and industry per server tick (every 0.2 s) after 18:00; the roll is applied once the scan is done. Lower spreads the work further on big servers. |
| `ZoneIndustrySurfaceBelowBlocks` | advanced | `8` | 0 – 64 | Industry block entities (forge, anvil, charcoal pit) count only from this far below the surface… |
| `ZoneIndustrySurfaceAboveBlocks` | advanced | `24` | 0 – 64 | …to this far above it. |
| `ZoneAttractionTier4Threshold` | advanced | `0.2` | .01 – 1 | Score for a 4-ring attraction radius (below: 2 rings). |
| `ZoneAttractionTier6Threshold` | advanced | `0.4` | ZoneAttractionTier4Threshold – 2 | Score for 6 rings. |
| `ZoneAttractionTier8Threshold` | advanced | `0.65` | ZoneAttractionTier6Threshold – 3 | Score for 8 rings. |
| `ZoneAttractionTier10Threshold` | advanced | `0.9` | ZoneAttractionTier8Threshold – 4 | Score for 10 rings. |
| `ZoneTraderDormantSeed` | main | `10` | 0 – 100 | Dormant normals seeded once per zone when a trader is first seen there. |
| `ZoneBellRangeZones` | main | `1` | 0 – 10 | Zone rings around a bell in which players hear it. |
| `ZoneBellOverrunThreshold` | main | `30` | 0 – 10000 | Dormant count in a bell zone that triggers three rings. |
| `ZoneMigrationChatAnnouncement` | main | `true` | on/off | Server-wide chat line after each migration that moved zombies. |
| `LastWatchVerboseLogging` | advanced | `false` | on/off | Log a line after each migration. |
| `ZoneMaxNoiseScore` | advanced | `0.35` | 0 – 1 | Cap on a zone's event-driven noise (+0.002 per block placed, +0.003 per block broken by a player, +0.01 per animal a player kills, +0.08 once per zone when its bells warn of arrivals), added to its sunset attraction score. |
| `ZoneNoiseDecayMultiplier` | advanced | `0.5` | 0 – 1 | Noise is multiplied by this after each daily roll (below 0.01 becomes 0). |
| `AlphaMigrationPackSize` | advanced | `5` | 0 – 20 | Dormant normals each migrating Alpha pulls from its zone along the same step to the same landing chunk. 0 disables packs. |

#### Seventh-night hordes

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `HordeEveryDays` | main | `7` | 1 – 365 | Scheduled horde every N in-game nights (night N where N % this == 0). |
| `HordeStartHour` | main | `18.0` | 0 – 23.99 | Hour used by the horde calendar; the horde starts HordeMinutesBeforeStartHour earlier. |
| `HordeMinutesBeforeStartHour` | main | `5.0` | 0 – 120 | Minutes before HordeStartHour that a scheduled horde begins (17:55 by default). |
| `HordeDurationSeconds` | main | `600.0` | 10 – 3600 | Real seconds a horde lasts (natural or /zombiehordestart).. |
| `HordeWaveIntervalSeconds` | main | `180.0` | 10 – 3600 | Real seconds between reinforcement waves. |
| `HordeInitialMinZombiesPerPlayer` | main | `3` | 1 – 50 | Minimum zombies per player in the opening wave; shortfalls are retried. |
| `HordeWaveMinZombiesPerPlayer` | main | `1` | 1 – 50 | Minimum zombies per eligible player per reinforcement wave. |
| `HordeWaveMaxZombiesPerPlayer` | main | `5` | HordeWaveMinZombiesPerPlayer – 50 | Maximum zombies per player per wave (forced ≥ both minimums). |
| `HordeGrowthEvery` | main | `2` | 0 – 100 | Seventh nights a player must hold for one more zombie per wave around them; dying in a horde takes one night back. 0 = hordes never grow. |
| `HordeGrowthMaxPerWave` | main | `4` | 0 – 50 | Most extra zombies per wave a player's held nights can add. |
| `HordePlacementsPerSlice` | advanced | `8` | 1 – 100 | Horde zombies the server tries to place every tenth of a second. Lower spreads a big wave further. Range 1–100. |
| `HordeInitialRetrySeconds` | main | `10.0` | 2 – 60 | Retry interval for a short opening wave. |
| `HordeInitialRetryWindowSeconds` | main | `120.0` | HordeInitialRetrySeconds – 600 | How long opening-wave retries continue. |
| `HordeSpawnIgnoreLightLevel` | main | `false` | on/off | Let horde waves ignore the light limit. |
| `HordeSpawnIgnoreSunLight` | main | `true` | on/off | Horde waves check only block light (torches, lanterns) against SpawnMaxLightLevel, ignoring sunlight/twilight, so the 17:55 opening wave appears while lit areas stay protected. Ignored when HordeSpawnIgnoreLightLevel is on. |
| `HordeSpawnsInClaims` | main | `false` | on/off | Let horde waves spawn inside land claims (claims still protect blocks). |
| `HordeMigrationMaxZoneSteps` | main | `2` | 1 – 2 | Zone steps a migrant may take when a horde is active at the roll (1–2). |
| `HordeEntityEnabled` | main | `true` | on/off | Horde entity: a zone holding HordeEntityDormantThreshold or more stored zombies may wake HordeEntityMembers of them as one creature drawn as a crowd of zombies (one AI for the whole crowd). Off = stored zombies always wake one by one. |
| `HordeEntityMembers` | main | `10` | 2 – HordeEntityRules.ModelBodies | Horde entity: zombie bodies in one horde (2–10). It takes this many stored zombies and returns the bodies still standing when it settles. |
| `HordeEntityHealth` | main | `200.0` | 20 – 1000 | Horde entity: total health (20–1000). Every HordeEntityHealth / HordeEntityMembers damage kills one body; only the last leaves a corpse with loot. |
| `HordeEntityDormantThreshold` | main | `15` | HordeEntityMembers – 1000 | Horde entity: stored zombies a zone needs before a horde can form there (at least HordeEntityMembers). |
| `HordeEntityMaxActive` | main | `4` | 0 – 20 | Horde entity: most hordes active in the world at once (0 = none). At most one per zone. |
| `HordeEntityDamagePerMember` | advanced | `0.4` | 0 – 2 | Horde entity: damage per hit is this times the bodies still standing, never below AttackDamage (default 4 at 10 bodies, 2 at 5 or fewer). Each hit counts as one bite toward infection. |
| `HordeEntitySpeedMultiplier` | advanced | `0.8` | .3 – 1.5 | Horde entity: walking speed relative to a normal zombie. |
| `HordeDetectionRange` | main | `80.0` | 4 – 128 | Detection radius while a horde is active. |
| `ManualHordeSoundRange` | advanced | `38.0` | 8 – 128 | Range of the horde raven/moan cue. |
| `ManualHordeMoans` | advanced | `3` | 1 – 8 | Moans played to each player at horde start. |

#### Survivor zombies

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `SurvivorZombieOnPlayerDeath` | main | `true` | on/off | A Survival player's body rises as a survivor zombie that looks like them and carries their clothes, backpacks and hotbar; killing it drops everything. It never despawns: away from players it goes dormant (saved with its items) and wakes again like other dormant zombies. Respects the world's keep-inventory death rule. Admin spawn pause blocks it. |
| `SurvivorZombieOnInfectedDeath` | main | `true` | on/off | Infected players always turn into survivor zombies, even when `SurvivorZombieOnPlayerDeath` is false. |
| `SurvivorZombieTakesClothing` | main | `true` | on/off | true: the survivor takes the worn clothes/armor (vanilla normally keeps them on the player). false: it wears copies for looks only; copies never drop. |
| `SurvivorZombieRiseSeconds` | main | `15.0` | 0 – 600 | Seconds the body lies at the death site before it gets up (0–600). It can be killed while lying. |
| `SurvivorZombieAnyHourWakeBlocks` | main | `40` | 0 – 96 | A stored survivor zombie wakes at any hour when a player comes this close; its owner wakes it even when the active cap is full. 0 = nights only. Range 0–96 (kept 8 blocks inside ZombieKeepActiveRadiusBlocks). |

#### Infection and treatment

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `NormalHitsToInfect` | main | `4` | 1 – 100 | Damaging hits from regular zombies within HitWindowSeconds that cause infection. |
| `AlphaHitsToInfect` | main | `2` | 1 – 100 | Damaging hits from Alphas (counted separately from regular hits). |
| `HitWindowSeconds` | main | `60.0` | 1 – 3600 | Sliding window for counting infecting hits (real seconds). |
| `InfectionTickSeconds` | main | `10.0` | 1 – 60 | Real seconds between infection poison ticks while untreated. |
| `InfectionDamagePerTick` | main | `0.2` | 0 – 50 | Poison damage per tick. |
| `InfectionFatalEnabled` | main | `true` | on/off | Kill the player at the fatal deadline (InfectionFatalDays after infection, extended while a timely course of treatment runs). |
| `InfectionFatalDays` | main | `7.0` | 1 – 365 | In-game days from infection to death. |
| `CureDosesRequired` | main | `6` | 1 – 10 | Mycobiotic Cure doses needed. Each accepted dose also heals 20 HP. |
| `CureDoseIntervalDays` | main | `1.0` | 0.05 – 30 | Minimum in-game days between doses. |
| `CureStartWindowDays` | main | `2.0` | 0.05 – InfectionFatalDays | In-game days after infection within which the FIRST dose must be taken (later first doses are refused; ignored when InfectionFatalEnabled is false). A course started in time can always finish: while treated, the fatal deadline is max(infection + InfectionFatalDays, first dose + CureDosesRequired × CureDoseIntervalDays). 0.05–InfectionFatalDays. |
| `InfectionPauseWhileOffline` | main | `true` | on/off | Infection deadlines pause while the player is offline: on login the infection, first-dose and last-dose days shift forward by the in-game time spent away (tracked in the server-only attribute seventhnight-infection-last-seen-day). |
| `StabilizerExtensionDays` | main | `1.5` | 0.25 – 7 | Bitter Poultice: in-game days each use pushes the infection day forward (extends the cure start window and the fatal deadline). Only before the cure is started; up to StabilizerMaxUses uses per infection. |
| `StabilizerMaxUses` | main | `3` | 1 – 10 | Bitter Poultice: uses allowed per infection (each needs StabilizerMinIntervalHours since the last). 1–10. |
| `StabilizerMinIntervalHours` | advanced | `24.0` | 0 – 168 | Bitter Poultice: in-game hours required between uses on the same infection. 0–168. |
| `StabilizerIntoxicationAmount` | advanced | `0.9` | 0 – 1 | Bitter Poultice: vanilla intoxication added (sway, blur, slurred chat), clamped to 1.0; vanilla decays it. |
| `TreatedInfectionTickSeconds` | main | `20.0` | InfectionTickSeconds – 180 | Poison tick interval after the first dose (≥ InfectionTickSeconds). |
| `CurePsychedelicEnabled` | main | `true` | on/off | Visual 'psychedelic' strength 0.4→2.0 across the course of doses. |

#### Combat, targeting and AI

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `AttackDamage` | main | `2.0` | .01 – 100 | Base melee damage per hit. |
| `AttackCooldownSeconds` | main | `2.5` | .25 – 60 | Seconds between melee hits. |
| `MoveSpeed` | main | `0.018` | .001 – .08 | Base movement speed (traverser units). |
| `AlphaSpeedMultiplier` | main | `1.65` | 1.01 – 5 | Alpha movement multiplier (others: Grabber 1.15, Hive 0.9, Bloater 0.7 — fixed). |
| `AlphaAttackDamageMultiplier` | main | `1.25` | 1 – 5 | Alpha melee damage multiplier. |
| `DetectionRange` | main | `32.0` | 32 – 128 | Prey detection radius (clamped to 32–128, cannot be lowered below 32). |
| `AlphaDetectionRangeBonus` | main | `32.0` | 0 – 128 | Extra detection range for Alphas. |
| `RainDetectionRangeMultiplier` | main | `0.75` | .25 – 1 | Detection range multiplier while it rains at the zombie (precipitation ≥ RainPrecipitationThreshold), sampled on each budgeted prey scan. |
| `RainNoiseMultiplier` | advanced | `0.5` | 0 – 1 | Zone noise multiplier at the sunset roll when it rains at the zone centre. |
| `RainPrecipitationThreshold` | advanced | `0.2` | .05 – 1 | Vanilla precipitation (0–1) at or above which it counts as rain. |
| `TemporalStormDetectionBonus` | main | `16.0` | 0 – 64 | Blocks added to detection range while a temporal storm is active (storm state cached each second). |
| `TemporalStormWakesDormantAnytime` | main | `true` | on/off | During a temporal storm, dormant zombies may wake at any hour; sunlight is ignored (block light still protects). Pause, claims, the active cap and wake budgets still apply. |
| `TargetWhitelist` | main | `[]` | ≤256 patterns, lower-cased | Extra targetable entity codes/prefixes (e.g. 'game:wolf-*'). |
| `TargetBlacklist` | main | `[]` | ≤256 patterns, lower-cased | Never-target entity codes/prefixes (wins over whitelist; applies to players/NPCs too). |
| `IgnoreVanillaAnimals` | main | `true` | on/off | Do not target non-humanoid game: entities unless whitelisted. |
| `NpcTraderInterestSeconds` | main | `120.0` | 10 – 3600 | Per-zombie budget for chasing traders/humanoid NPCs; renewed only after losing a player target. |
| `ZombieLostTargetPursuitSeconds` | main | `25.0` | 0 – 60 | Seconds a zombie walks toward the last seen prey position after losing it. Range 0–60. |
| `SneakDetectionRangeMultiplier` | advanced | `0.4` | .05 – 1 | Detection range multiplier vs a sneaking player (acquisition only). |
| `SneakAcquireChance` | advanced | `0.25` | 0 – 1 | Per-scan chance to acquire a sneaking player in range. |
| `SneakAlwaysDetectedDistance` | advanced | `4.0` | 1 – 16 | Sneaking players closer than this are always detected. |
| `SprintDetectionRangeMultiplier` | main | `1.25` | 1 – 2 | Detection range multiplier vs a sprinting player who is not yet being chased. 1 = off. Range 1–2. |
| `HiddenDetectionRangeMultiplier` | main | `0.65` | .1 – 1 | Detection range multiplier vs a player behind something solid (walls, earth; not glass, fences, leaves or doors). Ignored during hordes. 1 = off. Range 0.1–1. |
| `FollowAlphaEnabled` | advanced | `true` | on/off | Idle normal zombies follow a nearby Alpha. |
| `AlphaFollowRange` | advanced | `32.0` | 4 – 256 | Range at which an Alpha is followed. |
| `AlphaFollowStopDistance` | advanced | `3.0` | 1 – AlphaFollowRange | Distance at which followers stop. |
| `AlphaFollowRefreshSeconds` | advanced | `3.0` | .5 – 30 | Follow re-route interval. |
| `RoamEnabled` | advanced | `true` | on/off | Idle roaming. |
| `RoamWalkSeconds` | advanced | `30.0` | 1 – 300 | Roam walk phase length. |
| `RoamPauseSeconds` | advanced | `10.0` | 1 – 120 | Roam pause phase length. |
| `RoamRouteRefreshSeconds` | advanced | `4.0` | 1 – 30 | Roam re-route interval. |
| `RoamSpeedMultiplier` | advanced | `0.55` | .05 – 2 | Roam speed multiplier. |
| `AiPreyScansPerSecond` | advanced | `160` | 10 – 2000 | Server-wide budget of prey/Alpha scans per second. |
| `AiRouteRequestsPerSecond` | advanced | `60` | 5 – 1000 | Server-wide budget of async path requests per second, released smoothly (at most a tenth per server tick). |
| `AiMaxQueuedPathSearches` | advanced | `1` | 1 – 200 | Zombies wait instead of queueing a path search while the engine's shared path queue already holds this many. |
| `AiPreyScanIntervalSeconds` | advanced | `0.85` | .5 – 10 | Per-zombie interval between prey scans (+0–0.25 s jitter). |
| `PursuitSteerIntervalSeconds` | advanced | `0.55` | .25 – 3 | Interval between direct-steer updates in open terrain. |
| `PursuitDirectWalkRangeBlocks` | advanced | `10.0` | 3 – 20 | Max distance for direct steering instead of A*. |
| `PursuitRepathTargetMovementBlocks` | advanced | `1.5` | .5 – 10 | Prey movement that triggers a new route. |
| `PerformanceDiagnostics` | advanced | `false` | on/off | Enable WorkProfiler counters for /zombieperf (toggle live with /zombiediagnostics). |

#### Siege, claims and reinforcement

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `SiegeEnabled` | advanced | `true` | on/off | Master switch for stuck-based siege. |
| `BlockBreakingEnabled` | main | `true` | on/off | Zombies may damage blocks between them and their target when stuck. |
| `BlockBreakIntervalSeconds` | main | `2.5` | 0.5 – 120 | Seconds between siege strike attempts. |
| `BlockBreakChance` | main | `0.65` | 0 – 1 | Chance a siege strike happens (outside hordes). |
| `HordeBlockBreakChance` | main | `0.9` | 0 – 1 | Siege strike chance during hordes. |
| `NonHordeBlockReinforcementDamage` | main | `1` | 1 – 25 | Reinforcement points removed per strike outside hordes. |
| `HordeBlockReinforcementDamage` | main | `2` | 1 – 25 | Reinforcement points removed per strike during hordes. |
| `ProtectClaims` | main | `true` | on/off | Never spawn in, or damage/open blocks in, land claims (hordes may spawn there if HordeSpawnsInClaims). |
| `HordeSiegesClaims` | main | `false` | on/off | Let zombies break walls and open unlocked doors inside land claims while a horde runs (containers stay protected). Off = claims are always safe while ProtectClaims is on. |
| `ProtectReinforcedBlocks` | main | `false` | on/off | Reinforced blocks/doors are immune instead of losing strength. |
| `HordeOpensDoors` | main | `true` | on/off | During hordes, zombies open unclaimed doors toward their target. |
| `HordeDoorAttemptCooldownSeconds` | advanced | `2.0` | .25 – 60 | Seconds between door-open attempts. |
| `BlockBreakReach` | advanced | `2.2` | 1 – 4 | Max distance to an attackable obstruction. |
| `SiegeProgressSampleSeconds` | advanced | `2.5` | .5 – 15 | Interval for sampling movement progress. |
| `SiegeStuckSeconds` | advanced | `5.0` | SiegeProgressSampleSeconds – 60 | Seconds without progress before siege strikes begin. |
| `SiegeMinimumTravelBlocks` | advanced | `0.4` | .05 – 5 | Movement per sample below which a zombie counts as stuck. |
| `SiegeNavigationRefreshSeconds` | advanced | `2.0` | .5 – 15 | Chase re-route interval. |

#### Corpses and loot

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `CorpseDelaySeconds` | main | `30.0` | 1 – 3600 | Real seconds a corpse lies (while loaded) before poofing and dropping loot. |
| `CorpseRot` | main | `3` | 0 – 64 | game:rot dropped per corpse. |
| `CorpseBones` | main | `2` | 0 – 64 | game:bone dropped per corpse. |
| `CorpseRustyGears` | main | `1` | 0 – 64 | game:gear-rusty dropped per corpse (replaced small raw hides in 2.0.10; a saved CorpseSmallHides value is carried over once). |
| `AlphaFuneralMaskChanceDenominator` | main | `10` | 1 – 10000 | Alpha corpses drop one funeral mask with chance 1/N. |
| `AlphaFuneralMaskItemCodes` | main | `["game:clothes-face-funeralmask1", "g…` | list | Pool of item codes for the Alpha mask drop ('game:' assumed if no domain). |

#### Stealth equipment

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `FuneralMask1Durability` | main | `200` | 1 – 20000 | Max durability of funeral mask 1 (also sets the vanilla item's durability). |
| `OtherFuneralMaskDurability` | main | `50` | 1 – 20000 | Max durability of funeral masks 2–8. |
| `MaskDrainSeconds` | advanced | `1.0` | 1 – 600 | Seconds of crouching-with-mask per durability point. |
| `RotTunicFirstWearDamage` | advanced | `3.0` | 0 – 20 | Total sickness damage the first time a tunic item is worn (0.5 HP/s). |
| `RotTunicDrainSeconds` | advanced | `1.0` | 0.1 – 600 | Seconds worn per tunic durability point (any stance). |
| `QuietEyeBandageItemIds` | advanced | `[]` | list | Extra numeric item IDs treated as eye coverings (mutes pain sounds). IDs differ between worlds; vanilla bandages are recognised by name, so this is normally empty. |
| `EyeBandageCodeFragments` | advanced | `["eyepatch", "eye-patch", "eye-bandag…` | list | Item-code fragments treated as eye coverings. |
| `EyeBandageInventoryClasses` | advanced | `["character", "accessory", "equipment…` | list | Inventory class-name fragments searched for eye coverings. |

#### Sound

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `MoanMinSeconds` | advanced | `1.0` | 1 – 600 | Minimum seconds between moans. |
| `MoanMaxSeconds` | advanced | `30.0` | MoanMinSeconds – 900 | Maximum seconds between moans. |
| `ZombieMoanVolume` | advanced | `0.9` | 0 – 2 | Moan volume. |
| `ZombieHurtSoundVolume` | advanced | `0.85` | 0 – 2 | Hurt grunt volume. |
| `ZombieHurtSoundCooldownSeconds` | advanced | `0.65` | 0 – 30 | Minimum seconds between hurt grunts. |

#### Migration markers

| Key | File | Default | Valid range | Meaning |
|---|---|---|---|---|
| `LastSeenPursuitTuningVersion` | advanced | `0` | — | Upgrade marker; leave unchanged. |
| `EyeBandageIdsVersion` | advanced | `0` | — | Upgrade marker; leave unchanged. |

**Retired keys** (accepted when reading old files, removed on rewrite):
`LastWatchEnabled`, `ZoneChangesBonusPerBlock`, `ZoneHotspotBonus`, `ZoneHotspotBlocksChanged`, `ZoneAttractionMinBlocksChanged`, `TurnedPlayersEnabled`, `TurnedPlayerTakesWornGear`, `ManualHordeMinDistance`, `ManualHordeMaxDistance`, `HordeInitialFallbackMaxDistance`, `HordeInitialRecoveryMaxDistance`, `MaxNaturalZombiesPerPlayerPerNight`, `AlphaFollowPlayerBreakChance`, `NpcPlayerRetargetChance`, `NpcPlayerRetargetIntervalSeconds`, `DormantWakeRangeMultiplier`, `RoamShambleSideDriftBlocks`, `RoamShambleSpeedVariation`, `LostTargetFollowThroughSeconds`, `LostTargetTurnSeconds`, `LostTargetTurnAngleDegrees`, `LostTargetFollowThroughDistanceBlocks`, `SiegeRepathDelaySeconds`, `CorpseSmallHides`

## Appendix B — `/zombieconfig` short names

`grabberchance`→`GrabberSpawnChance`, `firebonus`→`ZoneFireActivityBonus`, `huntnoise`→`ZoneHuntNoise`, `presencecap`→`ZonePlayerPresenceMaxBonus`, `hivechance`→`HiveSpawnChance`, `screamerchance`→`ScreamerSpawnChance`, `bloaterchance`→`BloaterSpawnChance`, `alphachance`→`AlphaSpawnChance`, `leapcooldown`→`GrabberLeapCooldownSeconds`, `beecooldown`→`HiveBeeCooldownSeconds`, `diagnostics`→`PerformanceDiagnostics`, `ambientlimit`→`ZombiePopDailyAddLimit`, `dormantpopulationcap`→`DormantPopulationCap`, `despawndelay`→`ZombieIdleDespawnSeconds`, `npcinterest`→`NpcTraderInterestSeconds`, `nightonly`→`AmbientSpawnRequiresNight`, `strictnightonly`→`ZombieSpawnNightOnly`, `hordeonly`→`ZombieSpawnHordeNightOnly`, `activecap`→`MaxActiveZombies`, `blockbreaking`→`BlockBreakingEnabled`, `blockbreakinterval`→`BlockBreakIntervalSeconds`, `blockbreakchance`→`BlockBreakChance`, `nonhordereinforcementdamage`→`NonHordeBlockReinforcementDamage`, `hordereinforcementdamage`→`HordeBlockReinforcementDamage`, `protectreinforced`→`ProtectReinforcedBlocks`, `spawnchance`→`AmbientSpawnChancePerSecond`, `spawnlight`→`SpawnMaxLightLevel`, `spawnmindistance`→`SpawnMinDistance`, `spawnmaxdistance`→`SpawnMaxDistance`, `hordedays`→`HordeEveryDays`, `hordeduration`→`HordeDurationSeconds`, `hordewaveinterval`→`HordeWaveIntervalSeconds`, `hordewavemin`→`HordeWaveMinZombiesPerPlayer`, `hordewavemax`→`HordeWaveMaxZombiesPerPlayer`, `routebudget`→`AiRouteRequestsPerSecond`, `scanbudget`→`AiPreyScansPerSecond`, `scaninterval`→`AiPreyScanIntervalSeconds`, `lastseen`→`ZombieLostTargetPursuitSeconds`, `keepaliverange`→`ZombieKeepActiveRadiusBlocks`, `stayactive`→`ZombieStayActiveNearPlayers`, `wakebatch`→`DormantWakeBatchSize`, `wakeinterval`→`DormantWakeIntervalSeconds`, `wakeglobalbatch`→`DormantMaxTotalWakesPerPass`, `dormantreactivation`→`DormantReactivationPerZonePerDay`, `migrationhour`→`ZoneMigrationHour`, `migrationchance`→`ZoneBaseDailyMigrationChance`, `migrationmaxchance`→`ZoneMaxDailyMigrationChance`, `strongholdbonus`→`ZoneStrongholdBonus`, `playerbonus`→`ZonePlayerPresenceBonus`, `bonfirebonus`→`ZoneBonfireAttractionBonus`, `migrationannounce`→`ZoneMigrationChatAnnouncement`, `fatality`→`InfectionFatalEnabled`, `fataldays`→`InfectionFatalDays`, `curestartwindow`→`CureStartWindowDays`, `rustygears`→`CorpseRustyGears`, `protectclaims`→`ProtectClaims`, `normalhits`→`NormalHitsToInfect`, `alphahits`→`AlphaHitsToInfect`, `curedoses`→`CureDosesRequired`, `doseinterval`→`CureDoseIntervalDays`, `attackdamage`→`AttackDamage`, `detectionrange`→`DetectionRange`, `hordeblockbreakchance`→`HordeBlockBreakChance`, `deathalpha`→`SpawnAlphaOnPlayerDeath`, `infectionpauseoffline`→`InfectionPauseWhileOffline`, `hordeignoresunlight`→`HordeSpawnIgnoreSunLight`, `dormantfirst`→`DormantWakeBeforeAmbient`, `bloaterreinforcementdamage`→`BloaterReinforcementDamage`, `stabilizerdays`→`StabilizerExtensionDays`, `stabilizeruses`→`StabilizerMaxUses`, `survivorzombies`→`SurvivorZombieOnPlayerDeath`, `infectedsurvivors`→`SurvivorZombieOnInfectedDeath`, `survivorclothing`→`SurvivorZombieTakesClothing`, `survivorrise`→`SurvivorZombieRiseSeconds`, `hordeentity`→`HordeEntityEnabled`, `hordemembers`→`HordeEntityMembers`, `hordehealth`→`HordeEntityHealth`, `hordethreshold`→`HordeEntityDormantThreshold`, `hordemaxactive`→`HordeEntityMaxActive`, `raindetection`→`RainDetectionRangeMultiplier`, `stormdetection`→`TemporalStormDetectionBonus`, `stormwakesdormant`→`TemporalStormWakesDormantAnytime`, `unstablevariantmult`→`UnstableZoneMaxVariantMultiplier`, `riftleak`→`UnstableZoneRiftLeakEnabled`, `worldmonstersettings`→`RespectWorldMonsterSettings`, `daysettle`→`DeadSettleByDay`, `sleepdanger`→`SleepDangerBlocks`, `storedperplayer`→`StoredZombiesPerExtraPlayer`, `activeperplayer`→`ActiveZombiesPerExtraPlayer`, `activeceiling`→`ActiveZombieCeiling`, `hordegrowth`→`HordeGrowthEvery`, `hordegrowthmax`→`HordeGrowthMaxPerWave`, `heldground`→`HeldGroundEnabled`, `heldgroundminimum`→`HeldGroundMinimum`, `hordeclaims`→`HordeSiegesClaims`, `sprintdetection`→`SprintDetectionRangeMultiplier`, `hiddendetection`→`HiddenDetectionRangeMultiplier`, `survivorwake`→`SurvivorZombieAnyHourWakeBlocks`

## Appendix C — Block and item definitions

Transform (GUI/hand/ground) entries omitted.

**`seventhnightzombies/blocktypes/pitbonfire.json`**
```json
{"code": "pitbonfire", "class": "SeventhNightPitBonfire", "entityClass": "SeventhNightPitBonfireBE", "drawtype": "json", "blockmaterial": "Wood", "creativeinventory": {"general": ["*"]}, "textures": {"ash": {"base": "seventhnightzombies:block/pitbonfire/ash"}, "char": {"base": "seventhnightzombies:block/pitbonfire/char"}, "woodside": {"base": "seventhnightzombies:block/pitbonfire/woodside"}, "woodend": {"base": "seventhnightzombies:block/pitbonfire/woodend"}, "embers": {"base": "seventhnightzombies:block/pitbonfire/embers"}}, "resistance": 1.2, "lightAbsorption": 0, "sounds": {"place": "game:block/wood", "break": "game:block/wood"}, "attributes": {"reinforcable": false}, "shape": {"base": "seventhnightzombies:block/pitbonfire/empty"}, "collisionBox": {"x1": 0.1, "y1": 0, "z1": 0.1, "x2": 0.9, "y2": 0.22, "z2": 0.9}, "selectionBox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.45, "z2": 1}, "shapeInventory": {"base": "seventhnightzombies:block/pitbonfire/empty"}, "renderpass": "opaque", "sideopaque": {"all": false}, "sidesolid": {"all": false}, "sideao": {"all": false}, "faceCullMode": "NeverCull"}
```

**`seventhnightzombies/blocktypes/pitbonfirelit.json`**
```json
{"code": "pitbonfirelit", "class": "SeventhNightPitBonfire", "entityClass": "SeventhNightPitBonfireBE", "drawtype": "json", "blockmaterial": "Wood", "creativeinventory": {}, "textures": {"ash": {"base": "seventhnightzombies:block/pitbonfire/ash"}, "char": {"base": "seventhnightzombies:block/pitbonfire/char"}, "woodside": {"base": "seventhnightzombies:block/pitbonfire/woodside"}, "woodend": {"base": "seventhnightzombies:block/pitbonfire/woodend"}, "embers": {"base": "seventhnightzombies:block/pitbonfire/embers"}}, "resistance": 1.2, "lightAbsorption": 0, "sounds": {"place": "game:block/wood", "break": "game:block/wood"}, "attributes": {"reinforcable": false}, "lightHsv": [11, 6, 21], "shape": {"base": "seventhnightzombies:block/pitbonfire/burning"}, "collisionBox": {"x1": 0.1, "y1": 0, "z1": 0.1, "x2": 0.9, "y2": 0.51, "z2": 0.9}, "selectionBox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.65, "z2": 1}, "shapeInventory": {"base": "seventhnightzombies:block/pitbonfire/burning"}, "renderpass": "opaque", "sideopaque": {"all": false}, "sidesolid": {"all": false}, "sideao": {"all": false}, "faceCullMode": "NeverCull"}
```

**`seventhnightzombies/blocktypes/pitbonfireloaded.json`**
```json
{"code": "pitbonfireloaded", "class": "SeventhNightPitBonfire", "entityClass": "SeventhNightPitBonfireBE", "drawtype": "json", "blockmaterial": "Wood", "creativeinventory": {}, "textures": {"ash": {"base": "seventhnightzombies:block/pitbonfire/ash"}, "char": {"base": "seventhnightzombies:block/pitbonfire/char"}, "woodside": {"base": "seventhnightzombies:block/pitbonfire/woodside"}, "woodend": {"base": "seventhnightzombies:block/pitbonfire/woodend"}, "embers": {"base": "seventhnightzombies:block/pitbonfire/embers"}}, "resistance": 1.2, "lightAbsorption": 0, "sounds": {"place": "game:block/wood", "break": "game:block/wood"}, "attributes": {"reinforcable": false}, "shape": {"base": "seventhnightzombies:block/pitbonfire/loaded"}, "collisionBox": {"x1": 0.1, "y1": 0, "z1": 0.1, "x2": 0.9, "y2": 0.51, "z2": 0.9}, "selectionBox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.65, "z2": 1}, "shapeInventory": {"base": "seventhnightzombies:block/pitbonfire/loaded"}, "renderpass": "opaque", "sideopaque": {"all": false}, "sidesolid": {"all": false}, "sideao": {"all": false}, "faceCullMode": "NeverCull"}
```

**`seventhnightzombies/blocktypes/stronghold.json`**
```json
{"code": "stronghold", "class": "Block", "drawtype": "json", "blockmaterial": "Stone", "creativeinventory": {"general": ["*"]}, "textures": {"inside": {"base": "game:block/wood/crate/baldcypress-inside"}, "sides": {"base": "game:block/wood/crate/baldcypress-sides"}, "frame-generic": {"base": "game:block/wood/crate/frame-generic"}, "boards": {"base": "game:block/wood/planks/oak1"}, "handle": {"base": "game:block/wood/debarked/oak"}, "tool": {"base": "game:block/metal/sheet/iron1"}, "trim": {"base": "game:block/metal/sheet/copper1"}}, "resistance": 4.0, "lightAbsorption": 0, "sounds": {"place": "game:block/stone", "break": "game:block/stone"}, "attributes": {"reinforcable": true}, "shape": {"base": "seventhnightzombies:block/strongholdcrate"}, "sideopaque": {"all": false}, "sidesolid": {"all": false}, "collisionbox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1}, "selectionbox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1.6875, "z2": 1}}
```

**`seventhnightzombies/blocktypes/strongholdiron.json`**
```json
{"code": "strongholdiron", "class": "Block", "drawtype": "json", "blockmaterial": "Stone", "creativeinventory": {"general": ["*"]}, "textures": {"inside": {"base": "game:block/wood/crate/baldcypress-inside"}, "sides": {"base": "game:block/wood/crate/baldcypress-sides"}, "frame-generic": {"base": "game:block/wood/crate/frame-generic"}, "boards": {"base": "game:block/wood/planks/oak1"}, "handle": {"base": "game:block/wood/debarked/oak"}, "tool": {"base": "game:block/metal/sheet/iron1"}, "trim": {"base": "game:block/metal/sheet/iron1"}}, "resistance": 4.0, "lightAbsorption": 0, "sounds": {"place": "game:block/stone", "break": "game:block/stone"}, "attributes": {"reinforcable": true}, "shape": {"base": "seventhnightzombies:block/strongholdcrate"}, "sideopaque": {"all": false}, "sidesolid": {"all": false}, "collisionbox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1}, "selectionbox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1.6875, "z2": 1}}
```

**`seventhnightzombies/blocktypes/strongholdwood.json`**
```json
{"code": "strongholdwood", "class": "Block", "drawtype": "json", "blockmaterial": "Wood", "creativeinventory": {"general": ["*"]}, "textures": {"inside": {"base": "game:block/wood/crate/baldcypress-inside"}, "sides": {"base": "game:block/wood/crate/baldcypress-sides"}, "frame-generic": {"base": "game:block/wood/crate/frame-generic"}, "boards": {"base": "game:block/wood/planks/oak1"}, "handle": {"base": "game:block/wood/debarked/oak"}, "tool": {"base": "game:block/metal/sheet/iron1"}, "trim": {"base": "game:block/wood/planks/oak1"}}, "resistance": 2.0, "lightAbsorption": 0, "sounds": {"place": "game:block/planks", "break": "game:block/planks"}, "attributes": {"reinforcable": true}, "shape": {"base": "seventhnightzombies:block/strongholdcrate"}, "sideopaque": {"all": false}, "sidesolid": {"all": false}, "collisionbox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1}, "selectionbox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1.6875, "z2": 1}}
```

**`seventhnightzombies/blocktypes/watchtowerbell.json`**
```json
{"code": "watchtowerbell", "class": "SeventhNightWatchtowerBell", "drawtype": "json", "blockmaterial": "Metal", "creativeinventory": {"general": ["*"]}, "textures": {"bell": {"base": "game:entity/lore/bell/bell"}}, "resistance": 2.0, "lightAbsorption": 0, "sounds": {"place": "game:block/stone", "break": "game:block/stone"}, "attributes": {"reinforcable": true}, "shape": {"base": "seventhnightzombies:block/watchtowerbell"}, "sideopaque": {"all": false}, "sidesolid": {"all": false}, "collisionbox": {"x1": 0.0625, "y1": 0.03125, "z1": 0.24746, "x2": 0.9375, "y2": 0.89114, "z2": 0.75254}, "selectionbox": {"x1": 0.0625, "y1": 0.03125, "z1": 0.24746, "x2": 0.9375, "y2": 0.89114, "z2": 0.75254}}
```

**`seventhnightzombies/itemtypes/bitterpoultice.json`**
```json
{"code": "bitterpoultice", "class": "SeventhNightBitterPoultice", "maxstacksize": 16, "creativeinventory": {"general": ["*"]}, "shape": {"base": "game:item/medicine/poultice-reed"}, "textures": {"agent": {"base": "seventhnightzombies:item/rotconcentrate"}, "material": {"base": "seventhnightzombies:item/mycobiotic"}}, "attributes": {"handbook": {"groupBy": "recipe"}}, "materialDensity": 600}
```

**`seventhnightzombies/itemtypes/creature.json`**
```json
{"code": "creature", "class": "ItemCreature", "maxstacksize": 64, "variantgroups": [{"code": "type", "states": ["zombie", "alphazombie", "grabber", "hivezombie", "screamer", "bloater", "horde", "turnedplayer"]}], "shapeByType": {"*-zombie": {"base": "seventhnightzombies:entity/zombie"}, "*-alphazombie": {"base": "seventhnightzombies:entity/zombie"}, "*-grabber": {"base": "seventhnightzombies:entity/grabber"}, "*-hivezombie": {"base": "seventhnightzombies:entity/hivezombie"}, "*-screamer": {"base": "seventhnightzombies:entity/screamer"}, "*-bloater": {"base": "seventhnightzombies:entity/bloater"}, "*-horde": {"base": "seventhnightzombies:entity/zombie"}, "*-turnedplayer": {"base": "seventhnightzombies:entity/zombie"}}, "texturesByType": {"*-zombie": {"zombie": {"base": "seventhnightzombies:entity/zombie-normal"}}, "*-alphazombie": {"zombie": {"base": "seventhnightzombies:entity/zombie-alpha"}}, "*-grabber": {"zombie": {"base": "seventhnightzombies:entity/zombie-grabber"}}, "*-hivezombie": {"zombie": {"base": "seventhnightzombies:entity/zombie-hive"}, "skep-floor": {"base": "game:block/reed/beehive/floor"}, "skep-hive": {"base": "game:block/reed/beehive/hive-reed"}, "skep-wild": {"base": "game:block/reed/beehive/wild"}}, "*-screamer": {"zombie": {"base": "seventhnightzombies:entity/zombie-screamer"}}, "*-bloater": {"zombie": {"base": "seventhnightzombies:entity/zombie-bloater"}}, "*-horde": {"zombie": {"base": "seventhnightzombies:entity/zombie-normal"}}, "*-turnedplayer": {"zombie": {"base": "seventhnightzombies:entity/zombie-normal"}}}, "creativeinventory": {"general": ["*"], "creatures": ["*"]}, "materialDensity": 600}
```

**`seventhnightzombies/itemtypes/mycobiotic.json`**
```json
{"code": "mycobiotic", "class": "Item", "maxstacksize": 32, "creativeinventory": {"general": ["*"]}, "texture": {"base": "seventhnightzombies:item/mycobiotic"}, "attributes": {"handbook": {"groupBy": "recipe"}}}
```

**`seventhnightzombies/itemtypes/mycobioticcure.json`**
```json
{"code": "mycobioticcure", "class": "SeventhNightInfectionCure", "maxstacksize": 16, "creativeinventory": {"general": ["*"]}, "texture": {"base": "seventhnightzombies:item/mycobioticcure"}, "attributes": {"handbook": {"groupBy": "recipe"}}}
```

**`seventhnightzombies/itemtypes/rotconcentrate.json`**
```json
{"code": "rotconcentrate", "class": "Item", "maxstacksize": 16, "creativeinventory": {"general": ["*"]}, "attributes": {"handbook": {"groupBy": "recipe"}}, "shape": {"base": "game:item/rot"}, "textures": {"rot": {"base": "seventhnightzombies:item/rotconcentrate"}, "base": {"base": "seventhnightzombies:item/rotconcentrate"}}, "behaviors": [{"name": "GroundStorable", "properties": {"layout": "Messy12", "collisionBox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.125, "z2": 1}}}]}
```

**`seventhnightzombies/itemtypes/rotcoveredtunic.json`**
```json
{"code": "rotcoveredtunic", "class": "Item", "maxstacksize": 1, "durability": 20, "storageFlags": 128, "creativeinventory": {"general": ["*"]}, "attributes": {"clothescategory": "upperbody", "wearableAttachment": true, "warmth": 0, "statModifiers": {"walkSpeed": -0.3}, "handbook": {"groupBy": "recipe"}}, "behaviors": [{"name": "Wearable"}], "texture": {"base": "seventhnightzombies:item/rotcoveredtunic-reference"}}
```

## Appendix D — Entity definitions

**`seventhnightzombies/entities/zombie.json`** (template for all variants)
```json
{"code": "zombie", "class": "SeventhNightZombie", "tags": ["habitat-land"], "weight": 70, "knockbackResistance": 0.3, "canClimb": true, "deadHitboxSize": {"x": 1.7, "y": 0.4}, "eyeHeight": 1.65, "attributes": {"isMechanical": true, "deathByMultiplier": 1.0}, "drops": [], "client": {"renderer": "Shape", "shape": {"base": "seventhnightzombies:entity/zombie"}, "textures": {"zombie": {"base": "seventhnightzombies:entity/zombie-normal"}}, "behaviors": [{"code": "repulseagents"}, {"code": "controlledphysics", "stepHeight": 1.05, "climbUpSpeed": 0.028, "climbDownSpeed": 0.02}, {"code": "interpolateposition"}], "animations": [{"code": "idle", "animation": "idle", "blendMode": "Average", "triggeredBy": {"defaultAnim": true}}, {"code": "walk", "animation": "walk", "animationSpeed": 0.75, "blendMode": "Average", "weight": 5}, {"code": "attack", "animation": "attack", "blendMode": "Add", "weight": 8}, {"code": "attackleft", "animation": "attackleft", "blendMode": "Add", "weight": 8}, {"code": "attackgrab", "animation": "attackgrab", "blendMode": "Add", "weight": 8}, {"code": "attackbite", "animation": "attackbite", "blendMode": "Add", "weight": 8}, {"code": "die", "animation": "die", "blendMode": "Average", "weight": 10, "triggeredBy": {"onControls": ["dead"]}}]}, "server": {"behaviors": [{"code": "repulseagents"}, {"code": "controlledphysics", "stepHeight": 1.05, "climbUpSpeed": 0.028, "climbDownSpeed": 0.02}, {"code": "health", "currenthealth": 20, "maxhealth": 20}, {"code": "deaddecay", "hoursToDecay": 10000}], "attributes": {}}, "collisionBoxSize": {"x": 0.65, "y": 1.85}, "selectionBoxSize": {"x": 1.25, "y": 2.4}, "canClimbAnywhere": false, "climbTouchDistance": 0.65}
```

- `alphazombie`: same as zombie except {"weight": 85, "maxhealth": 44, "shape": "seventhnightzombies:entity/zombie", "textures": {"zombie": "seventhnightzombies:entity/zombie-alpha"}}

- `bloater`: same as zombie except {"weight": 130, "collisionBoxSize": {"x": 0.95, "y": 1.85}, "selectionBoxSize": {"x": 1.5, "y": 2.4}, "maxhealth": 40, "shape": "seventhnightzombies:entity/bloater", "textures": {"zombie": "seventhnightzombies:entity/zombie-bloater"}}

- `grabber`: same as zombie except {"maxhealth": 24, "shape": "seventhnightzombies:entity/grabber", "textures": {"zombie": "seventhnightzombies:entity/zombie-grabber"}}

- `hivezombie`: same as zombie except {"maxhealth": 28, "shape": "seventhnightzombies:entity/hivezombie", "textures": {"zombie": "seventhnightzombies:entity/zombie-hive", "skep-floor": "game:block/reed/beehive/floor", "skep-hive": "game:block/reed/beehive/hive-reed", "skep-wild": "game:block/reed/beehive/wild"}}

- `horde`: same as zombie except {"weight": 700, "collisionBoxSize": {"x": 1.2, "y": 1.85}, "selectionBoxSize": {"x": 2.8, "y": 2.4}, "maxhealth": 200, "shape": "seventhnightzombies:entity/horde"}

- `screamer`: same as zombie except {"maxhealth": 18, "shape": "seventhnightzombies:entity/screamer", "textures": {"zombie": "seventhnightzombies:entity/zombie-screamer"}}

**`seventhnightzombies/entities/survivorzombie.json`**
```json
{"code": "survivorzombie", "class": "SeventhNightSurvivorZombie", "tags": ["habitat-land"], "weight": 70, "knockbackResistance": 0.2, "canClimb": true, "deadHitboxSize": {"x": 1.0, "y": 0.5}, "eyeHeight": 1.7, "attributes": {"isMechanical": true, "deathByMultiplier": 1.0}, "drops": [], "client": {"renderer": "Shape", "pitchStep": false, "shape": {"base": "game:entity/humanoid/seraph-faceless"}, "texture": {"base": "game:entity/humanoid/seraph-naked-hairless"}, "behaviors": [{"code": "repulseagents"}, {"code": "controlledphysics", "stepHeight": 1.05, "climbUpSpeed": 0.028, "climbDownSpeed": 0.02}, {"code": "interpolateposition"}, {"code": "extraskinnable"}, {"code": "survivorinventory"}], "animations": [{"code": "idle", "animation": "idle1", "blendMode": "Average", "triggeredBy": {"defaultAnim": true}}, {"code": "walk", "animation": "walk", "animationSpeed": 0.65, "blendMode": "Average", "weight": 5}, {"code": "attack", "animation": "hit", "blendMode": "Add", "weight": 8}, {"code": "lie", "animation": "lie", "blendMode": "Average", "weight": 10}, {"code": "die", "animation": "die", "blendMode": "Average", "weight": 10, "triggeredBy": {"onControls": ["dead"]}}]}, "server": {"behaviors": [{"code": "repulseagents"}, {"code": "controlledphysics", "stepHeight": 1.05, "climbUpSpeed": 0.028, "climbDownSpeed": 0.02}, {"code": "health", "currenthealth": 30, "maxhealth": 30}, {"code": "extraskinnable"}, {"code": "survivorinventory"}, {"code": "deaddecay", "hoursToDecay": 10000}], "attributes": {}}, "collisionBoxSize": {"x": 0.6, "y": 1.85}, "selectionBoxSize": {"x": 0.8, "y": 1.9}, "canClimbAnywhere": false, "climbTouchDistance": 0.65}
```

- `turnedplayer`: same as zombie except {"maxhealth": 30, "shape": "seventhnightzombies:entity/zombie"}

**`seventhnightzombies/entities/zombiebees.json`**
```json
{"code": "zombiebees", "class": "EntityBeeMob", "tags": ["animal", "swarm", "ferocious", "habitat-air"], "weight": 0.01, "habitat": "Air", "hitboxSize": {"x": 0.5, "y": 0.5}, "client": {"renderer": "Shape", "shape": {"base": "game:entity/animal/invertebrate/beemob"}, "behaviors": [{"code": "controlledphysics", "stepHeight": 1.0001}, {"code": "interpolateposition"}], "animations": [{"code": "enraged", "animation": "enraged", "animationSpeed": 3, "weight": 1, "blendMode": "Average"}], "textures": {"wild": {"base": "game:block/metal/sheet/gold1"}}}, "server": {"attributes": {"pathfinder": {"minTurnAnglePerSec": 900, "maxTurnAnglePerSec": 1800}}, "weight": 0.2, "behaviors": [{"code": "lastwatchtemporaryswarm"}, {"code": "controlledphysics", "stepHeight": 1.0001}, {"code": "taskai", "aitasks": [{"code": "meleeattack", "entityCodes": ["player"], "skipEntityCodes": ["beemob", "zombiebees"], "priority": 2, "damageTier": 2, "damage": 0.25, "mincooldown": 1500, "maxcooldown": 1500, "damagePlayerAtMs": 1, "attackDurationMs": 1, "minHorDist": 0.5, "minVerDist": 0.5, "sound": "game:creature/beesting"}, {"code": "seekentity", "entityCodes": ["player"], "skipEntityCodes": ["beemob", "zombiebees"], "priority": 1.5, "mincooldown": 500, "maxcooldown": 1000, "movespeed": 0.03, "seekingRange": 15}, {"code": "wander", "priority": 1.0, "movespeed": 0.02, "executionChance": 0.01, "maxHeight": 5, "awaitReached": false}]}, {"code": "entitystatetags"}]}, "sounds": {}, "attributes": {}}
```

## Appendix E — Recipes

**`seventhnightzombies/recipes/cooking/mycobiotic.json`**
```json
{"perishableProps": {"freshHours": {"avg": 720}, "transitionHours": {"avg": 720}, "transitionRatio": 1, "transitionedStack": {"type": "item", "code": "game:rot"}}, "shape": {"base": "game:block/food/meal/liquid"}, "isFood": true, "code": "mycobiotic", "ingredients": [{"code": "concentrate", "validStacks": [{"type": "item", "code": "seventhnightzombies:rotconcentrate"}], "minQuantity": 1, "maxQuantity": 1}, {"code": "poisonmushroom", "validStacks": [{"type": "block", "code": "game:mushroom-bitterbolete-*"}, {"type": "block", "code": "game:mushroom-deathcap-*"}, {"type": "block", "code": "game:mushroom-devilbolete-*"}, {"type": "block", "code": "game:mushroom-devilstooth-*"}, {"type": "block", "code": "game:mushroom-earthball-*"}, {"type": "block", "code": "game:mushroom-elfinsaddle-*"}, {"type": "block", "code": "game:mushroom-flyagaric-*"}, {"type": "block", "code": "game:mushroom-funeralbell-*"}, {"type": "block", "code": "game:mushroom-golddropmilkcap-*"}, {"type": "block", "code": "game:mushroom-jackolantern-*"}, {"type": "block", "code": "game:mushroom-pinkbonnet-*"}], "minQuantity": 1, "maxQuantity": 1}], "cooksInto": {"type": "item", "code": "seventhnightzombies:mycobiotic", "quantity": 3}}
```

**`seventhnightzombies/recipes/cooking/rotconcentrate.json`**
```json
{"perishableProps": {"freshHours": {"avg": 720}, "transitionHours": {"avg": 720}, "transitionRatio": 1, "transitionedStack": {"type": "item", "code": "game:rot"}}, "shape": {"base": "game:block/food/meal/liquid"}, "isFood": true, "code": "rotconcentrate", "ingredients": [{"code": "rot", "validStacks": [{"type": "item", "code": "game:rot", "stackSize": 1}], "minQuantity": 4, "maxQuantity": 4, "portionSizeLitres": 6}], "cooksInto": {"type": "item", "code": "seventhnightzombies:rotconcentrate", "quantity": 1}}
```

**`seventhnightzombies/recipes/grid/bitterpoultice.json`**
```json
[{"ingredientPattern": "PRX", "width": 3, "height": 1, "shapeless": true, "ingredients": {"P": {"type": "item", "code": "game:poultice-*-horsetail"}, "R": {"type": "item", "code": "game:rot"}, "X": {"type": "item", "code": "game:charcoal"}}, "output": {"type": "item", "code": "seventhnightzombies:bitterpoultice", "quantity": 1}}, {"ingredientPattern": "PRX", "width": 3, "height": 1, "shapeless": true, "ingredients": {"P": {"type": "item", "code": "game:poultice-*-horsetail"}, "R": {"type": "item", "code": "game:rot"}, "X": {"type": "item", "code": "game:powder-sulfur"}}, "output": {"type": "item", "code": "seventhnightzombies:bitterpoultice", "quantity": 1}}]
```

**`seventhnightzombies/recipes/grid/mycobioticcure.json`**
```json
[{"ingredientPattern": "MB", "width": 2, "height": 1, "shapeless": true, "ingredients": {"M": {"type": "item", "code": "seventhnightzombies:mycobiotic"}, "B": {"type": "item", "code": "game:bandage-clean"}}, "output": {"type": "item", "code": "seventhnightzombies:mycobioticcure", "quantity": 1}}, {"ingredientPattern": "MB", "width": 2, "height": 1, "shapeless": true, "ingredients": {"M": {"type": "item", "code": "seventhnightzombies:mycobiotic"}, "B": {"type": "item", "code": "game:poultice-*-horsetail"}}, "output": {"type": "item", "code": "seventhnightzombies:mycobioticcure", "quantity": 1}}]
```

**`seventhnightzombies/recipes/grid/pitbonfire.json`**
```json
{"ingredientPattern": "RRR,_C_", "width": 3, "height": 2, "ingredients": {"R": {"type": "item", "code": "game:resin"}, "C": {"type": "item", "code": "game:cattailtops"}}, "output": {"type": "block", "code": "seventhnightzombies:pitbonfire", "quantity": 1}}
```

**`seventhnightzombies/recipes/grid/rotcoveredtunic.json`**
```json
{"ingredientPattern": "RRR,RGR,RRR", "width": 3, "height": 3, "ingredients": {"R": {"type": "item", "code": "game:rot", "quantity": 2}, "G": {"type": "item", "code": "game:clothes-upperbody-grass"}}, "output": {"type": "item", "code": "seventhnightzombies:rotcoveredtunic", "quantity": 1}}
```

**`seventhnightzombies/recipes/grid/sharpenedstakes.json`**
```json
{"ingredientPattern": "SKS,FRF", "width": 3, "height": 2, "ingredients": {"S": {"type": "item", "code": "game:stick"}, "K": {"type": "item", "isTool": true, "toolDurabilityCost": 5, "tags": ["tool-knife"]}, "F": {"type": "item", "code": "game:firewood"}, "R": {"type": "item", "code": "game:rope"}}, "output": {"type": "block", "code": "game:palisadestakes-west", "quantity": 1}}
```

**`seventhnightzombies/recipes/grid/stronghold.json`**
```json
{"ingredientPattern": "III,II_", "width": 3, "height": 2, "ingredients": {"I": {"type": "item", "code": "game:ingot-copper"}}, "output": {"type": "block", "code": "seventhnightzombies:stronghold", "quantity": 1}}
```

**`seventhnightzombies/recipes/grid/strongholdiron.json`**
```json
{"ingredientPattern": "III,II_", "width": 3, "height": 2, "ingredients": {"I": {"type": "item", "code": "game:ingot-iron"}}, "output": {"type": "block", "code": "seventhnightzombies:strongholdiron", "quantity": 1}}
```

**`seventhnightzombies/recipes/grid/strongholdwood.json`**
```json
{"ingredientPattern": "SRS,SAS,SRS", "width": 3, "height": 3, "ingredients": {"S": {"type": "item", "code": "game:stick"}, "R": {"type": "item", "code": "game:rope"}, "A": {"type": "item", "isTool": true, "toolDurabilityCost": 1, "tags": ["tool-axe"]}}, "output": {"type": "block", "code": "seventhnightzombies:strongholdwood", "quantity": 1}}
```

**`seventhnightzombies/recipes/grid/watchtowerbell.json`**
```json
{"ingredientPattern": "_C_,CSC,_S_", "width": 3, "height": 3, "ingredients": {"C": {"type": "item", "code": "game:ingot-copper"}, "S": {"type": "item", "code": "game:stick"}}, "output": {"type": "block", "code": "seventhnightzombies:watchtowerbell", "quantity": 1}}
```

## Appendix F — Lang (`assets/seventhnightzombies/lang/en.json`)

```json
{
 "item-creature-zombie": "Zombie",
 "entity-zombie": "Zombie",
 "death-eaten": "{0} was eaten.",
 "death-turned": "{0} was turned.",
 "entity-alphazombie": "Alpha Zombie",
 "item-creature-alphazombie": "Alpha Zombie",
 "item-rotconcentrate": "Rot Concentrate",
 "item-mycobiotic": "Mycobiotic",
 "item-mycobioticcure": "Mycobiotic Cure",
 "itemdesc-rotconcentrate": "Cook six Rot in each of the four cooking-pot ingredient slots (24 Rot in total) to brew one concentrate. Sneak + right-click the top of a solid floor to place a pile. Attracts zombies within 32 blocks; they eat one concentrate from the pile every two seconds until it is empty, and give up on a pile they cannot reach.",
 "itemdesc-mycobiotic": "One Rot Concentrate and one poisonous mushroom, cooked together in a pot, make three. Half a cure: each still needs a clean bandage or a horsetail poultice.",
 "itemdesc-mycobioticcure": "Craft from Mycobiotic plus a clean bandage or a horsetail poultice. Six doses cure the infection: take the first within two in-game days of infection, then one a day. A full course needs two pots of Mycobiotic (48 Rot).",
 "item-rotcoveredtunic": "Rot Covered Tunic",
 "itemdesc-rotcoveredtunic": "A grass shirt smeared with raw Rot: craft it from 16 Rot (two in each slot around a grass shirt). Zombies ignore you while the tunic is worn and has durability. Consumes 1 durability each second it is equipped (20 total). Slows walking speed by 30% while worn; taking it off restores normal speed. Causes 3 HP of sickness on first wear of each tunic.",
 "block-watchtowerbell": "Watch Tower Bell",
 "block-stronghold": "Copper Stronghold (50 reinforcement)",
 "block-pitbonfire": "Pit Bonfire Starter",
 "block-pitbonfirelit": "Burning Pit Bonfire",
 "blockdesc-pitbonfire": "Place over connected FULL 32-firewood ground piles. Right-click with four firewood, then ignite with a torch or firestarter. An uncovered lure for the undead.",
 "block-strongholdiron": "Iron Stronghold (300 reinforcement)",
 "block-pitbonfireloaded": "Pit Bonfire (Firewood Added)",
 "blockdesc-pitbonfireloaded": "Loaded with four firewood. Ignite with a torch or firestarter to burn the connected full firewood stacks below.",
 "block-strongholdwood": "Wooden Stronghold",
 "blockdesc-strongholdwood": "Reinforces newly placed eligible blocks in this zone to strength 5. Stronger strongholds take priority. Attracts migrating zombies.",
 "entity-grabber": "Grabber",
 "item-creature-grabber": "Spawn Grabber",
 "entity-hivezombie": "Hive Zombie",
 "item-creature-hivezombie": "Spawn Hive Zombie",
 "entity-screamer": "Screamer",
 "item-creature-screamer": "Spawn Screamer",
 "entity-bloater": "Bloater",
 "item-creature-bloater": "Spawn Bloater",
 "prefixandcreature-zombie": "a zombie",
 "prefixandcreature-alphazombie": "an Alpha zombie",
 "prefixandcreature-grabber": "a Grabber",
 "prefixandcreature-hivezombie": "a Hive Zombie",
 "prefixandcreature-screamer": "a Screamer",
 "prefixandcreature-bloater": "a Bloater",
 "entity-horde": "Zombie Horde",
 "item-creature-horde": "Spawn Zombie Horde",
 "prefixandcreature-horde": "a zombie horde",
 "entity-turnedplayer": "Turned Survivor",
 "entity-turnedplayer-named": "{0} (turned)",
 "item-creature-turnedplayer": "Spawn Turned Survivor",
 "prefixandcreature-turnedplayer": "a turned survivor",
 "entity-survivorzombie": "Survivor Zombie",
 "entity-survivorzombie-named": "Turned {0}",
 "prefixandcreature-survivorzombie": "a survivor zombie",
 "prefixandcreature-zombiebees": "a swarm of zombie bees",
 "item-creature-zombiebees": "Zombie Bees",
 "trait-infected": "Zombie infection",
 "traitdesc-infected-untreated": "untreated; start the Mycobiotic Cure within {0}.",
 "traitdesc-infected-toolate": "untreated; too late for the Mycobiotic Cure.",
 "traitdesc-infected-treated": "treatment {0}/{1} doses, next dose {2}.",
 "traitdesc-infected-dose-ready": "ready now",
 "traitdesc-infected-dose-in": "in {0}",
 "traitdesc-infected-fatal": "Fatal in {0}.",
 "traitdesc-infected-notfatal": "Not fatal.",
 "infected-acquired": "You have acquired the trait: Zombie infection. See Character > Traits.",
 "blockdesc-watchtowerbell": "Rings when the dead migrate nearby. Right-click to read how restless the dead are in this area.",
 "item-bitterpoultice": "Bitter Poultice",
 "itemdesc-bitterpoultice": "An emergency stabilizer for zombie infection: a horsetail poultice soaked with rot and charcoal or sulfur powder. Right-click while infected and before starting the Mycobiotic Cure to buy extra time (1.5 in-game days by default) for both the cure window and the fatal deadline. It hits hard: you will be heavily intoxicated. Up to 3 per infection, at least 24 in-game hours apart.",
 "handbook-staying-alive-title": "The Last Watch: Staying alive",
 "handbook-staying-alive-text": "<strong>The dead come out at night.</strong> They rise after sunset near living players, on open ground, in the dark. Light keeps them from rising: torches and lanterns make a safe circle.\n\n<strong>What gives you away</strong>\n• Walking in the open: about 32 blocks.\n• Sprinting is louder, sneaking much quieter.\n• Walls and earth between you and them muffle you. Glass, fences and doors do not.\n• Rain helps you. Temporal storms help them.\n\n<strong>To lose one that is chasing you,</strong> break its line of sight and sneak. Sneaking in plain view does not help.\n\n<strong>Day is your time.</strong> The dead go to ground soon after sunrise unless you are close by. They are not gone: they rise again where they lay down, on the next night you are there.\n\n<strong>Sleep</strong> is only possible while nothing dead is hunting you, and never during a horde.",
 "handbook-infection-title": "The Last Watch: Bitten",
 "handbook-infection-text": "<strong>Four bites within a minute infect you</strong> (two from an Alpha). Look at Character, then Traits, to see your time left.\n\n<strong>You have two days to start the cure and seven days to live.</strong>\n\n1. <strong>Rot Concentrate:</strong> six Rot in each of the four pot slots. The dead drop Rot.\n2. <strong>Mycobiotic:</strong> one concentrate and one poisonous mushroom in a pot. Makes three.\n3. <strong>Mycobiotic Cure:</strong> one Mycobiotic with a clean bandage or a horsetail poultice.\n\nTake one dose a day, six in all. Two pots of Mycobiotic cover a full course.\n\n<strong>Short on time?</strong> A Bitter Poultice buys a day and a half, up to three times, before you start the cure.\n\n<strong>If you die,</strong> your body gets up wearing your clothes, bags and hotbar. Put it down to get everything back. It stays near where you fell and wakes when you come close, day or night. It does not vanish.\n\nServers can change these numbers.",
 "handbook-defence-title": "The Last Watch: Holding a base",
 "handbook-defence-text": "<strong>Every seventh night a horde comes</strong> at five to six in the evening and lasts ten real minutes. Hordes ignore moonlight and dusk but still cannot rise in torchlight.\n\n<strong>Walls</strong> only buy time. Zombies that cannot reach you break what is between you and them. Reinforced blocks last far longer, and strongholds reinforce what you build near them: wood a little, copper ten times that, iron sixty times.\n\n<strong>Land claims</strong> keep zombies from breaking or opening anything inside, unless the server says otherwise.\n\n<strong>Sharpened stakes</strong> hold and hurt what walks into them. <strong>Rot Concentrate</strong> on the floor draws the dead away from you for a while.\n\n<strong>Hordes grow with you.</strong> The more seventh nights you have held, the more come. Dying in one takes a step back.\n\nServers can change these numbers.",
 "handbook-zones-title": "The Last Watch: Where the dead go",
 "handbook-zones-text": "<strong>The land is divided into squares</strong> of 96 by 96 blocks. The dead that nobody fights are kept there and rise again on a later night.\n\n<strong>Each sunset some of them walk,</strong> one square at a time, toward the living: players, strongholds, settlements, fires, forges, farm animals, noise and fresh deaths.\n\n<strong>A Watch Tower Bell</strong> rings when they arrive nearby. Right-click it to hear how restless the land is and from which side they come.\n\n<strong>A Pit Bonfire</strong> on stacks of firewood pulls them toward itself. Build it away from home.\n\n<strong>Hold your ground.</strong> Stand on your land at sunset with none of the dead left in it and nobody lost, and fewer will rise there that night. Keep it up for a few days and hardly any do. Leave, or die there, and it slips away.\n\n<strong>Unstable ground</strong> breeds worse things."
}
```

Legacy domain files:
- `seventhnight/entities/alphazombie.json`
- `seventhnight/entities/zombie.json`
- `seventhnight/itemtypes/creature.json`
- `seventhnight/lang/en.json`

Ground-storage patch:
```json
[{"op": "add", "path": "/entityBehaviors/-", "value": {"name": "LastWatchRotBait"}, "file": "game:blocktypes/groundstorage.json"}]
```

## Appendix G — `modinfo.json`

```json
{
  "type": "code",
  "modid": "seventhnightzombies",
  "name": "The Last Watch Zombies",
  "authors": [
    "Beani"
  ],
  "description": "Unified zombie survival with zone spawning, dormant populations, migration, settlements, infection, and seventh-night hordes.",
  "version": "2.11.0",
  "side": "Universal",
  "requiredOnClient": true,
  "requiredOnServer": true,
  "dependencies": {
    "game": "1.22.7",
    "survival": ""
  }
}
```
