"""Ink and pencil drawing kit (Intro polish, items 3 and 5): the logo's hand lettering and the menu icons.

Everything is drawn as strokes on a supersampled coverage canvas (0..255) and box-filtered down, so edges are anti-aliased
and nothing here depends on a font or a texture. Deterministic: every random choice comes from a seeded generator.

    sheet = Sheet(w, h, ss=4)
    sheet.pen(points, width=10, nib=35, ratio=0.3)      # broad-nib pen (thick / thin by direction), tapered ends
    sheet.pen(points, width=4)                           # round pen (constant line, a fine liner)
    sheet.pencil(points, width=2.2, passes=2, seed=3)    # graphite: several jittered passes with grain
    sheet.fill(polygon)                                  # a flat area (paper fills under ink outlines use a second sheet)
    img = sheet.rgba("#141414")                          # coverage -> RGBA in one colour
"""
import math
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

INK = "#141414"
PAPER = "#F3EEDF"
PENCIL = "#575757"
RED_INK = "#961E19"


def hex_rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def catmull(points, per=12, closed=False):
    """A smooth curve through the points (centripetal-ish Catmull-Rom, `per` samples per segment)."""
    p = list(points)
    if len(p) < 3:
        return p
    if closed:
        p = [p[-1]] + p + [p[0], p[1]]
    else:
        p = [p[0]] + p + [p[-1]]
    out = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = p[i - 1], p[i], p[i + 1], p[i + 2]
        for k in range(per):
            t = k / per
            t2, t3 = t * t, t * t * t
            out.append(tuple(0.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t2
                                    + (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t3) for j in (0, 1)))
    out.append(p[-2])
    return out


def resample(points, step):
    """Points every `step` units along the polyline."""
    out = [points[0]]
    acc = 0.0
    for a, b in zip(points, points[1:]):
        d = math.dist(a, b)
        if d == 0:
            continue
        s = step - acc
        while s <= d:
            t = s / d
            out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
            s += step
        acc = (acc + d) % step
    if math.dist(out[-1], points[-1]) > 1e-6:
        out.append(points[-1])
    return out


def arc(cx, cy, r, a0, a1, n=24, ry=None):
    """Points on an arc, angles in degrees (counter-clockwise in a y-up frame; the sheet flips y)."""
    ry = r if ry is None else ry
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * k / n)), cy + ry * math.sin(math.radians(a0 + (a1 - a0) * k / n))) for k in range(n + 1)]


class Noise1:
    """Smooth 1D value noise (cosine-interpolated lattice), seeded."""

    def __init__(self, seed, period=40.0):
        self.r = random.Random(seed)
        self.v = [self.r.uniform(-1, 1) for _ in range(512)]
        self.period = period

    def __call__(self, s):
        x = s / self.period
        i = int(math.floor(x))
        f = x - i
        f = (1 - math.cos(f * math.pi)) * 0.5
        a, b = self.v[i % 512], self.v[(i + 1) % 512]
        return a + (b - a) * f


