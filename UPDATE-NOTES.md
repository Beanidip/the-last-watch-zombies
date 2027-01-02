# 2.11.0 — new zombie animations (unreleased)
- **Zombies shamble.** They limp, drag the left leg and let the head hang.
- **Four attacks:** a chop, a swipe, a two-handed grab and a bite. They do the same damage.
- **A new death:** the knees give way, the zombie kneels for a moment, then falls on its face.
- Survivor zombies look and move as before.

# 2.10.1 — fixes from a code review
- **Works in Exploration worlds** and any other world with a monster grace timer.
  Before, the mod failed to start there.
- **Winter is no longer safe.** Zombies rise and arrive with hordes in deep snow too.
- **Zombies attack the wall, not your path.** From a stone path or farmland they used
  to dig up the ground or do nothing.
- **Your things survive a crash.** If the server dies right after someone kills your
  survivor zombie, the body comes back with everything on it.
- **Zombies stand around less.** They find their way over uneven ground, and stop
  pushing against corners and low beams.
- **A narrow open doorway no longer stops the big crowd.** It breaks the sides to get
  through. Land claims still protect your walls.
- **Hordes remember.** Kills and defenders survive a restart, and starting a horde
  by hand on a horde night counts once.
- **Eye bandages work in every world**, not only where their item number matched.
- Creative time pauses an infection.
- Admins: `/zombiemap` works with the minimap on.

# 2.10.0 — fair play, held ground, busy servers (unreleased)
**Back up your world first.** Worlds from every older version load, but a world
saved by 2.10 will not open in 2.9 or older.
- **Hiding works.** Walls muffle you and sprinting gives you away. To lose a zombie,
  break its line of sight and sneak.
- **Days are calmer.** Idle zombies go to ground soon after sunrise unless you are
  close. You can't sleep while one is hunting you or during a horde.
- **Hold your ground.** Clear your area before 18:00 and stay alive, and fewer
  zombies rise there each night: 5, 4, 3, 2, 1. Leave or die there and it slips.
- **Hordes grow with you.** Night 7 is the smallest. Every two hordes you hold add a
  zombie per wave, and at the end you see how you did.
- **The cure is reachable alone.** One pot of Mycobiotic now makes three doses.
- **Your body wakes by day too.** Come within 40 blocks of where it fell.
- **World settings count.** The monster grace timer and "creatures never hostile"
  now apply to zombies.
- **Four new handbook pages** explain all of this in game.
- **Big servers:** areas share the zombie limit fairly, horde waves arrive over a few
  seconds, storage grows with your players, and saves stay small.
- Admins: new `/zombieconfig` names are in QUICKSTART.md, among them `heldground`,
  `hordegrowth`, `daysettle`, `sleepdanger`, `worldmonstersettings`,
  `hordeclaims`, `storedperplayer`, `activeperplayer`.

# 2.9.0 — survivor zombies plus the migration updates (unreleased)
- **When you die, your body rises as a survivor zombie** that looks like you,
  wears your clothes and armour and carries your hotbar and backpacks. Kill it
  to get everything back. It lies there for 15 seconds before it gets up. A
  death while infected always rises. Survivor zombies are never deleted: away
  from players they go dormant whole and wake where they were. This replaces
  the 2.6 turned players; turned zombies already in a world still load and
  drop their things.
- Includes everything from 2.7.0 (fires and hunting draw zombies) and 2.8.0
  (fairer migration, smoother 18:00) below.
- Admins: `/zombieconfig survivorzombies`, `infectedsurvivors`,
  `survivorclothing` and `survivorrise` replace `turnedplayers` and `turnedgear`.

# 2.8.0 — fairer migration, smoother 18:00 (unreleased)
- **Bells no longer feed the horde.** Bells add noise once per area per evening,
  and the "overrun" ring adds none.
- **Only your animals count as livestock.** Wild herds no longer attract zombies.
- **Only real hunting is noise.** Killing drifters, locusts, wolves or bees
  makes no noise.
- **Abandoned settlements go quiet.** Leave a settlement with no stronghold and
  nobody there for about 10 days and it stops pulling zombies; come back or
  place a stronghold and the pull returns.
- **Creative builders make no noise.**
- **Big servers:** the 18:00 migration check is now spread over a few seconds
  instead of one spike, and a crowd of players in one place adds at most +0.30
  attraction (`/zombieconfig presencecap`).

