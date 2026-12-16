# Playtest 2: core features (everything from before 2.0.10)

This covers the systems that were already in v2.0.9: spawning, the stored
(dormant) population, migration, hordes, infection, sieges, defences, traps,
stealth gear, zombie types, loot, Zombieween and the admin tools. Values are the
defaults from the current source (2.2.1); where a later version changed
something, the test says so.

Run it with the same setup as **Playtest 1** (`docs/PLAYTEST_1_NEW_CHANGES.md`
section 0): a backed-up world, the same ZIP on server and clients, P1 admin,
P2 normal player, both in Survival. That guide also has the full command list,
the vanilla `/time`, `/weather` and `/giveitem` commands, and item codes.

Useful numbers:

| Thing | Default |
|---|---|
| Zone size | 3×3 chunks = 96×96 blocks |
| Night (ambient spawning) | 18:00 to 06:00 |
| New ambient zombies per zone per day | 5, shared by everyone in the zone |
| Spawn distance from a player | 20–48 blocks, inside that player's zone |
| Spawn light limit | light ≤ 12 (torch-lit areas are safe) |
| Active zombie cap (whole server) | 250 |
| Stored (dormant) zombie cap | 250 |
| Zombie goes into storage after | 300 real seconds with no player within 64 blocks |
| Stored zombies wake | up to 3 per zone every 5 s, 8 per pass server-wide |
| Detection range | 32 blocks (80 in hordes, Alphas +32); sneaking 40% |
| Migration roll | daily at 18:00 (sunset) |
| Horde | every 7th night, starts 17:55, lasts 600 real seconds |

---

## A. Startup, save and reload

- [ ] New world: the server starts cleanly; the log has no errors from
      `seventhnightzombies`; both config files appear in `ModConfig`.
- [ ] Save, stop, restart: `/lastwatch` in two or three zones shows identical
      stored counts and zone records; `/zombiepause` state is kept.
- [ ] A triggered stake keeps its countdown across a restart (see section I).

## B. Natural spawning

- [ ] P1 alone at night on open, dark, unclaimed ground. Within a few minutes up
      to 5 new zombies appear 20–48 blocks away. `/lastwatch` then shows
      "new ambient spawns this zone 5/5".
- [ ] P1 and P2 in the **same** zone: still 5 in total for that zone. In
      **different** zones: 5 each.
- [ ] Daytime, torch-lit areas and claimed land: no ambient spawns. `/snambienttest`
      explains why (light, claims, ground …).
- [ ] A Creative or Spectator player gets no spawns and is never targeted.
- [ ] `/snspawnstatus` explains the current state (paused, clock, cap, allowance).
- [ ] `/zombieconfig activecap 5`: every spawn source stops at 5 active zombies.
      Put back to 250.
- [ ] `/zombiepause` stops every new zombie (ambient, wakes, hordes, death
      Alphas, Screamer summons, bees, spawn items). Existing zombies keep acting.
      `/zombieunpause` resumes. The pause survives a restart.
- [ ] `/snambientreset` gives your zone 5 fresh ambient slots (testing aid).

## C. Stored (dormant) population

- [ ] Let some zombies exist, then walk more than 64 blocks away (chunks still
      loaded) for more than 5 real minutes. **Expect:** they disappear and
      `/lastwatch` "dormant" in their zone (and global) rises by the same number.
- [ ] Come back at night. **Expect:** they wake back up in batches (≤3 every 5 s),
      and the stored count falls by exactly as many as appear.
- [ ] Unload test: go far enough that the chunks unload **with live zombies in
      them**, then come back. **Expect:** the same zombies are there as entities and
      the stored count did not change (no duplicates).
