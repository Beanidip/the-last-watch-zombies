# Playtest 1: everything changed in 2.0.10, 2.1, 2.2, 2.2.1 and 2.2.2

Use this with `thelastwatchzombies_2.2.2.zip` (built from
`feature/2.2.2-zombie-model`). Each test says what to set up, what to do,
and what you should see. Tick the box when it passes; write down anything that
doesn't, along with what `/lastwatch` or `/zombieinfection` said and any
`seventhnightzombies` lines in the server log.

The older features (spawning, hordes, migration, sieges, traps and so on) are in
**Playtest 2** (`docs/PLAYTEST_2_CORE_FEATURES.md`). For 2.10.0 start with **Playtest 3**
(`docs/PLAYTEST_3_FAIR_PLAY.md`).

---

## 0. Before you start

- [ ] **Back up your world.** A world opened with 2.1 or 2.2 is saved in a newer
      format that 2.0.x refuses to load. Test on a copy.
- [ ] Remove any older The Last Watch Zombies ZIP from `Mods` on the server and on
      every client, then copy in `thelastwatchzombies_2.2.0.zip`. Everyone must
      have the same file.
- [ ] Best setup: a dedicated server with two players. **P1** is an admin, **P2**
      is a normal player. Several tests need the server to keep running while a
      player is offline, which single-player can't do.
- [ ] Both testers in Survival: `/gamemode survival`. Zombies ignore Creative and
      Spectator players. Switch to `/gamemode creative` only when you need to
      build or fly, then switch back.
- [ ] Every `/zombieconfig` change is saved to the config file **and** applies
      immediately. Section 9 lists everything to put back when you're done.

### Handy vanilla commands

| Command | What it does |
|---|---|
| `/time set 17:50` | Jump to a time of day (24-hour, or words like `night`, `midnight`, `sunrise`, `sunset`) |
| `/time add 1 day` | Skip forward (`minutes`, `hours`, `days`; decimals work, e.g. `/time add 2.1 days`) |
| `/weather setprecip 1` | Heaviest rain, held until reset. `0` = no rain but clouds; `-1` = clear sky |
| `/weather setprecipa` | Put the weather back on automatic |
| `/nexttempstorm` | Days until the next temporal storm; `/nexttempstorm now` starts one |
| `/giveitem <code> [amount]` | Give yourself an item, e.g. `/giveitem seventhnightzombies:mycobioticcure 6` |
| `/giveblock <code> [amount]` | Give yourself a block, e.g. `/giveblock seventhnightzombies:stronghold 1` |
| `/gamemode survival` / `creative` | Switch your own game mode |

### Item and block codes you'll want

| Thing | Code |
|---|---|
| Rot | `game:rot` |
| Rusty gear | `game:gear-rusty` |
| Clean bandage | `game:bandage-clean` |
| Horsetail poultice (reed / linen) | `game:poultice-reed-horsetail`, `game:poultice-linen-horsetail` |
| Honey-sulfur poultice (must NOT work in the cure) | `game:poultice-reed-honey-sulfur` |
| Charcoal / sulfur powder | `game:charcoal`, `game:powder-sulfur` |
| Mycobiotic / Mycobiotic Cure | `seventhnightzombies:mycobiotic`, `seventhnightzombies:mycobioticcure` |
| Bitter Poultice | `seventhnightzombies:bitterpoultice` |
| Rot Concentrate | `seventhnightzombies:rotconcentrate` |
| Strongholds (wood / copper / iron) | `seventhnightzombies:strongholdwood`, `seventhnightzombies:stronghold`, `seventhnightzombies:strongholdiron` |
| Watchtower bell | `seventhnightzombies:watchtowerbell` |
| Plumb and square (shows reinforcement) | `game:plumbandsquare` |

---

## 1. Command cheat sheet (all mod commands)

**Player commands** (anyone):

| Command | What it shows |
|---|---|
| `/zombiehorde` | Next horde night and time, how often hordes come, active zombies / cap |
| `/zombieinfection` | Your infection: doses taken, time left to start the cure or until the next dose, time until it kills you |

**Admin commands** (`controlserver`):

