"""Small SVG sheet toolkit for the one-page designs (no browser needed).

Every sheet is one inline SVG at its true print size inside a single HTML file.
Text is measured with Liberation Sans (same widths as Arial), so wrapping is
decided here and a box that cannot hold its text fails the build instead of
overflowing on the page. Units are px at 96 per inch.
"""
import html
from PIL import ImageFont

INK, MUTED, LINE, PAPER, PANEL = "#1f231c", "#5c6156", "#b4b3a6", "#fbfaf5", "#f1efe6"
VANILLA, DEAD, PLAYER, SERVER = "#a86400", "#b0261c", "#1d5c8a", "#5a4a8a"   # the four meanings of colour
TINT = {VANILLA: "#fbeed8", DEAD: "#f9e3df", PLAYER: "#dfebf4", SERVER: "#e8e4f3", INK: "#ffffff", MUTED: PANEL}
NIGHT = "#d5d8e6"
FONT = "Arial, 'Liberation Sans', Helvetica, sans-serif"
_F = {}


def font(size, bold):
    key = (round(size * 4), bold)
    if key not in _F:
        name = "LiberationSans-Bold.ttf" if bold else "LiberationSans-Regular.ttf"
        _F[key] = ImageFont.truetype("/usr/share/fonts/truetype/liberation/" + name, key[0])
    return _F[key]


def width(s, size, bold=False):
    return font(size, bold).getlength(s) / 4


def runs(s, bold):
    """'**bold** plain' -> [(text, bold)]."""
    out, on = [], bold
    for i, part in enumerate(s.split("**")):
        if part:
            out.append((part, on if i % 2 == 0 else True))
    return out


def wrap(s, size, w, bold=False):
    lines = []
    for para in s.split("\n"):
        words, open_end = [], False                          # did the last run end in the middle of a word?
        for text, b in runs(para, bold):
            for i, word in enumerate(text.split(" ")):
                if not word:
                    continue
                if i == 0 and open_end:
                    words[-1].append((word, b))          # glued to the previous run
                else:
                    words.append([(word, b)])
            open_end = text[-1] != " "
        line, lw = [], 0.0
        for word in words:
            ww = sum(width(t, size, b) for t, b in word)
            gap = width(" ", size) if line else 0
            if line and lw + gap + ww > w:
                lines.append(line)
                line, lw, gap = [], 0.0, 0
            if ww > w + .5:
                raise ValueError(f"word too wide ({ww:.0f}>{w:.0f}): {word}")
            line.append(word)
            lw += gap + ww
        lines.append(line)
    return lines


