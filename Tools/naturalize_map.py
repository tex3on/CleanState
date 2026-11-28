# -*- coding: utf-8 -*-
"""Naturalizes the notebook map: smooth/fractal coasts, islands, climate-driven biomes (equator through Saart,
cold north + cold far south), mountains, hillshade. Renders Apple-Maps-like previews of several variants.
Usage: python naturalize_map.py [out_dir]"""
import json, os, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy import ndimage as nd
sys.path.insert(0, os.path.dirname(__file__))
from lore import C

DATA = os.path.join(os.path.dirname(__file__), "..", "Assets", "StreamingAssets", "Data", "scenarios", "zemlya")
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "Docs", "map_variants")
os.makedirs(OUT, exist_ok=True)
m = json.load(open(os.path.join(DATA, "map.json")))
sc = json.load(open(os.path.join(DATA, "scenario.json"), encoding="utf-8"))
COLS, ROWS = m["width"], m["height"]
TAGS = [c["tag"] for c in C]
reg_owner = [TAGS.index(r["owner"]) + 1 if r.get("owner") in TAGS else 0 for r in sc["regions"]]
hex_owner = np.array([reg_owner[r] if r >= 0 else 0 for r in m["region"]]).reshape(ROWS, COLS)

S = 8                                   # pixels per hex column
Wp, Hp = int((COLS + 0.5) * S), int((ROWS * 0.866 + 0.5) * S)
yy, xx = np.mgrid[0:Hp, 0:Wp].astype(float)
def owner_raster(o):
    row = np.clip(np.round(yy / (S * 0.866) - 0.5).astype(int), 0, ROWS - 1)
    col = np.clip(np.floor(xx / S - 0.5 * (row & 1)).astype(int), 0, COLS - 1)
    return o[row, col]
base = owner_raster(hex_owner)

def fnoise(seed, scale, octaves=5):
    rng = np.random.default_rng(seed); out = np.zeros((Hp, Wp)); amp = 1; tot = 0
    for o in range(octaves):
        cell = max(2, scale / (2 ** o))
        g = rng.standard_normal((int(Hp / cell) + 3, int(Wp / cell) + 3))
        z = nd.zoom(g, cell, order=3)[:Hp, :Wp]
        if z.shape != (Hp, Wp): z = np.pad(z, ((0, Hp - z.shape[0]), (0, Wp - z.shape[1])), mode="edge")
        out += amp * z; tot += amp; amp *= 0.5
    return out / tot

