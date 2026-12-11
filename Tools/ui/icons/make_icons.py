"""Generate the draft icon set and its contact sheets.

    python Tools/ui/icons/make_icons.py            # icons + sheets into Tools/ui/icons/out/
    python Tools/ui/icons/make_icons.py --docs     # also copy the sheets to Docs/ui/icons_draft_*.png
    python Tools/ui/icons/make_icons.py --menu     # the six map-menu ink icons (menu_icons.py) and Docs/ui/menu_icons.png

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
    d.rounded_rectangle([7, 7, 63, 40], 3, fill="#7f9a3d")   # the flag window is filled with the country colour
    text(d, (35, 24), "LAB", MONOB(15), INK, "mm")
    put(im, icons["flag_frame"], 2, 0, 66)   # the frame is drawn OVER the tint and the code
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
    for i in range(5):
        bx = 1136 + i * 29
        d.ellipse([bx, 10, bx + 25, 34], fill=mix(PANEL, PAPER, 0.05), outline=PAPER if i == 2 else LINE_STRONG)
        text(d, (bx + 13, 22), str(i + 1), MONOB(13), PAPER, "mm")
    text(d, (14, 56), "mock-up 1: hotbar (24 px icons in chips, 20 px on the Fronts button, pause icon + numerals 1-5)", MONO(11), INK)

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


SIZES = (16, 20, 24, 28, 32, 40, 48)   # pre-rendered next to the 64 px original; the game picks the size that matches the screen pixels


def crisp(im, size):
    """Area-average downscale (Pillow premultiplies alpha), then the alpha is snapped to 0 / 255 so the edge is never a soft halo (the game draws with point filtering)."""
    big = im.resize((size, size), Image.BOX)
    px = big.load()
    for y in range(size):
        for x in range(size):
            r, g, b, a = px[x, y]
            px[x, y] = (r, g, b, 255 if a >= 112 else 0)
    return big


def export_resources(icons):
    """Assets/_Project/Resources/Icons/<name>.png (64) and <name>_<px>.png for every size in SIZES."""
    dst = os.path.join(ROOT, "Assets", "_Project", "Resources", "Icons")
    os.makedirs(dst, exist_ok=True)
    keep = set()
    for n, im in icons.items():
        im.save(os.path.join(dst, n + ".png")); keep.add(n + ".png")
        for z in SIZES:
            crisp(im, z).save(os.path.join(dst, "%s_%d.png" % (n, z))); keep.add("%s_%d.png" % (n, z))
    for f in os.listdir(dst):
        if f.endswith(".png") and f not in keep:
            os.remove(os.path.join(dst, f)); os.remove(os.path.join(dst, f + ".meta")) if os.path.exists(os.path.join(dst, f + ".meta")) else None
    print("exported", len(keep), "files to", dst)


def sheet_revision(icons, before_dir, path):
    pairs = ["disband", "trench", "map_supply", "stability", "income", "money", "recruit", "reinforce"]
    cw, ch = 400, 150
    cols = 2
    rows = math.ceil(len(pairs) / cols)
    im = new(cols * cw + 20, rows * ch + 190, PANEL)
    d = ImageDraw.Draw(im)
    text(d, (14, 12), "ICON REVISION 1: before | after (64 px, then 32 / 24 / 16 px as the game draws them)", MONOB(14), PAPER)
    text(d, (14, 34), "income = chart, reinforce = plate + rising arrow, speed play/fast icons removed", MONO(11), MUTED)
    for i, n in enumerate(pairs):
        cx, cy = 10 + (i % cols) * cw, 60 + (i // cols) * ch
        d.rounded_rectangle([cx + 2, cy, cx + cw - 6, cy + ch - 6], 6, fill=RAISED, outline=LINE)
        text(d, (cx + 10, cy + 6), n, MONOB(12), PAPER)
        bp = os.path.join(before_dir, n + ".png")
        if os.path.exists(bp):
            b = Image.open(bp).convert("RGBA")
            put(im, b, cx + 10, cy + 26, 64)
            put(im, b, cx + 82, cy + 26, 24); put(im, b, cx + 82, cy + 60, 24)
            text(d, (cx + 42, cy + 94), "before", MONO(10), MUTED, "ma")
        else:
            text(d, (cx + 42, cy + 56), "(unchanged)", MONO(10), MUTED, "ma")
        a = icons[n]
        put(im, a, cx + 130, cy + 26, 64)
        put(im, crisp(a, 32), cx + 204, cy + 26); put(im, crisp(a, 24), cx + 244, cy + 30); put(im, crisp(a, 16), cx + 280, cy + 34)
        d.rectangle([cx + 200, cy + 70, cx + 322, cy + 100], fill=INK)
        put(im, crisp(a, 32), cx + 204, cy + 68); put(im, crisp(a, 24), cx + 244, cy + 71); put(im, crisp(a, 16), cx + 280, cy + 75)
        text(d, (cx + 162, cy + 94), "after", MONO(10), MUTED, "ma")
        if n in ("recruit", "reinforce", "money", "income"):
            text(d, (cx + 10, cy + 112), "compare:", MONO(10), MUTED)
            other = {"recruit": "reinforce", "reinforce": "recruit", "money": "income", "income": "money"}[n]
            put(im, crisp(icons[other], 24), cx + 70, cy + 108)
            text(d, (cx + 98, cy + 120), other + " (24 px)", MONO(10), MUTED, "lm")
    # bottom: the changed icons at 20 px on map colours, each on the dark rounded plate the game draws behind map icons
    y0 = rows * ch + 70
    text(d, (14, y0), "on the map: 20 px icon on a dark rounded plate, over FES yellow, FOR gold, LAB olive, TOM grey", MONO(11), MUTED)
    for ci, col in enumerate(("#e8dd6a", "#e2b23c", "#7f9a3d", "#8c8c8c")):
        x = 14 + (ci % 2) * 396
        y = y0 + 22 + (ci // 2) * 48
        d.rectangle([x, y, x + 380, y + 40], fill=col)
        for j, n in enumerate(("disband", "trench", "map_supply", "stability", "income", "reinforce", "recruit", "money")):
            px0 = x + 8 + j * 46
            d.rounded_rectangle([px0, y + 6, px0 + 32, y + 34], 7, fill=INK)
            put(im, crisp(icons[n], 20), px0 + 6, y + 10)
    im.save(path)


def menu_main():
    """--menu: the six map-menu icons (menu_icons.py) -> Resources/Ink textures and Docs/ui/menu_icons.png (MENU_OUT=dir: both into dir instead)."""
    import menu_icons
    icons = menu_icons.render_all()
    out = os.environ.get("MENU_OUT")
    tex = out or os.path.join(ROOT, "Assets", "_Project", "Resources", "Ink")
    doc = os.path.join(out, "menu_icons.png") if out else os.path.join(ROOT, "Docs", "ui", "menu_icons.png")
    n = menu_icons.export(icons, tex)
    menu_icons.sheet(icons, doc, os.environ.get("MENU_FONTS") or FONTS)
    print("menu icons: %d textures -> %s, sheet -> %s" % (n, tex, doc))


def main():
    if "--menu" in sys.argv:
        menu_main()
        return
    docs = "--docs" in sys.argv
    before = None
    for a in sys.argv:
        if a.startswith("--before="): before = a.split("=", 1)[1]
    os.makedirs(os.path.join(OUT, "icons"), exist_ok=True)
    icons = build_all()
    for n, im in icons.items():
        im.save(os.path.join(OUT, "icons", n + ".png"))
    if "--export" in sys.argv: export_resources(icons)
    if before:
        sheet_revision(icons, before, os.path.join(OUT, "icons_revision.png"))
        if docs:
            import shutil
            shutil.copyfile(os.path.join(OUT, "icons_revision.png"), os.path.join(ROOT, "Docs", "ui", "icons_revision.png"))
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