class Sheet:
    def __init__(self, w_in, h_in, title, sub, meta, size_name):
        self.w, self.h = int(w_in * 96), int(h_in * 96)
        self.w_in, self.h_in, self.title = w_in, h_in, title
        self.o, self.boxes, self.minfont = [], [], 99
        self.rect(0, 0, self.w, self.h, fill=PAPER, stroke="none")
        self.m = 34
        self.text(self.m, 50, title, 27 if w_in > 12 else 22, bold=True)
        self.text(self.m, 72 if w_in > 12 else 68, sub, 13 if w_in > 12 else 11, fill=MUTED)
        x = self.w - self.m
        for i, line in enumerate(meta + [f"Print size: {size_name}"]):
            self.text(x, 34 + i * 13, line, 10, fill=MUTED, anchor="end", bold=(i == 0))
        self.line(self.m, 84, self.w - self.m, 84, INK, 1.6)

    # --- primitives
    def raw(self, s):
        self.o.append(s)

    def rect(self, x, y, w, h, fill="#fff", stroke=LINE, sw=1, r=0, dash=None):
        d = f' stroke-dasharray="{dash}"' if dash else ""
        self.raw(f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" rx="{r}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"{d}/>')

    def circle(self, x, y, r, fill="none", stroke=INK, sw=1, dash=None, op=1):
        d = f' stroke-dasharray="{dash}"' if dash else ""
        self.raw(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{r:.1f}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" fill-opacity="{op}"{d}/>')

    def line(self, x1, y1, x2, y2, color=INK, sw=1, dash=None, arrow=False):
        self.path(f"M{x1:.1f} {y1:.1f}L{x2:.1f} {y2:.1f}", color, sw, dash, arrow)

    def path(self, d, color=INK, sw=1.4, dash=None, arrow=False, fill="none", both=False, op=1):
        da = f' stroke-dasharray="{dash}"' if dash else ""
        mk = f' marker-end="url(#a{color[1:]})"' if arrow else ""
        mk += f' marker-start="url(#s{color[1:]})"' if both else ""
        self.raw(f'<path d="{d}" fill="{fill}" fill-opacity="{op}" stroke="{color}" stroke-width="{sw}" stroke-linejoin="round"{da}{mk}/>')

    def text(self, x, y, s, size=11, fill=INK, bold=False, anchor="start", rot=None):
        self.minfont = min(self.minfont, size)
        spans = "".join(f'<tspan font-weight="{700 if b else 400}">{html.escape(t)}</tspan>' for t, b in runs(s, bold))
        r = f' transform="rotate({rot} {x:.1f} {y:.1f})"' if rot else ""
        w = sum(width(t, size, b) for t, b in runs(s, bold))
        x0 = x - (w if anchor == "end" else w / 2 if anchor == "middle" else 0)
        if not rot and (x0 < 0 or x0 + w > self.w):
            raise ValueError(f"off the page: {s}")
        self.raw(f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" fill="{fill}" text-anchor="{anchor}" xml:space="preserve"{r}>{spans}</text>')
        return w

    def para(self, x, y, w, s, size=11, fill=INK, bold=False, lead=1.27, max_h=None, anchor="start"):
        """Wrapped text; y is the top. Returns the bottom y. Raises when it does not fit max_h."""
        self.minfont = min(self.minfont, size)
        yy = y + size * .95
        n = 0
        for line in wrap(s, size, w, bold):
            if line:
                parts = []
                for i, word in enumerate(line):
                    for j, (t, b) in enumerate(word):
                        t = (" " if i and j == 0 else "") + t
                        if parts and parts[-1][1] == b:
                            parts[-1][0] += t
                        else:
                            parts.append([t, b])
                spans = "".join(f'<tspan font-weight="{700 if b else 400}">{html.escape(t)}</tspan>' for t, b in parts)
                xx = x + (w / 2 if anchor == "middle" else 0)
                self.raw(f'<text x="{xx:.1f}" y="{yy + n * size * lead:.1f}" font-size="{size}" fill="{fill}" text-anchor="{anchor}" xml:space="preserve">{spans}</text>')
            n += 1
        bottom = y + n * size * lead
        if max_h is not None and bottom > y + max_h + 1:
            raise ValueError(f"text overflows by {bottom - y - max_h:.0f}px: {s[:60]}")
        return bottom

    # --- composites
    def box(self, x, y, w, h, head=None, body="", color=INK, size=10.5, hs=12, fill=None, pad=8, dash=None, sw=1.3, center=False):
        self._claim(x, y, w, h, head or body)
        self.rect(x, y, w, h, fill=fill or TINT.get(color, "#fff"), stroke=color, sw=sw, r=4, dash=dash)
        yy = y + pad - 1
        an = "middle" if center else "start"
        if head:
            yy = self.para(x + pad, yy, w - 2 * pad, head, hs, fill=color, bold=True, lead=1.15, anchor=an) + 2
        if body:
            self.para(x + pad, yy, w - 2 * pad, body, size, max_h=y + h - yy - 3, anchor=an)
        elif yy > y + h:
            raise ValueError("head overflows: " + head)

    def _claim(self, x, y, w, h, name):
        for (a, b, c, d, n) in self.boxes:
            if x < a + c - 1 and a < x + w - 1 and y < b + d - 1 and b < y + h - 1:
                raise ValueError(f"boxes overlap: {name!r} and {n!r}")
        if x < 0 or y < 0 or x + w > self.w or y + h > self.h:
            raise ValueError("box off the page: " + str(name))
        self.boxes.append((x, y, w, h, name))

    def section(self, x, y, s, w=None, color=INK):
        self.text(x, y, s, 13, fill=color, bold=True)
        if w:
            self.line(x, y + 5, x + w, y + 5, LINE, 1)

    def pill(self, x, y, s, color, size=9.5, solid=True):
        w = width(s, size, True) + 12
        self.rect(x, y, w, size + 7, fill=color if solid else "#fff", stroke=color, r=(size + 7) / 2)
        self.text(x + w / 2, y + size + 1.8, s, size, fill="#fff" if solid else color, bold=True, anchor="middle")
        return w

    def flag(self, x, y, n, color=DEAD):
        self.circle(x, y, 9.5, fill=color, stroke="#fff", sw=1.5)
        self.text(x, y + 3.8, str(n), 10.5, fill="#fff", bold=True, anchor="middle")

    def table(self, x, y, cols, rows, size=10, rh=19, head_color=INK, align=None, fills=None):
        """cols=[(title,width)]; rows of strings; returns bottom y. Cells must fit on one line."""
        cx = x
        total = sum(w for _, w in cols)
        self.rect(x, y, total, rh, fill=head_color, stroke=head_color)
        for i, (t, w) in enumerate(cols):
            self._cell(cx, y, w, rh, t, size, "#fff", True, (align or {}).get(i, "start"))
            cx += w
        yy = y + rh
        for r, row in enumerate(rows):
            cx = x
            for i, (t, (_, w)) in enumerate(zip(row, cols)):
                f = (fills or {}).get((r, i), "#fff" if r % 2 == 0 else PANEL)
                self.rect(cx, yy, w, rh, fill=f, stroke=LINE, sw=.7)
                self._cell(cx, yy, w, rh, t, size, INK, False, (align or {}).get(i, "start"))
                cx += w
            yy += rh
        return yy

    def _cell(self, x, y, w, h, t, size, fill, bold, an):
        tw = sum(width(a, size, b) for a, b in runs(t, bold))
        if tw > w - 8:
            raise ValueError(f"cell too wide ({tw:.0f}>{w - 8:.0f}): {t}")
        px = x + 5 if an == "start" else x + w / 2 if an == "middle" else x + w - 5
        self.text(px, y + h / 2 + size * .36, t, size, fill=fill, bold=bold, anchor=an)

    def legend(self, x, y, items, size=10):
        for kind, color, label in items:
            if kind == "box":
                self.rect(x, y - 9, 14, 11, fill=TINT.get(color, color), stroke=color if color in TINT else LINE, sw=1.3, r=2)
            elif kind == "night":
                self.rect(x, y - 9, 14, 11, fill=NIGHT, stroke=LINE)
            elif kind == "flag":
                self.circle(x + 7, y - 3.5, 6.5, fill=color, stroke="none")
            else:
                self.path(f"M{x} {y - 3.5}L{x + 14} {y - 3.5}", color, 2, "4 3" if kind == "dash" else None, arrow=(kind != "bar"))
            x += 20
            x += self.text(x, y, label, size, fill=MUTED) + 16
        return x

    def notes(self, x, y, w, h, questions):
        self._claim(x, y, w, h, "notes")
        self.rect(x, y, w, h, fill="#fff", stroke=MUTED, dash="5 4", r=4)
        self.text(x + 9, y + 17, "Notes / open questions", 11, bold=True, fill=MUTED)
        yy = y + 24
        for q in questions:
            yy = self.para(x + 9, yy, w - 18, "☐ " + q if False else "- " + q, 10, max_h=y + h - yy) + 2
        while yy + 20 < y + h - 4:
            yy += 20
            self.line(x + 9, yy, x + w - 9, yy, "#dddccf", .8)

    def save(self, path):
        colors = sorted({c for c in (INK, MUTED, VANILLA, DEAD, PLAYER, SERVER, LINE)})
        defs = "".join(
            f'<marker id="a{c[1:]}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="8" markerHeight="8" markerUnits="userSpaceOnUse" orient="auto"><path d="M0 0L10 5L0 10z" fill="{c}"/></marker>'
            f'<marker id="s{c[1:]}" viewBox="0 0 10 10" refX="1" refY="5" markerWidth="8" markerHeight="8" markerUnits="userSpaceOnUse" orient="auto"><path d="M10 0L0 5L10 10z" fill="{c}"/></marker>' for c in colors)
        svg = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {self.w} {self.h}" width="{self.w}" height="{self.h}" '
               f'font-family="{FONT}" role="img" aria-label="{html.escape(self.title)}"><defs>{defs}</defs>{"".join(self.o)}</svg>')
        page = f"""<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{html.escape(self.title)}</title>
<style>
@page {{ size: {self.w_in}in {self.h_in}in; margin: 0; }}
html, body {{ margin: 0; background: #d9d8cf; }}
.sheet {{ width: {self.w}px; max-width: 100%; margin: 18px auto; box-shadow: 0 2px 14px rgba(0,0,0,.25); line-height: 0; }}
.sheet svg {{ width: 100%; height: auto; display: block; }}
@media print {{ html, body {{ background: #fff; -webkit-print-color-adjust: exact; print-color-adjust: exact; }}
.sheet {{ margin: 0; box-shadow: none; width: {self.w_in}in; max-width: none; break-inside: avoid; }} }}
</style></head><body><main class="sheet">{svg}</main></body></html>
"""
        open(path, "w", encoding="utf-8").write(page)
        open(path.replace(".html", ".svg"), "w", encoding="utf-8").write(svg)
        used = sum(w * h for _, _, w, h, _ in self.boxes) / (self.w * self.h)
        print(f"{path.split('/')[-1]}: {self.w_in}x{self.h_in} in, smallest text {self.minfont}px = {self.minfont * .75:.1f}pt, boxes cover {used:.0%}")