# 2.7.0 — fires and hunting draw the dead (unreleased)
- **Fires attract zombies.** A campfire, clay oven, bloomery, pit kiln or burning
  coal pile still lit at sunset pulls zombies toward that area (each fire counts,
  up to three). Let it burn out before dusk to stay quieter.
- **Hunting makes noise.** Every animal you kill adds a little to your area's
  noise, like building does.
- Admins: `/zombieconfig firebonus 0` turns fire attraction off.

# 2.6.1 — players who turn, fixed (unreleased)
- **Any death while infected turns you**: the infection, a zombie's bite, a fall.
  Before, only the infection's own damage did, so being finished off by a zombie
  was a normal death.
- The server log now says, for every infected death, whether the player turned
  and why not if they didn't.

# 2.6.0 — players who turn (unreleased)
- **If the infection kills you, you rise as a zombie.** It wears your name, stands
  where you died and carries everything you had: hotbar, backpacks and, by
  default, your worn clothes and armour. Kill it to get it all back. It never
  wanders off into the unseen population or despawns, so it is there until
  someone puts it down.
- Worlds set to keep inventory on death keep your things; your zombie still rises.
- Admins: `/zombieturned` lists turned players and where they were last seen.
  `/zombieconfig turnedplayers off` turns the feature off; `turnedgear off` leaves
  worn clothing and armour with the player.

# 2.5.0 — zone pins (unreleased)
- **Zone pins for admins:** `/zombiepin add <name> safe|threat|epicenter [radius]`
  marks the area around you. Safe areas get no new zombies, wake-ups or horde
  waves, and stored zombies can't wander in. Threat and Epicenter areas get more
  zombies, more special zombies and occasional Alphas. See `/zombiepin list`.
- **Sharpened stakes** now face the direction you're looking when you place them.
- **Rot Concentrate** costs 24 Rot again (6 in each pot slot), as in 2.0.9.
- Back up your world first: 2.5 saves can't be opened by older versions.

# 2.4.0 — server stability and performance (unreleased)
- **Crash-proofing:** if anything in the mod goes wrong, it is logged and skipped
  instead of stopping the server. Repeated errors are summarised, not spammed.
- **Smoother AI work:** zombie path searches and scans are spread evenly across
  each second, and zombies wait instead of piling up path searches when the
  game's pathfinding queue is busy. Large hordes should cause fewer lag spikes.
- No gameplay or save changes.

# 2.3.0 — the horde creature (unreleased)

- **Hordes that look like hordes.** Where 15 or more zombies have gathered unseen, ten of them can now rise together at night as one shambling crowd. It has 200 health: every 20 damage one zombie in the crowd collapses, until the last one falls and leaves a corpse. A full crowd hits twice as hard as one zombie, breaks through walls and 1-wide doors, and each hit counts as a bite. If you walk away, the survivors melt back into the area's hidden population.
- **Special zombies look special again.** Grabbers are tall with long arms, Hive Zombies wear a beehive for a head, Screamers have long necks and Bloaters are wide, as in the original mod, now with the new zombie face and clothes in each type's own colour.
- Admins can spawn a horde from the creative menu (Spawn Zombie Horde) or with `/zombiespawn horde`. Turn the feature off with `/zombieconfig hordeentity false`.

---

# 2.2.2 — new zombie look, reusable Bitter Poultice (unreleased)

- **New zombie look.** Zombies keep their original body and animations, with a new face and clothes: grey skin, sunken staring eyes, a gaping mouth with crooked yellow teeth, a striped shirt, leather shoulder pads, a dirty apron, torn dark trousers and big pale hands. Each type has its own colour: Grabbers are green, Hive zombies straw-yellow, Screamers mauve, Bloaters olive, and Alphas are near-black with glowing red eyes.
- **Bitter Poultice: up to 3 per infection.** You can now use up to three Bitter Poultices on one infection, at least 24 in-game hours apart. Each one still delays the infection (and the window to start the cure) by 1.5 days, so three buy 4.5 days. It still won't work once you've started the Mycobiotic Cure.
- **You can hear sieges.** When a zombie strikes a reinforced block, you now hear the block's breaking sound even if the block holds.

---

# 2.2.1 — fixes (unreleased)

