from sheetlib import *
s = Sheet(17, 11, "Where does a running server keep its dead, and what can overload it?",
          "One server from boot to shutdown, up to 300 players. Boxes hold zombies; arrows are the only ways in and out; flags are the limits that fail first.",
          ["2026-12-25  first pass  ROUGH DRAFT", "Describes 2.9.1 as built, before any change", "For: Beani, server owners, programmers"], "11 x 17 in")
# focal flow
s.section(34, 108, "The population: every zombie is in exactly one place", 1130)
s.box(60, 150, 190, 74, "NEW", "5 per occupied zone per night, 1 roll a second", DEAD)
s.box(60, 240, 190, 74, "HORDE WAVES", "3 to 5 then 1 to 5 per player, every 3 real min", DEAD)
s.box(60, 330, 190, 74, "SEEDS", "trader camp 10, rift leak, epicenter pin, admin", DEAD)
s.box(430, 170, 270, 200, "WALKING  (max 250 bodies)", "Real entities with full AI.\nThis is the only state that costs CPU:\n- 160 prey scans a second, shared\n- 60 routes a second, shared\n- 1 path search queued at a time\n\nHorde creature: 10 bodies, one brain.", DEAD, size=11.5, hs=15)
s.box(900, 170, 264, 200, "STORED  (max 250 counts)", "Just numbers per chunk: normal, alpha.\nNo CPU until sunset.\n\nSurvivor zombies are stored whole, with their owner's gear, in a journal file.", SERVER, size=11.5, hs=15)
s.path("M250 187L424 215", DEAD, 2.4, arrow=True); s.path("M250 277L424 270", DEAD, 2.4, arrow=True)
s.path("M250 367C320 440 760 450 960 374", DEAD, 1.8, arrow=True)
s.text(330, 172, "active cap", 10.5, fill=MUTED); s.text(520, 440, "straight into storage", 10.5, fill=MUTED)
s.path("M700 215L894 215", SERVER, 2.6, arrow=True); s.text(797, 206, "idle 300 s, no one within 64", 10.5, fill=SERVER, anchor="middle")
s.path("M900 320L706 320", DEAD, 2.6, arrow=True); s.text(797, 311, "night, player in the zone", 10.5, fill=DEAD, anchor="middle"); s.text(797, 337, "3 a zone, 8 a server, per 5 s", 10.5, fill=DEAD, anchor="middle")
s.path("M1100 170C1100 118 1000 118 1000 164", SERVER, 2.2, arrow=True); s.text(1050, 128, "18:00: walk one zone", 10.5, fill=SERVER, anchor="middle")
s.box(470, 470, 190, 56, "KILLED", "corpse 30 s, then rot, bones, 1 gear", PLAYER)
s.path("M565 370L565 464", PLAYER, 2.4, arrow=True)
s.box(900, 470, 264, 56, "DELETED", "expired while storage is full", INK, dash="4 3"); s.path("M1030 370L1030 464", INK, 1.8, "5 4", arrow=True)
# flags
for n, x, y in [(1, 700, 176), (2, 250, 246), (3, 430, 246), (4, 1164, 176), (5, 900, 476), (6, 1100, 150)]: s.flag(x, y, n)
s.section(1200, 108, "What fails first, in order", 398)
g = ["**250 bodies for 300 players.** Whichever zones fill first keep every slot; the rest of the server has empty nights.",
     "**The wave is placed in one tick.** 300 players x 4 zombies x up to 64 spots x 17 heights before the server may continue.",
     "**Scan budget starves.** Above about 155 walkers the same ones win every tick; the last ones stand blind.",
     "**250 stored for a whole world.** The promise is that the dead wait for you. A busy server passes 250 in a night.",
     "**Silent delete.** Past that cap an expired zombie is gone, with only a hidden counter.",
     "**Save grows with the map.** Every explored zone is a JSON entry, rewritten on the main thread every 5 minutes."]
y = 122
for i, t in enumerate(g, 1):
    s.flag(1212, y + 9, i); y = s.para(1230, y, 368, t, 11) + 9
# clock
s.section(34, 570, "What runs when: one server day (48 real minutes)", 1564)
x0, x1, yy = 170, 1580, 640
def X(h): return x0 + (h / 24) * (x1 - x0)
s.rect(X(0), 600, X(6) - X(0), 200, fill=NIGHT, stroke="none"); s.rect(X(18), 600, X(24) - X(18), 200, fill=NIGHT, stroke="none")
for h in range(0, 25, 3): s.line(X(h), 600, X(h), 800, LINE, .8); s.text(X(h), 594, f"{h:02d}:00", 10, fill=MUTED, anchor="middle")
rows = [("every 1 s", "poison, masks, horde clock, ambient roll", 0, 24, SERVER), ("every 5 s", "wake stored zombies (night only)", None, None, DEAD), ("17:55, night 7", "", 17.92, 23.2, DEAD), ("18:00", "", 18, 18.35, SERVER), ("every 5 min", "autosave: population, zones, survivors", 0, 24, PLAYER)]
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
s.text(X(17.8), 612 + 3 * 37 + 13, "sunset roll: scan 8 zones per 0.2 s, then one move for all", 10.5, fill=SERVER, anchor="end")
# lifecycle row
s.section(34, 834, "What a server goes through", 1130)
life = [("Boot", "read both config files, load the counts, index 3x3-chunk zones", SERVER), ("A player joins", "next horde in chat; infection clock resumes where it stopped", PLAYER), ("Zone goes quiet", "chunk unloads: walkers sleep inside it, uncounted", SERVER), ("Clean stop", "save first, then dispose; a running horde keeps its time left", SERVER), ("Crash", "back to the last autosave; survivor journal is already on disk", DEAD)]
for i, (a, b, c) in enumerate(life):
    x = 34 + i * 229
    s.box(x, 850, 205, 72, a, b, c)
    if i < 4: s.path(f"M{x+205} 886L{x+227} 886", INK, 1.6, arrow=True)
s.text(34, 950, "Admin levers", 12, bold=True)
s.para(34, 956, 1130, "**/zombiepause** stops every new zombie.  **/zombiepin** safe, threat or epicenter for an area.  **/zombieconfig** changes a setting live.  **/lastwatch** reads one zone.  **/zombiemap** draws them all.  **/zombieperf** shows what is slow.", 11)
s.legend(34, 1032, [("box", DEAD, "walking dead or a spawn"), ("box", SERVER, "stored, costs nothing"), ("box", PLAYER, "player act"), ("night", NIGHT, "night"), ("flag", DEAD, "limit that fails")])
s.notes(1200, 846, 398, 194, ["Should caps follow the number of players?", "Who sees that storage is full?", "Should the horde be placed over a few seconds?"])
s.save("../drafts/draft-2-server-as-of-2.9.1.html")
