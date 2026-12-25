import math
from common import *

s = Sheet(17, 11, "How does one week with the dead play inside Vintage Story?",
          "One player, default settings, 48 real minutes per day. Read left to right. The numbered row is what 2.10 changed, one answer for each gap the first draft exposed.",
          meta(who="Beani, designers, playtesters"), "11 x 17 in")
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
new = [5, 4, 3, 2, 1, 1, 14]
for d, n in enumerate(new, 1):
    h = n * 5.6
    s.rect(X(d, 18.4), base - h, DW / 4 - 6, h, fill=DEAD, stroke="none")
    if 1 < d < 7: s.rect(X(d, 18.4), base - 28, DW / 4 - 6, 28 - h, fill="none", stroke=DEAD, dash="3 3")
    s.text(X(d, 21), base - max(h, 28) - 5, f"{n}" if d == 1 else f"{n} or 5" if d < 7 else "1 + 13", 11, bold=True, fill=DEAD, anchor="middle")
s.line(X0, base, X0 + 7 * DW, base, INK, 1.2)
s.path(f"M{X(1,22)} {base-50}L{X(6,20)} {base-50}", PLAYER, 1.4, arrow=True)
s.text(X(3, 12), base - 58, "keep your zone clear each day and it calms down; stop, and it is 5 again", 11, fill=PLAYER, anchor="middle")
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
v(7, 0, 358, 200, "17:55: the seventh night", "Raven call. 10 real minutes, 4 waves. No sleep. Walls break.", 66, DEAD)
lane(440, "YOU CAN ANSWER", "earliest day the materials exist", PLAYER)
v(1, 6, 442, 98, "Torches", "no spawn above light 12", 62, PLAYER)
v(1, 18, 442, 132, "Stakes, wood fort", "rope, sticks, firewood", 62, PLAYER)
v(2, 10, 442, 132, "Rot bait", "24 rot in the pot", 62, PLAYER)
v(3, 2, 442, 140, "Mycobiotic Cure", "1 pot makes 3 of 6 doses", 62, PLAYER)
v(3, 20, 442, 150, "Watch bell", "3 copper: hear migrations", 62, PLAYER)
v(4, 15, 442, 150, "Pit bonfire", "3+ stacks hold the dead", 62, PLAYER)
v(5, 10, 442, 150, "Copper stronghold", "5 ingots: 50 per block", 62, PLAYER)
v(6, 6, 442, 170, "Iron stronghold (later)", "5 ingots: 300 per block", 62, PLAYER)
# gaps
s.line(26, 516, X0 + 7 * DW, 516, LINE)
s.text(26, 534, "NEW IN 2.10", 11, bold=True, fill=PLAYER); s.para(26, 540, 112, "one answer for each gap in the first draft", 10, fill=MUTED)
gaps = [
 (1, X(1) + 4, "**The world's rules count.** A monster grace timer holds the dead back; \"never hostile\" worlds are left alone."),
 (2, X(2) + 4, "**The cure can be won alone.** 16 zombies pay for six doses, 8 of them before the first. It was 48."),
 (3, X(3) + 4, "**Day is a real rest.** Idle dead go to ground after 45 s. No sleeping while one hunts you."),
 (4, X(4) + 4, "**Get your body back by day.** It wakes when anyone comes within 40 blocks, at any hour."),
 (5, X(5) + 4, "**Hiding works.** Walls muffle, sprinting carries. Break sight and sneak to lose them."),
 (6, X(6) + 4, "**Held ground.** Each clear sunset, one zombie fewer rises: 5, 4, 3, 2, 1. A death costs two."),
 (7, X(7) + 4, "**Night 7 is the smallest.** Waves grow with the nights you hold, and the end tells you how it went."),
]
for n, x, t in gaps:
    s.flag(x + 10, 532, n, PLAYER)
    s.para(x + 24, 522, DW - 34, t, 11.6, max_h=112)
# bottom left: day loop
s.section(34, 672, "One day, five beats", 470)
cx, cy, r = 190, 850, 118
beats = [("06:00 Dawn", "idle dead go to ground", -90, PLAYER), ("Day", "gather, build, fetch your body", -18, VANILLA), ("17:55", "horde check", 54, DEAD),
         ("18:00 Sunset", "stored dead move", 126, DEAD), ("Night", "5 rise, stored wake", 198, DEAD)]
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
    s.text(766, y + 11, n, 10.5, anchor="end"); s.rect(774, y + 1, v_ * 480, 13, fill=c, stroke="none"); s.text(780 + v_ * 480, y + 11, f"+{v_:g}", 10.5, bold=True, fill=c)
s.para(1000, 740, 170, "**Score sets the reach.**\n0.20: 4 zones\n0.40: 6 zones\n0.65: 8 zones\n0.90: 10 zones\nBonfire of 6, 9 or 12 stacks adds its own lure from 1, 2 or 3 zones.", 10.5)
s.para(530, 916, 640, "**Reading it:** a working base with a stronghold scores about 1.2 on its own, so every base past the first week pulls from the full 10 zones (about 1 km). The bonfire is the only thing that moves them away.", 10.5)
s.legend(34, 1032, [("night", NIGHT, "night, 18:00 to 06:00"), ("box", VANILLA, "vanilla play"), ("box", DEAD, "the dead"), ("box", PLAYER, "your answer"), ("flag", PLAYER, "new in 2.10")])
s.box(1200, 660, 398, 150, "What to watch in a playtest", "- Does day 2 feel calmer than day 1 if you clear up?\n- Can one player get a first dose down in two nights?\n- Do you use walls and sneaking to get away?\n- Is the first horde won with stakes and torches?\n- Do you know why the ground is or is not held?", INK, size=11, hs=13)
s.notes(1200, 826, 398, 194, ["Is 5 a night in every zone right for a town of 20?", "Should a held zone also slow migrations into it?", "Is one night 7 every 5.6 real hours the right beat?"])
s.save("../sheets/1-one-week-inside-vintage-story.html")