- **Your world is safer.** Stopping the server or quitting single-player now saves the zombie population and town records; before, up to 5 minutes of changes could be lost. A typo in a config file no longer wipes zombies: the broken file is ignored (defaults used), named in the log and left untouched until you fix it.
- **Gates and trunks are safe from sieges.** Zombies no longer break a whole 2-wide gate or spill a trunk by hitting its second half.
- **Locks hold.** Horde zombies don't open padlocked, barred or story-locked doors, and you now hear doors they open. Zombie damage no longer removes padlocks from reinforced doors.
- **Grabbers, Screamers and Hive Zombies fit through doors.** They no longer get stuck at 2-block doorways.
- **Bonfires.** Breaking a bonfire gives back the unlit starter (and any firewood you loaded). A burning bonfire no longer becomes a light that never goes out.
- **Rot Concentrate is cheaper.** One Rot in each pot slot (4 total) makes one; up to 6 per slot makes six. It needed 24 Rot before.
- **Unstable ground works.** Special zombies are now noticeably more common where temporal stability is low (up to 2.5×), and unstable zones gain a few stored zombies at sunset (at most 20 world-wide per sunset).
- **Zombieween** no longer stops wandering zombies from being stored afterwards.
- Zombie moan and grunt volume settings now change volume (they changed pitch). The eye bandage mutes all your hurt sounds. Deaths name the zombie type instead of "a wild animal".

---

# 2.2.0 — weather and temporal instability (unreleased)

- **Bitter Poultice (emergency stabilizer).** Craft a horsetail poultice with rot and charcoal or sulfur powder. Used while infected and before you start the Mycobiotic Cure, it buys 1.5 extra in-game days for both the cure window and the deadline, but leaves you very drunk. Only one works per infection.
- **Rain hides you.** In rain, zombies notice you from only three quarters as far, and noise from busy zones carries less at sunset.
- **Temporal storms stir the dead.** During a storm, zombies sense you from further away, and stored zombies can rise at any hour (torch light still protects you).
- **Unstable ground breeds horrors.** Where temporal stability is low, special zombies are up to 2.5× more common, and deeply unstable zones slowly fill with stored zombies at each sunset.

---

# 2.1.0 — counterplay and zone ecology (unreleased)

- **Infection pauses while you're offline.** Logging out no longer eats your cure window: when you return, every infection deadline moves forward by the time you were away. Admins: `InfectionPauseWhileOffline`.
- **Hordes arrive on time.** At 17:55 the opening wave no longer fails because of twilight. Only torches, lanterns and other block light keep horde zombies from appearing next to you. Admins: `HordeSpawnIgnoreSunLight`.
- **The dead come home first.** A zone now wakes its stored (dormant) zombies before it creates new ones. Admins: `/zombieconfig dormantfirst off` restores the old order.
- **Screamers wind up.** After its scream a Screamer stands still for 2 seconds. Kill it in that window and no reinforcements come.
- **Bloaters eat reinforcement.** A Bloater that dies near your walls strips 30 reinforcement from blocks within 3 blocks. It never breaks blocks, and claimed land is safe.
- **Noise draws the dead.** Building, digging and ringing bells make a zone a little louder at the next sunset; the noise fades each day.
- **Alphas lead packs.** A migrating Alpha brings up to 5 stored zombies with it.
- **Read the bell.** Right-click a watchtower bell to hear how restless the dead are nearby and which way they gather.
- Fixed item descriptions for Rot Concentrate (4 Rot per concentrate, one in each pot slot) and the Rot Covered Tunic (16 raw Rot).

---

# 2.0.10 — stability update (unreleased)

Gameplay changes:

