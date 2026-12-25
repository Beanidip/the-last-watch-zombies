from common import *
s = Sheet(17, 11, "Where does a running server keep its dead, and what stops it overloading?",
          "One server from boot to shutdown, up to 300 players. Boxes hold zombies; arrows are the only ways in and out. Each flag is a limit that failed first in 2.9.1, with what 2.10 does about it.",
          meta(who="Beani, server owners, programmers"), "11 x 17 in")
# focal flow
s.section(34, 108, "The population: every zombie is in exactly one place", 1130)
s.box(60, 150, 190, 74, "NEW", "5 a zone a night, down to 1 on held ground", DEAD)
s.box(60, 240, 190, 74, "HORDE WAVES", "3 to 5, then 1 to 5 a player, + nights held", DEAD)
s.box(60, 330, 190, 74, "SEEDS", "trader camp 10, rift leak, epicenter pin, admin", DEAD)
s.box(430, 170, 270, 200, "WALKING  (max 250 bodies)", "Real entities with full AI.\nThis is the only state that costs CPU:\n- 160 looks for prey a second, shared\n- 60 routes a second, shared\n- 1 path search queued at a time\nPast 60% full, zones share what is left.\nHorde creature: 10 bodies, one brain.", DEAD, size=11.5, hs=15)
s.box(900, 170, 264, 200, "STORED  (250 + 25 a player)", "Just numbers per chunk: normal, alpha. No CPU until sunset. The extra 25 count from the 11th player who ever joined.\n\nSurvivor zombies are stored whole, with their owner's gear, in a journal on disk.", SERVER, size=11.5, hs=15)
s.path("M250 187L424 215", DEAD, 2.4, arrow=True); s.path("M250 277L424 270", DEAD, 2.4, arrow=True)
s.path("M250 367C320 440 760 450 960 374", DEAD, 1.8, arrow=True)
s.text(330, 172, "active cap", 10.5, fill=MUTED); s.text(700, 440, "straight into storage", 10.5, fill=MUTED)
s.path("M700 215L894 215", SERVER, 2.6, arrow=True); s.text(797, 206, "night: idle 300 s, no one in 64", 10.5, fill=SERVER, anchor="middle")
s.text(797, 232, "day: idle 45 s, no one in 24", 10.5, fill=SERVER, anchor="middle"); s.path("M900 320L706 320", DEAD, 2.6, arrow=True); s.text(797, 311, "night, player in the zone", 10.5, fill=DEAD, anchor="middle"); s.text(797, 337, "3 a zone, 8 a server, per 5 s", 10.5, fill=DEAD, anchor="middle")
s.path("M1100 170C1100 118 1000 118 1000 164", SERVER, 2.2, arrow=True); s.text(1050, 128, "18:00: walk one zone", 10.5, fill=SERVER, anchor="middle")
s.box(470, 470, 190, 56, "KILLED", "corpse 30 s, then rot, bones, 1 gear", PLAYER)
s.path("M565 370L565 464", PLAYER, 2.4, arrow=True)
s.box(900, 470, 264, 56, "DELETED", "storage full: the log says so once a day", INK, dash="4 3"); s.path("M1030 370L1030 464", INK, 1.8, "5 4", arrow=True)
# flags
for n, x, y in [(1, 700, 176), (2, 250, 246), (3, 430, 340), (4, 1164, 176), (5, 1164, 476), (6, 1100, 150)]: s.flag(x, y, n, PLAYER)
s.section(1200, 108, "Six limits, six answers", 398)
g = ["**One wall of 250 for everyone.** Occupied zones now share the room evenly: 100 busy zones get 2 or 3 each. Before, the first to fill kept every slot.",
     "**The wave landed in one tick.** 40 tries at once, then 8 every tenth of a second, players taking turns.",
     "**Some stood blind.** Past 155 walkers looks now stretch evenly: at 250, one every 1.7 s for each.",
     "**250 stored for a whole world.** Grows by 25 per known player beyond 10: 300 players, 7,500.",
     "**Silent delete.** A full store is written to the server log.",
     "**Saves grew with the map.** 160,000 explored zones: 30 KB packed, 3 MB before. Repacked only after new ground."]
