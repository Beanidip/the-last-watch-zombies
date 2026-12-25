# Playtest 3: 2.10.0

Use `thelastwatchzombies_2.10.0.zip` on the server and every client, on a **copy** of
your world: 2.9 can't open a world that 2.10 has saved. Survival mode; you need an
admin for the commands. About 45 minutes for all of it, ten for the first four.

## 1. First ten minutes
- [ ] The server log has no `seventhnightzombies` errors, and your old world still
      has its strongholds, bells and stored zombies (`/lastwatch`).
- [ ] **Handbook** (H): four pages named "The Last Watch: …" with readable text.
- [ ] **Cure:** one Rot Concentrate and one poisonous mushroom in a pot give 3 Mycobiotic.
- [ ] `/time set 12:00`, `/zombiespawn normal`, walk 45 blocks away behind a hill.
      Within a minute or two it is gone, and `/lastwatch` counts one more dormant.

## 2. Hiding (night, `/zombiespawn normal` 25 to 30 blocks away)
- [ ] Walk in the open: it comes. Stand behind a solid wall at 25 blocks: it doesn't.
- [ ] While it chases, sneak in plain view: it keeps coming, without stopping and starting.
- [ ] Step behind a wall and sneak: it walks to where you were and gives up.
- [ ] Stand in an open doorway: it can bite you.

## 3. Sleep and your body
- [ ] In bed with a zombie hunting you: you get up again and are told why.
- [ ] Die, wait over 5 minutes far away (or restart), come back by day: your body wakes
      within 40 blocks and drops everything when killed.

## 4. Horde
- [ ] `/zombiehordestart`: about ten minutes later the chat says how many you put down.
      A summoned horde doesn't count as held.
- [ ] On a real 7th night (`/time set 17:50`), after it ends `/zombiehorde` shows one night held.
- [ ] You can't sleep during it.

## 5. Held ground
- [ ] Clear your zone in the evening and stand in it past 18:00: chat says the ground is
      starting to hold, and `/lastwatch` shows `held ground 1/4` and an ambient limit of 4.
- [ ] Leave one or two alive: chat says how many are still in it.
- [ ] Die there: two nights come off at the next sunset.

## 6. World settings
- [ ] New world with a monster grace timer: no zombies and no horde until it ends;
      `/zombiehorde` says so.

## 7. Two or more players
- [ ] Both in different zones on a horde night: each gets zombies.
- [ ] No hitch at 17:55 or 18:00 (`/zombiediagnostics on`, `/zombieperf`).