| Command | What it does |
|---|---|
| `/zombiehordestart` | Start a horde now |
| `/zombiepause` / `/zombieunpause` | Stop / resume **all** new zombies (saved with the world). Existing ones keep moving |
| `/zombiespawn <type>` | Spawn one `normal`, `alpha`, `grabber`, `hive`, `screamer` or `bloater` 4–10 blocks away (ignores time, light and quotas) |
| `/snspawn` | Spawn one zombie 3 blocks east, random type roll |
| `/snambienttest` | Try one real ambient spawn in your zone; on failure lists why (light, claims, ground, …) |
| `/snambientreset` | Reset your zone's ambient count for today (testing only) |
| `/snspawnstatus` | Explain whether spawning can happen here right now |
| `/lastwatch` | Your zone: active and stored zombies, ambient used today, wakes today, spawn status, paths, deaths, strongholds, bells, bonfires |
| `/zombiemap` | Toggle the admin map overlay, then close and reopen the map (M) |
| `/zombiecycle` | Run a migration now (doesn't reset daily counts) |
| `/snseed` | Store 10 zombies in your zone |
| `/snseedneighbor` | Store 10 zombies in the zone to the east |
| `/zombieween` | +5 stored zombies in every known zone, 2 cures per online player |
| `/zombieconfig list` | List the 70 short setting names |
| `/zombieconfig <name>` | Show the running and saved value |
| `/zombieconfig <name> <value>` | Change a setting, saved and applied immediately |
| `/zombiediagnostics on` / `off` | Performance counters on/off (live) |
| `/zombieperf` | Print performance counters |

`QUICKSTART.md` inside the mod ZIP lists the most useful settings with defaults.

---

## 2. 2.0.10 changes

You've already confirmed most of these in game; re-check them quickly on the new
build.

### 2.1 Corpse loot: rusty gears instead of hide
- [ ] `/zombiespawn normal`, kill it, wait about 30 seconds by the corpse.
      **Expect:** a red dust puff, then **3 rot, 2 bones, 1 rusty gear**. No raw hide.
- [ ] `/zombieconfig rustygears 3`, kill another. **Expect:** 3 rusty gears.
      Put it back: `/zombieconfig rustygears 1`.

### 2.2 One chat message on infection
Tip: `/zombieconfig normalhits 1` makes a single bite infect you (put it back to 4 afterwards).
- [ ] Let a normal zombie bite you 4 times within 60 seconds.
      **Expect:** no "Zombie wound 1/4, 2/4 …" messages, then exactly one line:
      *"You have acquired the trait: Zombie infection. See Character > Traits."*
- [ ] Alpha (`/zombiespawn alpha`): 2 bites infect, same single message.

### 2.3 Infection in the Traits tab
- [ ] While infected, open the character dialog (C) → Traits.
      **Expect:** a red **Zombie infection** line after your class traits, saying
      how long you have to start the cure and when it becomes fatal.
- [ ] After one cure dose, reopen Traits. **Expect:** "treatment 1/6 doses, next dose in …".
- [ ] **P2 on a remote client** checks the same thing (the server sends the numbers).
- [ ] After you're cured or respawn, the line is gone.

### 2.4 Two-day window to start the cure
- [ ] Get infected. `/time add 1.9 days`, take a cure dose. **Expect:** accepted.
      Then dose once per in-game day (`/time add 1 day` between doses) until 6/6.
      **Expect:** cured, and you never die even though the 7-day deadline passed
      during treatment.
- [ ] New infection. `/time add 2.1 days`, try a dose. **Expect:** refused, the
      cure stays in your hand, `/zombieinfection` and Traits say it's too late.
      `/time add 5 days` → you turn (die).
- [ ] `/zombieconfig curestartwindow 3` changes the window live. Put back to 2.

### 2.5 Horsetail poultice in the cure recipe
- [ ] Crafting grid, Mycobiotic + clean bandage → Mycobiotic Cure.
- [ ] Mycobiotic + reed horsetail poultice → Cure.
- [ ] Mycobiotic + linen horsetail poultice → Cure.
- [ ] Mycobiotic + honey-sulfur poultice → **nothing** (must not craft).

### 2.6 Ghost strongholds removed (#7)
- [ ] In an unclaimed area place a copper stronghold. `/lastwatch` shows strongholds 1.
- [ ] Let zombies break it during a siege (or break it yourself).
      **Expect:** `/lastwatch` shows strongholds 0 straight away, and new blocks
      placed in the zone are no longer auto-reinforced (check with plumb and square).
- [ ] Blow one up or remove it with a world-edit tool. **Expect:** it's dropped
      at the next sunset or the next block placed in that zone.

### 2.7 Unreachable bait (#12)
- [ ] Sneak + right-click the ground with Rot Concentrate to place a pile, then
      wall it in completely (no gaps). Bring a zombie nearby.
      **Expect:** it tries for the bait, gives up within about 15 seconds, and
      hunts you again. It ignores that pile for about 60 seconds, then may try again.
- [ ] Reachable bait still works: zombies go to it, eat 1 every 2 seconds, then
      come back for you.

### 2.8 Live `/zombieconfig`
- [ ] At night with zombies spawning: `/zombieconfig activecap 5`.
      **Expect:** spawning stops at 5 active zombies right away, with no restart.
- [ ] `/zombieconfig activecap` shows the same running and saved value.
- [ ] Restart the server → still 5. Then put it back: `/zombieconfig activecap 250`.
- [ ] Linked settings fix each other: `/zombieconfig spawnmindistance 60` also
      raises the max distance (check `/zombieconfig spawnmaxdistance`). Put back
      to 20 and 48.
- [ ] `/zombiediagnostics on`, wait a minute, `/zombieperf` prints numbers;
      `/zombiediagnostics off`.
- [ ] Try a nonsense value, e.g. `/zombieconfig activecap banana` → clear error,
      nothing changed.

### 2.9 New `/zombieconfig` names
- [ ] Each of these shows a value: `protectclaims`, `normalhits`, `alphahits`,
      `curedoses`, `doseinterval`, `attackdamage`, `detectionrange`,
      `hordeblockbreakchance`, `deathalpha`.

### 2.10 QUICKSTART in the ZIP
- [ ] Open the ZIP: `QUICKSTART.md`, `CONFIG-REFERENCE.md` and `UPDATE-NOTES.md`
      are there and read sensibly.
- [ ] First start of a new world creates both config files (main and advanced)
      in `ModConfig`.

---

## 3. 2.1 changes

### 3.1 Infection pauses while you're offline
Needs a dedicated server (the clock must keep running while P1 is away).
- [ ] P1 gets infected and notes `/zombieinfection` (time left to start the cure).
- [ ] P1 logs out. P2 (or the console) runs `/time add 1 day`. P1 logs back in.
      **Expect:** P1's `/zombieinfection` and Traits show the **same** time left as
      before logging out (the deadlines moved forward by the day spent offline).
- [ ] Same with a dose taken first: "next dose in …" is also unchanged after the
      offline day.
- [ ] `/zombieconfig infectionpauseoffline off`, repeat. **Expect:** the day
      offline now counts against P1. Put it back: `on`.

### 3.2 Horde opening wave at 17:55 (twilight)
- [ ] `/zombiehorde` to see the next horde night. Skip to that day and
      `/time set 17:50`, stand on open ground.
      **Expect:** at 17:55 the raven and the announcement, and the opening wave
      appears within seconds even though it's still twilight.
- [ ] Repeat standing in a brightly lit area (many torches or lanterns all
      around). **Expect:** no horde zombies spawn inside the lit area; they
      appear in the dark beyond it.
- [ ] `/zombieconfig hordeignoresunlight off` → the twilight wave may be delayed
      until it's darker (old behaviour). Put it back: `on`.
- [ ] Quick version: `/zombiehordestart` any evening.

### 3.3 Stored zombies wake before new ones
- [ ] At night, in a dark unclaimed spot: `/snambientreset`, then `/snseed`.
      Stay in the zone, run `/lastwatch` every 10 seconds.
      **Expect:** "dormant this zone" falls (up to 3 per 5 seconds) while "new
      ambient spawns" stays at 0/5. Only after the stored ones are gone do new
      ambient zombies start counting up.
- [ ] `/zombieconfig dormantfirst off`, `/snambientreset`, `/snseed` again.
      **Expect:** the old order (5 new ambient zombies first, then stored ones
      wake). Put it back: `on`.

### 3.4 Screamer wind-up
- [ ] `/zombiespawn screamer` where you can see it. **Expect:** it screams on
      first sight and stands still for about 2 seconds.
- [ ] Kill it during those 2 seconds (strong weapon helps; it has 18 HP).
      **Expect:** no zombies are summoned.
- [ ] Let another one finish its scream. **Expect:** up to 10 normal zombies
      appear nearby over the next minute (none in claims, none while paused).

### 3.5 Bloater strips reinforcement
- [ ] In an unclaimed zone, place a copper stronghold, then build a short wall.
      Check a wall block with plumb and square: reinforcement 50.
- [ ] `/zombiespawn bloater`, lure it next to the wall, kill it.
      **Expect:** blocks within 3 blocks of where it died drop to 20
      reinforcement; **no block is destroyed**; the owner shown stays you.
- [ ] Do it again by a claimed wall. **Expect:** no change.
- [ ] `/zombieconfig protectreinforced on`, repeat. **Expect:** no change. Put it back: `off`.
- [ ] `/zombieconfig bloaterreinforcementdamage 0` → no stripping. Put back to 30.

### 3.6 Zone noise
Hard to see directly; this is a "feels right" check.
- [ ] Spend a while placing and breaking lots of blocks in one zone, then
      `/zombiecycle` a few times with stored zombies nearby (`/snseedneighbor`).
      **Expect:** zombies drift toward the noisy zone more than toward a quiet one.
- [ ] Over the next few sunsets, with no building, the pull fades.

### 3.7 Alpha-led packs
- [ ] Stand in zone A: `/snseed`, then `/zombiespawn alpha`. Walk more than 64
      blocks away (into the next zone, chunks still loaded) and wait about 5 real
      minutes, so the Alpha goes into storage in zone A.
- [ ] From the neighbouring zone, `/zombiecycle` several times, checking
      `/zombiemap` (reopen M each time) or `/lastwatch` in both zones.
      **Expect:** when the Alpha moves, a group of up to 5 normals moves with it to
      the same zone. The global stored total never changes.

### 3.8 Ring the bell (inspection)
- [ ] Place a watchtower bell, right-click it in a zone with nothing stored.
      **Expect:** *"The bell hangs still. The land around the watchtower is quiet."*
- [ ] `/snseed` once (10 stored) → *gathering*. `/snseed` twice more (30) →
      *overrun*. With a few stored zombies only → *restless*.
- [ ] `/snseedneighbor` and inspect from the zone to the west.
      **Expect:** a second sentence pointing **east**. No numbers anywhere.
- [ ] Spam-click: at most one message every 2 seconds.

### 3.9 Corrected descriptions
- [ ] Handbook/tooltip for the Rot Covered Tunic says it's made with 16 raw Rot
      (not Rot Concentrate).
- [ ] Rot Concentrate's description matches the cooking recipe (4 rot, one per
      pot slot, per concentrate). Since 2.2.1 the pot really behaves that way;
      see §4A.6.