- [ ] Restart the server mid-night. Counts are kept; wake-ups continue.
- [ ] Fill storage: `/snseed` repeatedly until the global count reaches 250.
      **Expect:** further expiries aren't stored (the count stays at 250).
      (`/zombieween` adds event-seeded zombies outside this cap; since 2.2.1 they
      don't use it up, so natural storage keeps working after one.)
- [ ] Stored zombies never wake in daylight (outside a temporal storm), in torch
      light, on claimed land, while paused, or above the active cap.

## D. Migration

- [ ] `/snseedneighbor` (10 stored one zone east), stay in your zone, run
      `/zombiecycle` several times. **Expect:** counts drift toward you; the
      **global** stored total is unchanged after every cycle.
- [ ] `/zombiemap`, then close and reopen the map (M). **Expect:** orange dashed
      borders on zones with stored zombies, a red inner line where live zombies
      are loaded, a blue rim on stronghold zones. Hovering a zone shows its numbers.
- [ ] The natural roll happens once per day at 18:00; sleeping through several
      days runs only one roll.
- [ ] Stone paths, a stronghold, player deaths, livestock (more than 10 animals),
      forges, anvils and burning charcoal pits make a zone attract zombies from
      further away. `/lastwatch` shows paths, deaths and strongholds.
- [ ] A player wearing a funeral mask at sunset doesn't count as presence.
- [ ] Migration chat line ("The undead are migrating! …") appears once per roll
      when anything moved. `/zombieconfig migrationannounce off` hides it.
- [ ] During a horde night migrants may move two zones instead of one.

## E. Seventh-night hordes

- [ ] `/zombiehorde` shows the next horde night and time.
- [ ] Skip to that day, `/time set 17:50`, both players online in Survival.
      **Expect:** at 17:55 a raven caw, moans and an announcement; an opening wave
      of 3–5 zombies per player.
- [ ] Waves keep coming every 3 real minutes (1–5 per player) for 10 minutes,
      then one "The horde has ended" message.
- [ ] During the horde zombies notice you from up to 80 blocks, hit blocks more
      often (90%), do 2 reinforcement damage per hit and open unclaimed doors
      toward the player they're hunting. Since 2.2.1 padlocked, bar-locked and
      story-locked doors stay shut, and gates and trunks are never broken.
- [ ] `/zombiehordestart` works any time. On the scheduled night it counts as
      that night's horde (no second announcement at 17:55).
- [ ] Horde zombies don't spawn on claimed land (unless `HordeSpawnsInClaims`).
- [ ] Known issue: restarting the server during a horde ends it; it doesn't resume.

## F. Infection and cure (base rules)

- [ ] 4 bites from normal zombies within 60 s infect you; 2 from an Alpha.
      Only damaging hits count.
- [ ] While infected: 0.2 HP poison every 10 real seconds; every 20 s once
      treatment starts.
- [ ] Crafting chain: 4 rot in a cooking pot → **Rot Concentrate**; concentrate +
      a poisonous mushroom (bitter bolete, death cap, devil bolete, devil's tooth,
      …) in a cooking pot → **Mycobiotic**; Mycobiotic + clean bandage or
      horsetail poultice → **Mycobiotic Cure**.
- [ ] Right-click the cure to take a dose: heals 20 HP; a second dose within one
      in-game day is refused and the item is kept.
- [ ] 6 doses on 6 different days → cured. The psychedelic visuals get stronger
      with each dose (visual only).
- [ ] Untreated for 7 in-game days → you die with a "turned" message. Respawn
      clears the infection.
- [ ] A healthy player using the cure is told they aren't infected; item kept.
- [ ] `/zombieconfig fatality off` → infection can't kill (put back `on`).

## G. Sieges, strongholds and claims

- [ ] Wall yourself in with dirt. A zombie that can't get closer for about 5 s
      starts striking the block between it and you (every 2.5 s, 65% chance),
      at feet and head height. It never digs through floors or ceilings.
- [ ] Reinforced wall: each strike removes 1 reinforcement (2 during a horde);
      the owner stays the same; the block only breaks once reinforcement is gone.
- [ ] Claimed land: no block damage, no doors opened, no spawning.
- [ ] Chests, doors and other blocks with a block entity are never broken.
- [ ] `/zombieconfig blockbreaking off` stops all block damage (put back `on`).
      `/zombieconfig protectreinforced on` makes reinforced blocks immune (put back `off`).
- [ ] Strongholds: wooden (6 sticks + 2 rope, axe as tool), copper (5 copper
      ingots), iron (5 iron ingots). Place one, then place new blocks in the same
      zone. **Expect:** they're auto-reinforced at 5 / 50 / 300 (check with plumb
      and square). The strongest tier in the zone wins.
- [ ] In a stronghold zone you can break your own reinforced blocks without
      removing the reinforcement first (claim access required).

## H. Watchtower bells and pit bonfires

- [ ] Bell recipe: 3 copper ingots + 2 sticks. Place one.
- [ ] After a migration roll the bell rings **once** for arrivals in a
      neighbouring zone, **twice** for arrivals in its own zone, **three times**
      when its zone holds more than 30 stored zombies. Players within one zone of
      the bell hear it and get a chat line.
