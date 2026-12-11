"""The "Clean State" wordmark in four variants (Intro polish, item 3).

    python Tools/ui/logo/make_logo.py

Writes
  Assets/_Project/Resources/Ink/logo_a.png .. logo_d.png   the game's textures (ink on transparent, 1200 x 340)
  Docs/ui/logo_variants.png                                the four variants on the paper and on black

  (a) hand-lettered ink: our own letter skeletons drawn with a broad-nib pen (thick / thin by direction, tapered ends)
  (b) the display font Caveat SemiBold (SIL OFL 1.1, Docs/THIRD_PARTY.md), the same face as the intro hint
  (c) an ink stamp: double frame, capitals, uneven pressure and worn spots, red ink, a few degrees off square
  (d) a pencil sketch: the same skeletons as (a) in graphite, two loose passes, with a ruler line under them

The game draws the variant named in Assets/StreamingAssets/Data/ui/logo.json ("variant": "a" | "b" | "c" | "d").
Needs Pillow and numpy. Deterministic (seeded).
"""
import math
import os
import random
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "Tools", "ui", "icons"))
from inklib import INK, PAPER, PENCIL, RED_INK, Sheet, arc, recolor, hex_rgb  # noqa: E402

FONTS = os.environ.get("LOGO_FONTS") or os.path.join(ROOT, "Assets", "_Project", "Fonts", "Resources")
OUT_TEX = os.environ.get("LOGO_OUT") or os.path.join(ROOT, "Assets", "_Project", "Resources", "Ink")
OUT_DOC = os.path.join(os.environ["LOGO_OUT"], "logo_variants.png") if os.environ.get("LOGO_OUT") else os.path.join(ROOT, "Docs", "ui", "logo_variants.png")
W, H = 1200, 340
TEXT = "Clean State"

# ------------------------------------------------------------------ letter skeletons (em units, y up, baseline 0, x-height 0.5, caps 0.78)
# each glyph: (advance, [strokes]); a stroke is a list of points the pen passes through (smoothed by a Catmull-Rom curve)
GLYPHS = {
    "C": (0.62, [arc(0.33, 0.39, 0.29, 52, 318, 28, ry=0.39)]),
    "l": (0.27, [[(0.16, 0.86), (0.12, 0.5), (0.1, 0.14), (0.15, 0.01), (0.25, 0.04)]]),
    "e": (0.43, [[(0.06, 0.24), (0.3, 0.29), (0.36, 0.4), (0.25, 0.5), (0.1, 0.43), (0.05, 0.24), (0.1, 0.05), (0.24, -0.005), (0.4, 0.07)]]),
    "a": (0.5, [[(0.36, 0.42), (0.22, 0.5), (0.08, 0.38), (0.06, 0.16), (0.14, 0.0), (0.27, 0.03), (0.36, 0.17)],
                [(0.375, 0.5), (0.36, 0.2), (0.38, 0.03), (0.45, 0.0), (0.5, 0.05)]]),
    "n": (0.5, [[(0.07, 0.5), (0.06, 0.0)],
                [(0.065, 0.3), (0.16, 0.46), (0.28, 0.5), (0.36, 0.42), (0.37, 0.2), (0.38, 0.04), (0.44, 0.0), (0.5, 0.05)]]),
    "S": (0.53, [[(0.47, 0.68), (0.33, 0.78), (0.15, 0.74), (0.09, 0.6), (0.17, 0.47), (0.33, 0.39), (0.45, 0.27), (0.44, 0.1), (0.29, 0.0), (0.12, 0.02), (0.03, 0.12)]]),
    "t": (0.36, [[(0.19, 0.7), (0.165, 0.3), (0.17, 0.07), (0.24, 0.0), (0.33, 0.06)], [(0.04, 0.46), (0.2, 0.475), (0.34, 0.47)]]),
    " ": (0.26, []),
}
SLANT = 0.16


def skeleton_strokes(x0, baseline, em):
    """The text's strokes in image pixels (y down)."""
    out = []
    x = x0
    for ch in TEXT:
        adv, strokes = GLYPHS[ch]
        for st in strokes:
            out.append([(x + (px + SLANT * py) * em, baseline - py * em) for px, py in st])
        x += adv * em
    return out, x