y = 122
for i, t in enumerate(g, 1):
    s.flag(1212, y + 9, i, PLAYER); y = s.para(1230, y, 368, t, 12.5) + 16
# clock
s.section(34, 570, "What runs when: one server day (48 real minutes)", 1564)
x0, x1, yy = 170, 1580, 640
def X(h): return x0 + (h / 24) * (x1 - x0)
s.rect(X(0), 600, X(6) - X(0), 200, fill=NIGHT, stroke="none"); s.rect(X(18), 600, X(24) - X(18), 200, fill=NIGHT, stroke="none")
for h in range(0, 25, 3): s.line(X(h), 600, X(h), 800, LINE, .8); s.text(X(h), 594, f"{h:02d}:00", 10, fill=MUTED, anchor="middle")
rows = [("every 1 s", "poison, masks, horde clock, new zombies, sleep check", 0, 24, SERVER), ("every 5 s", "wake stored zombies (night only)", None, None, DEAD), ("17:55, night 7", "", 17.92, 23.2, DEAD), ("18:00", "", 18, 18.35, SERVER), ("every 5 min", "autosave", 0, 24, PLAYER)]
for i, (a, b, h0, h1, c) in enumerate(rows):
    y = 612 + i * 37
    s.text(160, y + 13, a, 11, bold=True, fill=c, anchor="end")
    if h0 is None:
        for p, q in ((0, 6), (18, 24)): s.rect(X(p), y, X(q) - X(p), 18, fill=TINT[c], stroke=c)
        s.text(X(0) + 8, y + 13, b, 10.5)
    elif a == "every 5 min":
        for k in range(10): s.line(X(k * 2.5 + .6), y, X(k * 2.5 + .6), y + 18, c, 2.2)
        s.text(X(.8), y + 13, b, 10.5)
    else:
        s.rect(X(h0), y, X(h1) - X(h0), 18, fill=TINT[c], stroke=c)
        if b: s.text(X(h0) + 8, y + 13, b, 10.5)
s.text(X(17.8), 612 + 2 * 37 + 13, "horde: 10 real minutes, wave at 0, 3, 6, 9", 10.5, fill=DEAD, anchor="end")
s.text(X(17.8), 612 + 3 * 37 + 13, "sunset roll: 8 zones per 0.2 s, one move for all, held ground counted", 10.5, fill=SERVER, anchor="end")
# lifecycle row
s.section(34, 834, "What a server goes through", 1130)
life = [("Boot", "read both config files, load the counts, index 3x3-chunk zones", SERVER), ("A player joins", "next horde in chat; infection clock resumes where it stopped", PLAYER), ("Zone goes quiet", "chunk unloads: walkers sleep inside it, uncounted", SERVER), ("Clean stop", "save first, then dispose; a running horde keeps its time left", SERVER), ("Crash", "back to the last autosave; survivor journal is already on disk", DEAD)]
for i, (a, b, c) in enumerate(life):
    x = 34 + i * 229
    s.box(x, 850, 205, 72, a, b, c)
    if i < 4: s.path(f"M{x+205} 886L{x+227} 886", INK, 1.6, arrow=True)
s.text(34, 950, "Admin levers", 12, bold=True)
s.para(34, 956, 1130, "**/zombiepause** stops every new zombie.  **/zombiepin** safe, threat or epicenter for an area.  **/zombieconfig** changes a setting live.  **/lastwatch** reads one zone.  **/zombiemap** draws them all.  **/zombieperf** shows what is slow.", 11)
s.legend(34, 1032, [("box", DEAD, "walking dead or a spawn"), ("box", SERVER, "stored, costs nothing"), ("box", PLAYER, "player act"), ("night", NIGHT, "night"), ("flag", PLAYER, "limit answered in 2.10")])
s.notes(1200, 846, 398, 194, ["Should the 250 walking grow with players? (activeperplayer, off: not measured on a live server yet)", "What does /zombieperf show on your busiest night?", "Is 2 or 3 zombies a zone enough on a full server?"])
s.save("../sheets/2-the-running-server.html")
