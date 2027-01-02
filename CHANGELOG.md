# Changelog

All notable changes to The Last Watch Zombies. Gameplay versions follow
`modinfo.json`. Repository-only changes (docs, tooling, CI) are listed under
the version they were made against and do not change the packaged gameplay.

## [2.11.0] — unreleased (branch `claude/zombie-animations`)
New animations for every zombie that wears the mod's own bodies. Damage, reach, attack
timing and movement speed are unchanged.
### Changed: animations
- **A shamble instead of a walk.** The right leg steps, the left one drags along the
  ground. The body lurches over the bad leg, the right arm gropes ahead, the left one
  dangles and the head hangs to one side. The Bloater rocks more with shorter steps.
  The cycle plays a little faster (0.75, Alphas 1.0, was 0.65), which
  cuts foot sliding at roaming speed. Chasing zombies still slide, as before.
- **Four attacks instead of one:** overhead chop, left swipe, two-handed grab and bite.
  A zombie never uses the same one twice running. In the horde each
  front body strikes its own way. Zombies eat Rot Concentrate with the bite.
- **A new death.** The blow throws the chest back, the knees give, the zombie kneels for
  a moment, then falls on its face and twitches once. It takes 3.3 s (was 4).
- Survivor zombies use the game's own player model and keep its animations.
### Tooling
- `scripts/build-zombie-animations.py` writes the animations into the zombie and the four
  special bodies, fitted to each one's proportions. CI checks that they match.
- 3,882 regression assertions. Not run on a server or in a game client.

## [2.10.1] — unreleased (branch `claude/project-thread-vhbos4`)
A code review of 2.10.0 against the decompiled 1.22.7 engine. No new features.
### Fixed: worlds and saves
- **The mod starts in worlds with a monster grace timer** (the vanilla Exploration
  play style has one). It read the calendar before the game had made it, and the
  game then dropped the mod's main system.
- **A crash no longer costs a dead player's belongings.** Killing a survivor zombie
  after the last world save and then losing the server deleted the body while the
  looter's inventory rolled back. The body now comes back with everything.
- One damaged item or skin on a stored survivor zombie no longer stops it waking.
- A stored survivor zombie whose wake fails half way (an error in another mod, say)
  keeps its belongings and tries again. The next world save used to erase them.
- An error for one player, corpse or stake no longer skips everyone else's second.
- After an admin turns the calendar back, sunsets roll again.
- A sunset roll that fails still gives zones their next night's zombies.
### Fixed: zombies
- **The dead rise in the snow.** Snow deeper than one layer has a collision box, and
  nothing could spawn, wake or arrive with a horde where it lay, so cold regions
  were safe all winter. Zombies also eat Rot Concentrate that lies in snow,
  and walk straight at prey across snow and slabs.
- Idle and searching zombies aim for ground they can stand on. On uneven land most
  of their routes failed, so they stood still. A pack no longer loses its Alpha while
  the Alpha steps up or down a block.
- Zombies standing on a stone path, a slab or farmland attack the wall in front of
  them. They used to tear up the path one block at a time, and from farmland they
  could not attack a wall at all. An open door no longer shields what is behind it.
- Zombies no longer walk straight at prey through a beam at head height, and one
  caught on a corner asks for a route instead of pushing for ever.
- Two piles of Rot Concentrate out of reach no longer keep a zombie busy for ever. After
  the second it ignores all bait for 60 s and hunts.
- Straight chases work outside the main dimension.
- Armour stands and training dummies from other mods are no longer hunted as prey, nor
  are the game's own with `IgnoreVanillaAnimals` off. `TargetWhitelist` can add them.
- In a big crowd every zombie can be caught by stakes. The shared limit on looking
  for them always refused the same ones.
### Fixed: hordes
- Kills, defenders and deaths survive a restart in the middle of a horde.
- `/zombiehordestart` on a horde night counts that night once, not twice.
- Fair sharing of the active cap counts a horde creature as its ten bodies, and a
  rolled special that does not fit rises as a normal zombie.
- Tonight's horde no longer makes a cleared zone count as dirty for held ground.
- `/zombiehorde` and the end message respect the monster grace timer.
- A horde creature breaks the sides of an open doorway or tunnel too narrow for it,
  as designed. It only looked straight ahead, saw nothing in the way and stood there.
- A damaged horde creature no longer heals. Its fallen bodies stayed down while
  the health of the rest grew, most of all while players slept.