- [ ] Pit bonfire: 3 resin + 1 cattail tops. Build full 32-firewood ground
      piles, place the bonfire on top, add 4 firewood by right-clicking, light it
      with a normal igniter (takes about 2 seconds).
      **Expect:** flames over every connected full pile; burns 9 in-game hours;
      1–2 charcoal per pile afterwards. Breaking a bonfire gives back the unlit
      pit bonfire (plus loaded firewood if it isn't burning), never a lit one.
- [ ] With 3+ piles burning, the zone's stored zombies don't migrate away.
- [ ] With 6 / 9 / 12 piles, stored zombies from 1 / 2 / 3 zones away are
      drawn toward the fire (`/zombiecycle`, then `/zombiemap`).
- [ ] `/lastwatch` shows burning bonfires, stacks and the next-roll lure.

## I. Traps and bait

- [ ] Sharpened stakes: 2 sticks + a knife + 2 firewood + rope. Place them; a
      zombie within 2 blocks is held 3–20 seconds and takes 5 damage.
- [ ] 30 seconds after first catching something the stake turns into a loose
      stick. It can catch again until then. The countdown survives a restart.
- [ ] Rot Concentrate bait: sneak + right-click the ground to place a pile.
      Zombies within 32 blocks go to it first, eat 1 every 2 seconds, then
      resume chasing players. (2.0.10 added: unreachable bait is given up after
      about 15 s; see Playtest 1.)

## J. Stealth gear

- [ ] Funeral mask (vanilla, any of 1–8) + crouching → zombies don't target
      you and stop chasing. Durability drains 1 per second while crouched
      (mask 1: 200, others: 50). Not crouching → you're seen.
- [ ] Rot Covered Tunic: 16 rot (2 in each of 8 slots) around a grass shirt.
      Wearing it → zombies don't target you; you walk 30% slower; it loses
      1 durability per second (20 total). The first time each tunic is worn you
      get sick briefly (3 HP over 6 s).
- [ ] Eye bandage or eyepatch mutes your pain sounds.

## K. Zombie types

Use `/zombiespawn <type>`; also watch natural spawns (Grabber 4%, Hive 2%,
Screamer 1%, Bloater 3% of non-Alpha spawns).

- [ ] **Normal** (20 HP): chases, attacks, infects after 4 bites, roams when it
      loses you, follows a nearby Alpha.
- [ ] **Alpha** (44 HP): faster, hits harder, notices you from further, infects
      in 2 bites, other zombies follow it.
- [ ] **Grabber** (24 HP, green tint, looks tall but fits 2-high doors since 2.2.1): leaps at you from 2–7 blocks
      away, then waits about 8 s before leaping again.
- [ ] **Hive zombie** (28 HP, straw tint): releases a swarm of hostile bees
      (about 20 s) every 30 s when it can see you.
- [ ] **Screamer** (18 HP, mauve tint, long neck): screams when it first sees you,
      then summons up to 10 normal zombies (2.1 added the 2 s wind-up).
      Summons never spawn more Screamers.
- [ ] **Bloater** (40 HP, slow, big): when **killed**, a poison burst hurts
      Survival players within 4 blocks (4 damage, then poison for 10 s) and drops
      32 rot. Nothing happens if it simply despawns.
- [ ] Death Alpha: when a player dies, an Alpha appears 12–16 blocks from the
      death spot (not on top of anyone). `/zombieconfig deathalpha off` stops it.

## L. Corpses and loot

- [ ] A killed zombie leaves a corpse for about 30 seconds, then a red dust puff
      and the loot: 3 rot, 2 bones, 1 rusty gear (2.0.10 change).
- [ ] Alphas also have a 1-in-10 chance of dropping a random funeral mask.
- [ ] Zombies that go into storage or despawn drop nothing.
- [ ] Loot isn't duplicated if the area unloads and reloads during the corpse timer.

## M. Zombieween

- [ ] P2 (not admin) is refused; P1 and the server console can run `/zombieween`.
- [ ] `/lastwatch` shows +5 stored zombies in your zone per use, listed as
      event-seeded; nothing spawns immediately.
- [ ] Every online player gets 2 Mycobiotic Cures; a full inventory drops them on
      the ground. Known issue: a player with room for only one loses the second.
- [ ] Save and restart: the added counts are kept.
- [ ] Afterwards they wake through the normal rules (night, light, claims, cap).

## N. Admin tools

- [ ] `/zombiemap` toggles the overlay for this session only; reopening the map
      (M) refreshes it.
- [ ] `/zombieconfig list` shows the short names; `/zombieconfig <name>` shows the
      running and saved values.
- [ ] `/zombiediagnostics on`, play for a while, `/zombieperf` prints counters
      (`system.tick`, `ai.entityTick`, `spawn.*`, `migration.*`, …). Turn it off after.

## O. Performance (optional, on a copy)

- [ ] Around 250 active zombies near two players for 10 minutes: note
      `/zombieperf` (`system.tick`, `ai.entityTick`) and the server's tick rate.
- [ ] A very large stored population (repeat `/zombieween` on a well-explored
      copy): time `/zombiecycle`, `/lastwatch`, opening the map and a world save.
- [ ] Sunset with many players in different zones: note `migration.daily`.

---

Restore any settings you changed: see Playtest 1, section 9. Also
`/zombieconfig blockbreaking on`, `/zombieconfig fatality on`,
`/zombieconfig deathalpha on`, `/zombieconfig migrationannounce on`.