def build(seed, smooth, warp, coast_noise, island_bias):
    land0 = (base > 0).astype(float)
    wx, wy = fnoise(seed + 1, 140) * warp, fnoise(seed + 2, 140) * warp
    sx = np.clip(xx + wx, 0, Wp - 1).astype(int); sy = np.clip(yy + wy, 0, Hp - 1).astype(int)
    field = nd.gaussian_filter(land0, smooth)[sy, sx] - 0.5
    field += fnoise(seed + 3, 45, 6) * coast_noise
    field += island_bias * np.clip(fnoise(seed + 4, 30, 4) - 0.9, 0, None)   # small offshore islets
    land = field > 0
    lab, n = nd.label(land); sizes = nd.sum(land, lab, range(1, n + 1))
    for k in range(1, n + 1):
        if sizes[k - 1] < 40: land[lab == k] = False                    # drop specks
    lakes, nl = nd.label(~land); ls = nd.sum(~land, lakes, range(1, nl + 1))
    for k in range(1, nl + 1):
        if ls[k - 1] < 300: land[lakes == k] = True                     # fill puddles
    # ownership: nearest original owner, borders warped so they are not hex staircases
    bx = np.clip(xx + fnoise(seed + 5, 60) * 10, 0, Wp - 1).astype(int); by = np.clip(yy + fnoise(seed + 6, 60) * 10, 0, Hp - 1).astype(int)
    idx = nd.distance_transform_edt(base == 0, return_distances=False, return_indices=True)
    owner = base[idx[0], idx[1]][by, bx] * land
    # elevation: distance from coast + ridged noise (mountain chains) + pencil hills kept from the notebook
    dist = nd.distance_transform_edt(land)
    ridge = 1 - np.abs(fnoise(seed + 7, 120, 5)) * 4
    elev = np.clip(dist / 60, 0, 1) * 0.55 + np.clip(ridge, 0, 1) ** 2 * 0.6 * np.clip(dist / 25, 0, 1) + fnoise(seed + 8, 40, 4) * 0.08
    elev *= land
    # climate: equator through Saart (hottest point on the equator), cold north AND cold far south (Aklandia's ice)
    sa = np.argwhere(base == 17); eq = sa[:, 0].mean() if len(sa) else Hp * 0.7
    latw = yy + fnoise(seed + 9, 160) * 45                              # wavy climate belts
    lat = np.where(latw < eq, (eq - latw) / eq, (latw - eq) / (Hp - eq) * 0.55)   # 0 equator .. 1 pole (map ends before the south pole)
    temp = 1 - lat * 0.98 - elev * 0.35 + fnoise(seed + 10, 80) * 0.08
    coast = nd.distance_transform_edt(land)
    moist = 0.65 - np.clip(coast / 90, 0, 0.5) + fnoise(seed + 11, 90) * 0.35
    dry_belt = np.exp(-((lat - 0.22) / 0.12) ** 2) * 0.45             # subtropical desert belt
    moist -= dry_belt
    for o in (16, 17): moist[owner == o] -= 0.35                         # Sandi, Saart: deserts by lore
    moist[(owner == 18) & (yy < Hp * 0.85)] -= 0.3                       # Aklandia: hot dry north
    temp[(owner == 18) & (yy + fnoise(seed + 12, 70) * 45 >= Hp * 0.86)] -= 0.55                      # Aklandia: the icy south (Dark King's base)
    temp[(owner == 10)] -= 0.12                                         # Grennordia: half under snow
    return dict(land=land, owner=owner, elev=elev, temp=temp, moist=moist, dist=dist)

BIOME = {  # id: colour (soft, Apple-Maps-like)
 "ice": (238, 243, 246), "tundra": (214, 222, 214), "taiga": (154, 178, 148), "forest": (168, 199, 150),
 "grass": (200, 220, 166), "plains": (220, 226, 180), "savanna": (226, 214, 160), "desert": (240, 222, 178),
 "marsh": (176, 196, 170), "mountain": (184, 172, 156), "snowpeak": (236, 236, 238)}
def biomes(g):
    t, mo, e, land = g["temp"], g["moist"], g["elev"], g["land"]
    b = np.full(land.shape, "plains", dtype=object)
    b[mo > 0.45] = "forest"; b[(mo > 0.2) & (mo <= 0.45)] = "grass"
    b[(t > 0.55) & (mo < 0.05)] = "savanna"; b[(t > 0.5) & (mo < -0.1)] = "desert"
    b[(t < 0.35) & (mo > 0.2)] = "taiga"; b[t < 0.2] = "tundra"; b[t < 0.05] = "ice"
    b[(e < 0.12) & (mo > 0.6) & (t > 0.3)] = "marsh"
    b[e > 0.7] = "mountain"; b[(e > 0.78) & (t < 0.25)] = "snowpeak"
    return b