class Sheet:
    """A coverage canvas w x h (final pixels), drawn at ss x supersampling."""

    def __init__(self, w, h, ss=4):
        self.w, self.h, self.ss = w, h, ss
        self.img = Image.new("L", (w * ss, h * ss), 0)
        self.d = ImageDraw.Draw(self.img)

    def _p(self, x, y):
        return (x * self.ss, y * self.ss)

    def fill(self, poly, value=255):
        self.d.polygon([self._p(*q) for q in poly], fill=value)

    def ellipse(self, cx, cy, rx, ry=None, value=255):
        ry = rx if ry is None else ry
        s = self.ss
        self.d.ellipse([(cx - rx) * s, (cy - ry) * s, (cx + rx) * s, (cy + ry) * s], fill=value)

    def pen(self, points, width=4.0, nib=None, ratio=0.32, taper=(0.0, 0.0), wobble=0.0, seed=1, smooth=True, min_taper=0.35):
        """A pen stroke along the points (final-pixel units). nib = angle in degrees of a broad nib (thick / thin by direction), None = round.
        taper = (start, end) lengths over which the stroke swells from min_taper to full width; wobble = width noise (share)."""
        pts = catmull(points) if smooth and len(points) > 2 else list(points)
        pts = resample(pts, 0.35)
        if not pts:
            return
        total = sum(math.dist(a, b) for a, b in zip(pts, pts[1:])) or 1.0
        nz = Noise1(seed, period=14.0)
        s = 0.0
        prev = pts[0]
        ss = self.ss
        for i, q in enumerate(pts):
            if i:
                s += math.dist(prev, q)
            prev = q
            k = 1.0
            if taper[0] > 0:
                k = min(k, min_taper + (1 - min_taper) * min(1.0, s / taper[0]))
            if taper[1] > 0:
                k = min(k, min_taper + (1 - min_taper) * min(1.0, (total - s) / taper[1]))
            k *= 1.0 + wobble * nz(s)
            hw = width * 0.5 * k
            if nib is None:
                self.d.ellipse([(q[0] - hw) * ss, (q[1] - hw) * ss, (q[0] + hw) * ss, (q[1] + hw) * ss], fill=255)
            else:
                a = math.radians(nib)
                ca, sa = math.cos(a), math.sin(a)
                rx, ry = hw, max(0.6, hw * ratio)
                poly = []
                for j in range(14):
                    t = 2 * math.pi * j / 14
                    ex, ey = rx * math.cos(t), ry * math.sin(t)
                    poly.append(((q[0] + ex * ca - ey * sa) * ss, (q[1] + ex * sa + ey * ca) * ss))
                self.d.polygon(poly, fill=255)

    def pencil(self, points, width=2.0, passes=2, jitter=0.8, seed=1, grain=0.45, smooth=True):
        """Graphite: `passes` jittered round-pen passes, then a grain (paper tooth) eats into the line."""
        layer = Sheet(self.w, self.h, self.ss)
        r = random.Random(seed)
        for p in range(passes):
            nzx, nzy = Noise1(seed * 31 + p, 30.0), Noise1(seed * 57 + p, 30.0)
            off = (r.uniform(-jitter, jitter), r.uniform(-jitter, jitter))
            pts = catmull(points) if smooth and len(points) > 2 else list(points)
            pts = resample(pts, 1.0)
            s = 0.0
            moved = []
            for i, q in enumerate(pts):
                if i:
                    s += math.dist(pts[i - 1], q)
                moved.append((q[0] + off[0] + jitter * 0.6 * nzx(s), q[1] + off[1] + jitter * 0.6 * nzy(s)))
            layer.pen(moved, width=width * r.uniform(0.85, 1.05), smooth=False)
        a = np.asarray(layer.img, dtype=np.float32) / 255.0
        rng = np.random.default_rng(seed)
        tooth = rng.random(a.shape, dtype=np.float32)
        tooth = np.asarray(Image.fromarray((tooth * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(self.ss * 0.45)), dtype=np.float32) / 255.0
        tooth = (tooth - tooth.mean()) / (tooth.std() + 1e-6)
        a = np.clip(a * (0.78 + grain * 0.35 * tooth), 0, 1) * 0.92
        self.merge(a)

    def merge(self, cov):
        """Union with a coverage array (0..1, supersampled size)."""
        base = np.asarray(self.img, dtype=np.float32) / 255.0
        out = 1 - (1 - base) * (1 - cov)
        self.img = Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8))
        self.d = ImageDraw.Draw(self.img)

    def coverage(self):
        """Final-size coverage 0..1 (box filter = exact area coverage)."""
        small = self.img.resize((self.w, self.h), Image.BOX)
        return np.asarray(small, dtype=np.float32) / 255.0

    def rgba(self, color, alpha=1.0, cov=None):
        cov = self.coverage() if cov is None else cov
        rgb = hex_rgb(color)
        arr = np.zeros((self.h, self.w, 4), dtype=np.uint8)
        arr[..., 0], arr[..., 1], arr[..., 2] = rgb
        arr[..., 3] = np.clip(cov * alpha * 255 + 0.5, 0, 255).astype(np.uint8)
        return Image.fromarray(arr, "RGBA")


def recolor(img, color):
    """Same coverage, another ink colour (the logo sheet's dark rows)."""
    arr = np.array(img)
    arr[..., 0], arr[..., 1], arr[..., 2] = hex_rgb(color)
    return Image.fromarray(arr, "RGBA")


def over(bottom, top):
    out = bottom.copy()
    out.alpha_composite(top)
    return out
