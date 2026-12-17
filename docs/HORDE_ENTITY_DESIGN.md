# Horde entity: design proposal

Status: **proposal, not implemented.** Written 2026-12-17 on
`feature/2.2.2-zombie-model` from the owner's idea:

> one mob entity that contains 10 of the zombie models in it, it has 200
> health and as you damage the horde entity zombies die off one by one as you
> decrease its health.
>
> the zombies move together and shamble around as if they are a horde of
> zombies. we give the illusion of multiple mob entity but its actually only
> 1. saving on compute

The owner answered the open questions on 2026-12-17 (section 5). Nothing here
changes gameplay until it is built on its own branch with regression tests and
a CHANGELOG entry.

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
  original 2.0.9 zombie body: **10 copies** (`Body01` … `Body10`), each a full
  12-part body with its own element names (`Body03_UpperArmR`, …), set out in a
  loose clump about 3 blocks wide and 2.5 deep. Same texture atlas and
  per-type colours as the zombies (first version: all normal grey-green).
- **The illusion of ten zombies, the cost of one.** The bodies move together
  as one crowd, but each looks like its own zombie:
  - walk, idle and attack animations are copied per body with a different time
    offset and slightly different speed, so no two step in unison;
  - each body has a slow extra "drift" animation that sways it a little
    forward, back and sideways inside the clump, and turns its head, so the
    crowd seems to jostle and shamble rather than slide as a block;
  - a few bodies lean or limp (rest poses varied by the build script);
  - when the horde attacks, only the 2–3 bodies at the front swing.
  All of this is animation on the players' screens: the server still runs
  one creature, one AI and one path.
- **Removing fallen bodies** uses the engine's own hook (checked in 1.22.7
  `Entity.OnTesselation`, the `willDeleteElements` list that vanilla uses for
  `disableElements` and clothing): the horde's client code lists the fallen
  bodies' root elements, and when `lastwatch-horde-alive` changes it calls
  `MarkShapeModified()`, so the model is rebuilt without them. Bodies fall in
  a fixed order from the edges inward, so the crowd shrinks toward its centre.
- At each loss: a zombie death sound and a small particle puff where that body
  stood (client side, no server cost).
- Selection and collision box shrink in steps as members fall (10–7: 3.0 wide,
  6–4: 2.2, 3–1: 1.4), always 1.85 high.

### 3.3 Movement and targets
- Uses the zombie's target rules (players, eligible NPCs and traders,
  sneaking and funeral-mask stealth, rain and storm modifiers) through shared
  helpers, not a copy of `Zombie`.
- Speed `HordeEntitySpeedMultiplier` × zombie speed, default 0.8: a crowd is
  slower than one zombie.
- Path requests through the existing `WorkBudget` pathfinding budget, at most
  one every 3 s.
- Too wide for doors and 1-wide tunnels when large. It **breaks blocks** to get
  through (3.4); as it shrinks it fits through smaller gaps.

### 3.4 Attacking (owner: scales with bodies left; hits are bites)
- Melee reach 2.5 blocks (it's wide). One hit every 1.2 s.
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
  budget and `MaxActiveZombies`.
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
- `/lastwatch` and `/zombieperf` list active hordes and members alive.

### 3.8 New settings (with `/zombieconfig` short names)

| Setting | Default | Range | Short name |
|---|---|---|---|
| `HordeEntityEnabled` | true | bool | `hordeentity` |
| `HordeEntityHealth` | 200 | 20–1000 | `hordehealth` |
| `HordeEntityMembers` | 10 | 2–10 (bodies in the model) | `hordemembers` |
| `HordeEntityMaxActive` | 4 | 0–20 | `hordemaxactive` |
| `HordeEntityDamagePerMember` | 0.4 | 0–2 | advanced |
| `HordeEntitySpeedMultiplier` | 0.8 | 0.3–1.5 | advanced |
| `HordeEntitySpawnMinDistance` / `MaxDistance` | 48 / 80 | 24–160 | advanced |
| `HordeEntityDormantThreshold` | 15 | 10–1000 (at least the members) | `hordethreshold` |

`HordeEntityEnabled = false` keeps today's behaviour: stored zombies wake one by one.

## 4. Engineering notes

- **Save compatibility:** new entity code, new attributes, new settings only.
  No change to `LastWatchSave`, existing codes, SaveGame keys or JSON fields.
- **Class:** `EntityHorde : EntityAgent` with a small AI (target, budgeted
  path, stuck check, melee, block strikes) built on helpers shared with
  `Zombie`. A client-side override of `OnTesselation` hides fallen bodies.
- **Model size:** about 120 visible boxes and 10× the keyframes of one zombie.
  Fine for the renderer; the build script generates it so it stays in sync
  with the zombie body.
- **Performance:** one AI and one budgeted path per horde instead of ten.
- **Tests (`tests/Regression.csproj`):** members-alive maths at every health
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