- [ ] Watchtower bell tooltip mentions right-clicking it.

---

## 4. 2.2 changes

### 4.1 Bitter Poultice
- [ ] Craft it (any order in the grid): horsetail poultice + rot + **charcoal**.
      And again with **sulfur powder** instead of charcoal.
- [ ] Healthy, right-click it. **Expect:** "You are not infected." and you keep it.
- [ ] Infected, untreated: note Traits, then right-click it.
      **Expect:** both deadlines (start the cure, fatal) move 1.5 days later, a
      confirmation message, and heavy drunk effects (sway, blur, slurred chat).
- [ ] (2.2.2) Right away, use a second one. **Expect:** *"Your body is still
      reeling from the last stabilizer. Wait about 24 more in-game hour(s)."*,
      kept. `/time add 1 days`, then use it. **Expect:** accepted, deadlines
      another 1.5 days later, chat says "Stabilizers used: 2/3".
- [ ] (2.2.2) `/time add 1 days`, use a third. **Expect:** accepted (3/3),
      deadlines 4.5 days later than with no poultice. `/time add 1 days`, try a
      fourth. **Expect:** *"Your body cannot take another stabilizer for this
      infection."*, kept.
- [ ] New infection, take one cure dose first, then try the poultice.
      **Expect:** *"Treatment has already begun; a stabilizer will not help now."*, kept.
