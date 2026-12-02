"""Tiny drawing kit for 64x64 low-poly pixel icons (Pillow only, no anti-aliasing).

Rules baked in:
  * every colour comes from a ramp built from the UI palette tokens (Docs/UI_STYLE.md);
  * one light direction: top-left. Lit facets are lighter, bottom-right facets darker;
  * flat fills only, a 1 px near-black outline round the whole silhouette (and round holes).
"""
import math
from PIL import Image, ImageDraw

S = 64

# ---- palette tokens (Docs/UI_STYLE.md) ---------------------------------------------------------
INK = "#0B231A"
PANEL = "#12342A"
RAISED = "#1A4539"
LINE = "#24503F"
LINE_STRONG = "#3A7560"
PAPER = "#F1ECD8"
MUTED = "#ADC5B7"
GOOD = "#78DDA8"
BAD = "#FFA597"
WARN = "#F4C400"
DANGER = "#C2453A"
OUTLINE = "#06140E"  # INK pushed 45 % towards black: the 1 px silhouette line


def _rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def mix(a, b, t):
    A, B = _rgb(a), _rgb(b)
    return "#%02X%02X%02X" % tuple(round(A[i] + (B[i] - A[i]) * t) for i in range(3))


def ramp(base):
    """hi / l (lit) / b (base) / d (shade) / dd (deep shade): five flat tones from one token."""
    return {
        "hi": mix(base, "#FFFFFF", 0.45),
        "l": mix(base, "#FFFFFF", 0.20),
        "b": base,
        "d": mix(base, INK, 0.35),
        "dd": mix(base, INK, 0.62),
    }


FAM = {
    "paper": ramp(PAPER),
    "muted": ramp(MUTED),
    "good": ramp(GOOD),
    "bad": ramp(BAD),
    "warn": ramp(WARN),
    "wood": ramp(mix(WARN, INK, 0.55)),
    "teal": ramp(LINE_STRONG),
    "ink": ramp(RAISED),
}

LIGHT = (-0.6, -0.8)  # towards the light (top-left)
_TONES = ["dd", "d", "b", "l", "hi"]


def tone_for(nx, ny):
    """Pick a tone name for a facet whose outward normal is (nx, ny)."""
    d = nx * LIGHT[0] + ny * LIGHT[1]
    if d > 0.85:
        return "hi"
    if d > 0.30:
        return "l"
    if d > -0.30:
        return "b"
    if d > -0.80:
        return "d"
    return "dd"


