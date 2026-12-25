import math
from common import *
s = Sheet(8.5, 11, "What makes a zombie notice you?", "Seen from above, to scale. One rule, no hidden noise meter.", meta(), "Letter 8.5 x 11 in")
cx, cy, k = 306, 392, 6.7
# two half discs: open side left, wall side right
def half(r, left, color, op):
    R = r * k; sweep = 0 if left else 1
    s.path(f"M{cx} {cy-R}A{R} {R} 0 0 {sweep} {cx} {cy+R}Z", color, 1.5, fill=color, op=op)
for r, op in ((40, .07), (32, .10), (12.8, .20)): half(r, True, DEAD, op)
for r, op in ((26, .07), (20.8, .10), (8.32, .20)): half(r, False, PLAYER, op)
s.rect(cx - 3, cy - 40 * k, 6, 80 * k, fill="#8d8876", stroke=INK, sw=.8)
s.circle(cx, cy, 4 * k, fill=DEAD, stroke=DEAD, op=.55)
s.circle(cx, cy, 6, fill=INK, stroke="#fff", sw=1.5)
s.text(cx, cy + 20, "4", 12, bold=True, fill="#fff", anchor="middle")
s.text(cx - 80, 112, "IN THE OPEN", 13, bold=True, fill=DEAD, anchor="end"); s.text(cx + 80, 112, "BEHIND A WALL", 13, bold=True, fill=PLAYER)
def tag(x, y, big, small, c, an="middle"):
    s.text(x, y, big, 16, bold=True, fill=c, anchor=an); s.text(x, y + 13, small, 10.5, fill=INK, anchor=an)
tag(cx - 36 * k + 2, cy - 4, "40", "sprint", DEAD); tag(cx - 23 * k, cy - 4, "32", "walk", DEAD); tag(cx - 8.4 * k, cy - 4, "13", "sneak*", DEAD)
tag(cx + 23.4 * k, cy - 4, "26", "sprint", PLAYER); tag(cx + 15 * k, cy - 4, "21", "walk", PLAYER); s.text(cx + 6.1 * k, cy + 3, "8", 16, bold=True, fill=PLAYER, anchor="middle"); s.text(cx + 12.4 * k, cy + 48, "sneak*", 10.5, anchor="middle"); s.line(cx + 9.5 * k, cy + 41, cx + 6.7 * k, cy + 8, INK, .9)
s.text(cx + 8, cy + 38 * k, "wall, earth, roof", 10.5, fill=MUTED)
s.line(60, 672, 60 + 10 * k, 672, INK, 2); s.text(60 + 10 * k + 6, 676, "10 blocks", 10, fill=MUTED)
s.para(500, 508, 282, "**4 blocks:** always noticed, whatever you do.\n**\\* Sneaking** also gives it only a 1 in 4 chance each look, about once a second.\n**Not cover:** glass, fences, leaves, doors.".replace("\\*", "*"), 10.5)
# modifiers
s.section(500, 104, "Then the weather and the zombie", 282)
rows = [("Rain", "x 0.75", "24"), ("Temporal storm", "+ 16", "48"), ("Alpha", "+ 32", "64"), ("Horde", "80, walls no help", "80"), ("Alpha in a horde", "80 + 32", "112")]
s.table(500, 118, [("When", 108), ("Range", 104), ("Walking", 70)], rows, 10.5, 22, align={2: "middle"})
s.para(500, 262, 282, "**In a horde** they know where the living are. Sneaking still shortens the range; walls do not.", 10.5)
s.box(500, 312, 282, 74, "They cannot see at all", "Funeral mask while sneaking, or a Rot Covered Tunic. Both wear out.", PLAYER)
s.box(500, 398, 282, 92, "Worlds that opt out", "\"Creatures never hostile\": zombies ignore players. \"Monster grace timer\": none rise until it ends.", VANILLA)
# state machine
s.section(34, 712, "Once it has noticed you", 748)
bx = [(34, "IDLE", "roams, follows an Alpha", MUTED), (300, "HUNTING", "keeps you however you walk, while you are within 40", DEAD), (566, "SEARCHING", "walks to where it last knew you, 25 s", VANILLA)]
for x, h, b, c in bx: s.box(x, 742, 216, 66, h, b, c, hs=13)
s.path("M250 762L296 762", DEAD, 2, arrow=True); s.path("M516 762L562 762", PLAYER, 2, arrow=True)
s.path("M674 808C674 846 410 846 410 812", DEAD, 1.6, arrow=True); s.path("M720 808C720 872 142 872 142 812", MUTED, 1.6, "4 3", arrow=True)
s.text(273, 738, "notices", 10.5, fill=DEAD, anchor="middle"); s.text(539, 735, "break sight AND sneak", 10.5, bold=True, fill=PLAYER, anchor="middle")
s.text(540, 832, "notices again", 10.5, fill=DEAD, anchor="middle"); s.text(420, 871, "gives up; by day it goes to ground in 45 s, at night in 5 min", 10.5, fill=MUTED, anchor="middle") if False else None
s.para(150, 862, 560, "Gives up. By day it goes to ground after 45 s, at night after 5 min.", 10.5, fill=MUTED, anchor="middle")
s.box(34, 900, 364, 112, "What changed from 2.9.1", "- Walls and sprinting count at all.\n- Crouching in plain view no longer switches the chase on and off at random.\n- An open door no longer makes you untouchable.", INK)
s.notes(412, 900, 370, 112, ["Is x 0.65 through walls too strong, or too weak?", "Should a lit torch at night make you easier to see?"])
s.box(500, 588, 282, 78, "Worked example", "Rain (24) x sneak (0.4) x wall (0.65) = 6 blocks, and even then 1 look in 4.", INK)
s.legend(34, 1034, [("box", DEAD, "in the open"), ("box", PLAYER, "cover or your action"), ("box", VANILLA, "world setting")])
s.save("../sheets/3-what-makes-a-zombie-notice-you.html")
