"""Generate the draft icon set and its contact sheets.

    python Tools/ui/icons/make_icons.py            # icons + sheets into Tools/ui/icons/out/
    python Tools/ui/icons/make_icons.py --docs     # also copy the sheets to Docs/ui/icons_draft_*.png

Needs Pillow. Each icon is code (icons_def.py) on a 64x64 grid; nothing here touches the game.
"""
import os
import sys
import math

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from PIL import Image, ImageDraw, ImageFont  # noqa: E402
from iconlib import *  # noqa: E402,F401,F403
import icons_def  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(HERE, "out")
FONTS = os.path.join(ROOT, "Assets", "_Project", "Fonts", "Resources")


def font(name, size):
    return ImageFont.truetype(os.path.join(FONTS, name), size)


MONO = lambda s: font("IBMPlexMono-Medium.ttf", s)
MONOB = lambda s: font("IBMPlexMono-SemiBold.ttf", s)
BRIC = lambda s: font("BricolageGrotesque12pt-Medium.ttf", s)
BRICB = lambda s: font("BricolageGrotesque12pt-SemiBold.ttf", s)

COUNTRIES = {"FOR": "#e2b23c", "VAL": "#3f8f5c", "TNR": "#b5383a", "TOM": "#8c8c8c",
             "HOT": "#5fb0dc", "LIT": "#8a63c4", "LAB": "#7f9a3d", "FES": "#e8dd6a"}


def build_all():
    icons = {}
    for name, group, fn in icons_def.REG:
        ic = Icon()
        fn(ic)
        icons[name] = ic.finish()
    return icons


def small(im, size):
    return im.resize((size, size), Image.BOX)


def put(canvas, im, x, y, size=None):
    if size and size != im.size[0]:
        im = small(im, size)
    canvas.alpha_composite(im, (int(x), int(y)))


def new(w, h, bg):
    return Image.new("RGBA", (w, h), bg + "FF" if len(bg) == 7 else bg)


def text(d, xy, s, f, fill, anchor="la"):
    d.text(xy, s, font=f, fill=fill, anchor=anchor)


