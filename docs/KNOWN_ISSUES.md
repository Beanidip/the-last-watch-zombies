# Known Issues and Risks (v2.0.9 audit)

Status updated for 2.2.1 (branch `fix/2.2.1-release-blockers`); "Fixed" means fixed in
code with regression tests, **not** verified in a running game. Rows 17–27 come
from the December 2026 review (`docs/REVIEW_2026-12.md`).

Audit performed 2026-11 by static reading of the v2.0.9 source, a clean build,
the regression suite, and decompilation of the VS 1.22.7 reference assemblies
where engine behaviour mattered. **No in-game or dedicated-server session was
run during this audit.**

Confidence levels:

* **Confirmed (code)** — follows deterministically from the source / engine
  code; not yet reproduced in a running game.
* **Plausible** — likely from the code but depends on runtime engine behaviour
  that was not verified.
* **Design question** — works as written; may or may not be intended.

Severity: High (data loss / broken core loop), Medium (gameplay bug or notable
perf risk), Low (cosmetic, diagnostics, docs).

| # | Issue | Area | Confidence | Severity | GitHub | Status |
|---|---|---|---|---|---|---|
| 1 | Active horde does not survive a server restart | Horde | Confirmed (code + engine) | Medium | #11 | Fixed 2.7.0 (remaining time saved; resumes after restart) |
| 2 | `/zombieween` can silently lose a cure dose on partial inventory insert | Zombieween | Confirmed (code + engine) | Low | #8 | Fixed 2.7.0 |
| 3 | Infection can become uncurable: fatal clock keeps running during treatment; no config cross-check | Infection | Confirmed (code) | Medium | #6 | Fixed 2.0.10 (rule changed) |
| 4 | "Ghost" strongholds after non-player removal keep attracting and reinforcing | Settlements/siege | Confirmed (code) | Medium | #7 | Fixed 2.0.10 |
| 5 | Unreachable rot-bait pile pacifies zombies indefinitely | AI / bait | Confirmed (code) | Medium | #12 | Fixed 2.0.10 |
| 6 | Scheduled horde silently skipped when no Survival player is online at 17:55–18:00 | Horde | Confirmed (code) | Low–Medium (design?) | #13 | Mostly fixed 2.7.0: the horde now starts any time from 5 minutes before 18:00 until midnight when a Survival player is online |
| 7 | Migration conservation check can never fire | Population | Confirmed (code) | Low | #3 | Fixed 2.0.10 |
| 8 | Inert / dead configuration and code paths | Config | Confirmed (code) | Low | #10 | Fixed 2.0.10 (partly, see below) |
| 9 | Shipped `DEFAULT-*.json` and README out of date with source | Docs | Confirmed (tool) | Low | #10 | Fixed 2.0.10 |
| 10 | Per-ground-storage 2 s tick listener for bait detection | Performance | Confirmed (code) | Medium (large servers) | #5 | Fixed 2.0.10 |
| 11 | Sunset industry scan (~304k block reads per zone) on main thread | Performance | Confirmed (code) | Medium (many players) | #9 | Fixed 2.0.10 |
| 12 | Unbounded explored-zone ledger and `/zombieween` pool growth | Performance/persistence | Confirmed (code) | Medium (large worlds) | #8, #9 | Explored ledger packed 2.10; `/zombieween` pool growth open |
| 13 | Opening horde wave at 17:55 may be blocked by daylight | Horde | Plausible | Low–Medium | #4, #9 | Fixed 2.1 |
| 14 | Prey detection ignores walls; the sneak roll repeats every scan, so pursuit of a sneaking player flickers | AI | Design question | Low | roadmap M4 | Fixed 2.10 |
| 15 | Client funeral-mask durability uses client's local config | Equipment | Confirmed (code) | Low | #10 | Fixed 2.10.1 |
| 16 | Static Harmony instance shared by client and server sides | Compatibility | Plausible | Low | — | Open |
| 17 | Mod data since the last autosave lost on every clean shutdown (handlers removed before the engine's final save) | Persistence | Confirmed (engine) | High | review 2.1 | Fixed 2.2.1 |
| 18 | Unreadable config file stops the mod system; the engine then deletes zombie entities that fail to initialize | Persistence | Confirmed (engine) | High | review 2.2 | Fixed 2.2.1 |
| 19 | Sieges break whole gates/trunks through their multiblock part cells | Siege | Confirmed (engine) | High | review 2.4 | Fixed 2.2.1 |
| 20 | Rot Concentrate needed 24 Rot (pot treats Rot as liquid) | Content | Confirmed (engine) | High | review 2.5 | Fixed 2.2.1 |
| 21 | Broken lit bonfire dropped a permanent light item | Content | Confirmed (assets) | High | review 2.6 | Fixed 2.2.1 |
| 22 | Grabber/Screamer/Hive too tall for 2-high doorways | AI | Confirmed (assets) | High | review 2.7 | Fixed 2.2.1 (collision 1.85) |
| 23 | Horde zombies opened locked doors as the hunted player; siege wear dropped padlocks | Siege | Confirmed (engine) | High | review 2.8, 3.9 | Fixed 2.2.1 |
| 24 | `/zombieween` over the cap disabled natural dormancy | Population | Confirmed (code) | Medium | review 2.9 | Fixed 2.2.1 |
| 25 | 2.2 instability/rift leak nearly inert on vanilla surface stability | Variants | Confirmed (engine) | High | review 2.3 | Fixed 2.2.1 (recalibrated) |
| 26 | Volume settings bound to pitch; `smallhurt` not muted; deaths named "a wild animal" | Content | Confirmed (engine) | Medium | review 3.1, 3.3, 3.4 | Fixed 2.2.1 |
| 27 | Remaining review findings (sneak flicker, LOS through open doors, knockback key, hard-coded item IDs, bonfire unload, worldgen stakes, pathfinding bursts, …) | Various | See review | Medium–Low | `docs/REVIEW_2026-12.md` §3–5 | Partly fixed 2.10 (sneak flicker, open doors, knockback key, bonfire unload) and 2.10.1 (hard-coded item IDs, map overlay with the minimap on); rest open |

---

### 1. Active horde does not survive a server restart

`hordeUntilMs`, `nextHordeWaveMs` and the opening-wave retry state are in-memory
values based on `World.ElapsedMilliseconds`, which is a server `Stopwatch`
(`ServerMain.totalUnpausedTime`) that restarts at zero. On restart `Horde` is
false. `seventhnight-last-natural-horde-night` *is* persisted, so the scheduled
horde for that night is considered done and will not resume.
Files: `src/SeventhNightSystem.cs` (`Horde`, `BeginHorde`,
`TryStartScheduledHordeBeforeMigration`).
Fix direction: persist the remaining horde duration (and natural/manual flag) in
SaveGame data on `GameWorldSave`, restore on load.
**Fixed 2.7.0:** the remaining time and next-wave delay are saved under
`seventhnight-horde-remaining` at every world save and the horde resumes on
load (`RestoreHorde`). A crash loses only the time since the last autosave.

### 2. `/zombieween` can lose a cure on partial insert

`PlayerInventoryManager.TryGiveItemstack` (VintagestoryLib 1.22.7, decompiled)
returns `true` if *any* items moved; leftovers stay in the passed stack.
`/zombieween` only spawns the leftover on the ground when the call returns
`false` (`src/LastWatchZones.cs` ~line 188). A player who can accept exactly one
cure receives one; the second is discarded. Fix: after the call, always drop
`stack.StackSize > 0`. **Fixed 2.7.0** that way.

### 3. Infection can become uncurable

**Fixed in 2.0.10 (author-directed rule change):** players now have
`CureStartWindowDays` (2) in-game days after infection to take the first dose;
later first doses are refused and not consumed (the window is ignored when
`InfectionFatalEnabled=false`). While treated, the fatal deadline is
`max(infection + InfectionFatalDays, firstDose + CureDosesRequired × CureDoseIntervalDays)`,
so any course started in the window can be finished on schedule, for any
dose count. The first-dose day is stored in `seventhnight-first-cure-dose-day`
(estimated for older saves). Covered by `StabilityRegression.CureWindow` and
`VariantRegression.RunStability` (fixture). Not verified in game.


`Rules.IsFatalInfection` compares calendar days since infection with
`InfectionFatalDays` regardless of doses taken. With defaults (6 doses, ≥1 day
apart, fatal at 7 days) the last dose lands at `firstDose + 5 days`, so a player
who takes the first dose later than ~2.0 days after infection cannot finish.
`Config.Validate` clamps `CureDosesRequired` (1–10), `CureDoseIntervalDays`
(0.05–30) and `InfectionFatalDays` (1–365) independently, so e.g.
`CureDosesRequired=10` with defaults makes a cure impossible for everyone.
Death + respawn clears infection, so nothing gets permanently stuck, but the
player is guaranteed to die. `/zombieinfection` shows the fatal countdown, not
the latest viable start. Decide the intended rule (pause/extend the fatal clock
while under treatment? warn?) and add a validation cross-check.

### 4. Ghost strongholds

**Fixed in 2.0.10:** `LastWatchZones.ValidateBuildings` drops stronghold,
bell and bonfire records whose block is gone (loaded chunks only; unloaded
records are kept) and corrects a stronghold's tier from the actual block. It
runs before stronghold reinforcement on placement, on player breaks in
stronghold zones, before every migration roll and for `/lastwatch`. Zombie
sieges additionally call `ForgetBlock` immediately after `BreakBlock` (also
uncounting stone paths). Covered by `StabilityRegression.BuildingRecords`.
Not verified in game.


Stronghold blocks are plain `Block`s (no block entity), so zombies may break
them via `TryDamageWallBlock` → `BlockAccessor.BreakBlock(pos, null)` (unless
claimed). `LastWatchZones.Broken` is only reached for player breaks and returns
early when `player == null`, and stronghold records are never re-validated
(bells are, during migration; bonfires are validated via their BE). A destroyed
stronghold therefore keeps: +0.40 migration attraction, the permanent-settlement
flag path, and **auto-reinforcement of every new block placed in that zone** at
its tier strength. The same applies to explosions, WorldEdit, or other mods
removing the block. Fix: validate stronghold positions (when loaded) during
`Placed`/migration as is done for bells.

### 5. Unreachable rot bait pacifies zombies

**Fixed in 2.0.10:** `BaitPursuitState` — a zombie that neither gets ≥1 block
closer nor stands at the pile with a clear bite for 15 s gives up, ignores that
pile for 60 s and resumes normal targeting (other piles stay eligible).
Reachable-bait behaviour is unchanged. Covered by
`StabilityRegression.BaitGiveUp` (rule level). Not verified in game.


`Zombie.TickRotBait` runs before prey scanning and returns `true` while any
loaded concentrate pile is within 32 blocks, resetting the idle timer. If the
pile cannot be reached (sealed room, other side of a wall, different floor) the
zombie keeps re-routing every 2 s, never targets players, and never expires.
This works even during hordes. Fix direction: give up on a pile after N failed
routes / T seconds without progress and blacklist it for that zombie for a
while; optionally keep player targeting within melee range.

### 6. Scheduled horde skipped without an online player at sunset

`TryStartScheduledHordeBeforeMigration` requires a Survival player in dimension
0 between 17:55 and 18:00 (or at the migration roll). A player joining at 19:00
on the seventh night gets no horde, and the night is not marked as done (so it
also never runs later). Probably acceptable for multiplayer, surprising for
small servers. Design question.
**2.7.0:** the start window now runs from the lead time until midnight, so a
player joining at 19:00 still gets that night's horde, and a 0-minute lead or a
sleep over 17:55–18:00 no longer skips the night.

### 7. Migration conservation check is vacuous

**Fixed in 2.0.10:** `ApplyMigration` compares `CountStored()` (recomputed from
chunks) before and after, then `VerifyDormantCount()` logs and repairs any
counter drift without touching stored counts. Covered by
`StabilityRegression.DormantCounter`.


`ZombiePopulation.ApplyMigration` compares `DormantCount` before and after, but
`DormantCount` is the `dormantCount` field, which the method never changes —
it is not recomputed from `chunks`. The check cannot detect a real conservation
error. Fix: compare against `chunks.Values.Sum(c => c.Normal + c.Alpha)`.

### 8. Inert / dead configuration and code

**Fixed in 2.0.10:** the dead population methods, `AwaitDeparture`, and 34
inert config fields/markers with their never-called `Upgrade*` routines were
removed (old JSON values are ignored and dropped on the next config rewrite;
`AwaitDeparture` in old dormant snapshots is ignored). The bell message uses the
configured threshold; NaN fallbacks match the defaults. **Still open:** the
`DetectionRange` minimum of 32 is unchanged (deliberate pending a decision).


* Never-called population methods: `WakeNearby`, `ForceWakeCheck`,
  `WakeMigrantsInOccupiedZones`, `MoveDormant`, `NearPlayer`, `TryWake`,
  `CandidatesNear`. Hence `DormantWakeOnlyInSameZone=false`,
  `DormantWakeRadiusChunks`, `DormantMaxChunkAttemptsPerCheck`,
  `DormantDebugLogging` have **no effect** (the main config advertises the
  first as a real option).
* `DormantChunk.AwaitDeparture` is never set; all checks on it are no-ops.
* Inert migration keys (see `MIGRATION.md` §7), `HordeLeadMinutesBeforeMigration`,
  `ManualHordeZombieDetectionRadius`, `ZoneActivitySurface*`, `HitsToInfect`
  (superseded), `SneakLoseTargetChance` (`Rules.CanRetainSneakingTarget` unused).
* All `Upgrade*Defaults()` methods except `UpgradeLastSeenPursuit` are never
  called (intentional per a comment in `StartServerSide`). Two of them would
  conflict if ever re-enabled (`SiegeNavigationRefreshSeconds` 2→5 vs 5→2).
* `DetectionRange` is clamped to a minimum of 32, so it cannot be lowered.
* `Finite()` NaN fallbacks differ from declared defaults for
  `ZoneBaseDailyMigrationChance` (0.08 vs 0.02) and `ZoneStrongholdBonus`
  (0.20 vs 0.40).
* The 3-ring bell message hardcodes "30" although the threshold is configurable.

### 9. Stale shipped references

**Fixed in 2.0.10:** `scripts/refresh-config-files.sh` regenerates
`DEFAULT-*.json`, `CONFIG-REFERENCE.md` and `docs/CONFIGURATION.md` from source;
CI runs it with `--check` and fails on drift (currently 0).


`tools/ConfigDump` reports 58 differences between source defaults and the
shipped `DEFAULT-thelastwatchzombiesconfig*.json`: all ten variant settings are
missing, `ZombieLostTargetPursuitSeconds` is 10 (source 25), 21 retired keys are
still listed. The original `README.md` mixes 2.0.5-rc.1 instructions and package
names with 2.0.9 notes. `docs/CONFIGURATION.md` is generated from source and
supersedes both for defaults.

### 10. Bait listener on every ground-storage pile

**Fixed in 2.0.10:** the behaviour subscribes to the pile inventory's
`SlotModified` event (and refreshes on load) instead of a 2 s tick listener;
`RotBaitSystem` sweeps only its indexed bait piles every 10 s. Performance
impact not measured.


The patch adds `LastWatchRotBait` to **all** vanilla ground-storage blocks; each
loaded pile registers a 2 s tick listener that scans its inventory, whether or
not it holds concentrate. On bases with thousands of piles this is a constant
background cost. Fix direction: refresh on inventory-change events / on
placement of concentrate only.

### 11. Sunset industry scan

**Fixed in 2.0.10:** the scan enumerates the block entities of the zone's
loaded chunks (forge, anvil, charcoal pit are all block entities) within the
same surface band, instead of reading ~304k blocks. Behaviour change: finished
`charcoalpile` blocks (no block entity) no longer count; active charcoal pits
do. Covered by `StabilityRegression.IndustryScan`. Performance impact not measured.


`ScanIndustryInLoadedZone` reads every block from 8 below to 24 above the
surface across all 96×96 columns (≈304k `GetBlock` calls) per zone with a
player or stronghold, synchronously during the migration tick, stopping early
only when forge, charcoal and anvil are all found. 20 dispersed players ≈ 6M
reads in one tick. Fix direction: cache per zone, scan incrementally across
ticks, or track industry blocks on placement.

### 12. Growth on large worlds

`ExploredZones` grows by one entry per 3×3-chunk area ever loaded and is
re-serialized on every world save. Each `/zombieween` adds a dormant chunk per
recorded zone (5 counts each), repeatable. `/lastwatch` and the map snapshot
copy the entire dormant pool (`MigrationSnapshot`) per call; migration does one
RNG draw per dormant individual. Needs measurement (see `TESTING.md` stress
plan) before large public events.

### 13. Opening horde wave in daylight

**Fixed in 2.1:** `HordeSpawnIgnoreSunLight` (on) makes horde waves check only
block light, so twilight no longer blocks the 17:55 wave; torch-lit areas
remain protected. Covered by `EcologyRegression.HordeLight`. Not verified in game.

Scheduled hordes begin at 17:55. With `HordeSpawnIgnoreLightLevel=false` and
`SpawnMaxLightLevel=12`, outdoor `MaxTimeOfDayLight` at 17:55 may exceed 12 so
the opening wave falls short; the code has a 2-minute retry window for exactly
this case. Verify in-game how many opening zombies actually appear.

### 14. Detection model

`FindPrey` uses distance only (no line of sight), so zombies detect players
through walls and floors within 32 blocks (80 during hordes, +32 for Alphas).
Sneaking re-rolls on every prey scan, including for the zombie's current
target: a sneaking player more than 4 blocks away is dropped about 75% of the
time and then re-found, which restarts pathing and moans. (Earlier docs said an
acquired target was never lost by sneaking; that was wrong.)
Crouching with a usable funeral mask, or wearing the rot tunic, makes a player
completely untargetable.

### 15. Client mask durability

Fixed in 2.10.1. `StartClientSide` used to set funeral-mask max durability from
the client's own ModConfig (normally absent, so the defaults). The engine packs
the item types it sends to clients after `StartServerSide`, so they already carry
the server's values; the client-side override is gone.

### 16. Static Harmony instance

`CompatibilityHooks.harmony` is static; in single-player the client and server
mod instances share it. `Install` is guarded, but whichever side disposes first
unpatches for both. Low impact (both sides normally dispose together).

### 17. Turned players look like ordinary zombies (2.6) — fixed 2.7.0

Replaced by survivor zombies, which render the player's look and gear.
Original note:

A turned player's zombie carries their belongings but does not show them: it
uses the normal zombie body and texture with the player's name above it. Worn
clothing and held items are not drawn on it. Its belongings are released by
any removal except a chunk unload; if an admin deletes the chunk it stands in,
the items drop into that chunk as it is deleted.

### 2.7.0 review fixes (no earlier issue number)

- Death Alphas could spawn inside land claims or Safe-pinned zones; they now
  use the same claim and Safe-pin checks as other automatic spawns.
- A zone pin set to `spawns 0` reloaded as 1× after a restart (the zone save
  omits default values); fixed with matching `[DefaultValue]` attributes.
- Dormant survivor journal: only trusted when it belongs to the loaded save
  (per-save token), so a restored backup cannot delete or duplicate a dead
  player's belongings; an unreadable journal falls back to the save's copy.