def text_width(em):
    return sum(GLYPHS[c][0] for c in TEXT) * em


# ------------------------------------------------------------------ the four variants (each returns RGBA W x H, ink on transparent)
def variant_a():
    em = 222
    x0 = (W - text_width(em)) / 2 - 6
    strokes, _ = skeleton_strokes(x0, 252, em)
    sh = Sheet(W, H, 4)
    for i, st in enumerate(strokes):
        sh.pen(st, width=19, nib=38, ratio=0.28, taper=(14, 26), wobble=0.07, seed=11 + i)
    # a hair-line swash under the capitals' baseline: the pen leaving the page
    sh.pen([(x0 + 10, 286), (W * 0.45, 290), (W - x0 + 10, 281)], width=5, nib=None, taper=(80, 140), min_taper=0.1, seed=99)
    return sh.rgba(INK)


def font_img(font_file, size, text, color, angle=0.0, tracking=0):
    f = ImageFont.truetype(os.path.join(FONTS, font_file), size)
    big = Image.new("L", (W * 2, H * 2), 0)
    d = ImageDraw.Draw(big)
    if tracking:
        x = 0
        widths = [d.textlength(c, font=f) + tracking for c in text]
        total = sum(widths) - tracking
        x = W - total / 2
        for c, wd in zip(text, widths):
            d.text((x, H), c, font=f, fill=255, anchor="lm")
            x += wd
    else:
        d.text((W, H), text, font=f, fill=255, anchor="mm")
    if angle:
        big = big.rotate(angle, resample=Image.BICUBIC, center=(W, H))
    crop = big.crop((W // 2, H // 2, W // 2 + W, H // 2 + H))
    cov = np.asarray(crop, dtype=np.float32) / 255.0
    return cov


def to_rgba(cov, color):
    arr = np.zeros((H, W, 4), dtype=np.uint8)
    arr[..., 0], arr[..., 1], arr[..., 2] = hex_rgb(color)
    arr[..., 3] = np.clip(cov * 255 + 0.5, 0, 255).astype(np.uint8)
    return Image.fromarray(arr, "RGBA")


def variant_b():
    return to_rgba(font_img("Caveat-SemiBold.ttf", 250, TEXT, INK, angle=2.0), INK)


def variant_c():
    ss = 3
    big = Image.new("L", (W * ss, H * ss), 0)
    d = ImageDraw.Draw(big)
    m = 44 * ss
    d.rounded_rectangle([m, m, W * ss - m, H * ss - m], radius=22 * ss, outline=255, width=13 * ss)
    m2 = m + 22 * ss
    d.rounded_rectangle([m2, m2, W * ss - m2, H * ss - m2], radius=12 * ss, outline=255, width=4 * ss)
    f = ImageFont.truetype(os.path.join(FONTS, "BricolageGrotesque12pt-SemiBold.ttf"), 128 * ss)
    x, cy = 0.0, H * ss / 2 + 6 * ss
    letters = "CLEAN STATE"
    track = 14 * ss
    widths = [d.textlength(c, font=f) + track for c in letters]
    x = (W * ss - (sum(widths) - track)) / 2
    for c, wd in zip(letters, widths):
        d.text((x, cy), c, font=f, fill=255, anchor="lm")
        x += wd
    big = big.rotate(-3.0, resample=Image.BICUBIC, center=(W * ss / 2, H * ss / 2))
    cov = np.asarray(big.resize((W, H), Image.BOX), dtype=np.float32) / 255.0
    # uneven pressure: a low-frequency field (less ink toward one corner) and worn speckles where the rubber did not touch
    rng = np.random.default_rng(7)
    low = Image.fromarray((rng.random((H // 20 + 1, W // 20 + 1)) * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC)
    low = np.asarray(low, dtype=np.float32) / 255.0
    yy, xx = np.mgrid[0:H, 0:W]
    press = 0.78 + 0.22 * low - 0.18 * (xx / W) * (yy / H)
    speck = rng.random((H, W)).astype(np.float32)
    speck = np.asarray(Image.fromarray((speck * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.3)), dtype=np.float32) / 255.0
    speck = (speck - speck.mean()) / (speck.std() + 1e-6)
    worn = np.clip(1.0 - np.clip(-speck - 1.2, 0, 1) * 1.8, 0, 1)
    cov = np.clip(cov * press * worn, 0, 1)
    return to_rgba(cov, RED_INK)


def variant_d():
    em = 222
    x0 = (W - text_width(em)) / 2 - 6
    strokes, x_end = skeleton_strokes(x0, 248, em)
    sh = Sheet(W, H, 3)
    # the ruler line first (long, dead straight, overshooting the text both ways), and a faint x-height guide
    sh.pencil([(x0 - 40, 266), (x_end + 30, 262)], width=2.6, passes=2, jitter=0.5, seed=5, smooth=False)
    guide = Sheet(W, H, 3)
    guide.pencil([(x0 - 10, 250 - 0.5 * em), (x_end, 248 - 0.5 * em)], width=1.6, passes=1, jitter=0.3, seed=6, smooth=False)
    for i, st in enumerate(strokes):
        sh.pencil(st, width=5.0, passes=3, jitter=1.6, seed=21 + i)
    cov = np.clip(sh.coverage() + guide.coverage() * 0.35, 0, 1)
    return to_rgba(cov, PENCIL)


VARIANTS = [("a", "hand-lettered ink", variant_a), ("b", "display font (Caveat, OFL)", variant_b),
            ("c", "ink stamp", variant_c), ("d", "pencil sketch, ruler line", variant_d)]
ON_BLACK = {INK: PAPER, RED_INK: "#E4AEA0", PENCIL: "#C9C4B8"}


def paper_bg(w, h):
    img = Image.new("RGBA", (w, h), PAPER + "FF")
    d = ImageDraw.Draw(img)
    g = hex_rgb("#9FB2C4")
    a = int(255 * 0.22)
    for x in range(0, w, 24):
        d.line([(x, 0), (x, h)], fill=g + (a,))
    for y in range(0, h, 24):
        d.line([(0, y), (w, y)], fill=g + (a,))
    return img


def main():
    os.makedirs(OUT_TEX, exist_ok=True)
    made = []
    for key, name, fn in VARIANTS:
        img = fn()
        img.save(os.path.join(OUT_TEX, "logo_%s.png" % key))
        made.append((key, name, img))
    # the sheet: per variant one row, paper on the left, black on the right
    cw, chh, pad, lab = W // 2, H // 2, 24, 34
    sheet = Image.new("RGBA", (pad * 3 + cw * 2, pad + (chh + lab + pad) * len(made)), "#DDD8CA")
    d = ImageDraw.Draw(sheet)
    lf = ImageFont.truetype(os.path.join(FONTS, "IBMPlexSans-SemiBold.ttf"), 18)
    for i, (key, name, img) in enumerate(made):
        y = pad + i * (chh + lab + pad)
        d.text((pad, y + 6), "(%s) %s%s" % (key, name, "   <- in the game by default" if key == "a" else ""), font=lf, fill=INK)
        small = img.resize((cw, chh), Image.LANCZOS)
        bg = paper_bg(cw, chh)
        bg.alpha_composite(small)
        sheet.alpha_composite(bg, (pad, y + lab))
        col = None
        arr = np.array(img)
        for k, v in ON_BLACK.items():
            if tuple(arr[..., :3].reshape(-1, 3)[0]) == hex_rgb(k):
                col = v
        dark = Image.new("RGBA", (cw, chh), "#000000FF")
        dark.alpha_composite(recolor(small, col or PAPER))
        sheet.alpha_composite(dark, (pad * 2 + cw, y + lab))
    sheet.convert("RGB").save(OUT_DOC)
    print("logo: %d variants -> %s, sheet -> %s" % (len(made), OUT_TEX, OUT_DOC))


if __name__ == "__main__":
    main()
