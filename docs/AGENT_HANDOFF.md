# Agent Handoff — persistent development context

> Read this first. `docs/DESIGN.md` is the complete self-contained design
> (every rule, number, save format and asset definition). Then `docs/ARCHITECTURE.md`, `docs/KNOWN_ISSUES.md`,
> `docs/DEVELOPMENT_ROADMAP.md`. Update the **State** and **Dev log** sections
> at the end of every working session and commit them.

## State (update every session)

| Field | Value |
|---|---|
| Project version | **2.11.0** (unreleased) on `claude/zombie-animations`, from 2.10.1 (ee30e9b). 2.10.1 (unreleased) on `claude/project-thread-vhbos4`, from 2.10.0 (0dc5905). 2.10.0: `feature/2.10-one-page-design`, from 2.9.1 (fc96cd6). 2.9.1: the survivor-zombie line (survivor zombies replace the 2.6 turned players, review fixes; it called itself 2.7.0, from `feature/2.6-turned-players`) merged with the migration line (`feature/2.7-activity-attraction` 2.7.0 fires/hunting → `fix/2.8-migration-audit` 2.8.0). `main` = 2.0.9 gameplay + docs/tooling |
| Game target | Vintage Story 1.22.7, .NET 10 |
| Repository | https://github.com/Beanidip/the-last-watch-zombies (visibility: **public** — owner confirmed public is fine) |
| Primary branch | `main` |
| Current development branch | `claude/zombie-animations` (2.11.0 animations; PR into `claude/project-thread-vhbos4`, whose PR #15 is still open). Before it: `claude/project-thread-vhbos4` (2.10.1 review fixes; PR into `feature/2.10-one-page-design`). Before it: `feature/2.10-one-page-design` (no PR, not merged; owner asked for a new branch). Before it: `claude/project-thread-u86g11` (PR #14, base `feature/2.6-turned-players`). Use `feature/<topic>` or `fix/<issue#>-<slug>` branches for code changes |
| Pristine baseline | commit `b1f4675` on branch **`baseline/v2.0.9`** (never move/rebase it). Tree is byte-identical to `TheLastWatchZombies_Source_v2.0.9_Stable.zip` (SHA-256 `8c43186eb50a11f65ef7620f56a744259054bef74c7e51f985b5facc5b6ad062`). Parent `11b5b30` is the owner's GitHub "Initial commit" (LICENSE only) |
| Tag `v2.0.9` | **Not on GitHub yet.** The cloud agent session's proxy blocks tag pushes. Owner: run the command below once |
| Last completed task | 2.11.0: new walk, four attacks, new death (owner: "a more realistic shamble, a few varied attack animations, and a good death animation"). Before that, 2.10.1: code review and fixes, no new features (owner: "spend an hour working on improving the code", "more time reviewing code and less time doing tests"). See the dev log. Before that, 2.10.0: one-page design sheets (`docs/design-sheets`) and the 13 gaps they exposed. Before that, 2.9.0 merge (owner: "Merge into survivors"): 2.7 fires/hunting and 2.8 migration audit fixes merged into the survivor-zombie branch, survivor zombies kept. Before that, the survivor line's 2.7.0: owner said the 2.6 turned player "doesn't work" and asked for the survivor zombie (built first on 2.0.9, owner tested it OK in single player) to replace it on top of 2.6.1, and that survivors must never be deleted on despawn, crash or restart: they may go dormant but must wake like other zombies. `TryTurn` now raises a `SurvivorZombie` (`src/SurvivorZombie.cs`, `src/SurvivorSpawning.cs`); idle/out-of-range despawn stores the whole survivor (`StoredSurvivor`, journal file + save key `lastwatch-dormant-survivors`), woken near players in the dormant wake window; generation numbers + tombstones remove stale chunk copies after a crash without drops. 2.6 TurnedZombie kept for old saves; `TurnedPlayers*` settings retired Migration line: 2.8: migration audit fixes (owner: "Make these fixes", via another session): bells add noise once per zone and none when overrun, only domesticated livestock, hunting noise for animals only, abandoned settlements fade, Creative players make no noise, ground piles only when burning, rift-leak sampling capped at 256 zones per sunset, the 18:00 scan sliced 8 zones per 200 ms tick, player presence capped at +0.30 per zone. Save v11 (`SettlementIdleDays`). Before that, 2.7: fires and hunting attract migration (owner request via another session: "more varieties of player action like a lit campfire"). Lit heat sources at sunset (+0.05 each, max +0.15), hunting noise (+0.01 per animal), scan also covers the 32 noisiest zones, `/lastwatch` shows noise and fires. Before that, 2.6.1: owner playtest found an infected death raised no turned zombie. Now ANY death while infected turns (2.6.0 turned only the infection's own blow), a PlayerDeath-event fallback (`TryTurn(fallback: true)`) catches a missed entity-death event, and every infected death is logged with the outcome. Verified on a real server that OnEntityDeath reaches the mod and `SpawnTurned` creates a `TurnedZombie`. 2.6: players who turn (`src/TurnedPlayers.cs`, entity `turnedplayer`, `/zombieturned`, save key `lastwatch-turned`): an infection death raises a named zombie carrying the player's belongings (taken in OnEntityDeath before vanilla's queued drop; no duplicates); killing it drops them. Before that: 2.5 zone pins and stakes, 2.4 crash guards |
| Build status | ✅ 2.11.0: Release build 0 warnings / 0 errors, real 1.22.7 server assemblies. ✅ 2.10.1: Release build 0 warnings / 0 errors against the real 1.22.7 server assemblies (cloud Linux). ✅ 2.10.0: 0 warnings / 0 errors against references compiled from the public 1.22.7 source. ✅ Release build 0 warnings / 0 errors (local Linux, 2.9.0) |
| Test status | ✅ 2.11.0: 3882/3882. ❌ Not run on a server or in a client. ✅ 2.10.1: 3059/3059 regression assertions with the real server assemblies and assets. ❌ Not run on a server or in a client. ✅ 2.10.0: 2978 assertions against source-built references; 1 not run (reads a vanilla wolf shape, needs game files). An earlier commit of the same branch passed 2977 in CI against the real server assemblies. ❌ Not run on a server or in a client. ✅ 2849/2849 regression assertions locally on 2.9.1 (Alpha fallback + Alpha chance). 2.9.0: 2841/2841 (merge); dedicated server: all types spawn, `/zombiecycle` and a real 18:00 roll ran, 0 exceptions. ❌ Not run in a game client. Survivor line: ✅ 2776/2776 regression assertions locally on 2.7.0 (rewritten `TurnedPlayerRegression.cs`: death flow, dormancy store/wake, restart, crash re-wake, stale-copy dedupe, tombstones, legacy turned zombies). ✅ Owner: survivor look and drops OK in single player (2.0.9-based build); the horde creature works in game. ❌ 2.7 dormancy/restart and 2.1–2.6 features not yet tested in a game client or dedicated server Migration line: ✅ 2776/2776 regression assertions locally on 2.8.0 (+MigrationAuditRegression, incl. a 300-zone sliced-scan timing; bell, rift-budget and livestock fixes mutation-checked). 2.7.0: 2729 (+FireScan in StabilityRegression). 2.6.1: 2711 (+TurnedPlayerRegression incl. bite-while-infected and PlayerDeath fallback, fallback mutation-checked; mutation-checked bag-content skip, pause exemption, unload keep, duplicate-death guard). ✅ Owner: the horde creature works in game. ❌ 2.1–2.2.1 features, restored special models, zone pins and turned players not yet tested in a game client |
| Open known issues | `docs/KNOWN_ISSUES.md`: #17–#26 fixed in 2.2.1; open: #1 smoke test, #2/#8 zombieween cure loss, #11 horde restart, #12-scale growth, #13 late-join horde, #27 remaining review findings (sneak flicker, attack LOS at open doors, knockback key, hard-coded item IDs, bonfire unload, worldgen stakes, …; pathfinding bursts fixed in 2.4) |
| Immediate next steps | Owner: look at the 2.11 animations in game (walk at roaming and chasing speed, each attack, the death, a horde). Then: Owner: review the 2.10.1 PR, then playtest what only the game can show: a world with a monster grace timer starts, zombies rise in deep snow, a siege from a stone path, `/zombiemap` with the minimap on. Then: Owner playtest of 2.10 (`docs/PLAYTEST_3_FAIR_PLAY.md`); run CI on the branch tip; decide `HordeSiegesClaims` and whether the active cap should follow players (measure on a real server first). Then: Owner playtest of the 2.8 migration fixes (`docs/PLAYTEST_1_NEW_CHANGES.md` §4G), fires and hunting (§4F), survivor zombies (`docs/TESTING.md` §4M), zone pins, the horde creature and the 2.2.2 body; remaining review items (#27); merge order `fix/2.0.10-stability` → `main` → 2.1 → … → 2.6 → 2.7 (**on hold** until the owner says so) |
| Issue backlog | #1 build smoke test · #2 population tests · #3 migration tests + vacuous check · #4 spawning verification · #5 AI perf · #6 infection/cure feasibility · #7 siege/ghost strongholds · #8 zombieween cure loss/growth · #9 stress tests · #10 docs/config review · #11 horde restart · #12 unreachable bait · #13 late-join horde (design) |

Create the tag (owner, from any clone):

```bash
git fetch origin baseline/v2.0.9 && git tag -a v2.0.9 -m "The Last Watch Zombies 2.0.9 stable — pristine source baseline" origin/baseline/v2.0.9 && git push origin v2.0.9
```

## Architecture in one screen

* Two cooperating ModSystems: **`SeventhNightSystem`** (config, 1 s tick,
  spawning, hordes, infection, death Alphas, active-zombie ledger, most
  commands) and **`LastWatchZones`** (zones, quotas, buildings, sunset
  migration, zombieween). They hard-require each other.
* **`ZombiePopulation`** = dormant pool of per-chunk `Normal`/`Alpha` counts,
  indexed by 3×3-chunk `WatchZone`. Entry: idle expiry (`Expire`/`OutOfRange`
  despawn), trader seed, admin seeds, death-Alpha fallback, zombieween.
  Exit: `TryReactivateAtZone` only (after a successful spawn).
* **`Zombie : EntityAgent`** — one class for six entity codes; server-side AI
  in `OnGameTick` with shared scan/route budgets (`WorkBudget`).
* Order of a zone's night: 5 NEW ambient zombies first, then dormant wakes in
  batches (3/zone, 8/global per 5 s).
* Persistence = SaveGame JSON blobs (keys in `ARCHITECTURE.md` §6) + entity
  attributes. Load errors shut the server down rather than overwrite saves.
* Config: two ModConfig JSONs, rewritten on every server start;
  `docs/CONFIGURATION.md` is generated from source.

## Ground rules for agents

1. **Never** modify, rebase or force-push `baseline/v2.0.9`, or delete history.
2. Gameplay changes go on a branch, with a regression test (extend the
   `Fixture` fake server in `tests/VariantRegression.cs`) and a CHANGELOG entry.
3. Preserve save compatibility: mod ID, entity/item/block codes, SaveGame keys,
   JSON field names. Bump the snapshot `Version` with a migration path if a
   format must change.
4. Never commit Vintage Story assemblies, compiled DLLs, dist ZIPs, worlds or
   secrets. Use `scripts/fetch-vs-server.sh` (git-ignored `vs-server/`).
5. Never publish a release or upload the compiled mod without the author's
   explicit authorization. Repository is public: assume everything pushed is public.
6. Never claim a test passed or an in-game behaviour was observed unless it was
   actually run. Record results in `docs/TESTING.md` §3.
7. Don't overwrite users' ModConfig values; config default changes need an
   explicit, versioned migration (see roadmap M3).
8. Keep `modinfo.json` version and csproj `<Version>` equal (CI enforces).
9. Keep this file's State table and the Dev log current; commit before stopping.

## Environment notes (cloud agent sessions)

* `gh` works through a proxy that allows **repository-scoped** API calls only:
  issues, labels, PR reads and workflow-run reads work; creating repositories,
  changing repo settings, creating refs/tags via API and **pushing tags** were
  refused (HTTP 403 / remote hang-up). Branch pushes work.
* `dotnet` is not preinstalled: `apt-get install -y dotnet-sdk-10.0` worked
  (dot.net install script host was blocked). `cdn.vintagestory.at` is reachable.
* Starting the dedicated server from an agent session was blocked by the
  session's permission policy in the first session; ask the owner before
  retrying or run it locally.
* `ilspycmd` (`dotnet tool install -g ilspycmd`, run with
  `DOTNET_ROLL_FORWARD=Major`) is handy for checking engine behaviour in
  `VintagestoryLib.dll`.

## Building without the game (public source only)

The game CDN may be blocked. The mod and its tests also build against references
compiled from `github.com/anegostudios` (`vsapi`, `vsessentialsmod`,
`vssurvivalmod` at their "Updated to Version 1.22.7" commits, `vscreativemod`,
`cairo`) plus NuGet libraries, with `FrameworkVersion=net10.0`. Three catches:
`JsonPatchLoader.cs` needs a Tavis.JsonPatch build that is not on NuGet (leave it
out, add an empty `ModJsonPatchLoader`); `VintagestoryLib` is closed, so the test
fixture needs small stand-ins for `ServerPlayer`, `ServerWorldPlayerData` and
`ServerPlayerData`; reference Lib.Harmony 2.2.2, an old version, so the mod binds to
whatever newer Harmony the game ships. Never commit any of it. Installing the
libraries needs the owner's yes.

## Quick commands

```bash
bash scripts/fetch-vs-server.sh 1.22.7 vs-server
dotnet build TheLastWatchZombies.csproj -c Release -m:1 -t:Rebuild -p:VintageStoryPath=$PWD/vs-server
dotnet run --project tests/Regression.csproj -c Release -p:VintageStoryPath=$PWD/vs-server
python3 scripts/validate-assets.py
dotnet run --project tools/ConfigDump -c Release -p:VintageStoryPath=$PWD/vs-server -- config-dump .
python3 scripts/gen-config-doc.py config-dump > docs/CONFIGURATION.md
```

## Dev log (newest first)

### 2027-01-02 — zombie animations (`claude/zombie-animations`, 2.11.0)
- New `scripts/build-zombie-animations.py`: edit poses there, never in the shape files.
  Then run `build-horde-model.py`. `build-variant-models.py` no longer touches animations.
- Engine facts: starting an animation that is still active does nothing, and one that
  ends with `EaseOut` stays active about 0.75 s after its last frame. Keep an animation's
  entity code equal to its shape code, the client mixes the two up. Keyframe offsets
  move a part along its own turned axes. Poses blend in a straight line between
  keyframes, so a fast fall needs a keyframe almost every frame.
- Feet match the ground at about 1.2 blocks/s. Roaming is 1.4, chasing 2.5 (computed
  from `MoveSpeed`), so chasing zombies slide. Matching that needs its own run animation.
- 3882/3882 tests. Not run on a server or in a game client.

### 2026-12-27 — code review and fixes (`claude/project-thread-vhbos4`, 2.10.1)
- Read the whole mod several times and checked it against the decompiled 1.22.7
  engine and the vanilla assets. The full list is in the CHANGELOG. The most
  serious: no start in worlds with a grace timer (`StartServerSide` runs before
  the calendar exists), belongings lost when a survivor was killed after the last
  world save and the server crashed, nothing rising in snow deeper than one
  layer, sieges digging up stone paths, idle routes that could never succeed.
- Engine facts worth keeping: `SaveGameLoaded` also fires before the calendar
  shows the real date; player inventories reach the disk only at the world save;
  the path search accepts only the exact standing block as its goal; every new
  `WalkTowards` resets its stuck detection; item types are packed for clients
  after `StartServerSide`; "map opened" is not sent while the minimap shows.
- Vanilla blocks lower than a full block (stone path, farmland, snow layers,
  slabs) broke several rules that assumed whole cells. Use `StandingRoom`,
  `GroundCover` and `Zombie.InTheWay` instead of "has a collision box".
- Left alone: stakes at vanilla trader outposts still act as traps; most player
  messages are English only; a defender who logs off dead before the horde ends
  keeps their held nights.
- `scripts/refresh-config-files.sh` needs an absolute path to `vs-server`.
- `Zombie.SiegeLanes`: a siege looks along the middle only; `HordeZombie` (1.2 wide)
  also looks just inside its shoulders, so it widens open doorways and tunnels.
- 3059/3059 tests. Not run on a server or in a game client.

### 2026-12-25 — one-page design pass (`feature/2.10-one-page-design`, 2.10.0)
- Owner sent a one-page-design guide: use it to understand and plan the gameplay
  with vanilla and how a server runs the mod, then iterate on a new branch. Later:
  about an hour, only the public API/source, the mod and the guide.
- Sheets: `docs/design-sheets/drafts` (2.9.1 as found, with gaps) and `sheets`
  (2.10 as built). Generated by `src/*.py` (Pillow + Liberation Sans).
- New files: `Senses.cs`, `VanillaPlay.cs`, `ServerScale.cs`, `HordeNights.cs`,
  `HeldGround.cs`, `ExploredLedger.cs`; tests in `OnePageRegression.cs`.
  `LastWatchZones` is now partial; `LastWatchSave` v12.
- A load test on a real dedicated server was started in CI and dropped when the
  owner limited the work to public source; no result from it is used. That is why
  `ActiveZombiesPerExtraPlayer` ships as 0.

### 2026-12-21 — Alpha fallback and Alpha spawn chance (`claude/project-thread-u86g11`, 2.9.1)
- Owner asked: with survivor zombies off, an infected death spawns an Alpha;
  Alphas join the special pool. `DeathAlphaRules` (end of
  SeventhNightSystem.cs): infected + no survivor + not paused → Alpha queued for
  respawn, ignoring `SpawnAlphaOnPlayerDeath` and the night schedule
  (`pendingDeathAlphas` tuple gained `Infected`). `AlphaSpawnChance` (0.01,
  `alphachance`) is the fifth entry of `ZombieVariantRules.ScaledChances`
  (rolled after the bloater, scaled and normalized with the others).
- 2849/2849 tests; config artifacts regenerated. Not run in game.

### 2026-12-21 — 2.9.0: migration line merged into survivors (`claude/project-thread-u86g11`)
- Owner chose "Merge into survivors" when asked where 2.8 should go.
- Merged `fix/2.8-migration-audit` (2.7.0 fires/hunting + 2.8.0) into the
  survivor branch. Only code conflict: `LastWatchSave` header (kept Version 11
  and the survivor line's `[DefaultValue(-1L)] LastDailyRoll`). Survivor
  zombies kept; the migration line never touched turned-player code. Version
  2.9.0; CHANGELOG keeps both 2.7.0 sections, labelled by line.
- Checks: build 0 warnings, 2841/2841 tests, assets/config/appendix/model/JSON
  checks pass, dedicated-server smoke tests (spawn all types + `/zombiecycle`;
  clock jump to a real 18:00 sliced roll) 0 exceptions. Not run in a game client.

### 2026-12-20 — survivor zombies replace turned players (`claude/project-thread-u86g11`, 2.7.0)
- Merged `feature/2.6-turned-players` into the survivor branch (PR #14 rebased
  onto 2.6 by merge; conflicts taken from 2.6, survivor parts re-applied).
- `TryTurn` (still on `OnEntityDeath`, still with the PlayerDeath fallback and
  `InfectionBlow`) now calls `TryRaiseSurvivor`: every Survival death by default,
  always when infected. No survivor → vanilla drop. `TakeBelongings`,
  `SpawnTurned`, `TurnedPlayerRules.Turns/TakeAll/...` removed; `TurnedZombie`
  kept so 2.6 worlds keep and drop their items.
- Zombie hooks: `IdleExpires` (separate from `CanBeStored`), `AiSuspended(dt)`
  (survivor lies still while rising), `PlayMoan` protected.
- Dormancy: `SurvivorRules.OnDespawn` → Keep (unload/disconnect/death) / Store
  (expire, out of range) / Drop (other removals). `StoreSurvivor` captures look
  and stacks by item code into `storedSurvivors`, written at once to
  `ModData/<world id>/lastwatch-dormant-survivors.json` (temp file + move) and
  mirrored in the save on world save. `TickStoredSurvivors` wakes records near
  Survival players (96 blocks, same dimension) when `DormantWakeWindowOpen()`
  and the active cap allows. A woken record stays `Awake` until the next world
  save, then becomes a tombstone (60 in-game days). Entity `Generation`
  (server Attributes) vs record generation: `IsStaleCopy` removes outdated
  chunk copies (crash) without drops; killing a once-dormant survivor leaves a
  tombstone. A corrupt survivor save throws in `LoadPopulation` like the pool.
- Fixture: `Survivor(withGear)` builds the real inventory behaviour; the fake
  Api exposes `ClassRegistry`; spawned survivors enter `LoadedEntities`.
- Whole-mod code review (owner asked), fixed with tests
  (`tests/ReviewFixRegression.cs`): horde resumes after restart (KNOWN_ISSUES
  #1), horde start window lead..midnight (#6), /zombieween partial give (#2),
  death Alpha claim/Safe-pin checks, zone pin `spawns 0` lost on reload
  (`[DefaultValue]` vs IgnoreAndPopulate; mutation-checked), survivor journal
  per-save token (backup restore safety). Remaining review items: #27.
- Not run in game or on a dedicated server (server start from an agent was
  blocked once before; not retried).

### 2026-12-21 — migration audit fixes (`fix/2.8-migration-audit`, 2.8.0)
- Owner approved the audit plan ("Make these fixes") via another session.
- `src/LastWatchZones.cs`: `BellNoise` (once per zone per roll, none for 3
  rings); `IsDomesticated` (`generation` > 0 or `ownedby`) gates livestock;
  `IsHunt` excludes mechanical/rust creatures plus wolf, hyena, bee, trader,
  villager, humanoid; `MakesNoise` (Survival only) gates block noise;
  `SettlementFade` + `UpdateSettlementActivity` with `SettlementIdleDays`
  (save v11); `PlayerPresenceAttraction` cap overload; ground piles only when
  `IsBurning`, burning checks before the heightmap lookup; rift leak samples at
  most `RiftLeakSamplesPerSunset` (256) new zones per sunset.
- The 18:00 roll is split: `BeginSunset` (snapshot) → `SunsetSliceTick` every
  200 ms runs `ScanSunset` on `MigrationScanZonesPerTick` (8) zones → when done,
  `RunMigration(SunsetSnapshot)` scores, plans and applies atomically in one
  tick. `/zombiecycle` and tests use the one-call path. `Tick` waits while a
  scan is pending; a shutdown mid-scan skips that day's roll.
- New settings (advanced): `ZonePlayerPresenceMaxBonus` 0.30
  (`/zombieconfig presencecap`), `ZoneSettlementFadeStartDays` 3,
  `ZoneSettlementFadeDays` 7, `MigrationScanZonesPerTick` 8.
- Tests: `tests/MigrationAuditRegression.cs` (+46). 300-zone scan in the test
  harness: 34 ms in one call vs ≤ about 1 ms per 8-zone slice over 38 ticks
  (harness timings with proxy fakes, not a live server). Save-version tests now
  expect v11 and refuse v12.
- Not seen in a game client.

### 2026-12-21 — fires and hunting attract zombies (`feature/2.7-activity-attraction`, 2.7.0)

- Request (relayed from another of the owner's sessions): "more varieties of
  player action like a lit campfire attract zombie migration".
- Engine check (decompiled 1.22.7): fire pit, clay oven, bloomery, pit kiln,
  coal pile, forge and burning ground storage implement `IHeatSource`
  (VSSurvivalMod). Fire pit heat is 10 lit, 0.25 smouldering, 0 out; forge and
  bloomery 7 when burning; pit kiln 10 when lit; oven scales with temperature.
- `LastWatchZones.ScanActivityInLoadedZone` returns (industry flags, fires);
  a fire = `IHeatSource` block entity, not industry, heat ≥ 1, in the surface
  band; a throwing heat source is skipped. Stops at all industry + the fire
  cap. `ScanIndustryInLoadedZone` kept as a wrapper. Scan set adds the 32
  noisiest zones. Score adds `FireAttraction(fires)` = min(max, fires × bonus).
- Hunting: `OnEntityDeath` → `Hunted` adds `ZoneHuntNoise` when a player kills
  an `EntityAgent` that is not a player or zombie.
- Settings: `ZoneFireActivityBonus` 0.05 (main, `firebonus`),
  `ZoneFireActivityMaxBonus` 0.15 (advanced), `ZoneHuntNoise` 0.01 (advanced,
  `huntnoise`). No save change. `/lastwatch` shows noise and fires burning now.
- Tests 2711 → 2729. Not seen in game.

### 2026-12-20 — turned players fix (`feature/2.6-turned-players`, 2.6.1)

- Owner: "did a playtest and when I died nothing happened no zombie spawned".
- Checked on a real 1.22.7 server with temporary debug code (removed): the
  engine's OnEntityDeath event reaches the mod's handler, and `SpawnTurned`
  creates a `TurnedZombie` carrying items. Decompiled engine: damage → `Die`
  → `TriggerEntityDeath` is synchronous; `PlayerDeath` fires later from
  ServerSystemEntitySimulation. A dying player cannot be simulated here (no
  client), so the exact in-game death is unconfirmed.
- Likeliest cause: the playtest step makes a zombie bite you with
  `normalhits 1`, and the zombie then kills you; 2.6.0 treated any death
  other than the infection's own blow as a normal death.
- Change: `TurnedPlayerRules.Turns(enabled, survival, infected, infectionBlow)`
  = enabled && survival && (infected || infectionBlow). `OnPlayerEntityDeath`
  → `TryTurn(player, source, fallback: false)`; `OnDeath` (PlayerDeath) calls
  `TryTurn(fallback: true)` under SafeCall when no turn was recorded. Logs:
  "X turned at ... (death: Source Type)" or "X died infected but did not turn
  (reason)"; a fallback turn logs a warning.
- Tests 2705 → 2711 (rule table, uninfected fallback ignored, bite while
  infected turns, fallback turns once and suppresses the death Alpha).
  Version 2.6.1; CHANGELOG, UPDATE-NOTES, DESIGN §4.12a, FEATURES, playtest §4E
  and config descriptions updated.

### 2026-12-20 — players who turn (`feature/2.6-turned-players`, 2.6.0)
- Owner request: "A player who dies of infection rises as a zombie with their
  name, gear and inventory... Friends have to hunt it down to get the gear back."
- Engine research (1.22.7 decompiled): `Entity.Die` sets Alive=false, fires
  `TriggerEntityDeath`, then runs behaviours; `EntityBehaviorPlayerInventory`
  only *enqueues* `InventoryManager.OnDeath()` (drops), skipped when the server
  attribute `keepContents` is set (death punishment "keep"). Backpack drops are
  the bag stacks only (contents inside). Worn gear (`InventoryGear`) is kept by
  vanilla. Lethal damage calls `Die` synchronously inside `ReceiveDamage`.
  `ServerChunk` unload despawns with `Unload`; chunk deletion uses `Death`
  through `DespawnEntity`; `/entity remove` uses `Die(Removed)`.
- Built: `TurnedZombie` (never stored/expired/paused away; belongings in
  server-only Attributes; drop once on any non-Unload despawn), capture in
  `OnPlayerEntityDeath` (registered on `OnEntityDeath` via SafeCall), infection
  damage wrapped in `InfectionBlow`, no death Alpha for turned deaths, respawn
  message, `/zombieturned` list, settings `turnedplayers`/`turnedgear`.
- Decisions made without asking (reported to owner): worn gear taken by
  default; keep-inventory worlds keep items but the zombie still rises; 30 HP;
  normal zombie look with a nametag (gear not drawn); other deaths while
  infected do not turn.
- Checks: build 0 warnings, 2705 assertions, validate-assets, config/appendix
  drift clean; four mutations caught.

### 2026-12-19 — stakes face the player (`feature/2.5-zone-pins`)
- Owner: stakes only faced one way. Vanilla `palisadestakes` has `side` variants but no orientation behaviour; added `patches/palisadestakes-orientable.json` (HorizontalOrientable, dropBlockFace west) plus an asset check. Real-server load: "16 patches ... successfully applied 16 ... no errors". Not tried in a game client.

### 2026-12-17 — 2.5 zone pins and Rot Concentrate (`feature/2.5-zone-pins`)
- Owner answers: "rot 24", pins 1C / 2A / 3A / 4A.
- Pins: `ZonePinRecord`/`ZonePinEffect`/`ZonePins` (pure rules), `LastWatchZones` pin list + `PinEffect`, `AmbientLimit`, Safe gate in `CanReactivateDormant`, `PlanZoneMigration(..., blocked)` with `ZonePins.ClipMigration`, `RunEpicenterFeed` (finishDay only), rift-leak skip, `/zombiepin` (`PinCommand` is pure for tests), `/lastwatch` pin line; `SeventhNightSystem` scales the wake batch, keeps horde waves out of Safe zones, and promotes/boosts rolled spawns in `Spawn`. Map snapshot is now `{Zones, Pins}` (client and server must match versions, as before).
- Save v10; v1–9 load with no pins; bad pin records fail closed.
- Rot Concentrate recipe `portionSizeLitres` back to 6; validator and docs follow.

### 2026-12-17 — 2.4 performance and crash-proofing (`feature/2.4-performance`)
- Owner asked to focus on "make sure this mod isnt going to crash the server and to optimize performance".
- Findings (1.22.7 decompiled): `GameTickListener` rethrows without an error handler; `RegisterCallback` and `ServerEventManager` triggers have no try/catch; entity ticks are caught but logged in full every tick; `PathfindingAsync` runs up to 1000 queued searches on the main thread every 20 ms when >1 are queued; the old `WorkBudget` gave the whole second's budget out in one tick.
- Changes: `SafeCall` guard on every registration (source-scan test enforces it); Zombie AI tick guarded; token-bucket budgets; queue-aware `RequestRoute`; new advanced setting `AiMaxQueuedPathSearches` (1, clamp 1–200). No save or gameplay changes.
- Not done: per-zombie search depths unchanged (800–1500); no stress test with hundreds of zombies yet.

### 2026-12-17 — 2.3 special bodies + horde spawn item (Claude Code, cloud)
- Owner: the horde works in game; asked for a creative-menu spawn item for
  it, and for the special zombies' original unique models back with the new
  zombie texture mapped on, keeping each type's hue.
- `creature.json` gained the `horde` state; a horde spawned without
  `SpawnHorde` (spawn item, `/entity spawnat`) now takes members and health
  from the settings in `Initialize`.
- `scripts/build-variant-models.py` (`--from-baseline` restores the 2.0.9
  shapes from `b1f4675`, `--check` in CI): copies zombie.json's faces onto
  every shared part of grabber/hivezombie/screamer/bloater, keeps parts the
  original left invisible hidden (the Hive head under the skep), keeps the
  skep textures with their 16×16 sizes, and lifts the Bloater's final die
  pose (it sank 0.34 blocks in 2.0.9). Alpha's 2.0.9 shape was identical to
  the zombie's, so it stays on zombie.json.
- `tests/VariantModelRegression.cs`; 2606 tests pass.

### 2026-12-17 — 2.3 horde creature (Claude Code, cloud)
- Owner asked whether a "10 zombies in one mob" entity existed (it never
  did), then designed one: one creature, 10 bodies, 200 health, bodies die
  off as health drops, moving as a shambling crowd for the compute of one.
  Owner answers: forms when a zone has 15+ stored (takes 10), damage scales
  with bodies left, loot only from the last corpse, breaks blocks and bites
  like zombies. Owner later said no to mixing special types into the crowd.
- Built on `feature/2.3-horde-entity`: `HordeZombie : Zombie` with virtual
  hooks on `Zombie`; weighted active ledger (`activeZombieWeights`);
  `TryWakeHorde` before single wakes (storage debited after spawn);
  `/zombiespawn horde`; settings `HordeEntity*` (5 main + 2 advanced, short
  names `hordeentity`, `hordemembers`, `hordehealth`, `hordethreshold`,
  `hordemaxactive`); `/lastwatch`, the map and `/zombiehorde` count standing
  bodies.
- Model: `scripts/build-horde-model.py` copies the zombie body 10 times
  (B01..B10, parts `Bnn_<part>`), offsets walk/idle per body, adds wrapper
  sway; CI runs `--check`. Engine facts checked in 1.22.7: removed elements
  must all be listed in `willDeleteElements` or each logs a warning (so the
  hidden list has wrapper + 12 parts); duplicate attachment point codes warn
  (stripped from B02–B10); 130 joints vs cap 230.
- Checks: build 0 warnings; 2503 tests pass (incl. a mutation check on the
  hidden list); validate-assets, config refresh, design appendices and
  horde-model checks clean; real 1.22.7 server spawned 2 hordes, 0 errors.
  Not seen in a game client.

### 2026-12-16 — 2.2.2 zombie model + siege sound (Claude Code, cloud)

- Branch `feature/2.2.2-zombie-model` from `fix/2.2.1-release-blockers`;
  version 2.2.2. Owner asked to replace every zombie with the model in
  `traderzombie_bundle.zip` (not called "trader"), recolour the specials
  slightly, make the Alpha very dark, keep the face pointing where it walks,
  and add the block break sound to siege damage.
- WRONG, corrected below: "entities face +X". Vanilla creatures face −X. Engine facts checked in decompiled 1.22.7: (renderer adds
  90° to yaw); anim v0 keyframes are added to the rest rotation and offsets are
  applied inside the rotated frame; the head controller only exists for
  players, so no Neck element is needed; shapes whose path contains "trader"
  are prey (`IsHumanoidPrey`), so nothing may be named that.
- `scripts/build-zombie-model.py SOURCE.json` converts the bundle shape
  (−Z→+X, centred, relative keyframes, offsets un-rotated, corpse override
  −7.6 so it lies on the ground, shelf-packed 64×64 UVs), then `reshape`
  replaces every part's size and rest pose from `GEOMETRY`, `retune_death`
  sets the die frame from `DEATH_POSE`, `add_details` adds `DETAILS`, and it
  always repaints the six 128×128 textures. Rerun without a
  source to repaint only. The source bundle itself is not in the repo.
- Vanilla `BreakBlock` already plays the break sound on full breaks; added
  `SiegeSounds` for strikes that only wear reinforcement.
- Tests 2096 → 2231 (`tests/ZombieModelRegression.cs` uses the engine's
  `Shape` loader and `ServerAnimator` to check pose/facing per animation).
  Headless dedicated-server smoke test passed (see State). Client rendering
  is unverified; software previews only.
- Owner feedback "doesn't match concept art" (specials stay colour-only):
  repainted the textures against `traderzombie_bundle/preview/traderzombie_example.png`
  — paler skin, big pale staring eyes, smaller mouth with yellow teeth,
  mustache + lighter long beard, three rows of small checks on the hat band,
  pale hands, darker torn trousers, pale shoes, gore cut back.
- Owner: "looks way worse, give the model itself more detail" then "get rid of
  the hat". `DETAILS` in the build script adds ~40 child boxes (brow, nose,
  ears, hair wisps, beard strands, collar, apron straps/pocket/hem flaps, belt,
  sleeve cuffs, hands + fingers + thumbs, shoes + toes); `DROP` leaves out the
  source's `TraderHat`. Then "more definition to the skull peeking out ... and
  the legs, using the reference": bone-painted 3D brow ridge, cheekbones,
  jawbone, upper teeth, skull patches; knee caps, shin bones, trouser flaps and
  cuffs, boot wraps. 72 parts, atlas still 64×64. New tests: parts present,
  no hat, nothing sinks below ground standing or dead. Tests 2231 → 2259.
  Server smoke test re-run on the 72-part ZIP: loads, spawns all types, 0
  exceptions (`/entity cmd e[type=..] kill` gave no output with no players
  online, so corpses are still unexercised on the server).
- Owner compared a "photo" render with the concept and asked "how do these
  look different?"; I listed 13 differences (small upright head, no hunch,
  symmetric arms, thin legs together, toy-like claws, narrow beard, short
  apron, cartoon eyes, bone boxes reading as stripes, sticker-like knee
  patches, big orange pads, speckled high-res paint, clean colours). Owner:
  "Rework the model". The build script now reshapes every source part from a
  `GEOMETRY` table (big head tilted 9°/9°, torso hunched 16°, left arm out,
  right arm across the belly, legs apart), keeps only chunky extras (hands,
  shoes, 4 beard strands, 2 apron flaps; 25 parts), and paints at 2 px per UV
  unit (128×128) with a muddier palette; skull and rips are shading only.
  `DEATH_POSE` cancels the hunch and raised arms at the die frame and the
  corpse drop is −7.6, so the body lies flat (lowest corner +0.05 units).
  Tests now sample poses from each part's real size; checks: 20–40 parts,
  head at least 85% of torso width, 128×128 PNGs. Tests 2259 → 2256 (the
  long 72-part detail list shrank). Server smoke test on the reworked ZIP:
  loads, every type spawns, 0 exceptions. Client rendering still unseen.
- Owner liked the texture but "the arms need to be coming out of the shoulder
  area": the `GEOMETRY` arm entries had the shoulder joint 2.8 units above the
  8-unit torso (head height). Moved to 1.5 below the torso top on its sides
  (`LeftUpperArm`/`RightUpperArm` y 0.7..7.2, origin y 6.5, z ±4.7 from the
  centre). New test: each arm's shoulder lies between chest and torso top and
  on the torso's side; it fails on the previous shape. Tests 2256 → 2260.
- Owner chose to keep the apron as is (thin panel that reads as a strip from
  the side); don't change it unless asked.
- Owner tested in game: "the zombie is walking backwards ... turn the model
  around", "get rid of the beard", and "use the bitter poultice up to 3 times
  24 hours apart". My +X facing assumption was wrong: the vanilla 1.22.7 wolf
  has its neck at lower X than its tail, so creatures face −X.
  `turn_around()` in the build script turns the finished model 180° (per
  element in its parent frame: x→W−x, z→D−z, rotX/rotZ and keyframe
  offsetX/offsetZ negated, faces east↔west and north↔south); the UV layout
  and painter now treat "west" as the front. `DROP` also leaves out `Beard`
  (20 parts); corpse drop −8.2. Tests: the wolf convention (reads the wolf
  shape from the VS install; the test assembly carries `VintageStoryPath` as
  assembly metadata), all facing checks now −X, and a PNG check that the head's
  painted face (darker) is on its −X side; a +X copy and a face-swapped copy
  both fail. Poultice: `StabilizerMaxUses` (3, main, `stabilizeruses`),
  `StabilizerMinIntervalHours` (24, advanced), attributes
  `seventhnight-stabilizer-uses`/`-last-day`; old `-used` bool = one use.
  Tests 2260 → 2272. Rendered previews must add 180° to yaw now.
- Owner confirmed in game (2026-12-17): the zombie now walks face-first.
  Not yet reported: other types' colours, attack and death poses, the siege
  sound, and the 3-use Bitter Poultice.
- Owner (2026-12-17): "I actually prefer our original zombie model ... put
  this face and texture on that zombie model"; answer to my question: new
  face AND new body clothes. The reworked bundle model is retired (git
  history up to `8403c9d`; the old builder is not kept in the tree).
  `assets/seventhnightzombies/shapes/entity/zombie.json` is the 2.0.9
  `zombie` shape again (12 visible parts, hidden Knife/saw/Shovel props,
  original idle/walk/attack/die), with only its UVs re-packed:
  `scripts/build-zombie-model.py --relayout` points every visible face at
  `#zombie` and shelf-packs a 32×77 atlas at 3 px per unit; without the flag
  it only repaints the six 96×231 textures (Head = new face on west/−X,
  torso/thighs get the apron front, striped shirt, leather shoulders, pale
  hands at the forearm ends, pale shoes at the shin ends). The 2.0.9 body
  already faces −X (its attack swings UpperArmR toward −X). Owner approved
  the render ("looks perfect in that pic").
- `ZombieModelRegression` rewritten for this body: exactly the 12 visible
  parts, props stay hidden, UV/texture checks skip disabled faces, painted
  face and apron brighter/darker on the right sides, arms hinge at the
  shoulders and hang, feet on the ground, attack swings forward, die played
  180 frames (the 2.0.9 die is 120 frames and holds). Swapping the head's
  east/west faces fails the facing test. Tests 2272 → 2367 (more keyframe
  elements in the 2.0.9 animations).
- Owner asked whether this version has "10 zombies in one mob entity". It
  doesn't: every zombie is its own entity; stored (dormant) zombies are
  plain counts per chunk, and a Screamer summons up to 10 separate zombies.
  Asked the owner what they meant.
- Owner wants a horde entity: one creature drawn as 10 zombie bodies that
  shamble together, 200 health, one body falls every 20 damage, so it looks
  like 10 zombies but costs one AI. Design in `docs/HORDE_ENTITY_DESIGN.md`
  (not implemented). Owner decisions: it forms when a zone holds 15+ stored
  zombies (10 of them wake as one horde; horde nights unchanged); damage
  scales with bodies left (4 at 10, 2 at 5 or fewer); loot only from the last
  corpse; breaks blocks and its hits count as bites. Engine check: fallen
  bodies can be hidden per entity through `Entity.OnTesselation`'s
  `willDeleteElements` plus `MarkShapeModified()` (1.22.7 API). Colours not
  asked yet (plan: all normal).

### 2026-12-16 — 2.2.1 release blockers (Claude Code, cloud)

- Branch `fix/2.2.1-release-blockers` from `feature/2.2-weather-instability`;
  version 2.2.1. Fixed review §9: `Dispose` now saves (engine disposes mods
  before its final save), unreadable/mistyped config files are skipped and not
  rewritten, `Zombie.Initialize` survives a missing mod system, sieges skip
  `BlockMultiblock`, horde doors respect padlock/bar/story locks and open as
  nobody, reinforcement wear uses `ConsumeStrength` (keeps owner and lock),
  tall variants collision 1.85, bonfires drop the unlit starter, Rot
  Concentrate `portionSizeLitres` 1 (owner hadn't chosen; recommended option
  taken, one-line revert), instability recalibrated (threshold 1.0, floor 0.8,
  rift leak 0.9, per-sunset cap 20, one-time config migration), event-seeded
  dormant tracked outside the cap (`EventSeeded`, optional field), volume
  settings now volume, `smallhurt` muted, `prefixandcreature-*` names.
- Tests 2056 → 2096 (`tests/ReleaseBlockerRegression.cs`); mutation-checked
  each fix. Build 0 warnings; validate-assets, config drift 0.
- Docs: CHANGELOG, UPDATE-NOTES, DESIGN, KNOWN_ISSUES (#17–#27), FEATURES,
  review status note, both playtest guides (Playtest 1 §4A), guide page.
- Not tested in game. Merges still on hold.

### 2026-12-16 — mod guide page (Claude Code, cloud)

- Added `docs/guide/index.html`: a self-contained illustrated guide to every
  2.2.0 feature (population, migration, hordes, types, AI, infection/cure,
  sieges, defences, stealth, weather, loot, Zombieween, commands, key settings,
  known issues from the review). Figures taken from source/FEATURES/MIGRATION;
  describes real behaviour where docs are known wrong (Rot Concentrate = 24 rot;
  instability nearly inert). Update it when gameplay numbers change.

### 2026-12-15 — expert review (Claude Code, cloud)

- Wrote `docs/REVIEW_2026-12.md`: three focused reviews (AI, world/persistence,
  content/client) checked against decompiled 1.22.7; every critical/high item
  re-verified by hand. Nothing run in game; no code changed.
- **Critical:** `Dispose` unsubscribes `GameWorldSave` before the engine's final
  shutdown save (ServerSystemModHandler disposes mods before
  ServerSystemLoadAndSaveGame saves) → up to 5 min of mod state lost per clean
  stop, wake duplication. Malformed config → ModSystem dropped →
  `Zombie.Initialize` NRE → engine removes every zombie entity from loaded chunks.
- **My own earlier errors found:** 2.1 Rot Concentrate text (Rot is a pot liquid,
  needs 6/slot = 24 rot); 2.2 instability/rift leak nearly inert (vanilla surface
  stability floor 0.8; leak threshold 0.7). Docs listed in review §8 still carry
  the wrong claims; fix them in 2.2.1.
- Also confirmed: multiblock siege via part cells, bonfire self-drops (lit = free
  permanent light), volume args bound to pitch, sneak re-roll on current target
  (contradicts KNOWN_ISSUES #14 text), `smallhurt` not muted, internal
  RELEASE-*.md files shipped in the ZIP.

### 2026-12-15 — playtest guides, 2.2 build, zone-pin questions (Claude Code, cloud)
- Built `dist/thelastwatchzombies_2.2.0.zip` from `feature/2.2-weather-instability`
  (0 warnings; 2056/2056 tests) and handed it to the owner (not committed, not released).
- Wrote `docs/PLAYTEST_1_NEW_CHANGES.md` and `docs/PLAYTEST_2_CORE_FEATURES.md`.
  Vanilla commands used there were checked against the decompiled 1.22.7 server:
  `/time set|add`, `/weather setprecip|setprecipa`, `/nexttempstorm now`,
  `/giveitem`, `/giveblock`, `/gamemode`.
- Zone pins (owner task file "3-Tier Admin Zone Pins"): code read, design
  questions sent, **not started**. Open: (1) which spawn sources a Safe pin
  blocks, (2) whether rift leak / Zombieween skip Safe zones, (3) two-zone horde
  migration past a Safe zone (stop at edge vs landing-zone check), (4) Epicenter
  feed on daily roll only or also `/zombiecycle`. Planned branch
  `feature/2.3-zone-pins` off 2.2, save v10, version 2.3.0.

### 2026-12-13 — 2.2 weather & temporal instability (Claude Code, cloud)
- Branch `feature/2.2-weather-instability` off 2.1; version 2.2.0.
- Verified APIs by decompiling 1.22.7: `intoxication` watched float (vanilla clamp 1.1,
  decay in EntityBehaviorHunger), `WeatherSystemBase.GetPrecipitation(x,y,z)`,
  `SystemTemporalStability.GetTemporalStability(x,y,z)` (includes storm glitch) and
  `StormData.nowStormActive`. All behind `IEnvironmentProbe` (tests: `FakeEnvironment`).
- `game:powderedsulfur` does not exist in 1.22.7 → recipe uses `game:powder-sulfur`.
  Dedicated-server assets have no item textures, so the Bitter Poultice uses the vanilla
  reed-poultice shape with the mod's own textures.
- Zone stability cache is never filled during storms (vanilla subtracts glitch strength).
- `KillFromInfection` now reads the watched `health` tree (fixture players have no behaviours).
- Tests 2056/2056; 11 mutations caught. Nothing run in game.

### 2026-12-13 — 2.1 counterplay & zone ecology (Claude Code, cloud)
- Branch `feature/2.1-counterplay-ecology` off `fix/2.0.10-stability`; version 2.1.0.
- Added 9 settings (4 main with /zombieconfig names, 5 advanced); `LastWatchSave` v9
  (`NoiseScore`); new server-only attribute `seventhnight-infection-last-seen-day`;
  new zombie attribute `lastwatch-scream-windup-remaining`; new block class
  `SeventhNightWatchtowerBell` (code unchanged).
- Offline clock resumes on PlayerReady OR the first infection tick of the session
  (whichever first) so a tick between join and ready cannot kill on stale deadlines.
- Migration planning extracted to static `PlanZoneMigration` (per zone; Alphas first).
- Reinforcement wear shared via `ReinforcementWear`/`IReinforcementAccess` (tests use
  `FakeReinforcement`). Fixture gained `Claimed`, `BrokenBlocks`, UID-specific PlayerByUid.
- Legacy tests pinned to `DormantWakeBeforeAmbient=false` / `ScreamerWindupSeconds=0`.
- `scripts/gen-design-appendices.py` + refresh/CI check for DESIGN.md appendices.
- Tests 1992/1992; 10 mutations caught. Nothing run in game.

### 2026-12-13 — design doc (Claude Code, cloud)
- Added `docs/DESIGN.md`: self-contained design + rebuild-from-scratch spec for
  handing to other AIs. Appendices generated from the repo (config keys with
  `Validate()` ranges, `/zombieconfig` names, block/item/entity JSON, recipes,
  lang, patch, modinfo). Regenerate the appendices if assets/config change.
- Fixed a stale `SpawnMinDistance` description (claimed dormant wakes keep it
  from every player; that was the removed dead wake path).

### 2026-11-24 — live /zombieconfig, quick start (Claude Code, cloud)
- Owner: hold the merge; add missing short names, live config apply, and an
  in-ZIP quick start.
- `AdminConfiguration.ApplyLive`: set the field on the running Settings, then
  `Validate()` (keeps dependent pairs consistent) and sync `Profiler.Enabled`.
  Audit found only profiler + mask durabilities cached at startup (masks not exposed).
- 9 new short names (60 total). `QUICKSTART.md` generated by
  `gen-config-doc.py --quickstart`, packaged via the csproj, checked in CI.
- Tests 1903/1903. Merge of `fix/2.0.10-stability` on hold per owner.

### 2026-11-24 — infection chat cleanup (Claude Code, cloud)
- Owner confirmed poultice recipe + Traits tab work in game.
- Removed per-bite "Zombie wound" chat; infection now sends one localized line
  (`infected-acquired`) via `SeventhNightSystem.Text` (English fallback; tests
  run without a loaded language). Cure-dose messages unchanged.
- Tests 1888/1888 (fixture now records chat via `SilentServerPlayer.Messages`).

### 2026-11-24 — cure recipe + Traits tab (Claude Code, cloud)
- Owner confirmed the 2.0.10 build works in game; asked for the horsetail
  poultice as a cure ingredient and infection under Traits.
- Recipe file is now an array: bandage-clean OR `game:poultice-*-horsetail`
  (reed + linen; honey-sulfur excluded). `validate-assets.py` asserts it.
- Vanilla Traits tab (`CharacterSystem.getClassTraitText`) only lists class
  traits — `extraTraits` would NOT show — so a Harmony postfix appends a line.
  Server publishes deadlines via `SyncInfectionDisplay` (writes only on change).
- Tests 1885/1885. Not yet seen in game.

### 2026-11-24 — 2.0.10 stability session (Claude Code, cloud)
- Owner requested: rusty gears instead of raw hide; 2 days to start the cure;
  fix #3, #5/#9 lag sources, #7, #10, #12; clean up; keep JSON valid.
- Branch `fix/2.0.10-stability`, version bumped to 2.0.10 (modinfo + csproj).
- Loot: `game:gear-rusty` (`CorpseRustyGears`, migrates `CorpseSmallHides`).
- Cure: `CureStartWindowDays=2`; treated deadline `firstDose + doses×interval`;
  window ignored when fatality is disabled (avoids a permanently poisoned player).
- #7 `ValidateBuildings`/`ForgetBlock`; #12 `BaitPursuitState`; #3
  `CountStored`/`VerifyDormantCount`; #5 event-driven bait index; #9 block-entity
  industry scan (charcoal piles no longer count — note for the author).
- #10: removed dead wake code, `AwaitDeparture`, 34 inert settings and 10 dead
  upgrade routines; added `scripts/refresh-config-files.sh` (+ CI `--check`).
- Tests 1875/1875 (50 new, mutation-checked). All 49 JSON files valid. Build 0/0.
- Not run in game. `DetectionRange` min clamp (32) intentionally left as is.

### 2026-11-24 — onboarding session (Claude Code, cloud)
- Extracted the v2.0.9 archive, verified the tree is identical, committed it as
  `b1f4675` on top of the owner's `11b5b30` (LICENSE-only initial commit). The
  baseline commit replaces that LICENSE with the archive's (MIT, "Beani" instead
  of "Beanidip"; otherwise the same text, re-wrapped). Pushed `main` and
  `baseline/v2.0.9`. Tag push blocked (see above).
- Installed .NET 10.0.115 and fetched the VS 1.22.7 server; clean Release
  build 0/0; 1825/1825 tests. Added tooling + CI; CI run green.
- Full source read; wrote docs; generated the config reference (194 active-file
  keys + 21 retired) from source; found 58 drift entries vs the shipped DEFAULT files.
- Decompiled `TryGiveItemstack` and `ServerMain.ElapsedMilliseconds` to confirm
  KI#2 and KI#1.
- Dedicated-server smoke test attempted but blocked by session policy, **not run**.
- Created GitHub issues #1–#13 (labels
  `bug`, `performance`, `enhancement`, `testing`, `documentation`, `build`,
  `needs-verification`).