def render(g, name, title, show_borders=True):
    land, e = g["land"], g["elev"]
    b = biomes(g)
    img = np.zeros((Hp, Wp, 3))
    for k, c in BIOME.items(): img[b == k] = c
    # hillshade
    gy, gx = np.gradient(nd.gaussian_filter(e, 1.5) * 60)
    shade = np.clip(1 + (-gx * 0.7 - gy * 0.7) * 0.35, 0.65, 1.25)
    img *= shade[..., None]
    # water: depth from coast
    dsea = nd.distance_transform_edt(~land)
    shallow, deep = np.array([178, 214, 238]), np.array([118, 168, 214])
    k = np.clip(nd.gaussian_filter(dsea, 6) / 110 + fnoise(5, 120) * 0.08, 0, 1)[..., None]
    water = shallow * (1 - k) + deep * k
    img = np.where(land[..., None], img, water)
    # coast highlight
    edge = land & ~nd.binary_erosion(land, iterations=1)
    img[edge] = img[edge] * 0.8
    im = Image.fromarray(np.clip(img, 0, 255).astype(np.uint8))
    d = ImageDraw.Draw(im)
    o = g["owner"]
    if show_borders:
        bd = np.zeros_like(land)
        bd[:-1] |= (o[:-1] != o[1:]) & land[:-1] & land[1:]
        bd[:, :-1] |= (o[:, :-1] != o[:, 1:]) & land[:, :-1] & land[:, 1:]
        arr = np.asarray(im).copy(); arr[nd.binary_dilation(bd)] = (110, 105, 120); im = Image.fromarray(arr); d = ImageDraw.Draw(im)
    try: font = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 15); fbig = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 22)
    except Exception: font = fbig = ImageFont.load_default()
    SHORT = {"LAB": "Лаббсия", "LIT": "Литания", "FOR": "Форкания", "VAL": "Валкания", "TNR": "ТНР", "VER": "Вернамия",
             "TUG": "Тугестанск", "HOT": "Хотастия", "FES": "Фестзуд", "GRE": "Греннордия", "SOI": "Соед. Острова",
             "TAR": "Таркия", "LAT": "Латская Держава", "IST": "Истрия", "TOM": "Томия", "SAN": "Санди", "SAA": "Саарт",
             "OPA": "Акландия", "KON": "Конту"}
    placed = [(0, 0, d.textlength(title, font=fbig) + 30, 44)]           # keep clear of the title
    for i, c in enumerate(C, start=1):
        mask = o == i
        if mask.sum() < 30: continue
        inner = nd.distance_transform_edt(mask)                 # label at the most "inland" point, never in the sea
        inner[:60, :] *= 0.2; inner[-40:, :] *= 0.2; inner[:, :50] *= 0.2; inner[:, -60:] *= 0.2   # prefer points away from the frame
        y, x = np.unravel_index(np.argmax(inner), inner.shape)
        y = min(max(y, 56), Hp - 30); x = min(max(x, 60), Wp - 70)
        label = SHORT[c["tag"]]
        w = d.textlength(label, font=font); h = 16
        # nudge down/up until the box does not touch another label (no overlapping text)
        for dy in (0, 18, -18, 36, -36, 54, -54):
            box = (x - w / 2 - 4, y - 8 + dy - 3, x + w / 2 + 4, y - 8 + dy + h + 3)
            if all(box[2] < p[0] or box[0] > p[2] or box[3] < p[1] or box[1] > p[3] for p in placed): break
        placed.append(box)
        d.text((box[0] + 4, box[1] + 3), label, font=font, fill=(60, 60, 70), stroke_width=2, stroke_fill=(255, 255, 255))
    d.text((16, 12), title, font=fbig, fill=(40, 40, 50), stroke_width=3, stroke_fill=(255, 255, 255))
    im.save(os.path.join(OUT, name))

VARIANTS = [
 ("A_berezhnaya.png", "A — бережная: формы тетради, сглаженные берега", dict(seed=11, smooth=3.0, warp=6, coast_noise=0.18, island_bias=0.0)),
 ("B_prirodnaya.png", "B — природная: фрактальные берега, шхеры, островки", dict(seed=23, smooth=4.5, warp=14, coast_noise=0.32, island_bias=1.6)),
 ("C_smelaya.png", "C — смелая: крупнее переработка, узкие косы рвутся в архипелаги", dict(seed=37, smooth=7.0, warp=22, coast_noise=0.38, island_bias=2.4)),
]
if __name__ == "__main__":
    for fname, title, p in VARIANTS:
        g = build(**p); render(g, fname, title)
        np.savez_compressed(os.path.join(OUT, fname.replace(".png", ".npz")), owner=g["owner"].astype(np.int8), elev=g["elev"].astype(np.float16), temp=g["temp"].astype(np.float16), moist=g["moist"].astype(np.float16))
        print(fname, "land %", round(g["land"].mean() * 100, 1))
