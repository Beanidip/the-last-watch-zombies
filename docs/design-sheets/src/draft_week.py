import math
from sheetlib import *

s = Sheet(17, 11, "How does one week with the dead play inside Vintage Story?",
          "One player, default settings, 48 real minutes per day. Read left to right; the numbered flags are gaps this first pass exposed.",
          ["2026-12-25  first pass  ROUGH DRAFT", "Describes 2.9.1 as built, before any change", "For: Beani, designers, playtesters"], "11 x 17 in")
X0, DW = 150, 206
Y0 = 100
def X(day, hour=0): return X0 + (day - 1) * DW + hour / 24 * DW
# day grid
top, bot = Y0 + 30, 640
s.rect(X0, top, DW * 7, bot - top, fill="#fff", stroke=LINE)
for d in range(1, 8):
    s.rect(X(d), top, DW / 4 if d > 1 else 0.1, bot - top, fill=NIGHT, stroke="none")
    s.rect(X(d, 18), top, DW / 4, bot - top, fill=NIGHT, stroke="none")
    s.line(X(d), Y0 + 8, X(d), bot, LINE)
    s.text(X(d) + 8, Y0 + 22, f"Day {d}", 13, bold=True)
    s.text(X(d + 1) - 6, Y0 + 22, f"{int(d*48//60)} h {d*48%60:02d} real", 9.5, fill=MUTED, anchor="end")
# threat bars
base = 262
s.text(26, 160, "NEW ZOMBIES", 11, bold=True, fill=DEAD); s.para(26, 166, 112, "that can come for one player each night", 10, fill=MUTED)
new = [5, 5, 5, 5, 5, 5, 18]
for d, n in enumerate(new, 1):
    h = n * 5.6
    s.rect(X(d, 18.4), base - h, DW / 4 - 6, h, fill=DEAD, stroke="none")
    s.text(X(d, 21), base - h - 5, "5" if n == 5 else "5 + 13", 11, bold=True, fill=DEAD, anchor="middle")
s.line(X0, base, X0 + 7 * DW, base, INK, 1.2)
s.path(f"M{X(1,21)} {base-44}L{X(6,21)} {base-44}", DEAD, 1.2, "4 4")
s.text(X(3, 12), base - 52, "nights 1 to 6 are the same night", 11, fill=DEAD, anchor="middle")
# lanes
def lane(y, name, sub, color):
    s.text(26, y + 16, name, 11, bold=True, fill=color); s.para(26, y + 22, 112, sub, 10, fill=MUTED)
    s.line(26, y - 7, X0 + 7 * DW, y - 7, LINE)
lane(276, "VANILLA ASKS", "what the week is for without the mod", VANILLA)
W = DW * .73
def v(d, h, y, w, head, body="", hh=62, color=VANILLA, **k): s.box(X(d, h), y, w, hh, head, body, color, size=9.6, hs=10.8, pad=6, **k)
v(1, 6, 278, 98, "Flint and food", "knife, axe, berries, dirt hut")
v(2, 6, 278, 98, "Clay", "cooking pot, crock, pit kiln")
v(3, 6, 278, 98, "Copper", "pan, find nuggets")
v(4, 6, 278, 98, "Charcoal", "pit burns ~18 h")
v(5, 6, 278, 98, "First cast", "pick, hammer")
v(6, 6, 278, 98, "Farm, fence", "walls, livestock")
v(7, 6, 278, 98, "Prospect", "bronze ahead")
lane(356, "THE DEAD DO", "sunset is the only clock they keep", DEAD)
v(1, 6, 358, 200, "Night: 5 rise per zone", "20 to 48 blocks off, on dark open ground. 4 bites in 60 s infect.", 66, DEAD)
v(2, 10, 358, 200, "18:00: the stored dead walk", "One zone (96 blocks) a sunset, toward noise, fire, forges, paths, people.", 66, DEAD)
v(3, 14, 358, 212, "Infection clock", "2 days to take dose 1, then 6 daily doses. Death on day 7.", 66, DEAD)
v(4, 18, 358, 226, "Zones past 15 stored", "10 of them come back as one horde creature: 200 HP, one path.", 66, DEAD)
v(7, 0, 358, 200, "17:55: the seventh night", "Raven call. 10 real minutes, 4 waves. Doors open, walls break.", 66, DEAD)
lane(440, "YOU CAN ANSWER", "earliest day the materials exist", PLAYER)
v(1, 6, 442, 98, "Torches", "no spawn above light 12", 62, PLAYER)
v(1, 18, 442, 132, "Stakes, wood fort", "rope, sticks, firewood", 62, PLAYER)
v(2, 10, 442, 132, "Rot bait", "24 rot in the pot", 62, PLAYER)
v(3, 2, 442, 140, "Mycobiotic Cure", "bait + mushroom + bandage", 62, PLAYER)
v(3, 20, 442, 150, "Watch bell", "3 copper: hear migrations", 62, PLAYER)
v(4, 15, 442, 150, "Pit bonfire", "3+ stacks hold the dead", 62, PLAYER)
v(5, 10, 442, 150, "Copper stronghold", "5 ingots: 50 per block", 62, PLAYER)
v(6, 6, 442, 170, "Iron stronghold (later)", "5 ingots: 300 per block", 62, PLAYER)
# gaps
s.line(26, 516, X0 + 7 * DW, 516, LINE)
s.text(26, 534, "GAPS", 11, bold=True, fill=DEAD); s.para(26, 540, 112, "what this page made obvious", 10, fill=MUTED)
gaps = [
 (1, X(1) + 4, "**World rules ignored.** \"No monsters for 5 days\" in the world settings does not hold the zombies back."),
 (2, X(2) + 4, "**Cure cannot be won solo.** 6 doses x 24 rot = 144 rot = 48 zombies. Five a night give 15."),
 (3, X(3) + 4, "**Day has no relief.** At dawn they keep hunting as before; sleep skips every night whole."),
 (4, X(4) + 4, "**Your body hides by day.** A stored survivor wakes only at night, when you have no gear."),
 (5, X(5) + 4, "**Hiding does nothing.** They sense you through walls, and lose you at random when you crouch."),
 (6, X(6) + 4, "**No lasting progress.** A cleared zone raises 5 again every night for ever."),
 (7, X(7) + 4, "**Night 7 = night 70.** Same waves every time, no result at the end, nothing to say you held."),
]
for n, x, t in gaps:
    s.flag(x + 10, 532, n)
    s.para(x + 24, 522, DW - 34, t, 10, max_h=112)