### Fixed: smaller things
- Eye bandages are recognised by name (`clothes-face-bandage…`). The old numeric
  IDs differ between worlds and could mute the wrong item; untouched defaults are
  cleared once from existing configs, IDs you set yourself stay.
- Clients show the server's funeral mask durability. They used to replace it with the
  value from a config file on the player's own computer.
- The Rot Covered Tunic's icon, dropped item and in-hand view use the grass shirt's
  placement instead of the default one.
- Creative or spectator time pauses an infection. Creative kills make no noise.
- A bonfire whose fuel pile is briefly unloaded keeps counting at sunset. One that
  never burned leaves no record when removed.
- Rift leaks no longer always go to the zones explored first.
- Logging out on the death screen no longer cancels the death Alpha; it waits
  dormant where the player died.
- `/zombiemap` works with the minimap on. The game never asked for the overlay
  then, however often the map was reopened. It now appears at once, refreshes every
  10 s while you pan or walk, and disappears when switched off. Unticking the layer
  on the map also hides its text under the cursor.
- With `RotTunicDrainSeconds` above 1, a worn tunic is sent to clients only when it
  loses durability, not every second.
- Less work per chasing zombie when checking what a player wears.
### Saves and checks
- `LastWatchSave` stays at v12. One new optional key, `seventhnight-horde-record`.
- Release build without warnings and 3,059 regression assertions, against the real
  1.22.7 server files. Not run on a server or in a game client.

## [2.10.0] — unreleased (branch `feature/2.10-one-page-design`)
Drawn first, then built: the five one-page design sheets in `docs/design-sheets`
show how the mod plays inside Vintage Story and how a server runs it. The first
drafts exposed 13 gaps; this version closes them.
### Added
- **Held ground** (save v12): a zone where a Survival player stands at sunset,
  nobody died and no dead are left raises one new zombie fewer per night, 5 down
  to 1 (`HeldGroundEnabled`, `HeldGroundMinimum`). A death takes two nights back,
  an empty zone one. Players there and the watch tower bell are told.
- **Hordes grow with the player.** Every two scheduled hordes held add one zombie
  per wave around that player, 4 at most (`HordeGrowthEvery`,
  `HordeGrowthMaxPerWave`). Dying in one takes a night back. When a horde ends
  every defender reads how it went; `/zombiehorde` shows the count.
- **Handbook guide pages:** staying alive, bitten, holding a base, where the dead go.
- **World settings count** (`RespectWorldMonsterSettings`): nothing rises before the
  world's monster grace timer ends, and zombies leave players alone where
  creatures are never hostile.
- **No sleeping** during a horde or while a zombie within 24 blocks hunts you
  (`SleepDangerBlocks`).
- `HordeSiegesClaims` (off): hordes may break into land claims.
### Changed
- **Noticing players:** sprinting carries further (x1.25), solid walls and ground
  muffle (x0.65, not in hordes). A chasing zombie no longer forgets a sneaking
  player it can see; break its sight and sneak to lose it.
- **By day the dead go to ground:** idle zombies return to storage after 45 s and
  only a player within 24 blocks keeps them up (`DeadSettleByDay`,
  `DayIdleDespawnSeconds`, `DayKeepActiveRadiusBlocks`).
- **Stored survivor zombies wake at any hour** when someone comes within 40 blocks
  (`SurvivorZombieAnyHourWakeBlocks`), and for their owner even when the active
  cap is full.
- **The cure can be earned alone:** one Rot Concentrate and one mushroom now make
  three Mycobiotic. Six doses cost 48 Rot (16 zombies), not 144 (48 zombies).
- A temporal storm no longer adds range on top of a horde's 80 blocks.
### Busy servers
- Occupied zones share the active cap once 60% of it is used, so the first zones
  no longer keep every slot.
- Horde waves are placed a few zombies per tick, players taking turns.
- Storage grows with everyone who has ever joined (`StoredZombiesPerExtraPlayer`,
  25 beyond 10 players). A full store is logged once a day. The active cap can
  follow players too (`ActiveZombiesPerExtraPlayer`, 0 = off by default).
- Zombies refused a look by the shared budget retry at a random moment, and looks
  stretch evenly, so none stand blind. Player lookups no longer search the world.
- Explored zones are saved packed: 160,000 zones take tens of KB, not megabytes,
  and are rebuilt only when a new zone was explored.
