# Horde entity: design

Status: **implemented in 2.3.0** on `feature/2.3-horde-entity` (not merged,
not yet seen in game). Written 2026-12-17 from the owner's idea:

> one mob entity that contains 10 of the zombie models in it, it has 200
> health and as you damage the horde entity zombies die off one by one as you
> decrease its health.
>
> the zombies move together and shamble around as if they are a horde of
> zombies. we give the illusion of multiple mob entity but its actually only
> 1. saving on compute

The owner answered the open questions on 2026-12-17 (section 5). Section 4
records how it was built and where the build differs from the first proposal.

## 1. What exists today

- **A horde is an event, not a creature.** Every `HordeEveryDays` (7) nights at
  `HordeStartHour` (18:00, raven cue at 17:55) `SpawnHordeWave` spawns ordinary
  `Zombie` entities 20–48 blocks from each Survival player: at least
  `HordeInitialMinZombiesPerPlayer` (3) at once, then 1–5 per player every
  `HordeWaveIntervalSeconds` (180 s) for `HordeDurationSeconds` (600 s).
  Each counts toward `MaxActiveZombies` (250).
- **Stored (dormant) zombies are only numbers** per chunk in `ZombiePopulation`,
  saved in `LastWatchSave`; they migrate between 96×96 zones at sunset and wake
  as single entities near players.
- No entity stands for a group of zombies, in 2.0.9 or since.

## 2. The idea

A **horde** (`seventhnightzombies:horde`) is **one creature** made of **10
zombie bodies** packed into a shuffling crowd. It has **200 health**. Every
**20 damage** kills one body: that body collapses and disappears from the crowd,
and the horde gets weaker. When the last body falls, the horde is dead. It uses
**one** AI and **one** path for all ten, so it costs far less server time than
ten separate zombies.

## 3. Proposed behaviour

