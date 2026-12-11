"""The six map-menu icons (Intro polish, item 5), in the notebook's ink: paper fills under black ink outlines, drawn by inklib strokes.

    python Tools/ui/icons/make_icons.py --menu        # writes the textures and Docs/ui/menu_icons.png

Each icon is drawn on a 128 x 128 grid (y down) and exported twice: normal (ink 5.2 px) and bold (ink 7.4 px: the hover outline,
about +1 screen px at the menu size of 56-64 px). An icon with a moving part is split into layers that the game moves on a click:
    cycles   = hourglass              (one layer: the whole glass flips 180 degrees)
    sandbox  = compass + needle       (the needle swings about the centre)
    load     = book + ribbon          (the bookmark ribbon drops)
    settings = gear                   (one layer: turns)
    help     = ring + mark            (the question mark bounces)
    quit     = frame + door           (the door opens: scaled about its hinge on the left)
Files: Assets/_Project/Resources/Ink/menu_<icon>_<layer>[_bold].png (the import rule for Resources/Ink: trilinear, mipmaps, no compression).
"""
import math
import os

from PIL import Image, ImageDraw, ImageFont

from inklib import INK, PAPER, RED_INK, Sheet, arc, hex_rgb

S = 128          # final texture size
SS = 4           # supersampling
LINE, BOLD = 5.2, 7.4

ICONS = [  # (action, icon name, layers)
    ("cycles", "hourglass", ["glass"]),
    ("sandbox", "compass", ["body", "needle"]),
    ("load", "bookmark", ["book", "ribbon"]),
    ("settings", "gear", ["gear"]),
    ("help", "question", ["ring", "mark"]),
    ("quit", "door", ["frame", "door"]),
]


class Layer:
    """Paper fills (and coloured fills) under ink strokes, composed into one RGBA image."""

    def __init__(self, line):
        self.line = line
        self.paper = Sheet(S, S, SS)
        self.color = {}            # hex -> Sheet of coloured fills (drawn above the paper, under the ink)
        self.ink = Sheet(S, S, SS)

    def fill(self, poly, color=None):
        if color is None:
            self.paper.fill(poly)
        else:
            self.color.setdefault(color, Sheet(S, S, SS)).fill(poly)

    def disc(self, cx, cy, r, color=None):
        sh = self.paper if color is None else self.color.setdefault(color, Sheet(S, S, SS))
        sh.ellipse(cx, cy, r)

    def stroke(self, pts, w=1.0, closed=False, smooth=False):
        p = list(pts) + ([pts[0], pts[1]] if closed else [])
        self.ink.pen(p, width=self.line * w, smooth=smooth, wobble=0.04, seed=len(pts))

    def dot(self, cx, cy, r):
        self.ink.ellipse(cx, cy, r)

    def image(self):
        out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        out.alpha_composite(self.paper.rgba(PAPER))
        for col, sh in self.color.items():
            out.alpha_composite(sh.rgba(col))
        out.alpha_composite(self.ink.rgba(INK))
        return out