### Fixed
- Open doors and ladders no longer make a player impossible to bite; long lines
  no longer step over thin walls.
- A pit bonfire no longer goes out when a fuel pile's chunk is unloaded.
- `knockbackResistance` moved to where the engine reads it, so Alphas and hordes
  are harder to push.
- Zombies stop following an Alpha that has despawned.
### Saves and checks
- `LastWatchSave` v12 reads v1 to v11. **2.9.x refuses a v12 save: back up first.**
- Built and tested against 1.22.7 references compiled from the public
  anegostudios source: 2,978 assertions pass; one that reads a vanilla wolf
  model needs the game's files and was not run. Not run in a game client.

## [2.9.1] — unreleased (branch `claude/project-thread-u86g11`)
### Added
- **Alpha zombies join the special-zombie pool**: `AlphaSpawnChance` (default
  1%, `/zombieconfig alphachance`) rolls an Alpha for ambient, horde and
  dormant-wake spawns, scaled by unstable zones and normalized with the other
  special chances like Grabber/Hive/Screamer/Bloater.
### Changed
- When survivor zombies are switched off (or none can rise) and a player dies
  **infected**, an Alpha zombie rises after they respawn instead. This ignores
  `SpawnAlphaOnPlayerDeath` and the night-only schedule, but still respects
  `/zombiepause`, the active cap, land claims and Safe pins (dormant Alpha
  fallback if there is no room).
- Regression: 2,849 assertions.

## [2.9.0] — unreleased (branch `claude/project-thread-u86g11`)
### Merged
- Two lines that were both called 2.7.0 come together: the survivor-zombie
  line (survivor zombies replace the 2.6 turned players, whole-mod review
  fixes) and the migration line (2.7.0 fires and hunting attract zombies, 2.8.0
  migration audit fixes and the sliced 18:00 roll). Survivor zombies are kept;
  everything below from both lines is included. Save format: `LastWatchSave`
  v11 (2.8.0) with the survivor line's `LastDailyRoll` default fix.

## [2.8.0] — unreleased (branch `fix/2.8-migration-audit`)
### Changed (migration audit)
- **Bells:** a zone gains bell noise once per roll however many bells ring
  there, and the overrun ring (3 rings) adds none, so bells no longer feed the
  horde they warn about.
- **Livestock:** only domesticated animals count toward the farm bonus (bred in
  captivity, `generation` above 0, or tamed, `ownedby`). Wild herds no longer
  make an empty meadow a "settlement".
- **Hunting noise:** animals only. Drifters, locusts, bowtorn, shivers and other
  mechanical/rust creatures, wolves, hyenas, bees, traders and villagers no
  longer count.
- **Settlements fade:** a permanent settlement with no stronghold and no player
  at sunset for 3 sunsets loses its pull over the next 7
  (`ZoneSettlementFadeStartDays`, `ZoneSettlementFadeDays`, advanced; fade days
  0 = never). A stronghold or a player at sunset restores it in full.
- **Creative and spectator players** make no building/digging noise.
- **Player presence** is capped at +0.30 per zone
  (`ZonePlayerPresenceMaxBonus`, advanced, `/zombieconfig presencecap`), so a
  crowded hub can't reach the 10-ring tier on headcount alone.
### Performance
- **The 18:00 roll is spread over several ticks.** The fire/industry block
  scan now covers `MigrationScanZonesPerTick` zones (default 8) every 0.2 s;
  scoring, planning and applying the moves still happen in one tick as one
  all-or-nothing transaction once the scan is done. A test with 300 loaded
  player zones measured 34 ms in one tick before and at most about 1 ms per
  slice after (test harness timings, not a live server). `/zombiecycle` still
  runs the whole roll at once. A shutdown mid-scan skips that day's roll (the
  existing missed-roll rule).
- **Fire scan exits early:** ground piles are only checked when actually
  burning, and the burning checks run before the heightmap lookup.
- **Rift leak after a restart:** at most 256 zones have their temporal
  stability sampled per sunset; the rest are sampled on later sunsets.
### Save format
- `LastWatchSave` v11 adds `SettlementIdleDays` per zone (omitted when 0).
  Saves v1–10 load unchanged; an older mod version refuses a v11 save (fail
  closed, as before).

