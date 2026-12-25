from common import *
s = Sheet(8.5, 11, "How long does a base hold, tonight and by day 70?", "Left to right is time in every chart. A horde lasts 600 real seconds.", meta(), "Letter 8.5 x 11 in")
s.section(34, 108, "Tonight: seconds until one block falls", 748)
x0, w = 190, 560
def X(t): return x0 + t / 600 * w
for t in range(0, 601, 60): s.line(X(t), 136, X(t), 356, LINE, .8); s.text(X(t), 131, str(t), 10, fill=MUTED, anchor="middle")
s.text(X(600) + 14, 131, "s", 10, fill=MUTED)
per = 2.5 / .9 / 2                         # seconds per point of reinforcement, one zombie, horde night
tiers = [("Plain block", 1, MUTED), ("Wood fort (5)", 5, VANILLA), ("Copper fort (50)", 50, VANILLA), ("Iron fort (300)", 300, VANILLA)]
y = 146
for name, r, c in tiers:
    s.text(180, y + 24, name, 12, bold=True, anchor="end")
    for i, n in enumerate((1, 3)):
        t = max(2.5 / .9, r * per) / n; yy = y + 6 + i * 18
        s.rect(X(0), yy, max(3, t / 600 * w), 14, fill=DEAD if n == 1 else TINT[DEAD], stroke=DEAD)
        s.text(X(t) + 6, yy + 11, f"{t:.0f} s, {n} zombie" + ("s on the same block" if n > 1 else ""), 10.5)
    y += 53
s.path(f"M{X(600)} 136L{X(600)} 356", PLAYER, 2.4); s.text(X(600) - 6, 200, "horde ends", 10.5, bold=True, fill=PLAYER, anchor="end")
s.para(34, 366, 748, "Fort = placed inside a stronghold's zone. On other nights the same work takes 2.8 times as long (iron: 19 minutes). **They only hit what stands between them and you**, and only after 5 s without progress.", 10.5)
bx = [("Light", "Nothing rises above light 12, hordes included.", PLAYER), ("Land claim", "Walls and doors inside are untouchable (server option to change that).", PLAYER), ("Stakes, rot bait", "Hold them 3 to 20 s; feed them 2 s a piece.", PLAYER), ("Doors", "Hordes open unlocked, unclaimed doors.", DEAD)]
for i, (h, t, c) in enumerate(bx): s.box(34 + i * 190, 410, 178, 74, h, t, c)
# hordes over time
s.section(34, 518, "Every seventh night: zombies in the waves around you, if you keep holding", 748)
base, gx = 690, 60
for i in range(10):
    night = 7 * (i + 1); extra = min(4, i // 2); total = 13 + 4 * extra; x = gx + i * 72
    s.rect(x, base - 13 * 4.4, 46, 13 * 4.4, fill=DEAD, stroke="none")
    if extra: s.rect(x, base - total * 4.4, 46, 4 * extra * 4.4, fill=VANILLA, stroke="none")
    s.text(x + 23, base - total * 4.4 - 5, str(total), 12, bold=True, anchor="middle"); s.text(x + 23, base + 15, f"night {night}", 10, fill=MUTED, anchor="middle")
s.line(50, base, 770, base, INK, 1.2)
s.para(60, 534, 330, "Average of 4 waves (3 to 5, then 1 to 5 three times). **+1 a wave for every 2 nights you held**, 4 at most.", 10.5)
s.para(34, 716, 748, "Counted per player: a newcomer on an old server starts at night 7's size. Dying in a horde takes one held night back. When it ends you are told how many you put down.", 10.5)
# held ground
s.section(34, 772, "Every ordinary night: new zombies in a zone you keep clear", 364)
for i, n in enumerate((5, 4, 3, 2, 1, 1)):
    x = 44 + i * 58
    s.rect(x, 900 - n * 17, 44, n * 17, fill=PLAYER, stroke="none"); s.text(x + 22, 900 - n * 17 - 5, str(n), 12, bold=True, anchor="middle")
    s.text(x + 22, 914, ("start" if i == 0 else f"held {i}" if i < 5 else "after"), 10, fill=MUTED, anchor="middle")
s.line(38, 900, 392, 900, INK, 1.2)
s.box(412, 772, 370, 146, "A sunset counts as held when", "- a living player stands in the zone,\n- none of the dead are left in it, walking or stored,\n- nobody died there that day.\n\nA death takes 2 back. An empty zone loses 1 a sunset. Hordes and migrations still come: calmer, never safe.", PLAYER, hs=12.5)
s.notes(34, 934, 748, 82, ["Should hordes besiege land claims on your server? (HordeSiegesClaims, off today)", "Is 29 zombies at night 63 enough of a threat for four players in iron?"])
s.legend(34, 1036, [("box", DEAD, "the dead"), ("box", PLAYER, "your work"), ("bar", VANILLA, "growth from nights you held")])
s.save("../sheets/5-how-long-does-a-base-hold.html")