def rect(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


# ------------------------------------------------------------------ the icons (each fills one Layer per layer name)
def hourglass(L, part):
    L.fill(rect(26, 12, 102, 24)); L.fill(rect(26, 104, 102, 116))
    L.stroke(rect(26, 12, 102, 24), closed=True); L.stroke(rect(26, 104, 102, 116), closed=True)
    L.stroke([(33, 24), (33, 104)], 0.8); L.stroke([(95, 24), (95, 104)], 0.8)
    left = [(42, 24), (43, 42), (58, 60), (61, 64), (58, 68), (43, 86), (42, 104)]
    right = [(128 - x, y) for x, y in left]
    glass = left + list(reversed(right))
    L.fill(glass)
    L.fill([(46, 104), (64, 88), (82, 104)], INK)                 # the sand that has run down
    L.fill([(53, 50), (75, 50), (64, 61)], INK)                    # what is left on top
    L.stroke([(64, 62), (64, 92)], 0.35)                           # the thin stream
    L.stroke(left, smooth=True); L.stroke(right, smooth=True)


def compass(L, part):
    if part == "body":
        L.disc(64, 64, 52); L.stroke(arc(64, 64, 52, 0, 360, 64), closed=True)
        L.stroke(arc(64, 64, 42, 0, 360, 64), 0.45, closed=True)
        for a in range(0, 360, 90):
            ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
            L.stroke([(64 + ca * 34, 64 + sa * 34), (64 + ca * 42, 64 + sa * 42)], 0.7)
        for a in range(45, 360, 90):
            ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
            L.stroke([(64 + ca * 38, 64 + sa * 38), (64 + ca * 42, 64 + sa * 42)], 0.45)
        L.disc(64, 6, 6); L.stroke(arc(64, 6, 6, 0, 360, 20), 0.7, closed=True)   # the ring on top
    else:
        north = [(64, 24), (72, 64), (56, 64)]
        south = [(56, 64), (72, 64), (64, 104)]
        L.fill(north, RED_INK); L.fill(south)
        L.stroke(north + [(64, 104), (72, 64)], 0.8)
        L.stroke([(64, 24), (56, 64), (64, 104)], 0.8)
        L.dot(64, 64, 4.5)


def bookmark(L, part):
    if part == "book":
        cover = rect(20, 22, 104, 92)
        L.fill(rect(24, 92, 108, 104)); L.stroke([(24, 92), (24, 104), (108, 104), (108, 92)], 0.8)   # the pages under the cover
        L.stroke([(28, 98), (104, 98)], 0.35)
        L.fill(cover); L.stroke(cover, closed=True)
        L.stroke([(32, 22), (32, 92)], 0.6)                         # the spine fold
        L.stroke([(44, 40), (86, 40)], 0.4); L.stroke([(44, 50), (76, 50)], 0.4)
    else:
        rib = [(72, 60), (90, 60), (90, 122), (81, 112), (72, 122)]
        L.fill(rib, RED_INK); L.stroke(rib, 0.8, closed=True)


def gear(L, part):
    n, ro, ri = 8, 56, 44
    pts = []
    for k in range(n):
        a0 = 2 * math.pi * k / n
        for da, r in ((-0.16, ri), (-0.11, ro), (0.11, ro), (0.16, ri)):
            pts.append((64 + r * math.cos(a0 + da), 64 + r * math.sin(a0 + da)))
        # the valley between teeth follows the inner circle
        for j in range(1, 4):
            a = a0 + 0.16 + (2 * math.pi / n - 0.32) * j / 4
            pts.append((64 + ri * math.cos(a), 64 + ri * math.sin(a)))
    L.fill(pts); L.stroke(pts, closed=True)
    L.stroke(arc(64, 64, 17, 0, 360, 40), 0.9, closed=True)
    L.stroke(arc(64, 64, 31, 0, 360, 56), 0.35, closed=True)


def question(L, part):
    if part == "ring":
        L.disc(64, 64, 54); L.stroke(arc(64, 64, 54, 0, 360, 72), closed=True)
    else:
        L.ink.pen([(44, 46), (47, 33), (58, 26), (72, 27), (82, 36), (82, 48), (72, 57), (64, 64), (64, 76)],
                  width=L.line * 1.9, nib=None, smooth=True, taper=(10, 4), min_taper=0.6, seed=4)
        L.dot(64, 94, L.line * 1.15)


def door(L, part):
    if part == "frame":
        L.fill(rect(30, 14, 98, 114), INK)                          # the dark doorway behind the door
        L.stroke([(24, 114), (24, 8), (104, 8), (104, 114)], 1.0)
        L.stroke([(12, 116), (116, 116)], 0.8)                      # the floor line
    else:
        panel = rect(30, 14, 98, 114)
        L.fill(panel); L.stroke(panel, 0.85, closed=True)
        L.stroke(rect(40, 24, 88, 58), 0.4, closed=True); L.stroke(rect(40, 68, 88, 104), 0.4, closed=True)
        L.disc(86, 64, 4.5); L.stroke(arc(86, 64, 4.5, 0, 360, 16), 0.5, closed=True)


DRAW = {"hourglass": hourglass, "compass": compass, "bookmark": bookmark, "gear": gear, "question": question, "door": door}


def render_all():
    """{icon: {layer: {"normal": img, "bold": img}}}"""
    out = {}
    for action, name, layers in ICONS:
        out[name] = {}
        for part in layers:
            imgs = {}
            for kind, w in (("normal", LINE), ("bold", BOLD)):
                L = Layer(w)
                DRAW[name](L, part)
                imgs[kind] = L.image()
            out[name][part] = imgs
    return out


def composed(layers, kind):
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    for part, imgs in layers.items():
        img.alpha_composite(imgs[kind])
    return img


def export(icons, tex_dir):
    os.makedirs(tex_dir, exist_ok=True)
    n = 0
    for name, layers in icons.items():
        for part, imgs in layers.items():
            for kind, img in imgs.items():
                img.save(os.path.join(tex_dir, "menu_%s_%s%s.png" % (name, part, "_bold" if kind == "bold" else "")))
                n += 1
    return n


def sheet(icons, path, font_dir):
    """Docs/ui/menu_icons.png: each icon at 64 px and 128 px, normal and hover (bold, 110 %), on paper and on a country fill, with its layers."""
    f = ImageFont.truetype(os.path.join(font_dir, "Caveat-SemiBold.ttf"), 30)
    fs = ImageFont.truetype(os.path.join(font_dir, "IBMPlexSans-SemiBold.ttf"), 15)
    cw, ch = 300, 330
    W, H = 3 * cw + 20, 2 * ch + 60
    im = Image.new("RGBA", (W, H), PAPER + "FF")
    d = ImageDraw.Draw(im)
    g = hex_rgb("#9FB2C4")
    for x in range(0, W, 24):
        d.line([(x, 0), (x, H)], fill=g + (56,))
    for y in range(0, H, 24):
        d.line([(0, y), (W, y)], fill=g + (56,))
    d.text((14, 12), "Map menu icons (Intro polish, item 5): 64 px as in the menu at 1080p, hover = bold ink at 110 %; layers that move on a click", font=fs, fill=INK)
    labels = {"hourglass": "Cycles", "compass": "Sandbox", "bookmark": "Load", "gear": "Settings", "question": "Help", "door": "Quit"}
    fills = ["#7FA36C", "#D98E73", "#8FA8D6", "#D7B95E", "#B48CC4", "#93B7A4"]
    for i, (action, name, layers) in enumerate(ICONS):
        x0, y0 = 10 + (i % 3) * cw, 44 + (i // 3) * ch
        d.rounded_rectangle([x0 + 4, y0, x0 + cw - 8, y0 + ch - 12], 10, outline=INK, width=2)
        lay = icons[name]
        normal, bold = composed(lay, "normal"), composed(lay, "bold")
        im.alpha_composite(normal.resize((64, 64), Image.LANCZOS), (x0 + 20, y0 + 20))
        hb = bold.resize((70, 70), Image.LANCZOS)
        im.alpha_composite(hb, (x0 + 100, y0 + 17))
        d.text((x0 + 20 + 32, y0 + 90), "rest", font=fs, fill=INK, anchor="ma")
        d.text((x0 + 100 + 35, y0 + 90), "hover", font=fs, fill=INK, anchor="ma")
        # on a country fill, with the label in the display face as in the menu
        d.rectangle([x0 + 180, y0 + 14, x0 + cw - 20, y0 + 112], fill=fills[i])
        im.alpha_composite(normal.resize((64, 64), Image.LANCZOS), (x0 + 180 + (cw - 200 - 64) // 2, y0 + 18))
        d.text((x0 + 180 + (cw - 200) // 2, y0 + 96), labels[name], font=f, fill=INK, anchor="mm")
        im.alpha_composite(normal, (x0 + 14, y0 + 124))
        d.text((x0 + 150, y0 + 130), "%s (%s)" % (labels[name], action), font=fs, fill=INK)
        lx = x0 + 150
        for j, part in enumerate(lay):
            im.alpha_composite(lay[part]["normal"].resize((56, 56), Image.LANCZOS), (lx + j * 66, y0 + 160))
            d.text((lx + j * 66 + 28, y0 + 220), part, font=fs, fill=INK, anchor="ma")
        d.text((x0 + 14, y0 + 262), "128 px texture; ink 5.2 px, bold 7.4 px", font=fs, fill="#575757")
    im.convert("RGB").save(path)