## [2.7.0] — survivor zombies line, unreleased (branch `claude/project-thread-u86g11`)
### Changed
- **Survivor zombies replace the 2.6 turned players.** The 2.6 turned zombie
  did not work reliably in play and looked like an ordinary zombie. Now, when a
  Survival player dies, their body rises as a **survivor zombie** that looks
  like them (skin, hair, face, voice) and wears their clothes, armour and
  backpacks, with their held items in its hands. It carries their hotbar and
  backpack contents; killing it drops everything where it falls.
  - Every Survival death rises (`SurvivorZombieOnPlayerDeath`, default on);
    a death **while infected always** rises (`SurvivorZombieOnInfectedDeath`),
    however the player died.
  - The body lies for `SurvivorZombieRiseSeconds` (15) before it gets up.
  - Worn clothing is taken (vanilla keeps it); `SurvivorZombieTakesClothing=false`
    shows copies instead. Keep-inventory worlds get a cosmetic survivor that
    takes and drops nothing.
  - No death Alpha for that death. If no survivor can be created the normal
    death drop applies. `/zombiepause` stops new survivors.
- `TurnedPlayersEnabled` and `TurnedPlayerTakesWornGear` are retired (read from
  old files, no longer written); `/zombieconfig turnedplayers|turnedgear` are
  replaced by `survivorzombies`, `infectedsurvivors`, `survivorclothing`,
  `survivorrise`. 2.6 `turnedplayer` zombies already in a world still load,
  keep and drop their belongings.
### Added
- **Survivor zombies are never deleted.** A chunk unload keeps one saved with
  its chunk. When it idles out or is despawned out of range it goes **dormant
  whole** (look, name and every item, saved by item code with attributes) and
  wakes at the same place like other dormant zombies: when a Survival player
  comes within 96 blocks during the dormant wake window and the active cap
  allows. Other removals drop the items instead of deleting them.
- Crash safety: dormant survivors are written at once to a journal next to the
  world (`ModData/<world id>/lastwatch-dormant-survivors.json`) and mirrored in
  the save under the new key `lastwatch-dormant-survivors`. A survivor woken
  before a crash wakes again; outdated copies left in chunks by a crash are
  recognised by a generation number and removed without dropping, so items
  are neither lost nor duplicated. A corrupt dormant-survivor save stops the
  population load (like the dormant pool) instead of being overwritten.
- `/zombieturned` also lists dormant survivors and where they sleep.
- `/zombiesurvivortest` (admin): a cosmetic copy of yourself that rises after
  3 s and drops nothing.
- New entity `seventhnightzombies:survivorzombie`. No existing codes, save keys
  or JSON field names changed.