- [ ] Past the 2-day window but before death: the poultice can reopen the
      window (the whole infection moves 1.5 days later).
- [ ] After you're cured or respawn, a new infection can use a poultice again.
- [ ] `/zombieconfig stabilizerdays 3` → the next one adds 3 days. Put back to 1.5.

### 4.2 Rain hides you
Zombies normally notice you within 32 blocks; in rain that drops to 24.
- [ ] Spawn a zombie, get it to lose you and wander. In clear weather walk to
      about 28 blocks from it (not sneaking). **Expect:** it comes for you.
- [ ] `/weather setprecip 1` (heavy rain), repeat at 28 blocks.
      **Expect:** it doesn't notice you until about 24 blocks.
      `/weather setprecipa` afterwards.
- [ ] `/zombieconfig raindetection 1` → rain makes no difference. Put back to 0.75.

### 4.3 Temporal storms
- [ ] `/nexttempstorm now`. **Expect:** zombies notice you from further away
      (about 48 blocks instead of 32).
- [ ] At **midday**, stand in a dark-ish unclaimed spot: `/snseed`, then
      `/nexttempstorm now`. **Expect:** the stored zombies start waking during
      the storm even though it's daytime; `/lastwatch` spawn status mentions the
      storm.
- [ ] They don't wake inside torch light, in claims, or while `/zombiepause` is on.
- [ ] `/zombieconfig stormwakesdormant off` → no daytime wakes during a storm.
      Put it back: `on`. `/zombieconfig stormdetection 0` → no range bonus. Put back to 16.

### 4.4 Unstable ground (recalibrated in 2.2.1)
Where your temporal stability bar drains (ground stability below 1.0), special
zombies become more common, up to 2.5× the normal odds on the most unstable
surface ground (0.8). Explored zones whose centre is below 0.9 slowly gain stored
zombies at sunset: +1 per zone per sunset, at most 10 per zone and at most 20
across the whole world per sunset.
- [ ] In an area where your stability bar drains, watch natural spawns over a
      night or two. **Expect:** noticeably more Grabbers, Hive zombies, Screamers
      and Bloaters than on stable ground. To make it obvious:
      `/zombieconfig unstablevariantmult 10` (put back to 2.5).
- [ ] `/zombiespawn …` isn't affected (it always spawns the type you ask for).
- [ ] After a few real sunsets in an unstable explored zone, `/lastwatch` there
      shows stored zombies you didn't seed, growing by 1 per sunset up to 10.
