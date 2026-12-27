# Commands and Permissions

All commands are registered server-side in `StartServerSide`. Verified against
v2.0.9 source; syntax is exactly as registered (VS chat command API).
`controlserver` is the vanilla admin privilege (server console has it);
`chat` is held by every normal player.

## Player commands (`chat`)

| Command | Args | Source | Effect |
|---|---|---|---|
| `/zombiehorde` | — | `SeventhNightSystem.cs` | Next scheduled horde (in-game time), frequency, active zombies / cap. Also sent to each player on join (`PlayerReady`). |
| `/zombieinfection` | — | `SeventhNightSystem.cs` | Your infection state, poison rate, doses taken / required, time left to start the cure (2-day window) or next-dose time, fatal countdown. Player only. |

## Admin commands (`controlserver`)

### Hordes and spawning

| Command | Args | Effect / notes |
|---|---|---|
| `/zombiehordestart` | — | Start a horde now (duration `HordeDurationSeconds`). Requires ≥1 Survival player in dimension 0; refused while paused. If tonight is a scheduled horde night it counts as that night's horde. |
| `/zombiepause` | — | Pause **all new** zombies (ambient, hordes, dormant wakes, death Alphas, survivor zombies, screamer summons, bee swarms, creative spawn items). Saved in the world. Existing zombies keep acting. `/zombieween` is not affected (it spawns nothing). |
| `/zombieunpause` | — | Resume. |
| `/zombiespawn <variant>` | `normal\|alpha\|grabber\|hive\|screamer\|bloater\|horde` | Spawn one variant 4–10 blocks from you (`horde`: one horde creature 5–11 blocks away, not taken from storage; it needs room for all its bodies under the active cap and `HordeEntityMaxActive`). Respects pause, loaded space, claims and the active cap; ignores time, light and quotas. |
| `/snspawn` | — | Spawn one zombie (random variant roll) 3 blocks east of you. Ignores quotas/time/light; respects pause and cap. |
| `/snambienttest` | — | Force one *genuine* ambient attempt for your zone with every normal rule; on failure prints counts per rejection reason (zone/quota, unloaded chunk, ground/clearance, light, claims, nearby players, cap). A success spends one ambient slot. |
| `/snambientreset` | — | **Testing only.** Reset your zone's NEW-ambient counter (not dormant, not settlement data). |
| `/snspawnstatus` | — | Explain spawn eligibility: pause, Survival, clock, schedule window, active count/cap, zone allowance, light limit, ring, chance. |

### Population and migration

