# Migration and Settlement Ecology

Source: `LastWatchZones.RunMigration` (`src/LastWatchZones.cs` ~line 820) and
`ZombiePopulation.ApplyMigration`. Only **dormant counts** migrate; live
entities never move between zones by this system.

## 1. Schedule

`LastWatchZones.Tick` runs every 5 s. When the calendar hour ≥
`ZoneMigrationHour` (18:00) and the current day number > `LastDailyRoll`:

1. `TryStartScheduledHordeBeforeMigration(atMigrationRoll: true)` — guarantees a
   due seventh-night horde starts first even after a `/time` jump.
2. The roll — exactly one per in-game day. Since 2.8 it is spread over
   several ticks: `BeginSunset` snapshots players, domesticated livestock and
   the zones to scan; `SunsetSliceTick` (every 200 ms) scans
   `MigrationScanZonesPerTick` (8) of those zones for fires and industry; when
   the scan is done, scoring, planning and applying the moves run in one tick
   as one all-or-nothing transaction, from the stored-zombie counts at that
   moment. A zone whose scan throws is logged and skipped. A shutdown
   mid-scan skips that day's roll (missed-roll rule below). Skipped days
   (sleeping, time jumps, server offline) are **not** replayed; on load,
   daily allowances are reset once if a roll was missed.
3. Bonfires still burning at sunset book their fuel for the next cycle.
4. Daily allowances reset (ambient/dormant counters, per-player stats,
   `PlayerDeaths`, used bonfire records).

`/zombiecycle` runs the same roll immediately (whole scan in one call) **without** the daily reset.

## 2. Attraction score per target zone

Candidate target zones = zones with a settlement, paths, deaths or strongholds
∪ zones with an online Survival player ∪ zones with industry ∪ zones with more
than `ZoneFarmAnimalThreshold` loaded farm animals.

| Source | Contribution (default) | Notes |
|---|---|---|
| Stone paths | `StonePaths × 0.002` (max 300 paths → 0.6) | block code contains `stonepath`/`stone-path` |
| Player deaths this cycle | `× 0.075` each | reset every sunset |
| Any stronghold in zone | `+0.40` (`ZoneStrongholdBonus`) | flat, any tier |
| Permanent settlement | `+0.30`, fading when abandoned (2.8) | ≥25 paths **and** a stronghold; see "Settlement fade" |
| Unmasked Survival players present at sunset | `+0.10` each, max `+0.30` per zone (2.8, `ZonePlayerPresenceMaxBonus`) | a player wearing a usable funeral mask (crouching not required) is not counted |
| Livestock | `+0.12` if > 10 loaded **domesticated** sheep/goat/pig/chicken/cow… | loaded entities only; since 2.8 only animals bred in captivity (`generation` > 0) or tamed (`ownedby`) count |
| Forge | `+0.08` | industry scan, see below |
| Active charcoal pit | `+0.10` | |
| Anvil | `+0.06` | |
| Each fire still burning (2.7) | `+0.05` (`ZoneFireActivityBonus`), max `+0.15` | campfire (fire pit), clay oven, bloomery, pit kiln, burning coal pile, modded heat sources; forges count as industry instead |

Industry and fires are found by a once-per-sunset scan (sliced over ticks since 2.8) of the **block entities** in
**loaded** chunks of zones that contain a Survival player or a stronghold, or
(2.7) recent player activity (noise; the 32 noisiest zones),
counting only those from 8 below to 24 above the heightmap surface (block code
contains `forge`, `charcoalpit`, `anvil`). Since 2.0.10 finished charcoal piles
(plain blocks) no longer count; an active charcoal pit does. Fires: only
`IHeatSource` block entities with heat ≥ 1; ground piles only while actually
burning (2.8 early exit, before the heightmap lookup).

### Settlement fade (2.8)

Each permanent settlement counts the sunsets in a row it had no stronghold
and no Survival player in the zone (`SettlementIdleDays`, saved, `LastWatchSave`
v11). Its `+0.30` stays full for `ZoneSettlementFadeStartDays` (3) idle
sunsets, then falls linearly to 0 over `ZoneSettlementFadeDays` (7). A
stronghold or a player at sunset resets the count and restores it in full.
`ZoneSettlementFadeDays = 0` never fades (2.7 behaviour). Only real sunsets
count; `/zombiecycle` does not age settlements.

Score → attraction **radius (zone rings)** via `AttractionTierRadius`:

| Score | Radius |
|---|---|
| < 0.20 | 2 |
| ≥ 0.20 | 4 |
| ≥ 0.40 | 6 |
| ≥ 0.65 | 8 |
| ≥ 0.90 | 10 |

### Zone noise (2.1)

Each zone also carries an event-driven `NoiseScore` (saved, `LastWatchSave` v9):
+0.002 per block a Survival player places, +0.003 per block a Survival player
breaks (2.8: Creative and spectator players make none), +0.01 per
animal a player kills (2.7, `ZoneHuntNoise`; 2.8: animals only, not drifters,
locusts, bowtorn, shivers or other mechanical creatures, wolves, hyenas, bees,
traders or villagers), +0.08 once per zone per roll when its bells ring 1 or 2
times (2.8: however many bells; the overrun ring adds none), capped at `ZoneMaxNoiseScore` (0.35). Zones with noise are scoring
candidates; the noise is added to the zone's attraction score at the daily roll
and then multiplied by `ZoneNoiseDecayMultiplier` (0.5; values below 0.01
become 0). Bells ring after the roll, so a ring counts toward the next sunset.
No world scans: only existing place/break/death events and bell announcements.