class Icon:
    def __init__(self):
        self.im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im)

    # ---- primitives ------------------------------------------------------------------------
    def poly(self, pts, c):
        self.d.polygon([(float(x), float(y)) for x, y in pts], fill=c)

    def rect(self, x0, y0, x1, y1, c):
        self.d.rectangle([x0, y0, x1, y1], fill=c)

    def px(self, x, y, c):
        self.d.point((x, y), fill=c)

    def line(self, pts, c, w=1):
        self.d.line([(float(x), float(y)) for x, y in pts], fill=c, width=w, joint="curve")

    def erase_poly(self, pts):
        self.d.polygon(pts, fill=(0, 0, 0, 0))

    def erase_circle(self, cx, cy, r, n=24):
        self.erase_poly(circle_pts(cx, cy, r, n))

    # ---- shaded shapes ---------------------------------------------------------------------
    def fan(self, cx, cy, r, n, fam, rot=0.0, squash=1.0, inv=False, a0=0.0, a1=360.0):
        """Faceted disc / sector: n slices, each toned by its facing. inv = recessed (lit from the other side)."""
        f = FAM[fam]
        span = (a1 - a0)
        for i in range(n):
            s = math.radians(a0 + span * i / n + rot)
            e = math.radians(a0 + span * (i + 1) / n + rot)
            m = (s + e) / 2
            nx, ny = math.cos(m), math.sin(m)
            if inv:
                nx, ny = -nx, -ny
            t = tone_for(nx, ny)
            self.poly([(cx, cy),
                       (cx + math.cos(s) * r, cy + math.sin(s) * r * squash),
                       (cx + math.cos(e) * r, cy + math.sin(e) * r * squash)], f[t])

    def bar(self, cx, cy, length, thick, ang, fam, light=True):
        """Rotated bar with a lit strip on the lit long side and a shade strip on the other."""
        f = FAM[fam]
        a = math.radians(ang)
        u = (math.cos(a), math.sin(a))
        n = (-math.sin(a), math.cos(a))
        hl, ht = length / 2.0, thick / 2.0

        def P(s, t):
            return (cx + u[0] * s + n[0] * t, cy + u[1] * s + n[1] * t)

        self.poly([P(-hl, -ht), P(hl, -ht), P(hl, ht), P(-hl, ht)], f["b"])
        if not light:
            return
        sg = 1 if (n[0] * LIGHT[0] + n[1] * LIGHT[1]) >= 0 else -1
        k = max(1.0, thick * 0.30)
        self.poly([P(-hl, sg * (ht - k)), P(hl, sg * (ht - k)), P(hl, sg * ht), P(-hl, sg * ht)], f["l"])
        self.poly([P(-hl, -sg * (ht - k)), P(hl, -sg * (ht - k)), P(hl, -sg * ht), P(-hl, -sg * ht)], f["d"])

    def tri_shaded(self, pts, fam):
        """Triangle/polygon fan from its centroid, each outer edge toned by its outward normal."""
        f = FAM[fam]
        cx = sum(p[0] for p in pts) / len(pts)
        cy = sum(p[1] for p in pts) / len(pts)
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            ex, ey = b[0] - a[0], b[1] - a[1]
            nx, ny = ey, -ex
            mx, my = (a[0] + b[0]) / 2 - cx, (a[1] + b[1]) / 2 - cy
            if nx * mx + ny * my < 0:
                nx, ny = -nx, -ny
            ln = math.hypot(nx, ny) or 1
            self.poly([(cx, cy), a, b], f[tone_for(nx / ln, ny / ln)])

    def prism(self, x, y, w, h, dx, dy, fam):
        """Oblique box: front face at (x,y,w,h), top and right faces thrown up-right by (dx,-dy)."""
        f = FAM[fam]
        self.poly([(x, y), (x + dx, y - dy), (x + w + dx, y - dy), (x + w, y)], f["l"])
        self.poly([(x + w, y), (x + w + dx, y - dy), (x + w + dx, y + h - dy), (x + w, y + h)], f["d"])
        self.rect(x, y, x + w, y + h, f["b"])

    # ---- finish ----------------------------------------------------------------------------
    def finish(self):
        """Add the 1 px silhouette outline (also round holes) and return the 64x64 RGBA image."""
        src = self.im
        out = src.copy()
        px = src.load()
        op = out.load()
        oc = _rgb(OUTLINE) + (255,)
        for y in range(S):
            for x in range(S):
                if px[x, y][3] >= 128:
                    continue
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    xx, yy = x + dx, y + dy
                    if 0 <= xx < S and 0 <= yy < S and px[xx, yy][3] >= 128:
                        op[x, y] = oc
                        break
        return out


def circle_pts(cx, cy, r, n=16, rot=0.0):
    return [(cx + math.cos(math.radians(rot + 360.0 * i / n)) * r,
             cy + math.sin(math.radians(rot + 360.0 * i / n)) * r) for i in range(n)]


def rot_pts(pts, cx, cy, ang):
    a = math.radians(ang)
    c, s = math.cos(a), math.sin(a)
    return [(cx + (x - cx) * c - (y - cy) * s, cy + (x - cx) * s + (y - cy) * c) for x, y in pts]


def star_pts(cx, cy, ro, ri, n=5, rot=-90):
    pts = []
    for i in range(n * 2):
        r = ro if i % 2 == 0 else ri
        a = math.radians(rot + 180.0 * i / n)
        pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
    return pts