- **Corpse loot:** zombies now drop **1 rusty gear** (`game:gear-rusty`) instead of a small raw hide. Rot, bones, the Alpha funeral-mask chance and Bloater rot are unchanged. A server that had customised `CorpseSmallHides` keeps that number as `CorpseRustyGears`.
- **Mycobiotic Cure recipe:** Mycobiotic + a clean bandage **or** a horsetail poultice (reed or linen).
- **Settings without restarts:** `/zombieconfig <name> <value>` now takes effect immediately (and is still saved). New names: `protectclaims`, `normalhits`, `alphahits`, `curedoses`, `doseinterval`, `attackdamage`, `detectionrange`, `hordeblockbreakchance`, `deathalpha`.
- **QUICKSTART.md:** a one-page guide to commands and the most useful settings is now included in the mod ZIP.
- **Less chat spam:** bites no longer post a "Zombie wound: n/4" counter. Getting infected sends one message: *You have acquired the trait: Zombie infection*.
- **Traits tab:** while infected, your character dialog's Traits tab shows "Zombie infection" with the time left to start the cure (or your dose progress and next dose) and the fatal countdown.
- **Infection:** you have **2 in-game days** after infection to take the first Mycobiotic Cure dose (`CureStartWindowDays`). Start in time and the course can always be finished: while you keep dosing, death is postponed to *first dose + 6 days*. After the 2-day window the cure is refused (and not consumed); untreated infection is still fatal after 7 days. `/zombieinfection` shows the time left to start.

Fixes:

- Strongholds, bells and stone paths destroyed by zombies (or removed by explosions/other mods) no longer leave "ghost" records that kept attracting hordes and reinforcing new blocks.
- Zombies give up on a rot-concentrate pile they cannot reach after 15 seconds without progress and ignore it for 60 seconds, instead of ignoring players forever.
- The migration "conservation" safety check now really compares stored dormant counts (it could never trigger before) and repairs a drifted counter.

Performance:

- Ground-storage piles no longer each run a 2-second timer to look for bait; the bait index updates from inventory events.
- The sunset industry check reads the block entities of loaded chunks instead of ~300,000 individual blocks per zone. Forges, anvils and *active* charcoal pits count; finished charcoal piles no longer do.

Configuration cleanup:

- Removed 34 settings that had no effect (including `DormantWakeOnlyInSameZone`, which was advertised as restoring a 5-chunk wake radius but did nothing). Old values are ignored and dropped the next time the server rewrites its config.
- `DEFAULT-*.json` and `CONFIG-REFERENCE.md` are regenerated from the source and now match the real defaults.

---

# 2.0.9 STABLE — Zombieween dormant event

- Added admin-only `/zombieween` (`controlserver` privilege), callable by console or an admin player.
- Adds five dormant normal zombies to each recorded generated/loaded 96×96-block Last Watch zone. No immediate world entities, spawn queues, terrain loads or new terrain generation.
- Records generated/loaded chunk-column zones in the saved Last Watch zone index; old saved zone states, dormant-population zones, and current player zones are included too. Historical zones that have never loaded since 2.0.9 and have no saved Last Watch activity cannot be discovered from the public engine API; visit/reload them first if desired.
- The admin event bypasses `DormantPopulationCap` to ensure five per zone. All existing activation, ambient, active zombie, light, time and claim constraints still apply. Subsequent normal dormant additions remain capped as configured.
- Every currently online player receives a stack of two `seventhnightzombies:mycobioticcure`. If inventory insertion fails, uninserted doses drop at the player's location rather than being destroyed.
- Event is additive/repeatable; immediately saves dormant counts and generated-zone records. No automatic one-time lock.
- Preserves the rot concentrate pile and lure fixes from 2.0.9-rc.1.
- Stable release: packaging/version and Windows upgrade handling updated; gameplay identical to 2.0.9-rc.2.

---

# 2.0.9-rc.1 — rot concentrate lure restored

The 2.0.8 release contained rot concentrate as a plain item. The floor-placement behavior and lure implementation had remained in the earlier branch. Both are restored here without reverting the current traps, variants, or bell.

## Use

1. Replace the previous mod ZIP on the server and all clients, then restart.
2. Hold Rot Concentrate. Hold your sneak key (Shift by default) and right-click the top of a solid floor to create a vanilla ground-storage pile. Existing concentrate stacks work; no recrafting is needed.
3. Zombies in the same dimension within 32 blocks prioritize the pile over ordinary chasing. Discovery may take about three seconds.
4. At the pile, zombies eat one concentrate per pile every two seconds, even with several zombies present. They must be close enough and have an unobstructed bite path.
5. Once the concentrate is gone, zombies return to their normal targeting behavior. Empty piles disappear; any unrelated stored items remain.

Vanilla ground storage owns the inventory, saves and player access checks. Only loaded bait piles are indexed; unload/removal clears them and reloading restores discovery. No persistent zombie ID ledger is added for the lure. Variant movement speeds are retained.

The current 30-second stake countdown and vanilla-style watchtower bell remain in this release.