### Fixed (whole-mod code review)
- A horde running when the server restarts now resumes with its remaining
  time (save key `seventhnight-horde-remaining`) instead of ending silently
  (issue #1).
- The scheduled horde starts any time from its lead time until midnight of the
  horde day; a 0-minute lead, a sleep over the 5-minute window, or the first
  player joining later that evening no longer skips the night (issue #6).
- `/zombieween` no longer loses the second cure dose when a player has room
  for only one (issue #2).
- Death Alphas no longer spawn inside land claims (with `ProtectClaims`) or
  Safe-pinned zones.
- A zone pin set to `spawns 0` no longer reverts to 1× after a restart.
- The dormant survivor journal is only used when it belongs to the loaded save,
  so restoring a world backup cannot delete or duplicate belongings.
- Regression: `tests/SurvivorRegression.cs`, the rewritten
  `tests/TurnedPlayerRegression.cs` and `tests/ReviewFixRegression.cs`
  (2,776 assertions in total).
  **Not yet tested on a dedicated server.** Single-player check of the
  survivor look and drops by the owner (2.0.9-based build): OK.
## [2.7.0] — fires and hunting line, unreleased (branch `feature/2.7-activity-attraction`)
### Added
- **Fires attract zombies.** Every fire still burning at the sunset migration
  roll adds +0.05 to its zone's attraction, up to +0.15 (three fires): lit
  campfires (fire pits), clay ovens, bloomeries, pit kilns, burning coal piles
  and any modded heat source. Detected by the existing once-per-sunset scan of
  loaded block entities (`IHeatSource`, heat ≥ 1, so smouldering embers don't
  count); forges keep counting as industry. Settings `ZoneFireActivityBonus`
  (main, `/zombieconfig firebonus`, 0 turns it off) and
  `ZoneFireActivityMaxBonus` (advanced).
- **Hunting makes noise.** Each animal a player kills adds +0.01 zone noise
  (`ZoneHuntNoise`, advanced, `/zombieconfig huntnoise`), event-driven, within
  the existing noise cap and decay.
- The sunset scan now also covers zones with recent player activity (noise),
  the 32 noisiest, so a camp left burning while the player is away still counts.
  No save-format change.

## [2.6.1] — unreleased (branch `feature/2.6-turned-players`)
### Changed
- **Any death while infected now turns the player**, not only a death from the
  infection's own damage. A playtest death while infected produced no turned
  zombie; the likeliest cause is that a zombie (or something else) dealt the
  killing blow, which 2.6.0 deliberately treated as a normal death.
### Fixed
- Safety net: if the engine's entity-death event never reaches the mod, the
  later player-death event turns the player instead (once; whatever the game
  already dropped stays on the ground, nothing is duplicated).
- The server log now records every infected death: who turned, where, how many
  stacks and the killing damage, or why they did not turn (setting off, game
  mode).

## [2.6.0] — unreleased (branch `feature/2.6-turned-players`)
### Added
- **Players who turn** (`src/TurnedPlayers.cs`, entity `turnedplayer`): a
  Survival player killed by the infection's own damage (the fatal deadline or
  the infection's damage-over-time) rises as a zombie named after them, where
  they died, carrying their belongings. Killing it drops everything.
  - Taken: hotbar, backpacks (with their contents), crafting grid and the
    held cursor item, plus worn clothing and armour with
    `TurnedPlayerTakesWornGear` (default on; vanilla keeps worn gear).
  - Items are taken in `OnEntityDeath`, which the engine fires inside
    `Entity.Die` before the player inventory behaviour queues its drop, so
    vanilla finds the slots empty: nothing is duplicated. Worlds with the
    "keep inventory" death rule keep everything; the zombie still rises.
  - The zombie never expires, never becomes a stored count and is never
    removed by `/zombiepause`. Its belongings are saved with its chunk. Any
    removal other than a chunk unload (death, `/entity remove`, a deleted
    chunk) drops them, once, with vanilla's death-drop lifetime.
  - No death Alpha for a turned death; everyone is told the player turned,
    and the player is told on respawn that their body must be hunted down.
  - Other deaths while infected (bites, falls, bad food) do not turn
    (changed in 2.6.1: they do).
  - If no zombie can be created, the belongings drop where the player died.
- `/zombieturned` (admin): who turned, what they carry, last known position.
  Kept under the new save key `lastwatch-turned` (an informational list; a lost
  list loses no items).
- Settings `TurnedPlayersEnabled` (`/zombieconfig turnedplayers`) and
  `TurnedPlayerTakesWornGear` (`turnedgear`), both main config, default on.
- Creative item "Spawn Turned Survivor" (no name, carries nothing).

## [2.5.0] — unreleased (branch `feature/2.5-zone-pins`)
### Added
- **Admin zone pins** (`/zombiepin add|set|remove|list`, `src/ZonePins.cs`):
  Safe, Threat and Epicenter pins over a square of zones (radius 0–10).
  - **Safe** blocks new ambient zombies, stored-zombie wakes (and horde
    creatures) and horde-night waves inside it; death Alphas and Screamer
    summons still appear (owner choice C). Stored zombies there stay stored and
    wake once the pin is removed. The rift leak skips Safe zones; `/zombieween`
    still seeds them and despawning zombies are still stored (choice A).
    With `blockmigration` (default on) migration is checked step by step, so
    stored zombies stop at the border and never jump a Safe strip (choice A).
  - **Threat** scales the ambient quota, wake batch and special odds and adds a
    natural Alpha chance; **Epicenter** does the same, strongest at its centre
    and fading linearly to the edge, and feeds stored zombies into its centre
    zone at each real daily sunset only (choice A). Overlaps: Safe wins,
    otherwise the maximum of each value (never multiplied).
  - Shown in `/lastwatch`, the spawn status line, and `/zombiemap`.
- `LastWatchSave` v10 adds `Pins` (omitted when empty). v1–9 saves load with
  no pins; a bad pin record stops the server instead of being dropped. Older
  builds refuse a v10 save, so back up worlds before testing.
### Changed
- **Sharpened stakes face where you look:** vanilla palisade stakes have four
  facings but no placement rule, so they always landed facing west. A patch
  (`patches/palisadestakes-orientable.json`) adds the game's HorizontalOrientable
  behaviour; broken stakes drop as the west stack so they merge with crafted ones.
  The zombie trap already works with all four facings.
- **Rot Concentrate costs 24 Rot again** (6 per pot slot), as in 2.0.9; the
  2.2.1 change to 4 Rot is reverted at the owner's request.
### Tests
- `tests/ZonePinRegression.cs`: Chebyshev boundaries, dimension isolation,
  overlap precedence, Epicenter falloff, Safe gates, migration clipping and
  conservation, Epicenter feed vs cap and Safe, save v10 round trip and
  rejection cases, and `/zombiepin` validation and clamping.

## [2.4.0] — unreleased (branch `feature/2.4-performance`)
Server stability and performance. No gameplay changes; save format unchanged.
### Fixed
- **Crash-proofing:** an error in any mod timer, delayed callback or server event
  (block placed/broken, entity spawned/loaded, chunk loaded, player death,
  disconnect, respawn, ready) is now caught, logged once with its stack trace and
  then summarised every 200 repeats, instead of propagating into the server's
  main loop. 1.22.7 does not guard these itself. (`src/SafeCall.cs`)
- **Log flooding:** a failure in a zombie's AI is reported the same rate-limited
  way and that zombie stops its route, instead of the engine logging a full
  stack trace on every tick for every affected zombie.
### Performance
- **No pathfinding bursts:** the shared AI budgets (route requests, prey scans,
  special-spawn and stake scans) are now token buckets. A whole second's budget
  can no longer be spent in a single server tick; at most a tenth is available
  at once. Long-run rates are unchanged.
- **No main-thread pathfinding:** the engine runs its shared path queue on the
  main thread whenever more than one search is waiting. Zombies now wait instead
  of queueing a search while that queue is backed up (new advanced setting
  `AiMaxQueuedPathSearches`, default 1).
### Tests
- `tests/SafetyRegression.cs`: guard behaviour, log rate limiting, a source scan
  that fails if any tick listener, callback or server event is registered
  without the guard, and path-queue deferral. Budget tests updated for smooth
  refill.

## [2.3.0] — unreleased (branch `feature/2.3-horde-entity`)

The horde creature: one creature drawn as a shambling crowd of ten zombies.
Design and owner decisions: `docs/HORDE_ENTITY_DESIGN.md`. New entity code
`seventhnightzombies:horde`, new entity attributes and seven new settings
(added with their defaults to existing config files). Save format
(`LastWatchSave` v9), existing codes and SaveGame keys unchanged.
Not yet seen in game.

Gameplay
- **Horde creature.** One creature, ten zombie bodies, 200 health. Every 20
  damage one body collapses (a grunt and a blood puff) and vanishes; a big
  hit can drop several. It hits for 0.4 per standing body (4 at full
  strength), never less than a normal zombie (2). Each hit counts as one
  infection bite. It breaks blocks like a horde-night zombie (claims,
  `ProtectReinforcedBlocks` and padlocks respected), moves at 0.8× zombie
  speed, reaches 2.5 blocks and is 1.2 blocks wide, so it sieges 1-wide
  doors. No loot until the last body falls; then one normal corpse.
- **It forms from stored zombies.** When the night wake pass reaches a zone
  holding 15 or more stored zombies (at least 10 of them ordinary, not
  Alpha), 10 of them wake as one horde instead of single zombies. Same wake
  rules as single zombies (night or storm, distance, light, claims, pause,
  active cap, the zone's daily wake limit). At most one per zone and 4 in
  the world. Storage is only taken once the horde has spawned. Horde nights
  are unchanged.
- **Settling.** When it idles away from players it goes back into storage as
  its standing bodies (a horde that lost 3 returns 7), exactly once.
- **Active cap.** The active-zombie cap is now weighted: a horde counts its
  standing bodies, and the count falls as bodies fall. `/lastwatch`, the
  zombie map, `/zombiehorde` and `/snambienttest` count it that way.
- **`/zombiespawn horde`** spawns one near you for testing (not taken from
  storage).
- New settings: `HordeEntityEnabled` (`hordeentity`, true),
  `HordeEntityMembers` (`hordemembers`, 10), `HordeEntityHealth`
  (`hordehealth`, 200), `HordeEntityDormantThreshold` (`hordethreshold`, 15),
  `HordeEntityMaxActive` (`hordemaxactive`, 4); advanced
  `HordeEntityDamagePerMember` (0.4) and `HordeEntitySpeedMultiplier` (0.8).
  `HordeEntityEnabled = false` restores one-by-one waking.

- **Creative menu:** a "Spawn Zombie Horde" item joins the zombie spawn
  items. A horde spawned that way (or with `/entity spawnat`) takes its size
  and health from the settings.

Visuals
- **Special zombies have their own bodies again.** Grabber (long body and
  arms, its own walk), Hive Zombie (beehive head, vanilla skep textures),
  Screamer (long neck) and Bloater (wide torso) are back on their 2.0.9
  shapes and animations, wearing the new face and clothes in their own
  colours. `scripts/build-variant-models.py` copies the zombie model's faces
  onto every part they share (stretched on longer or wider parts; the Hive
  Zombie's head stays hidden under the beehive, as in 2.0.9) and lifts the
  Bloater's final death pose so its corpse no longer sinks a third of a block
  into the ground (a 2.0.9 bug). Collision boxes stay 1.85 high, so they
  still fit 2-high doors. Spawn items show each type's own body. CI checks
  the generated models.
- `shapes/entity/horde.json`, generated by `scripts/build-horde-model.py`
  from the zombie model: ten bodies out of step with each other, swaying and
  jostling inside the crowd; only the front bodies swing when it attacks.
  Fallen bodies are removed on each client with the engine's own
  element-removal hook (`lastwatchhordebodies` behavior). 130 animation
  joints (engine cap 230).

Code
- `HordeZombie : Zombie` (`src/HordeEntity.cs`); `Zombie` gained small
  virtual hooks for the horde (active weight, stored count, damage, reach,
  strike chance, speed).

Tests and tooling
- `tests/HordeRegression.cs` (rules, settings, waking from storage, caps,
  settling, damage) and `tests/HordeModelRegression.cs` (the model loaded,
  animated and cut down to 9, 5 and 1 bodies in the engine's own animator,
  with no engine warnings; every body faces −X; feet on the ground) and
  `tests/VariantModelRegression.cs` (the four special models in the engine
  loader and animator: zombie faces on shared parts, own colours, facing,
  standing and lying on the ground; a creative spawn item for every creature).
- CI checks `scripts/build-horde-model.py --check`.

## [2.2.2] — unreleased (branch `feature/2.2.2-zombie-model`)

New zombie look (original body, new face and clothes), a siege sound and a
reusable Bitter Poultice. Save format and entity codes unchanged; existing
zombies in a world simply render with the new look. Two new settings (`StabilizerMaxUses`, `StabilizerMinIntervalHours`)
are added with their defaults to existing config files.

Visuals
- **Original 2.0.9 body, new face and clothes.** All six types (and the
  legacy `seventhnight:` types) now share the original 2.0.9 zombie shape
  and its idle, walk, attack and death animations, unchanged. Only the
  texture is new, painted by the new `scripts/build-zombie-model.py`
  (`--relayout` rebuilds the shape's UV layout; the shape itself is the
  2.0.9 one with every face pointed at one `#zombie` texture). The owner
  preferred this body to the reworked model built earlier in 2.2.2 from the
  author-supplied `traderzombie_bundle.zip`, which is retired (it is in git
  history up to commit `8403c9d`).
  - Face, adapted from that work: grey skin, deep bruised eye sockets with
    cloudy, mismatched eyes, a rotted-out nose and a wide gaping mouth with
    gappy yellow teeth. No hat and no beard (owner requests).
  - Clothes: striped shirt, leather shoulder pads, a grimy off-white apron
    over the front, torn dark trousers with grey-skinned rips, big pale
    hands and pale shoes.
  - The face is painted on the head's −X side: vanilla creatures face −X
    (the 1.22.7 wolf's neck is at lower X than its tail). A reworked build
    once faced +X and walked backwards in game (owner report); tests now
    check both the wolf convention and the painted face's side.
  - The original's hidden tools (knife, saw, shovel) stay hidden.
- **Per-type colours** (96×231 textures, 3 px per shape unit): normal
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
- Build 0 warnings; 2,367 regression assertions (new `ZombieModelRegression`:
  shape loads in the engine's `Shape` loader without warnings, exactly the 12
  original body parts are visible and the tools stay hidden, the engine's
  `ServerAnimator` poses every animation, the painted face and apron are on
  the −X side, the attack swings forward, feet on the ground, corpse lies
  down, UVs in range, texture sizes match the atlas, all entities reference
  existing textures/animations, siege sound rules). Swapping the head's front
  and back faces makes the facing test fail.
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