- [ ] Zones whose stability wasn't measured (first visited during a storm) are
      skipped until they've been measured outside a storm.
- [ ] `/zombieconfig riftleak off` stops that. Put it back: `on`.

---

## 4A. 2.2.1 release-blocker fixes

Use a throwaway copy of a world for 4A.1 and 4A.2.

### 4A.1 Clean stop keeps mod data
- [ ] Place a wooden stronghold, then within 5 minutes stop the server cleanly
      (`/stop`, or quit single-player).
- [ ] Restart. **Expect:** `/lastwatch` in that zone still lists the stronghold.
      In 2.2.0 and earlier it was lost (and stored zombies could duplicate).
- [ ] Also: lure a zombie away so it goes into storage, stop within 5 minutes,
      restart. **Expect:** the stored count is the same as before the stop.

### 4A.2 Broken config file
- [ ] Stop the server. In `ModConfig/thelastwatchzombiesconfigmain.json`, add a
      stray comma or change a number to `"abc"`, then start the server.
- [ ] **Expect:** an error in the server log naming that file; zombies already
      in the world are still there and still move (no "Will remove from chunk,
      sorry!" lines); the broken file is **not** rewritten (your typo is still
      there); the mod runs on default settings for that file.
- [ ] Fix the file and restart. **Expect:** your values are back.

### 4A.3 Sieges and doors
- [ ] Build a box with a 2-wide gate or a trunk in the wall, stand inside, and
      let zombies siege (a horde, or `/zombiehordestart`).
      **Expect:** they never break the gate or trunk; other wall blocks can break.
- [ ] During a horde, stand behind a padlocked door (plumb and square lock), a
      bar-locked door, and a normal door.
      **Expect:** the padlocked and bar-locked doors stay shut; the normal door
      opens and **you hear it open**.
- [ ] Reinforce a wall, let zombies hit it, then check with plumb and square.
      **Expect:** reinforcement goes down, you're still the owner, and a padlock
      on a reinforced door is still there.
- [ ] Bloater test (§3.5) again on a padlocked reinforced door: strength drops,
      lock stays.

### 4A.4 Tall zombies fit doorways
- [ ] `/zombiespawn grabber`, `/zombiespawn screamer` and `/zombiespawn hive`,
      then walk through a 1-wide, 2-high doorway and a 2-high tunnel.
      **Expect:** each follows you through instead of getting stuck. They should
      use the new 2.2.2 look (see 4B).

### 4A.5 Pit bonfire drops
- [ ] Break an unlit, empty pit bonfire. **Expect:** you get the pit bonfire back.
- [ ] Load it with firewood (not lit) and break it. **Expect:** pit bonfire plus
      the firewood.
- [ ] Light it and break it while burning. **Expect:** only the unlit pit bonfire,
      no glowing item in your inventory. Middle-click on any bonfire picks the
      unlit one.

### 4A.6 Rot Concentrate recipe
- [ ] Put 1 Rot in each of the 4 cooking-pot slots and cook.
      **Expect:** 1 Rot Concentrate. With 6 Rot per slot: 6 concentrates.
      (2.2.0 needed 6 per slot, 24 Rot, for one.)

### 4A.7 Zombieween and storage
- [ ] Run `/zombieween` on a world with many explored zones, then check
      `/lastwatch`. **Expect:** it shows natural stored zombies and event-seeded
      ones separately.
- [ ] Afterwards, lure zombies far from players. **Expect:** they still go into
      storage (natural stored count rises) instead of being deleted.

### 4A.8 Sounds and death messages
- [ ] Listen to moans and hit grunts. **Expect:** clearly audible and at the
      usual pitch; `/zombieconfig` moan or hurt volume changes now change
      loudness, not pitch. (Moans are louder by default than in 2.2.0.)
- [ ] Wear the eye bandage and take light hits or poison. **Expect:** no hurt sound.
- [ ] Get killed by a zombie, an Alpha, a special zombie and Hive bees.
      **Expect:** the death message names the zombie type, not "a wild animal".

## 4B. 2.2.2 new zombie look and siege sound

Zombies are back on the original 2.0.9 body and animations, with the new face
and clothes painted on. The owner confirmed face-first walking on the
reworked model that was tried before; this body hasn't been checked in a game
client yet. If anything here looks wrong, a screenshot helps most.

### 4B.1 Each type looks right
- [ ] `/zombiespawn` each type (`normal`, `alpha`, `grabber`, `hive`, `screamer`,
      `bloater`) and look at them in daylight. **Expect:** the original
      zombie body and pose, with grey skin, deep dark eye sockets with cloudy
      eyes, a wide gaping mouth with gappy yellow teeth, no hat, no beard,
      a striped shirt, leather shoulder pads, a dirty apron on the front,
      dark trousers with grey rips, big pale hands and pale shoes. No knife,
      saw or shovel. Colours: normal grey-green, Grabber cool green,
      Hive straw yellow, Screamer mauve, Bloater olive, Alpha near-black with
      glowing red eyes. No purple/black "missing texture" squares.