### 3.1 Health and members
- Max health `HordeEntityHealth` = 200; members = `HordeEntityMembers` = 10;
  health per member = 200 / 10 = 20 (one ordinary zombie's worth).
- **Members alive = ceil(health / 20).** At 200–181 health all 10 stand; at
  180 one has fallen; at 20 or less only one is left; at 0 the horde dies.
- One big hit can drop several members at once (e.g. 45 damage from full drops
  2). Overkill on the last member is ignored.
- No healing (zombies don't regenerate today).
- Server-owned. Clients read one synced attribute,
  `lastwatch-horde-alive` (int 0–10), to know how many bodies to draw.

### 3.2 Look
- One shape, `shapes/entity/horde.json`, made by the build script from the
  original 2.0.9 zombie body (`scripts/build-horde-model.py`): **10 copies**
  (`B01` … `B10`), each an invisible wrapper around a full 12-part body with
  its own element names (`B03_UpperArmR`, …), set out in a loose clump about
  2.5 blocks across, each turned up to ±18° and leaning slightly. Same texture atlas and
  per-type colours as the zombies (first version: all normal grey-green).
- **The illusion of ten zombies, the cost of one.** The bodies move together
  as one crowd, but each looks like its own zombie:
  - walk and idle are stretched to 100 frames and copied per body with a
    different time offset, so no two step in unison;
  - each body's wrapper sways a little forward, back and sideways and turns
    inside the clump, so the crowd seems to jostle and shamble rather than
    slide as a block;
  - each body stands at its own angle and lean;
  - when the horde attacks, only the front bodies (B01, B03, B04, B07) swing,
    each with a different one of the four attacks (2.11).
  All of this is animation on the players' screens: the server still runs
  one creature, one AI and one path.
- **Removing fallen bodies** uses the engine's own hook (checked in 1.22.7
  `Entity.OnTesselation`, the `willDeleteElements` list that vanilla uses for
  `disableElements` and clothing): the client behavior
  `lastwatchhordebodies` lists each fallen body's wrapper **and all 12 of its
  parts** (the engine logs a warning for every removed animated element it
  isn't told about), and when `lastwatch-horde-alive` changes it calls
  `MarkShapeModified()`, so the model is rebuilt without them. Bodies fall in
  a fixed order, B10 first and B01 (the centre) last.
- At each loss: a zombie grunt (pitch 0.7) and a small blood puff where that
  body stood.
- The selection box (what you click) shrinks as members fall: 2.8 wide at
  7–10, 2.0 at 4–6, 1.25 at 1–3; 2.4 high. The collision box stays 1.2 wide
  and 1.85 high, so it fits 2-wide gaps and sieges 1-wide doors.

### 3.3 Movement and targets
- It **is** a zombie in code (`HordeZombie : Zombie`), so it uses exactly the
  zombie's target rules (players, eligible NPCs and traders, sneaking and
  funeral-mask stealth, rain and storm modifiers), pursuit, roaming and stuck
  handling.
- Speed `HordeEntitySpeedMultiplier` × zombie speed, default 0.8: a crowd is
  slower than one zombie.
- Path requests go through the existing zombie pathfinding budget.
- 1.2 blocks wide, so 1-wide doors and tunnels stop it and it **breaks
  blocks** to get through (3.4); 2-wide gaps let it pass.

### 3.4 Attacking (owner: scales with bodies left; hits are bites)
- Melee reach 2.5 blocks (it's wide); attack timing is the zombie's.
- Damage per hit scales with members alive: `HordeEntityDamagePerMember`
  (0.4) × members, never below a normal zombie hit (2): 4 damage at 10
  members, 2 once 5 or fewer are left.
- **Infection:** each horde hit counts as one zombie bite toward infection
  (4 bites infect), the same as a normal zombie.
- **Sieges:** it strikes blocks in its way like a horde-night zombie
  (`HordeBlockBreakChance`, reinforcement wear, claims and
  `ProtectReinforcedBlocks` respected, padlocked doors stay shut).

### 3.5 When a member falls (owner: loot only from the last corpse)
- A fallen body drops **nothing**; it just collapses and disappears from the
  crowd.
- When the **last** member falls, the horde leaves one normal zombie corpse
  with the usual delayed loot (rot, bones, rusty gear, rare drops).
- Bloater and other special-zombie death effects never apply.

### 3.6 Where hordes appear (owner: from stored zombies)
- **From the stored population.** When the dormant wake pass would wake
  zombies in a zone next to a player, and that zone holds **15 or more** stored
  zombies (`HordeEntityDormantThreshold`), it wakes **10** of them
  (`HordeEntityMembers`) as **one horde entity** instead of 10 single
  zombies. The 10 are taken from the stored count first, so nothing is
  created or lost; any Alpha among them stays stored (Alphas wake alone).
- It uses the same wake rules as single zombies: night (or temporal storm)
  only, spawn distance from players, light level, claims, pause, the wake
  budget, the zone's daily wake limit (each member counts as one wake) and
  `MaxActiveZombies`. If it can't spawn, single zombies wake as before and
  nothing is taken from storage.
- At most one horde per zone at a time, and at most `HordeEntityMaxActive`
  (4) in the world.
- Horde nights are unchanged: they still spawn single zombies.
- **Admin:** `/zombiespawn horde` spawns one (not taken from storage) for
  testing.

### 3.7 Population accounting
- **Counts as its members alive toward `MaxActiveZombies`** (a full horde uses
  10 of the 250), so it can't bypass the cap. It isn't spawned if fewer than 10
  slots are free.
- Extra global cap `HordeEntityMaxActive` (default 4).
- **Settling:** with no Survival player within
  `ZombieKeepActiveRadiusBlocks` (64) for `ZombieIdleDespawnSeconds` (300), it
  expires and its **members alive** go back to the stored count of its chunk,
  exactly once (guarded by a marker attribute, like zombies today). So a
  horde that takes 10 from storage and loses 3 returns 7.
- Chunk unload saves the entity in its chunk like any creature; it is not
  counted as stored while saved, so reloads can't duplicate it.
- `/lastwatch` and the zombie map count a horde as its standing bodies;
  `/zombiehorde` and `/snambienttest` also show how many horde creatures are
  active.

### 3.8 New settings (with `/zombieconfig` short names)

| Setting | Default | Range | Short name |
|---|---|---|---|
| `HordeEntityEnabled` | true | bool | `hordeentity` |
| `HordeEntityHealth` | 200 | 20–1000 | `hordehealth` |
| `HordeEntityMembers` | 10 | 2–10 (bodies in the model) | `hordemembers` |
| `HordeEntityMaxActive` | 4 | 0–20 | `hordemaxactive` |
| `HordeEntityDamagePerMember` | 0.4 | 0–2 | advanced |
| `HordeEntitySpeedMultiplier` | 0.8 | 0.3–1.5 | advanced |
| `HordeEntityDormantThreshold` | 15 | 10–1000 (at least the members) | `hordethreshold` |

`HordeEntityEnabled = false` keeps today's behaviour: stored zombies wake one by one.

## 4. Engineering notes (as built)

- **Save compatibility:** new entity code `seventhnightzombies:horde`, new
  entity attributes (`lastwatch-horde-members`, `lastwatch-horde-alive`,
  `lastwatch-horde-maxhealth`, `lastwatch-horde-health-applied`) and new
  settings only. No change to `LastWatchSave`, existing codes, SaveGame keys
  or JSON fields.
- **Class:** `HordeZombie : Zombie` (`src/HordeEntity.cs`), registered as
  `SeventhNightHorde`. Reusing `Zombie` instead of a new AI was the lower-risk
  choice: it keeps targeting, paths, sieges, infection bites, idle expiry into
  storage and corpse loot identical. `Zombie` gained small virtual hooks
  (`ActiveWeight`, `StoredCount`, `MeleeDamage`, `MeleeReachSquared`,
  `StrikeChance`, `VariantSpeedMultiplier`) that the horde overrides.
- **Active cap:** the server's active ledger is weighted: each zombie counts
  1, a horde counts its standing bodies, and the weight drops as bodies fall.
- **Waking:** `ZombiePopulation.TryReactivateAtZone` tries `TryWakeHorde`
  first; storage is debited only after the horde has spawned.
- **Model size:** 130 elements, 130 animation joints (engine cap 230; a
  client whose `maxAnimatedElements` setting is lower than 131 will log an
  error and not draw the horde, but won't crash). Duplicate attachment points
  are stripped from bodies B02–B10. The build script regenerates the model
  from `zombie.json`, and CI checks it's up to date.
- **Performance:** one AI and one budgeted path per horde instead of ten.
- **Tests (`tests/HordeRegression.cs`, `tests/HordeModelRegression.cs`):** members-alive maths at every health
  band and for multi-member hits; no loot until the last member, then one
  corpse; damage scaling; infection bites; cap accounting (spawn refused with fewer than 10
  free slots); settling adds members alive to storage exactly once (repeat
  callbacks, unload/reload); horde shape loads in the engine `Shape` loader,
  every body animates in `ServerAnimator`, the face is on −X for every body,
  and removing 1–9 bodies leaves a valid animator; a zone with 14 stored zombies
  never forms a horde and one with 15 takes exactly 10; `HordeEntityEnabled=false`
  reproduces today's dormant wake; config defaults and ranges.
- **Needs in-game tuning:** clump width against trees and fences, swimming and
  fall damage, and whether the 15/10 numbers feel right.



## 5. Owner decisions (2026-12-17)

| Question | Decision |
|---|---|
| Where it appears | From stored zombies: a zone with 15+ stored zombies wakes 10 of them as one horde (plus `/zombiespawn horde`). Horde nights unchanged. |
| Damage | Scales with bodies left: 4 at 10, down to 2 at 5 or fewer |
| Loot | Only the last corpse |
| Sieges | Breaks blocks like horde-night zombies (claims protected) |
| Infection | Each hit counts as a zombie bite |
| Colours | Not asked yet; first version uses the normal grey-green on all 10 bodies |

Interpretation to confirm while building: the 15 is counted per 96×96 zone
(the unit the wake pass and `/lastwatch` use), not per chunk.