# ---------------------------------------------------------------------------------------------
def sheet_all64(icons, path):
    names = list(icons)
    cols, cw, ch = 8, 120, 112
    rows = math.ceil(len(names) / cols)
    W, H = cols * cw + 20, rows * ch + 56
    im = new(W, H, PANEL)
    d = ImageDraw.Draw(im)
    text(d, (14, 12), "ICON DRAFT: all icons at 64 px (native, no scaling)", MONOB(15), PAPER)
    for i, n in enumerate(names):
        cx, cy = 10 + (i % cols) * cw, 44 + (i // cols) * ch
        d.rounded_rectangle([cx + 4, cy + 2, cx + cw - 6, cy + ch - 6], 6, fill=RAISED, outline=LINE)
        put(im, icons[n], cx + (cw - 64) // 2 - 1, cy + 10)
        text(d, (cx + cw // 2 - 1, cy + 84), n, MONO(12), MUTED, "ma")
    im.save(path)


def sheet_zoom(icons, names, path, title):
    cols, z = 4, 3
    cw, ch = 64 * z + 28, 64 * z + 48
    rows = math.ceil(len(names) / cols)
    im = new(cols * cw + 20, rows * ch + 56, PANEL)
    d = ImageDraw.Draw(im)
    text(d, (14, 12), title, MONOB(15), PAPER)
    for i, n in enumerate(names):
        cx, cy = 10 + (i % cols) * cw, 44 + (i // cols) * ch
        d.rounded_rectangle([cx + 4, cy + 2, cx + cw - 6, cy + ch - 6], 6, fill=RAISED, outline=LINE)
        big = icons[n].resize((64 * z, 64 * z), Image.NEAREST)
        put(im, big, cx + 14, cy + 8)
        text(d, (cx + cw // 2 - 1, cy + 64 * z + 14), n, MONO(13), MUTED, "ma")
    im.save(path)


def sheet_small(icons, path):
    names = list(icons)
    cols = 3
    cw, ch = 400, 76
    rows = math.ceil(len(names) / cols)
    im = new(cols * cw + 20, rows * ch + 90, PANEL)
    d = ImageDraw.Draw(im)
    text(d, (14, 12), "ICON DRAFT: 32 px and 24 px on the panel colour #12342A and on ink #0B231A", MONOB(15), PAPER)
    text(d, (14, 36), "each row: name | 32 panel | 24 panel | 32 ink | 24 ink   (64 -> n by area averaging)", MONO(12), MUTED)
    for i, n in enumerate(names):
        cx, cy = 10 + (i % cols) * cw, 66 + (i // cols) * ch
        d.rectangle([cx, cy, cx + cw - 8, cy + ch - 6], fill=PANEL, outline=LINE)
        d.rectangle([cx + 190, cy + 1, cx + cw - 9, cy + ch - 7], fill=INK)
        text(d, (cx + 8, cy + 30), n, MONO(12), MUTED)
        put(im, icons[n], cx + 112, cy + 18, 32)
        put(im, icons[n], cx + 156, cy + 22, 24)
        put(im, icons[n], cx + 224, cy + 18, 32)
        put(im, icons[n], cx + 268, cy + 22, 24)
        put(im, icons[n], cx + 312, cy + 26, 16)
    im.save(path)


def sheet_on_map(icons, path):
    names = list(icons)
    cols = 8
    sw = 56
    # one strip per country colour, 32 px icons in plain rows of 12
    per = 12
    rows_per = math.ceil(len(names) / per)
    H = 52 + len(COUNTRIES) * (rows_per * 44 + 22)
    im = new(max(per * 44 + 120, 780), H, PANEL)
    d = ImageDraw.Draw(im)
    text(d, (14, 12), "ICON DRAFT: 32 px on country colours (the icons sit on the map as well as on panels)", MONOB(15), PAPER)
    y = 44
    for code, hx in COUNTRIES.items():
        d.rectangle([10, y, im.size[0] - 10, y + rows_per * 44 + 6], fill=hx)
        text(d, (16, y + 4), code, MONOB(13), INK)
        for i, n in enumerate(names):
            put(im, icons[n], 70 + (i % per) * 44, y + 4 + (i // per) * 44, 32)
        y += rows_per * 44 + 22
    im.save(path)


# ---------------------------------------------------------------------------------------------
def pill(d, box, fill=None, outline=LINE_STRONG, w=1):
    d.rounded_rectangle(box, (box[3] - box[1]) // 2, fill=fill or mix(PANEL, PAPER, 0.05), outline=outline, width=w)


def sheet_hud(icons, path):
    W, H = 1280, 560
    im = new(W, H, "#7f9a3d")  # LAB olive: a typical map ground to judge contrast
    d = ImageDraw.Draw(im)
    # ---- 1. hotbar ------------------------------------------------------------------------
    d.rectangle([0, 0, W, 46], fill=mix(PANEL, "#000000", 0.0))
    d.rectangle([0, 46, W, 46], fill=LINE)
    d.rounded_rectangle([7, 7, 63, 40], 3, fill="#6b8333")   # a sample flag
    d.polygon([(7, 7), (35, 7), (7, 40)], fill="#e2b23c")
    put(im, icons["flag_frame"], 2, 0, 66)
    chips = [("money", "TREASURY", "683", "+0.0"), ("political_power", "POLITICAL POWER", "50", "+0.0"),
             ("stability", "STABILITY", "79%", ""), ("manpower", "MANPOWER", "20,000", "+0"),
             ("production", "PRODUCTION", "0.0", ""), ("food", "FOOD", "+0.0", ""),
             ("science", "SCIENCE/DAY", "0.0", "")]
    x = 76
    for key, cap, val, rate in chips:
        w = int(max(d.textlength(cap, MONO(9)), d.textlength(val, MONOB(14)) + (30 if rate else 0))) + 44
        d.rounded_rectangle([x, 4, x + w, 40], 6, fill=RAISED, outline=LINE)
        put(im, icons[key], x + 4, 10, 24)
        text(d, (x + 32, 9), cap, MONO(9), MUTED)
        text(d, (x + 32, 20), val, MONOB(14), PAPER)
        if rate:
            text(d, (x + 32 + d.textlength(val, MONOB(14)) + 6, 24), rate, MONO(9), GOOD)
        x += w + 8
    pill(d, (918, 11, 992, 33))
    put(im, icons["fronts"], 922, 12, 20)
    text(d, (948, 22), "Fronts", BRIC(12), PAPER, "lm")
    text(d, (1050, 22), "01.01.1345", MONOB(14), PAPER, "mm")
    pill(d, (1094, 10, 1126, 34), outline=PAPER)
    put(im, icons["speed_pause"], 1102, 14, 16)
    for i, k in enumerate(("speed_play", "speed_play", "speed_play", "speed_play", "speed_fast")):
        bx = 1136 + i * 29
        d.ellipse([bx, 10, bx + 25, 34], fill=mix(PANEL, PAPER, 0.05), outline=LINE_STRONG)
        put(im, icons[k], bx + 6, 16, 13)
    text(d, (14, 56), "mock-up 1: hotbar (24 px icons in chips, 20 px on the Fronts button, 16 / 13 px speed controls)", MONO(11), INK)

    # ---- 2. side buttons + map modes --------------------------------------------------------
    d.rectangle([0, 80, 330, 330], fill="#7f9a3d")
    items = [("government", "Government"), ("research", "Research"), ("diplomacy", "Diplomacy"),
             ("construction_economy", "Construction & Economy"), ("army", "Army")]
    for i, (k, label) in enumerate(items):
        y = 90 + i * 40
        pill(d, (6, y, 216, y + 32), outline=PAPER if k == "diplomacy" else LINE_STRONG)
        put(im, icons[k], 12, y + 4, 24)
        text(d, (44, y + 16), label, BRICB(12) if k == "diplomacy" else BRIC(12), PAPER, "lm")
        d.polygon([(204, y + 11), (204, y + 21), (210, y + 16)], fill=MUTED)
    text(d, (236, 96), "mock-up 2: side buttons", MONO(11), INK)
    text(d, (236, 112), "(24 px icon + label)", MONO(11), INK)
    modes = [("map_political", "Political"), ("map_terrain", "Terrain"), ("map_regions", "Regions"),
             ("map_supply", "Supply"), ("map_resources", "Resources")]
    x = 6
    d.rounded_rectangle([0, 300, 640, 346], 8, fill=PANEL, outline=LINE)
    x = 10
    for k, label in modes:
        w = 112
        pill(d, (x, 308, x + w, 338), outline=PAPER if k == "map_political" else LINE_STRONG)
        put(im, icons[k], x + 6, 312, 22)
        text(d, (x + 32, 323), label, BRIC(12), PAPER, "lm")
        x += w + 8
    text(d, (660, 316), "map-mode buttons (22 px)", MONO(11), INK)

    # ---- 3. army panel ----------------------------------------------------------------------
    px, py, pw, ph = 340, 366, 600, 180
    d.rounded_rectangle([px, py, px + pw, py + ph], 8, fill=PANEL, outline=LINE)
    d.rounded_rectangle([px + 10, py + 10, px + 62, py + 62], 6, fill=RAISED, outline=LINE)
    put(im, icons["division"], px + 14, py + 14, 44)
    text(d, (px + 74, py + 12), "Home army", BRICB(17), PAPER)
    put(im, icons["general"], px + 74, py + 36, 18)
    text(d, (px + 96, py + 46), "General: Commander 3 · Level 4", BRIC(12), MUTED, "lm")
    put(im, icons["experience"], px + 74, py + 54, 16)
    text(d, (px + 96, py + 62), "Experience 35%", BRIC(12), MUTED, "lm")
    text(d, (px + 440, py + 18), "Divisions: 5", BRICB(13), PAPER)
    for j, lab in enumerate(("Strength", "Organization")):
        yy = py + 38 + j * 16
        text(d, (px + 440, yy), lab, BRIC(11), MUTED, "lm")
        d.rounded_rectangle([px + 500, yy - 4, px + 560, yy + 4], 4, fill=INK, outline=LINE)
        d.rounded_rectangle([px + 500, yy - 4, px + 560, yy + 4], 4, fill=PAPER)
        text(d, (px + 566, yy), "100%", MONO(10), MUTED, "lm")
    btns = [("fronts", "Create front", 118), ("hold", "Hold", 66), ("attack", "Attack", 78),
            ("retreat", "Retreat", 84), ("general", "Change general", 124), ("disband", "Disband", 86)]
    x = px + 10
    for k, lab, w in btns:
        pill(d, (x, py + 84, x + w, py + 112))
        put(im, icons[k], x + 6, py + 88, 20)
        text(d, (x + 30, py + 98), lab, BRIC(12), PAPER, "lm")
        x += w + 6
    btns2 = [("training", "Train 30 days", 124, False), ("training", "30 days", 90, False),
             ("reinforce", "Reinforce: on", 124, True), ("recruit", "Recruit", 92, False),
             ("supply_point", "Supply", 82, False), ("trench", "Trench", 82, False)]
    x = px + 10
    for k, lab, w, on in btns2:
        pill(d, (x, py + 120, x + w, py + 148), outline=PAPER if on else LINE_STRONG)
        put(im, icons[k], x + 6, py + 124, 20)
        text(d, (x + 30, py + 134), lab, BRICB(12) if on else BRIC(12), PAPER, "lm")
        x += w + 6
    text(d, (px + 10, py + 160), "mock-up 3: army panel buttons (20 px icons in 28 px pills, 44 px unit badge, 16-18 px inline)", MONO(10), MUTED)
    # right of the army panel: signals
    sx = 960
    d.rounded_rectangle([sx, py, sx + 300, py + 120], 8, fill=PANEL, outline=LINE)
    text(d, (sx + 12, py + 10), "Signals and toasts", BRICB(13), PAPER)
    sig = [("warning", "Out of supply", WARN), ("alert", "New event", PAPER), ("war", "At war", BAD),
           ("peace", "At peace", GOOD), ("alliance", "Allied", PAPER), ("relations", "+60", GOOD)]
    for i, (k, lab, col) in enumerate(sig):
        xx, yy = sx + 12 + (i % 2) * 146, py + 34 + (i // 2) * 28
        put(im, icons[k], xx, yy, 22)
        text(d, (xx + 28, yy + 12), lab, BRIC(12), col, "lm")
    im.save(path)


def main():
    docs = "--docs" in sys.argv
    os.makedirs(os.path.join(OUT, "icons"), exist_ok=True)
    icons = build_all()
    for n, im in icons.items():
        im.save(os.path.join(OUT, "icons", n + ".png"))
    names = list(icons)
    third = math.ceil(len(names) / 3)
    jobs = [
        ("icons_draft_01_all_64.png", lambda p: sheet_all64(icons, p)),
        ("icons_draft_02_small_24_32.png", lambda p: sheet_small(icons, p)),
        ("icons_draft_03_hud_mockups.png", lambda p: sheet_hud(icons, p)),
        ("icons_draft_04_on_country_colours.png", lambda p: sheet_on_map(icons, p)),
        ("icons_draft_05_zoom_a.png", lambda p: sheet_zoom(icons, names[:third], p, "ICON DRAFT: zoom x3 (pixels visible), part 1")),
        ("icons_draft_06_zoom_b.png", lambda p: sheet_zoom(icons, names[third:2 * third], p, "ICON DRAFT: zoom x3, part 2")),
        ("icons_draft_07_zoom_c.png", lambda p: sheet_zoom(icons, names[2 * third:], p, "ICON DRAFT: zoom x3, part 3")),
    ]
    for fname, fn in jobs:
        p = os.path.join(OUT, fname)
        fn(p)
        if docs:
            import shutil
            os.makedirs(os.path.join(ROOT, "Docs", "ui"), exist_ok=True)
            shutil.copyfile(p, os.path.join(ROOT, "Docs", "ui", fname))
    print("icons:", len(icons))


if __name__ == "__main__":
    main()