- [ ] The creative-inventory spawn eggs (creature items) show the matching colour.

### 4B.2 Facing and animations
- [ ] Let a zombie chase you, then step sideways so it turns. **Expect:** its
      face and apron always point the way it walks. It never
      walks sideways or backwards.
- [ ] Watch it stand still, walk and hit you. **Expect:** idle sway, a walking
      leg swing, and an arm swing in front of it when it attacks.
- [ ] Kill one. **Expect:** it falls and lies flat on the ground, not floating
      above it or sunk into it. The corpse can still be harvested.
- [ ] Look at a zombie in the dark: the Alpha's red eyes stand out.

### 4B.3 Targeting box
- [ ] Hit each type in the head and the legs. **Expect:** your crosshair
      selects it over its whole body, and Grabber, Hive and Screamer are no
      harder or easier to hit than a normal zombie.

### 4B.4 Siege sound on reinforced blocks
- [ ] Reinforce a wall with a plumb and square, then let zombies hit it
      (`/zombiehordestart` makes them strike far more often). **Expect:** each
      strike that wears reinforcement plays the block's breaking sound (wood
      cracks, stone crunches) while the block stays up.
- [ ] Let them hit an unreinforced block until it breaks. **Expect:** the normal
      break sound once, when it breaks, and the block drops as usual.

## 4C. 2.3 horde creature

One creature drawn as a crowd of ten zombies, 200 health. Nothing here has
been seen in a game client yet; the model passed the engine's own loader and
animator in tests, and the creature spawned on a real 1.22.7 server.

### 4C.0 Special zombies have their own bodies again
- [ ] `/zombiespawn grabber`, `hive`, `screamer` and `bloater` (or use the
      spawn items in the creative menu). **Expect:** the original 2.0.9
      shapes: the Grabber tall with a long body and long arms, the Hive
      Zombie with a beehive for a head, the Screamer with a long neck, the
      Bloater with a wide torso. Each wears the new face (except the Hive
      Zombie, whose head is the beehive) and clothes in its own colour:
      Grabber green, Hive straw yellow, Screamer mauve, Bloater olive. No
      purple/black squares; the beehive shows the game's reed skep texture.
- [ ] Watch each walk and attack. **Expect:** face and apron point the way
      they walk; the Grabber uses its own longer stride.
- [ ] Kill a Bloater. **Expect:** its corpse lies on the ground, not half
      sunk into it.