## 3. Pit bonfires (independent lure)

A lit bonfire books its fuel stack count for the upcoming roll at ignition
(so an extinguished fire still counts that day). For the zone of the fire:

| Fuel stacks | Effect |
|---|---|
| ≥ 3 | **No outbound migration** from that zone |
| ≥ 6 / 9 / 12 | Lures dormant zombies from 1 / 2 / 3 rings away |

Bonfire lure weight = `min(0.85, 0.02 + 0.70) / √distance`.

## 4. Per-zombie roll

For every origin zone that holds dormant counts (and isn't bonfire-protected),
a weight table is computed once:

* stay: `0.02 × 0.35 = 0.007`
* each of the 8 neighbours: `0.02 × 0.65 / 8 = 0.001625`
* each attraction target within its radius at ring distance `d`:
  `min(0.85, 0.02 + score) / √d`
* each bonfire lure in range: as above

`chanceToMove = min(0.85, max(0.02, strongest single influence))`.

Then for **each dormant individual** (Normal and Alpha separately): with
probability `chanceToMove`, pick a goal by weight; "stay" is a no-op; otherwise
move one zone step toward the goal (**two** steps if a horde is active at the
roll — which is the case on every scheduled horde night because the horde starts
at 17:55). The landing chunk is random within the destination zone; the height
band is preserved.

All moves are collected into one transaction and applied atomically
(`ApplyMigration` validates every source total before debiting anything; if
validation fails nothing moves and an error is logged).

### Worked examples (defaults)

* **One player alone, adjacent zone with dormant zombies.** Score 0.10 → radius 2.
  Influence at d=1: 0.12. Weights: stay 0.007 + neighbours 0.013 + target 0.12 →
  P(a given zombie moves toward the player today) ≈ 0.12 × 0.1216/0.14 ≈ **10%**.
* **Fortified settlement** (stronghold, 100 paths, 1 player, settlement flag):
  score 0.40+0.20+0.10+0.30 = 1.00 → radius 10. A zone 5 rings away:
  influence 0.85/√5 ≈ 0.38 → roughly a third of that zone's dormant zombies
  step one zone closer every night. Distant hordes take several nights to arrive.
* **Big bonfire** (12 stacks) 3 rings away: 0.72/√3 ≈ 0.42 per zombie per night,
  and the bonfire's own zone keeps everything it has.

### Alpha-led packs (2.1)

Planning is done per origin zone (`PlanZoneMigration`). Dormant Alphas roll
first; each Alpha that moves pulls up to `AlphaMigrationPackSize` (5) dormant
normals from the same zone (its own chunk first, keeping each source chunk's
height band) along the same step to the same landing chunk. The remaining
normals then roll independently. The pack only adds transfers to the same
atomic transaction, so validation and conservation are unchanged.

## 5. Watchtower bells

After a committed migration, for every zone with a bell (only loaded bells
ring; a loaded position that is no longer a bell is removed):

| Rings | Condition |
|---|---|
| 3 | bell zone holds > `ZoneBellOverrunThreshold` (30) dormant zombies |
| 2 | migrants arrived in the bell's zone |
| 1 | migrants arrived in an adjacent zone |

Players within `ZoneBellRangeZones` (1) zone rings hear the sound and get a
chat message. A global chat line announces the total moved if
`ZoneMigrationChatAnnouncement` is on. A 1- or 2-ring warning adds noise to the
bell's zone once per roll, however many bells ring there; the 3-ring overrun
warning adds none (2.8), so bells don't feed the horde they report.

**Inspection (2.1):** right-clicking a bell (2 s per-player cooldown) gives a
qualitative reading of the bell's zone (quiet, restless, gathering, overrun) and
the direction of the heaviest adjacent zone, read from the dormant pool — no
raw numbers.

## 6. How players influence migration

* **Draw zombies in:** build roads (paths), strongholds, settle permanently,
  keep livestock, run forges/anvils/charcoal pits, stay in the zone at sunset,
  die (temporarily).
* **Push them away / hide:** wear a usable funeral mask at sunset (removes your
  presence bonus), avoid industry in exposed zones.
* **Control them:** a ≥3-stack bonfire pins a zone's population in place;
  6/9/12 stacks pull zombies from 1/2/3 rings — usable as a decoy away from a
  base, or a trap.
* **Watch them:** bells report arrivals and overruns.
* Strongholds both attract (+0.40) and protect (auto-reinforce newly placed
  blocks in their zone at 5/50/300 strength for wood/copper/iron).

## 7. Removed settings (2.0.10)

v2.0.9 wrote 13 migration settings that no code read
(`ZoneSettlementThresholdChanges`, the eight `Zone*AttractionRadiusZones` keys,
`ZoneHighAttractionThreshold`, `ZoneRandomDirectionWeightMultiplier`,
`ZoneFuneralMaskPresenceReduction`, `ZoneStrongholdReinforcement`). They were
removed in 2.0.10; saved values are ignored. Masks still remove the whole
presence bonus, and stronghold tiers remain the fixed 5/50/300.

## 8. Building records

Stronghold, bell and bonfire records are validated against the world
(loaded chunks only) before every roll, on placement in stronghold zones and
for `/lastwatch`; blocks broken by zombies are forgotten immediately.
