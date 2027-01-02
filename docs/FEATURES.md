# Verified Feature Inventory — v2.2.1 (branch `fix/2.2.1-release-blockers`)

Status legend: **Implemented** = present in source and exercised by unit tests or
clearly wired end-to-end in code; **Implemented (untested in game)** = wired in
code, never observed in a running game by this audit; **Partial / inert** =
code or setting exists but has no effect. "Brief" refers to the onboarding
mission description; deviations from it are called out.

> **2.11.0** gives the zombies a new walk, four attacks and a new death.
> **2.10.1** fixes bugs found in a code review; no new features (`CHANGELOG.md`).
>
> **2.10.0** adds held ground, growing hordes, cover and sprint detection, day
> settling, sleep danger, world monster settings, handbook pages and server-size
> scaling. Rules and numbers: `CHANGELOG.md` and the sheets in `docs/design-sheets`.

## Zombie types

| Type | Entity code | HP | Speed × | Special | Status |
|---|---|---|---|---|---|
| Zombie | `seventhnightzombies:zombie` | 20 | 1.0 | infects after 4 hits / 60 s | Implemented |
| Alpha Zombie | `alphazombie` | 44 | 1.65 | 1.25× damage, +32 detection, 2 hits infect, followed by normals, spawns after player deaths, 1/10 funeral-mask drop | Implemented |
| Grabber | `grabber` | 24 | 1.15 | leap (physics impulse) at prey 2–7 blocks away, 8 s cooldown; green-tinted texture; same model and 1.85 height as the others (2.2.2) | Implemented (untested in game) |
| Hive Zombie | `hivezombie` | 28 | 0.9 | releases a hostile vanilla-bee swarm (20 s life, ≤3 per 16 blocks) every 30 s with clear line | Implemented (untested in game) |
| Screamer | `screamer` | 18 | 1.0 | one scream on first clear sight, 2 s wind-up (killing it cancels everything, 2.1) → summons 10 normals over up to 60 s (respect pause/claims/cap; no chains) | Implemented (untested in game) |
| Bloater | `bloater` | 40 | 0.7 | on real death: +32 rot, 4 poison damage + 0.5 HP/s for 10 s to Survival players within 4 blocks with clear line; never on expiry; strips 30 reinforcement within 3 blocks (owners kept, never breaks blocks, 2.1) | Implemented (untested in game) |

* **Look (2.3):** Grabber, Hive Zombie, Screamer and Bloater have their own
  2.0.9 bodies again (long body and arms, beehive head, long
  neck, wide torso); normal and Alpha share the 2.0.9 zombie body. All wear
  the new face and clothes texture painted by `scripts/build-zombie-model.py`
  (mapped onto the special bodies by `scripts/build-variant-models.py`), each
  in its own colour:
  normal grey-green, Grabber cool green, Hive straw yellow, Screamer mauve,
  Bloater sickly olive, Alpha near-black with red eyes. There is no runtime tint.
* **Movement (2.11, untested in game):** limping walk with a dragged left leg, four attacks
  picked at random without repeats, and a death that goes down on the knees first
  (`scripts/build-zombie-animations.py`). Survivor zombies keep the vanilla player's.
* Variant roll for every natural spawn (ambient, horde, dormant
  reactivation, `/snspawn`): Grabber 4%, Hive 2%, Screamer 1%, Bloater 3%,
  Alpha 1% (2.9.1, `AlphaSpawnChance`), otherwise normal. Alphas also come from
  player deaths, dormant Alpha counts and Threat/Epicenter pins. Screamer
  summons are always normal.
* All variants share the `SeventhNightZombie` class; variant = entity code.
* Legacy codes `seventhnight:zombie` / `seventhnight:alphazombie` still exist so
  pre-merge worlds load (note: legacy entity JSON has `canClimb: false`).

## Targeting and AI

