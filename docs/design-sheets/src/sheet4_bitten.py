from common import *
s = Sheet(8.5, 11, "Can a bitten player still be saved?", "The infection clock on top, what the cure costs under it. Four bites in a minute start it, two from an Alpha.", meta(), "Letter 8.5 x 11 in")
x0, dw = 96, 82
def X(d): return x0 + d * dw
s.section(34, 108, "The clock, in game days (48 real minutes each)", 748)
top = 128
for d in range(0, 9):
    if d < 8: s.rect(X(d) + dw * .5, top, dw * .5, 250, fill=NIGHT, stroke="none")
    s.line(X(d), top, X(d), top + 250, LINE); s.text(X(d), top - 4, f"day {d}" if d else "bitten", 10.5, bold=True, anchor="middle")
s.text(90, 152, "NO CURE", 10.5, bold=True, fill=DEAD, anchor="end")
s.rect(X(0), 138, 7 * dw, 20, fill=TINT[DEAD], stroke=DEAD); s.text(X(0) + 8, 152, "poisoned: 0.2 damage every 10 s", 10.5); s.flag(X(7), 148, "X")
s.text(X(7) + 14, 152, "dead", 11, bold=True, fill=DEAD)
s.text(90, 192, "START BY", 10.5, bold=True, fill=PLAYER, anchor="end")
s.rect(X(0), 178, 2 * dw, 20, fill=PLAYER, stroke=PLAYER); s.text(X(1), 192, "first dose in here", 10.5, bold=True, fill="#fff", anchor="middle")
for i in range(3): s.rect(X(2 + 1.5 * i), 178, 1.5 * dw, 20, fill=TINT[VANILLA], stroke=VANILLA, dash="4 3"); s.text(X(2.75 + 1.5 * i), 192, f"poultice {i+1}: +1.5", 10.5, fill=VANILLA, anchor="middle")
def course(y, start, label):
    s.text(90, y + 14, label, 10.5, bold=True, fill=PLAYER, anchor="end")
    s.rect(X(start), y + 5, 5 * dw, 10, fill=TINT[PLAYER], stroke=PLAYER)
    for i in range(6):
        s.circle(X(start + i), y + 10, 10, fill=PLAYER, stroke="#fff"); s.text(X(start + i), y + 14, str(i + 1), 11, bold=True, fill="#fff", anchor="middle")
    s.text(X(start + 5) + 14, y + 14, "cured", 11, bold=True, fill=PLAYER)
course(220, .5, "EARLY"); course(262, 2, "LATEST")
s.para(X(0) + 4, 296, 640, "Each dose heals 20 HP and the poison halves after the first. A course started in time can always be finished: the deadline moves with it. While you are offline the clock stops.", 10.5)
s.line(X(0), 346, X(8), 346, LINE)
s.text(X(0) + 4, 364, "Nights in the way: 2 before the first dose at the latest, 5 more before the last.", 10.5, fill=MUTED)
# economy
s.section(34, 416, "What six doses cost, and who has to fall for it", 748)
s.box(34, 436, 150, 76, "Rot Concentrate", "24 Rot: 6 in each of 4 pot slots", DEAD)
s.box(222, 436, 150, 76, "Mycobiotic x 3", "+ 1 poisonous mushroom, in a pot", VANILLA)
s.box(410, 436, 164, 76, "Mycobiotic Cure", "+ 1 clean bandage or horsetail poultice each", PLAYER)
s.box(612, 436, 170, 76, "Twice over = 6 doses", "48 Rot, 2 mushrooms, 6 bandages", PLAYER)
for a, b in ((184, 218), (372, 406), (574, 608)): s.path(f"M{a} 474L{b} 474", INK, 1.8, arrow=True)
s.text(34, 544, "Zombies to put down (3 Rot each)", 11, bold=True)
def dots(y, n, per, label, c):
    s.text(34, y + 9, label, 10.5, bold=True, fill=c)
    for i in range(n): s.circle(136 + (i % per) * 13, y + 5 + (i // per) * 13, 5, fill=c, stroke="none")
dots(556, 48, 48, "2.9.1:   48", MUTED); dots(580, 16, 48, "2.10:    16", DEAD)
s.path(f"M{136 + 8*13 - 6.5} 574L{136 + 8*13 - 6.5} 598", INK, 1.2, "3 2")
s.text(136 + 16 * 13 + 4, 589, "8 for doses 1 to 3, 8 more by dose 4", 10.5, fill=MUTED)
s.para(34, 606, 748, "**Alone:** five new zombies rise in your zone a night, so two nights give up to 10. That now covers the first pot in time. At 48 it could not be done without a horde or a group.", 11)
# death
s.section(34, 664, "If you die anyway: your body gets up", 748)
b = [(34, "You fall", "bitten or not", DEAD), (226, "It rises", "15 s later, in your clothes, bags and hotbar", DEAD), (418, "It settles", "nobody near for 5 min: stored whole, in a journal on disk", SERVER), (610, "You come back", "within 40 blocks it wakes, day or night", PLAYER)]
for x, h, t, c in b: s.box(x, 684, 172, 78, h, t, c, hs=13)
for a in (206, 398, 590): s.path(f"M{a} 722L{a+16} 722", INK, 1.8, arrow=True)
s.box(34, 776, 364, 76, "Put it down", "30 HP. Everything drops. It is never deleted, and a full server still wakes it for its owner.", PLAYER, hs=13)
s.box(412, 776, 370, 76, "Before 2.10", "A settled body woke only at night, when its owner stood there with nothing to fight it with.", MUTED, hs=13)
s.box(34, 868, 364, 144, "Watch these numbers", "- 5 a night x 3 Rot = 15 Rot. The first pot needs 24.\n- A Bloater drops 32 more Rot, so one is a pot.\n- Poultices only help before dose 1.\n- Rot is also bait and camouflage: every pot is a choice.", INK, hs=13)
s.notes(412, 868, 370, 144, ["Is 16 zombies the right price for a mistake?", "Should the horsetail poultice alone carry an early player?"])
s.legend(34, 1034, [("box", DEAD, "the dead"), ("box", PLAYER, "your action"), ("box", VANILLA, "vanilla item"), ("box", SERVER, "stored"), ("night", NIGHT, "night")])
s.save("../sheets/4-can-a-bitten-player-be-saved.html")