| Command | Args | Effect / notes |
|---|---|---|
| `/lastwatch` | — | Your zone: active zombies in zone, dormant (zone/global/cap), ambient used/limit, dormant wakes today, your contribution, spawn status, settlement, paths, deaths, strongholds, bells, bonfire state, zone noise and fires burning now (2.7), migration hour. Player only. |
| `/zombiemap` | — | Toggle the admin map overlay **for this session** (not saved). It shows at once and refreshes every 10 s while you pan or walk. Red = loaded zombies, orange = dormant. Max 10,000 zones per snapshot. |
| `/zombiecycle` | — | Run a migration roll now. Does **not** reset daily allowances or change `LastDailyRoll`. Saves population and zones. |
| `/zombieturned` | (none) | Admin (`controlserver`): lists survivor zombies (and 2.6 turned zombies): whose they are, the item stacks each carries and the last known position as a `/tp =X =Y =Z` command. Dormant survivors are listed with where they sleep; they wake when a player comes within 96 blocks during the dormant wake window. |
| `/zombiesurvivortest` | (none) | Admin: spawn a **cosmetic** survivor zombie copy of yourself about 3 blocks away; it rises after 3 s and attacks. Your items are copied for looks only and it drops nothing. Respects pause. |
| `/zombiepin` | `add <name> <safe\|threat\|epicenter> [radius]` · `set <name> <radius\|strength\|spawns\|alphachance\|blockmigration\|sunsetfeed> <value>` · `remove <name>` · `list` | 2.5 admin zone pins, placed at your current 96×96 zone. **Safe** (radius 1): no ambient spawns, wakes or horde waves inside, stored zombies stay stored, the rift leak skips it, and (blockmigration, on by default) stored zombies can't migrate in; death Alphas and Screamer summons can still appear. **Threat** (radius 3): spawns 1.5×, specials 1.5×, 2% Alpha. **Epicenter** (radius 5): spawns 2×, specials 2.5×, 5% Alpha at the centre fading to the edge, plus 2 stored zombies fed into its centre zone at each daily sunset (not `/zombiecycle`). Overlaps: Safe wins; otherwise the strongest value wins. Values are clamped; settings that do nothing for a pin type are refused. Saved immediately; at most 100 pins. Shown in `/lastwatch` and on `/zombiemap` (green Safe, orange Threat, red Epicenter, thick outline at an Epicenter centre). |
| `/snseed` | — | Add 10 dormant normals to your zone (respects `DormantPopulationCap`). Survival player only. |
| `/snseedneighbor` | — | Add 10 dormant normals to the zone directly east (+X). |
| `/zombieween` | — | Apocalypse event: +5 dormant normals in every recorded zone (bypasses the dormant cap) and 2 Mycobiotic Cure to every online player (ground drop if inventory full — see KNOWN_ISSUES #2). Repeatable; saves immediately; spawns nothing. Console or admin. |

### Configuration and diagnostics

| Command | Args | Effect / notes |
|---|---|---|
| `/zombieconfig` | `list` \| `<name>` \| `<name> <value>` | List short names; show running vs saved value; validate a value, save it to the owning ModConfig file and **apply it immediately** (no restart). Booleans accept `true/false/on/off`. Values outside the allowed range are rejected with the nearest valid value. |
| `/zombiediagnostics` | `on` \| `off` | Shortcut for `/zombieconfig diagnostics …` (`PerformanceDiagnostics`). Takes effect immediately. |
| `/zombieperf` | — | Print profiler counters since diagnostics were enabled (`system.tick`, `ai.entityTick`, `ai.preyScans`, `ai.routes.*`, `spawn.*`, `migration.*`, `map.snapshot` …). |

## `/zombieconfig` short names

| Short name | Config field | Short name | Config field |
|---|---|---|---|
| `grabberchance` | `GrabberSpawnChance` | `stayactive` | `ZombieStayActiveNearPlayers` |
| `hivechance` | `HiveSpawnChance` | `wakebatch` | `DormantWakeBatchSize` |
| `screamerchance` | `ScreamerSpawnChance` | `wakeinterval` | `DormantWakeIntervalSeconds` |
| `bloaterchance` | `BloaterSpawnChance` | `wakeglobalbatch` | `DormantMaxTotalWakesPerPass` |
| `leapcooldown` | `GrabberLeapCooldownSeconds` | `dormantreactivation` | `DormantReactivationPerZonePerDay` |
| `beecooldown` | `HiveBeeCooldownSeconds` | `migrationhour` | `ZoneMigrationHour` |
| `diagnostics` | `PerformanceDiagnostics` | `migrationchance` | `ZoneBaseDailyMigrationChance` |
| `ambientlimit` | `ZombiePopDailyAddLimit` | `migrationmaxchance` | `ZoneMaxDailyMigrationChance` |
| `dormantpopulationcap` | `DormantPopulationCap` | `strongholdbonus` | `ZoneStrongholdBonus` |
| `despawndelay` | `ZombieIdleDespawnSeconds` | `playerbonus` | `ZonePlayerPresenceBonus` |
| `npcinterest` | `NpcTraderInterestSeconds` | `bonfirebonus` | `ZoneBonfireAttractionBonus` |
| `nightonly` | `AmbientSpawnRequiresNight` | `migrationannounce` | `ZoneMigrationChatAnnouncement` |
| `strictnightonly` | `ZombieSpawnNightOnly` | `fatality` | `InfectionFatalEnabled` |
| `hordeonly` | `ZombieSpawnHordeNightOnly` | `fataldays` | `InfectionFatalDays` |
| `activecap` | `MaxActiveZombies` | `curestartwindow` | `CureStartWindowDays` |
| `blockbreaking` | `BlockBreakingEnabled` | `rustygears` | `CorpseRustyGears` |
| `blockbreakinterval` | `BlockBreakIntervalSeconds` | `protectclaims` | `ProtectClaims` |
| `blockbreakchance` | `BlockBreakChance` | `normalhits` | `NormalHitsToInfect` |
| `nonhordereinforcementdamage` | `NonHordeBlockReinforcementDamage` | `alphahits` | `AlphaHitsToInfect` |
| `hordereinforcementdamage` | `HordeBlockReinforcementDamage` | `curedoses` | `CureDosesRequired` |
| `protectreinforced` | `ProtectReinforcedBlocks` | `doseinterval` | `CureDoseIntervalDays` |
| `spawnchance` | `AmbientSpawnChancePerSecond` | `attackdamage` | `AttackDamage` |
| `spawnlight` | `SpawnMaxLightLevel` | `detectionrange` | `DetectionRange` |
| `spawnmindistance` | `SpawnMinDistance` | `hordeblockbreakchance` | `HordeBlockBreakChance` |
| `spawnmaxdistance` | `SpawnMaxDistance` | `deathalpha` | `SpawnAlphaOnPlayerDeath` |
| `hordedays` | `HordeEveryDays` | `infectionpauseoffline` | `InfectionPauseWhileOffline` |
| `hordeduration` | `HordeDurationSeconds` | `hordeignoresunlight` | `HordeSpawnIgnoreSunLight` |
| `hordewaveinterval` | `HordeWaveIntervalSeconds` | `dormantfirst` | `DormantWakeBeforeAmbient` |
| `hordewavemin` | `HordeWaveMinZombiesPerPlayer` | `bloaterreinforcementdamage` | `BloaterReinforcementDamage` |
| `hordewavemax` | `HordeWaveMaxZombiesPerPlayer` | `stabilizerdays` | `StabilizerExtensionDays` |
| `routebudget` | `AiRouteRequestsPerSecond` | `raindetection` | `RainDetectionRangeMultiplier` |
| `scanbudget` | `AiPreyScansPerSecond` | `stormdetection` | `TemporalStormDetectionBonus` |
| `scaninterval` | `AiPreyScanIntervalSeconds` | `stormwakesdormant` | `TemporalStormWakesDormantAnytime` |
| `lastseen` | `ZombieLostTargetPursuitSeconds` | `unstablevariantmult` | `UnstableZoneMaxVariantMultiplier` |
| `keepaliverange` | `ZombieKeepActiveRadiusBlocks` | `riftleak` | `UnstableZoneRiftLeakEnabled` |
| `firebonus` | `ZoneFireActivityBonus` | `huntnoise` | `ZoneHuntNoise` |
| `presencecap` | `ZonePlayerPresenceMaxBonus` | | |

Any other setting must be edited in the JSON files while the server is stopped
(see `CONFIGURATION.md`). Server owners: `QUICKSTART.md` (shipped in the mod ZIP)
lists the most useful settings with their short names.

## Discrepancies with older docs

* The brief/README list `/snspawn` as "spawn test zombie" — it rolls a random
  variant like any natural spawn; use `/zombiespawn normal` for a plain zombie.
* `/snspawnstatus` and `/snseedneighbor` exist but were missing from some lists.
* `/lastwatch` requires `controlserver` (it is not a player command).
