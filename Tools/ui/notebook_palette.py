"""Notebook palette (Docs/UI_STYLE.md section 10): the country colours of the scenario, harmonised.

Every colour keeps its hue; lightness and chroma are pulled into one band (coloured pencil on paper), then
neighbouring countries (they share a tile edge, or a sea zone touches both) are pushed apart until their
CIELAB distance (dE76) is at least MIN_DE. Writes Assets/StreamingAssets/Data/ui/notebook_palette.json
({"version":1, "colors": {tag: "#rrggbb"}, "report": [...]}).

Run:  python Tools/ui/notebook_palette.py            (no third-party packages)
The map, the HUD flag, the division counters and the globe read the file; a missing tag falls back to the scenario colour.
"""
import json, math, os, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DATA = os.path.join(ROOT, "Assets", "StreamingAssets", "Data")
SCEN = os.path.join(DATA, "scenarios", "zemlya")
OUT = os.path.join(DATA, "ui", "notebook_palette.json")

L_MIN, L_MAX = 58.0, 80.0      # lightness band: light enough for black ink and counters, dark enough to read on cream paper
C_MIN, C_MAX = 24.0, 44.0      # chroma band: coloured pencil, never neon
GREY_C = 6.0                   # a grey stays grey (TOM)
MIN_DE = 18.0                  # neighbours must differ at least this much


def srgb_to_lin(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def lin_to_srgb(c):
    c = 12.92 * c if c <= 0.0031308 else 1.055 * (c ** (1 / 2.4)) - 0.055
    return max(0, min(255, round(c * 255)))


def hex_to_lab(h):
    r, g, b = (srgb_to_lin(int(h[i:i + 2], 16)) for i in (1, 3, 5))
    x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047
    y = 0.2126 * r + 0.7152 * g + 0.0722 * b
    z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883
    f = lambda t: t ** (1 / 3) if t > 0.008856 else 7.787 * t + 16 / 116
    fx, fy, fz = f(x), f(y), f(z)
    return 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz)


def lab_to_hex(L, a, b):
    fy = (L + 16) / 116; fx = fy + a / 500; fz = fy - b / 200
    inv = lambda t: t ** 3 if t ** 3 > 0.008856 else (t - 16 / 116) / 7.787
    x, y, z = inv(fx) * 0.95047, inv(fy), inv(fz) * 1.08883
    r = 3.2406 * x - 1.5372 * y - 0.4986 * z
    g = -0.9689 * x + 1.8758 * y + 0.0415 * z
    bb = 0.0557 * x - 0.2040 * y + 1.0570 * z
    return "#%02x%02x%02x" % tuple(lin_to_srgb(max(0.0, min(1.0, v))) for v in (r, g, bb))


def lch(lab):
    L, a, b = lab
    return L, math.hypot(a, b), math.degrees(math.atan2(b, a)) % 360


def from_lch(L, C, H):
    return L, C * math.cos(math.radians(H)), C * math.sin(math.radians(H))


def de(p, q):
    return math.dist(p, q)


def main():
    scen = json.load(open(os.path.join(SCEN, "scenario.json"), encoding="utf-8"))
    mp = json.load(open(os.path.join(SCEN, "map.json"), encoding="utf-8"))
    tags = [c["tag"] for c in scen["countries"]]
    owner_of_region = [tags.index(r["owner"]) if r.get("owner") in tags else -1 for r in scen["regions"]]
    tile_owner = [owner_of_region[r] if r >= 0 else -1 for r in mp["region"]]

    # neighbours: a shared tile edge, or a sea zone whose coast touches both (they face each other across a strait)
    nb = set()
    for t in range(mp["tileCount"]):
        a = tile_owner[t]
        for k in range(mp["adjStart"][t], mp["adjStart"][t + 1]):
            b = tile_owner[mp["adjTo"][k]]
            if a >= 0 and b >= 0 and a != b: nb.add((min(a, b), max(a, b)))
    for z in mp["seaZones"]:
        owners = sorted({tile_owner[t] for t in z["coastTiles"] if tile_owner[t] >= 0})
        for i in range(len(owners)):
            for j in range(i + 1, len(owners)): nb.add((owners[i], owners[j]))

    # 1. pull every colour into the band (hue kept)
    cols = []
    for c in scen["countries"]:
        L, C, H = lch(hex_to_lab(c["color"]))
        L = min(L_MAX, max(L_MIN, L))
        C = C if C < GREY_C else min(C_MAX, max(C_MIN, C))
        cols.append([L, C, H])

    # 2. push clashing neighbours apart: the lighter one gets lighter, the darker one darker, then the hues turn away (bounded)
    report = []
    for it in range(400):
        worst = None
        for a, b in sorted(nb):
            d = de(from_lch(*cols[a]), from_lch(*cols[b]))
            if d < MIN_DE and (worst is None or d < worst[0]): worst = (d, a, b)
        if worst is None: break
        d, a, b = worst
        hi, lo = (a, b) if cols[a][0] >= cols[b][0] else (b, a)
        if cols[hi][0] < L_MAX: cols[hi][0] = min(L_MAX, cols[hi][0] + 1.0)
        if cols[lo][0] > L_MIN: cols[lo][0] = max(L_MIN, cols[lo][0] - 1.0)
        if cols[hi][0] >= L_MAX and cols[lo][0] <= L_MIN:
            dh = ((cols[a][2] - cols[b][2] + 180) % 360) - 180
            step = 3.0 if dh >= 0 else -3.0
            cols[a][2] = (cols[a][2] + step) % 360; cols[b][2] = (cols[b][2] - step) % 360
    out = {tags[i]: lab_to_hex(*from_lch(*cols[i])) for i in range(len(tags))}
    for a, b in sorted(nb):
        d = de(hex_to_lab(out[tags[a]]), hex_to_lab(out[tags[b]]))
        report.append("%s-%s dE %.1f%s" % (tags[a], tags[b], d, "" if d >= MIN_DE else " (LOW)"))
    low = [r for r in report if "LOW" in r]
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"version": 1, "minDeltaE": MIN_DE, "colors": out, "neighbours": report}, f, ensure_ascii=False, indent=1)
    print("wrote", OUT)
    for t in tags: print("  %s %s -> %s" % (t, scen["countries"][tags.index(t)]["color"], out[t]))
    print("neighbour pairs:", len(report), " below %.0f: %d" % (MIN_DE, len(low)))
    for r in low: print("  ", r)
    return 1 if low else 0


if __name__ == "__main__":
    sys.exit(main())