# bottom left: day loop
s.section(34, 672, "One day, five beats", 470)
cx, cy, r = 190, 850, 118
beats = [("06:00 Dawn", "nothing changes", -90, VANILLA), ("Day", "gather, build, bury", -18, VANILLA), ("17:55", "horde check", 54, DEAD),
         ("18:00 Sunset", "the stored dead move", 126, DEAD), ("Night", "5 rise, stored wake", 198, DEAD)]
s.circle(cx, cy, r, stroke=INK, sw=1.6)
for name, sub, a, c in beats:
    x, y = cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a))
    s.circle(x, y, 7, fill=c, stroke="#fff", sw=2)
    right = math.cos(math.radians(a)) > .2; left = math.cos(math.radians(a)) < -.2
    an = "start" if right else "end" if left else "middle"
    dx = 13 if right else -13 if left else 0
    dy = -16 if not (right or left) else 0
    s.text(x + dx, y + dy, name, 11, bold=True, fill=c, anchor=an) if not left else s.text(x + 13, y - 2, name, 11, bold=True, fill=c)
    s.text(x + (dx if not left else 13), y + dy + 13 if (right or left) else y + 22, sub, 10, fill=MUTED, anchor=an if not left else "start")
s.para(cx - 52, cy - 14, 104, "24 real min of day, 24 of night", 10.5, fill=MUTED, anchor="middle")
# bottom middle: what pulls
s.section(530, 672, "What pulls the stored dead toward your zone each sunset", 640)
pulls = [("Stronghold", .40, PLAYER), ("Settlement (25 paths + stronghold)", .30, PLAYER), ("Noise: building, digging, hunting (max)", .35, VANILLA), ("People, 0.10 each (max)", .30, VANILLA),
         ("Lit fires, 0.05 each (max)", .15, VANILLA), ("Penned livestock, more than 10", .12, VANILLA), ("Charcoal pit", .10, VANILLA), ("Forge", .08, VANILLA), ("Anvil", .06, VANILLA), ("Each death that day", .075, DEAD)]
for i, (n, v_, c) in enumerate(pulls):
    y = 692 + i * 21
    s.text(766, y + 11, n, 10.5, anchor="end"); s.rect(774, y + 1, v_ * 480, 13, fill=c, stroke="none"); s.text(780 + v_ * 480, y + 11, f"+{v_:.2f}".rstrip("0") if v_ != .4 else "+0.4", 10.5, bold=True, fill=c)
s.para(1000, 740, 170, "**Score sets the reach.**\n0.20: 4 zones\n0.40: 6 zones\n0.65: 8 zones\n0.90: 10 zones\nBonfire of 6, 9 or 12 stacks adds its own lure from 1, 2 or 3 zones.", 10.5)
s.para(530, 916, 640, "**Reading it:** a working base with a stronghold scores about 1.2 on its own, so every base past the first week pulls from the full 10 zones (about 1 km). The bonfire is the only thing that moves them away.", 10.5)
s.legend(34, 1032, [("night", NIGHT, "night, 18:00 to 06:00"), ("box", VANILLA, "vanilla play"), ("box", DEAD, "the dead"), ("box", PLAYER, "your answer"), ("flag", DEAD, "gap found")])
s.notes(1200, 660, 398, 380, ["Which gap would a new player hit first? (2, then 4)", "Should days be a real rest or only a lull?", "Is 5 a night in every zone right for a town of 20?"])
s.save("../drafts/draft-1-week-as-of-2.9.1.html")