- [ ] Lead a Grabber or Screamer through a 2-high door. **Expect:** it gets
      through (its head may clip the top of the doorway; that's only visual).

### 4C.1 Spawn and look
- [ ] Open the creative menu's creatures tab. **Expect:** a "Spawn Zombie
      Horde" item next to the other zombie spawn items; using it spawns a
      horde at full health.
- [ ] `/zombiespawn horde` at night. **Expect:** a crowd of ten grey-green
      zombies 5–11 blocks away, all facing the way they walk, stepping out of
      time with each other and jostling a little. No purple/black squares.
      Chat names it "Zombie Horde". The server log has no "joint cap" error.
- [ ] Let it chase you and turn. **Expect:** the whole crowd turns and walks
      face-first; only the front few swing when it attacks.

### 4C.2 Bodies fall
- [ ] Hit it repeatedly (a spear or sword is fine). **Expect:** every 20
      damage one outer zombie collapses with a grunt and a blood puff and
      disappears; the crowd shrinks toward its centre. Bodies never come back.
- [ ] Watch its hits as the crowd shrinks. **Expect:** about 4 damage per hit
      at full strength, falling to a normal zombie's 2 once 5 or fewer remain.
- [ ] Kill the last one. **Expect:** one zombie corpse lies flat, with normal
      zombie loot after the usual delay. Nothing dropped earlier.
- [ ] `/zombiehorde` while it's alive. **Expect:** "Horde creatures: 1/4" and
      the active count includes its standing bodies.

### 4C.3 Bites, sieges and doors
- [ ] `/zombieconfig normalhits 1`, then let it hit you once. **Expect:** you
      are infected (its hits count as bites).
- [ ] Stand behind a 1-wide door or wall. **Expect:** it can't squeeze
      through and strikes the blocks instead (claims still protect them).
      A 2-wide gap lets it through.

### 4C.4 Forming from stored zombies
- [ ] At night, run `/snseed` twice (20 stored zombies in your zone) and
      check `/lastwatch`. Wait nearby. **Expect:** within a minute or two a
      horde rises 20–48 blocks away and `/lastwatch` shows 10 fewer stored;
      any remainder wakes as single zombies over time.
- [ ] Walk far away (over 64 blocks) for 5 minutes, come back and check
      `/lastwatch`. **Expect:** the horde has gone back into storage as its
      standing bodies (a horde that lost 3 returns 7).
- [ ] `/zombieconfig hordeentity false` and repeat the seeding. **Expect:**
      zombies only wake one by one. Set it back with `/zombieconfig hordeentity true`.

### 4C.5 Multiplayer
- [ ] With a second player watching, knock bodies off the horde. **Expect:**
      both players see the same number of bodies standing.

---

## 4D. 2.5 zone pins and Rot Concentrate

Back up the world first: once 2.5 saves, older versions refuse it.

- [ ] **Stakes:** place sharpened stakes while facing north, east, south and west; each points the way you faced. Break one: you get a stake that stacks with crafted ones. Zombies are still caught by every facing.
- [ ] **Rot Concentrate:** 6 Rot in each of the 4 cooking-pot slots makes one; 1 Rot per slot no longer works.
- [ ] `/zombiepin add home safe` at your base. `/lastwatch` shows `Pin: Safe (home)`; the spawn status says Safe.
- [ ] At night inside the Safe area: no new zombies appear, and stored zombies don't wake (`/snseed` next door, then walk in: they stay stored).
- [ ] `/zombiehordestart` while standing inside: horde zombies appear only outside the Safe area and walk in.
- [ ] Die inside the Safe area: the death Alpha can still appear (by design).
- [ ] `/zombiepin add hot threat 0` in another zone: `/lastwatch` shows spawns 1.5×; up to 8 new zombies per sunset there instead of 5.
- [ ] `/zombiepin add nest epicenter 2`: after the next real sunset `/lastwatch` at the centre shows 2 more stored zombies. `/zombiecycle` does **not** add any.
- [ ] `/zombiepin set nest strength 9` replies with 5 (clamped). `/zombiepin set home strength 2` is refused.
- [ ] `/zombiemap`, then open M: green border on Safe zones, orange on Threat, red on Epicenter with a thick outline on its centre; hover shows the pin line.
- [ ] Restart the server: `/zombiepin list` still shows every pin.
- [ ] `/zombiepin remove home`: stored zombies there start waking again at night.

## 4E. 2.6 players who turn

> **Superseded in 2.9.0:** survivor zombies replace turned players. Test them
> with `docs/TESTING.md` §M ("2.7 survivor zombies") instead; the `/zombieconfig turnedplayers` and
> `turnedgear` names below no longer exist. Keep this section only for old
> worlds that already contain 2.6 turned zombies.

Use a throwaway world. Quick infection: `/zombieconfig normalhits 1` and
`/zombieconfig fataldays 1` (the shortest allowed), then let a zombie bite you
once. Put a few marked items in your hotbar, a backpack with items
inside it, and wear some clothing.

- [ ] Let the infection kill you: `/time add 1.1 days` passes the deadline and
  the next infection tick (within a few seconds) is fatal.
  Chat says you have turned and walk with the dead. **No** items lie on the
  ground where you died.
- [ ] A zombie with your name above it stands where you died. No death Alpha
  appears.
- [ ] After respawning, chat tells you your body rose and must be hunted.
- [ ] `/zombieturned` lists you, the number of item stacks and a `/tp` command.
- [ ] Walk far away (or log out) so its chunk unloads, come back: it is still
  there, still named, and `/zombieturned` still lists it.
- [ ] Restart the server, come back: same.
- [ ] Kill it: every item comes back, including the backpack **with its
  contents** and your clothing. Nothing is doubled. `/zombieturned` no longer
  lists it.
- [ ] `/zombiepause`, then turn again: the zombie still appears and stays.
  `/zombieunpause` afterwards.
- [ ] Die infected some other way (fall damage, a zombie bite): you turn just
  the same (2.6.1).
- [ ] Die while **not** infected: normal death, items drop as usual, no turned
  zombie.
- [ ] If a death does not turn you, look in `server-main.log` for a line
  starting "The Last Watch Zombies:" with "turned" or "did not turn": it says
  why.
- [ ] `/zombieconfig turnedgear off`, turn again: you respawn still wearing your
  clothing; the zombie carries only the rest.
- [ ] `/zombieconfig turnedplayers off`: an infection death is an ordinary death.
- [ ] Optional: a world with death punishment "keep inventory": you keep
  everything, the zombie still rises but drops nothing.

Reset afterwards: `/zombieconfig normalhits 4`, `/zombieconfig fataldays 7`,
`/zombieconfig turnedplayers on`, `/zombieconfig turnedgear on`.

## 4F. 2.7 fires and hunting

`/lastwatch` now ends with "noise …, fires burning now N (+X attraction if
still lit at sunset)". `/zombiecycle` runs the sunset roll now.

