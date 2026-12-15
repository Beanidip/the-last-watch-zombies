# Playtest 1: everything changed in 2.0.10, 2.1 and 2.2

Use this with `thelastwatchzombies_2.2.0.zip` (built from
`feature/2.2-weather-instability`). Each test says what to set up, what to do,
and what you should see. Tick the box when it passes; write down anything that
doesn't, along with what `/lastwatch` or `/zombieinfection` said and any
`seventhnightzombies` lines in the server log.

The older features (spawning, hordes, migration, sieges, traps and so on) are in
**Playtest 2** (`docs/PLAYTEST_2_CORE_FEATURES.md`).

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
      pot slot, per concentrate).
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
- [ ] Use a second one on the same infection. **Expect:** *"Your body cannot take
      another stabilizer for this infection."*, kept.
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

### 4.4 Unstable ground
Temporally unstable areas (where your stability bar drains) spawn more special
zombies, and very unstable explored zones slowly gain stored zombies at sunset.
- [ ] In a low-stability area, watch natural spawns over a night or two.
      **Expect:** noticeably more Grabbers, Hive zombies, Screamers and Bloaters
      than on stable ground. To make it obvious: `/zombieconfig unstablevariantmult 10`
      (put back to 2.5).
- [ ] `/zombiespawn …` isn't affected (it always spawns the type you ask for).
- [ ] After a few real sunsets in a very unstable explored zone, `/lastwatch`
      there shows stored zombies you didn't seed, up to 10.
- [ ] `/zombieconfig riftleak off` stops that. Put it back: `on`.

---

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
/zombiediagnostics off
/weather setprecipa
```