| Behaviour | Status |
|---|---|
| Detect & pursue Survival players (32 blocks; 80 in hordes; Alphas +32); no line-of-sight requirement | Implemented |
| Rain: detection ×0.75 at precipitation ≥ 0.2; temporal storm: +16 detection | — | Implemented 2.2 (fixture + unit tested) |
| Temporal storms let dormant zombies wake at any hour (sunlight ignored; pause, claims, cap, budgets kept) | `TemporalStormWakesDormantAnytime=on` | Implemented 2.2 (fixture-tested) |
| Unstable ground: special-variant chances rise from ×1 at stability 1.0 to ×2.5 at 0.8 (vanilla's lowest surface value); sunset rift leak into zones below 0.9 (zone cap 10, natural cap, 20 per sunset) | — | Implemented 2.2, recalibrated 2.2.1 (2.2.0 was nearly inert) (fixture + unit tested) |
| Creative/Spectator players never targeted; whitelist cannot override | Implemented |
| Traders / humanoid NPCs targeted with a 120 s attention budget per zombie | Implemented |
| Vanilla animals ignored by default; mechanical/rust creatures never; whitelist/blacklist patterns | Implemented (unit-tested patterns) |
| Sneaking: 40% range, 25% acquisition chance per scan, always seen within 4 blocks | Implemented. The roll repeats every scan, including for the current target, so pursuit of a sneaking player flickers (KNOWN_ISSUES #14) |
| Last-known-position pursuit (25 s) then roam | Implemented |
| Follow nearest Alpha when idle | Implemented |
| Idle roam: walk 30 s / pause 10 s at 55% speed | Implemented |
| Direct steering in open terrain + budgeted async A* | Implemented |
| Shared per-second scan (160) and route (60) budgets | Implemented (unit-tested budget window) |
| Idle expiry after 300 s away from players → dormant | Implemented |

## Spawning

| Feature | Default | Status |
|---|---|---|
| Night-only ambient spawning (18:00–06:00) | on | Implemented |
| One roll per occupied zone per second (p = 0.30) | — | Implemented |
| 5 new ambient zombies per zone per sunset cycle (shared) | `zombiepopdailyaddlimit=5` | Implemented |
| Spawn 20–48 blocks from a player, inside their zone, on the surface, light ≤ 12, unclaimed, ≥12 from other players | — | Implemented |
| Global active cap | 250 | Implemented (O(1) ledger) |
| Per-zone placement backoff 15/30/60 s | — | Implemented (unit-tested) |
| Only Survival players in dimension 0 drive spawning | — | Implemented |
| Death-created Alpha placed 12–16 blocks away after respawn (dormant fallback) | on | Implemented |
| An infected death that raises no survivor zombie (survivor zombies off) always gets an Alpha, even with death Alphas off or outside the night schedule | — | Implemented 2.9.1 (unit-tested) |

## Persistent population & migration

See `POPULATION_SYSTEM.md` and `MIGRATION.md`. Dormant pool, zone index,
dormant-first reactivation (2.1; ambient-first optional), Alpha-led migration
packs (2.1), event-driven zone noise (2.1; hunting adds noise in 2.7), lit fires at
sunset attract (2.7), sunset migration with tiered attraction (2.8: sliced
over ticks, presence capped, abandoned settlements fade, only domesticated
livestock, bells add noise once and not when overrun), bonfire
pinning/lures, bells, trader seeding, explored-zone ledger: **Implemented**.
Radius-based wake mode: **inert**.

## Seventh-night hordes

| Feature | Default | Status |
|---|---|---|
| Scheduled every 7th night at 17:55 (5 min before sunset roll) | — | Implemented (calendar unit-tested) |
| 600 real seconds; opening wave 3–5 per player; waves every 180 s of 1–5 per player | — | Implemented |
| Opening-wave shortfall retries every 10 s for 120 s | — | Implemented |
| Horde waves check block light only (twilight never blocks them; torches do) | `HordeSpawnIgnoreSunLight=on` | Implemented 2.1 (unit-tested rule) |
| Horde waves ignore ambient quotas; obey active cap, light (unless overridden), claims (unless overridden) | — | Implemented |
| Raven caw + 3 moans per player; nearby zombies moan | — | Implemented |
| Hordes raise detection to 80, siege chance to 90%, reinforcement damage to 2, open doors | — | Implemented |
| Migrants may take two zone steps on horde nights | — | Implemented |
| `/zombiehordestart` manual horde | — | Implemented |
| Survives server restart | — | **No** (KNOWN_ISSUES #1) |

## Horde creature (2.3)

| Feature | Default | Status |
|---|---|---|
| One creature drawn as 10 zombie bodies, 200 health, a body falls every 20 damage | `HordeEntityHealth=200`, `HordeEntityMembers=10` | Implemented 2.3 (unit- and engine-model-tested; not seen in game) |
| Forms from 10 stored normals in a zone holding 15+ stored zombies, same wake rules as single zombies | `HordeEntityDormantThreshold=15` | Implemented 2.3 (unit-tested) |
| At most one per zone, 4 in the world; counts standing bodies toward the active cap | `HordeEntityMaxActive=4` | Implemented 2.3 |
| Damage 0.4 per standing body (min 2), reach 2.5, 0.8× speed, hits are bites, breaks blocks | — | Implemented 2.3 |
| Settles back into storage as its standing bodies; one corpse on death | — | Implemented 2.3 |
| `/zombiespawn horde` | — | Implemented 2.3 (spawned on a real 1.22.7 server) |

## Survivor zombies (2.7; replaced the 2.6 turned players)

| Mechanic | Default | Status |
|---|---|---|
| A dead Survival player's body rises as a survivor zombie next to where they died, named "Turned <name>" | on (`SurvivorZombieOnPlayerDeath`) | Implemented; seen working in single player (2.0.9-based build) |
| A death while infected (any cause) always rises | on (`SurvivorZombieOnInfectedDeath`) | Implemented (unit-tested) |
| Looks like the player: skin, hair, face, voice; wears their clothes, armour, backpacks; held items in its hands | — | Implemented; seen in single player |
| Carries hotbar and backpack contents; killing it drops everything once | — | Implemented (unit-tested) |
| Takes worn clothing (vanilla keeps it); off = cosmetic copies | on (`SurvivorZombieTakesClothing`) | Implemented (unit-tested) |
| Lies still, then rises | `SurvivorZombieRiseSeconds=15` | Implemented |
| Never deleted: unload keeps it in its chunk; idle/out-of-range goes dormant whole and wakes near players like other dormant zombies | — | Implemented (unit-tested); not yet seen on a dedicated server |
| Crash/restart safe: write-through journal + save mirror; stale chunk copies removed without drops | — | Implemented (unit-tested) |
| Keep-inventory worlds: cosmetic survivor, drops nothing | — | Implemented (unit-tested) |
| No death Alpha for that death; `/zombiepause` stops new survivors | — | Implemented (unit-tested) |
| `/zombieturned` lists survivors (walking and dormant); `/zombiesurvivortest` | — | Implemented |
| 2.6 `turnedplayer` zombies already in a world keep and drop their belongings | — | Kept for old saves (unit-tested) |

## Infection and Mycobiotic treatment

| Mechanic | Default | Status |
|---|---|---|
| Regular / Alpha hits to infect (within 60 s, damaging hits only; counted silently, one chat line on infection) | 4 / 2 | Implemented (unit-tested) |
| Poison 0.2 HP every 10 real s; 20 s once treatment starts | — | Implemented |
| First dose must be taken within 2 in-game days of infection (later first doses refused, not consumed; window ignored if fatality is off) | `CureStartWindowDays=2` | Implemented 2.0.10 (unit + fixture tested) |
| Bitter Poultice: up to 3 per untreated infection, 24 in-game hours apart (2.2.2; was once), +1.5 days each to the start window and fatal deadline, heavy vanilla intoxication | `StabilizerExtensionDays=1.5`, `StabilizerMaxUses=3`, `StabilizerMinIntervalHours=24` | Implemented 2.2 (fixture-tested) |
| Deadlines pause while offline (all infection timestamps shift on login) | `InfectionPauseWhileOffline=on` | Implemented 2.1 (fixture-tested) |
| Fatal after 7 in-game days untreated; while treated, deadline extends to first dose + 6 days so a timely course always finishes | on | Implemented 2.0.10 (unit + fixture tested) |
| 6 doses, ≥1 in-game day apart; early/invalid doses not consumed | — | Implemented (unit-tested spacing) |
| Each accepted dose heals 20 HP | — | Implemented |
| Psychedelic visuals 0.4 → 2.0 over the course | on | Implemented (visual only) |
| Death + respawn clears infection, tunic sickness, rot poison | — | Implemented |
| "Eaten" / "turned" / "has turned and walks with the dead" death announcements | — | Implemented |
| State persistence | watched/entity attributes on the player | Implemented |

Crafting chain: 24 rot (6 per pot slot) → **Rot Concentrate** (cooking pot); concentrate + a
poisonous mushroom (bitterbolete, deathcap, devilbolete, devilstooth, …) →
**Mycobiotic** (cooking); Mycobiotic + a clean bandage **or** a horsetail
poultice (reed or linen) (grid) → **Mycobiotic Cure**. Right-click the cure to
take a dose. Since 2.0.10 an infected player sees a **Zombie infection** line
in the character dialog's Traits tab (start-window or next-dose time and fatal
countdown, published by the server).

## Siege and block destruction

| Feature | Default | Status |
|---|---|---|
| Siege only after 5 s without ≥0.4 block progress while chasing | — | Implemented |
| Strike every 2.5 s with 65% (horde 90%) chance on the first collidable block on a horizontal ray toward the target, within 2.2 blocks, feet then head height | — | Implemented |
| Never: claimed blocks (`ProtectClaims`), blocks with block entities (chests, doors, machines), bedrock/mantle/admin/creative/portal codes, `Replaceable > 2000` | — | Implemented |
| Reinforced blocks lose 1 (horde 2) strength per strike via vanilla `ConsumeStrength` (owner, group and padlock kept, 2.2.1); final point removed without breaking | — | Implemented |
| Never: multiblock part cells (2-wide gates, trunks) | — | Implemented 2.2.1 |
| `ProtectReinforcedBlocks=true` makes reinforcement immune | off | Implemented |
| Horde door opening (unclaimed, toward a player target; never padlocked, barred, story-locked or not-hand-openable doors; heard by everyone, 2.2.1) | on | Implemented |

## Defensive structures and traps

| Structure | Recipe | Behaviour | Status |
|---|---|---|---|
| Wooden stronghold | 6 sticks + 2 rope + axe (tool) | +0.40 attraction; new blocks placed in its zone auto-reinforced at **5**. Records are dropped when the block is gone (zombie siege, explosion, other mods) | Implemented (record validation 2.0.10) |
| Copper stronghold | 5 copper ingots | auto-reinforce **50** | Implemented |
| Iron stronghold | 5 iron ingots | auto-reinforce **300**; strongest tier in the zone wins | Implemented |
| Stronghold-zone convenience | — | in a stronghold zone, a player with claim access may break their own reinforced blocks without removing reinforcement first | Implemented |
| Watchtower bell | 3 copper ingots + 2 sticks | Right-click: qualitative reading of nearby dormant zombies and their direction (2.1). 1/2/3 rings after migration (neighbour arrivals / local arrivals / >30 dormant here); shown on map | Implemented |
| Pit bonfire | 3 resin + 1 cattail tops | add 4 firewood (right-click), ignite over full 32-firewood ground piles connected beneath (≤128 piles, same zone); burns 9 in-game hours; ≥3 stacks pins zone population, 6/9/12 lure from 1/2/3 rings; yields 1–2 charcoal per pile and consumes the starter. Broken early, any bonfire drops the unlit starter (+ loaded firewood if not burning) (2.2.1) | Implemented |
| Sharpened stakes | 2 sticks + knife + 2 firewood + rope → vanilla `game:palisadestakes-west` | any zombie within 2 blocks is held 3–20 s and takes 5 damage; first trigger starts a 30 s countdown (persisted) after which the stake becomes a loose stick; reusable until then; re-catchable after release | Implemented (unit-tested rules). Brief's "zombie capture … destruction after activation … loose-stick drop" matches: the stake is *replaced by* a loose-stick block rather than dropping an item |
| Rot Concentrate bait | sneak + right-click a floor → vanilla ground pile | zombies within 32 blocks (same dimension) prioritise the pile, eat 1 per pile per 2 s, then resume; only loaded piles indexed (event-driven, 2.0.10). A zombie that makes no progress toward a pile for 15 s ignores it for 60 s | Implemented (give-up 2.0.10) |

## Stealth equipment

| Item | Behaviour | Status |
|---|---|---|
| Funeral masks 1–8 (vanilla) | Crouching while wearing a usable mask → **untargetable** (also drops current pursuit). Durability drains 1/s while crouched: mask 1 = 200, others 50. Wearing any usable mask (crouch not needed) removes your +0.10 migration presence. | Implemented |
| Rot Covered Tunic | 16 rot (8 slots × 2) + grass shirt. While worn and durable (20): **untargetable**, −30% walk speed (item stat). Drains 1 durability per real second worn. First wear of each tunic item: 3 HP sickness over 6 s. Uses the vanilla grass-shirt shape. | Implemented |
| Eye bandage / eyepatch | Mutes the wearer's pain vocalizations (Harmony hook) | Implemented |

## Corpses and loot

Real deaths leave a corpse for 30 real seconds (while loaded), then a red dust
puff and: 3 rot, 2 bones, 1 rusty gear (`game:gear-rusty`, replaced the small raw hide in 2.0.10); Alphas also 1/10 chance of one
random funeral mask; Bloaters +32 rot immediately on death. A loot-dropped flag
prevents duplicates across reloads. Expiry/removal never drops loot. Dormancy is
never a death. **Implemented.**

## Zombieween

`/zombieween`: +5 dormant normals per recorded zone (outside the cap, tracked separately since 2.2.1 so natural storage keeps working), 2 cures per
online player, no immediate spawns, repeatable, saved immediately.
**Implemented (untested in game)** — partial-insert cure loss (KNOWN_ISSUES #2)
and large-world growth (KNOWN_ISSUES #12).

## Admin & tooling

20 commands (`COMMANDS.md`), admin map overlay, profiler, persistent spawn
pause, config editor. **Implemented.**