- [ ] Light a campfire (fire pit) and keep it fuelled: `/lastwatch` shows
  "fires burning now 1 (+0.05 …)". Let it go out: back to 0.
- [ ] Light three or four fires (fire pit, clay oven, pit kiln): the count stops
  at 3 and the bonus at +0.15.
- [ ] A fire pit that has burned down to embers counts as 0.
- [ ] With zombies stored a zone or two away, keep fires lit over a few
  sunsets: more of them drift toward you than without (compare `/zombiemap`).
- [ ] Leave a fire burning, walk 200+ blocks away (chunk still loaded, e.g. a
  second player nearby), `/zombiecycle`: it still counts if you built or broke
  blocks there recently.
- [ ] Kill a few animals, `/lastwatch`: "noise" goes up by 0.010 each.
- [ ] `/zombieconfig firebonus 0`: fires stop counting. Set it back to 0.05.
- [ ] A big base with many block entities: no lag spike at 18:00 (`/zombieperf`).

## 4G. 2.8 migration fixes

- [ ] Two bells in one zone, migrants arrive: `/lastwatch` noise rises by 0.08
  once, not 0.16. With more than 30 stored zombies (3 rings, overrun), no noise.
- [ ] A wild herd of 11+ sheep in a zone with nobody there: no livestock bonus
  (`/zombiecycle` with verbose logging, or watch `/zombiemap`). Breed or tame
  animals: they count.
- [ ] Kill a wolf or a drifter: noise does not change. Kill a deer: +0.010.
- [ ] In Creative, place and break blocks: noise does not change. In Survival
  it does.
- [ ] A settlement (25+ paths and a stronghold): break the stronghold, leave
  the area for 4+ sunsets (`/time add 1day`, stay far away): its pull fades.
  Come back at sunset or place a stronghold: full again.
- [ ] Old 2.7 world: loads fine, zones and pins intact, `/lastwatch` works.
- [ ] Many players or a big base: at 18:00 `/zombieperf` shows
  `migration.scanSlice` in small pieces and no single big spike; the
  migration still completes a few seconds later (chat announcement or log).
- [ ] `/zombieconfig presencecap 0.1`: a crowd counts as one player. Set it
  back to 0.3.

## 5. Save and upgrade checks

- [ ] Copy a 2.0.9 or 2.0.10 world, note `/lastwatch` in a couple of zones and
      any infection state, then open it with 2.2.
      **Expect:** it loads, same stored counts and zone records, infections carry
      over (Traits line appears for infected players).
- [ ] Save, stop, restart. **Expect:** everything identical, including the pause
      state, stored counts, infection timers and stabilizer use.
- [ ] Old configs: a config file from 2.0.9 loads; unused old settings disappear
      the next time the server rewrites the file; your custom values are kept.
- [ ] (Optional) Opening the upgraded world with 2.0.x refuses to load and stops
      the server rather than overwriting the save. Use a throwaway copy.

---

## 6. Multiplayer checks

- [ ] P1 and P2 both infected at different times: each sees their own Traits
      line and `/zombieinfection`; neither affects the other.
- [ ] P2 (not admin) is refused for admin commands: `/zombieconfig`, `/lastwatch`,
      `/zombiespawn`, `/zombieween`.
- [ ] P2 can use `/zombiehorde` and `/zombieinfection`.

---

## 7. Logs

- [ ] After the session, search the server log for `seventhnightzombies` and
      `Last Watch`. Note any errors, especially "conservation ERROR",
      "counter mismatch" or anything with an exception.

---

## 8. Known open issues (don't report these as new)

- A horde in progress ends if the server restarts and doesn't resume.
- `/zombieween` loses the second cure when a player has room for only one.
- Review items still open after 2.2.1 (`docs/KNOWN_ISSUES.md` #27): sneaking
  players flicker in and out of a zombie's target, zombies can't hit a player
  standing just inside an open door, pathfinding bursts with very many zombies,
  and a lit bonfire can go out when a fuel pile's chunk unloads.

---

## 9. Put settings back

If you changed any of these, restore the defaults:

```
/zombieconfig normalhits 4
/zombieconfig rustygears 1
/zombieconfig curestartwindow 2
/zombieconfig activecap 250
/zombieconfig spawnmindistance 20
/zombieconfig spawnmaxdistance 48
/zombieconfig infectionpauseoffline on
/zombieconfig hordeignoresunlight on
/zombieconfig dormantfirst on
/zombieconfig protectreinforced off
/zombieconfig bloaterreinforcementdamage 30
/zombieconfig stabilizerdays 1.5
/zombieconfig raindetection 0.75
/zombieconfig stormdetection 16
/zombieconfig stormwakesdormant on
/zombieconfig unstablevariantmult 2.5
/zombieconfig riftleak on
/zombieconfig hordeentity on
/zombiediagnostics off
/weather setprecipa
```
