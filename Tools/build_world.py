# -*- coding: utf-8 -*-
import collections, sys, json, os, math, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
sys.path.insert(0, os.path.dirname(__file__))
from lore import C, WORLD, SEAS, ALLIANCES, EVENTS, SEPARATISTS
import lore as _lore
import start_hubs

DATA = os.path.join(os.path.dirname(__file__), "..", "Assets", "StreamingAssets", "Data")
SCAN = os.path.join(os.path.dirname(__file__), "map_source", "zemlya_map_scan.png")  # notebook map, rotated north-up
OUT = os.path.join(os.path.dirname(__file__), "..", "Docs"); os.makedirs(OUT, exist_ok=True)

# ---------------------------------------------------------------- 1. segment the scan
im = np.asarray(Image.open(SCAN).convert('RGB')).astype(int)
H, W, _ = im.shape
r, g, b = im[..., 0], im[..., 1], im[..., 2]
Y0, Y1, X1 = 362, 2405, 2840          # map area inside the page (below the red margin line)
dark = nd.binary_closing(im.mean(-1) < 85, iterations=3)
frame = np.zeros_like(dark); frame[:Y0, :] = True; frame[Y1:, :] = True; frame[:, :10] = True; frame[:, X1:] = True
outline = dark | frame
free = ~outline
lab, n = nd.label(free)
strict_sea = ((b - r) > 35) & ((b - g) > 22)          # blue/violet pencil = water (teal/cyan land colouring is not)
sizes = nd.sum(free, lab, range(1, n + 1)); seaf = nd.mean(strict_sea, lab, range(1, n + 1))
biggest = int(np.argmax(sizes)) + 1
land = np.zeros((H, W), bool)
for k in range(1, n + 1):
    if k != biggest and sizes[k - 1] > 300 and seaf[k - 1] < 0.12: land |= lab == k
land &= ~(nd.uniform_filter(strict_sea.astype(float), 81) > 0.25)
land = nd.binary_opening(land, iterations=2)
# small islands are drawn as thick black blobs with tiny interiors: the whole blob is land
ol, on = nd.label(dark & ~frame)
osz = nd.sum(dark & ~frame, ol, range(1, on + 1))
for k in range(1, on + 1):
    if 800 < osz[k - 1] < 45000:
        m = ol == k
        ys, xs = np.nonzero(m)
        if ys.min() > Y0 + 5 and ys.max() < Y1 - 5 and xs.max() < X1 - 5: land |= nd.binary_fill_holes(m)
# coasts: the pen line belongs half to land, half to sea
land |= nd.binary_dilation(land, iterations=14) & dark

# ---------------------------------------------------------------- 2. which country is which shape
# Anchors = where the country numbers / capital stars are on the scan (x, y in pixels). First anchor = capital.
A = {
 1: [(870, 2100), (690, 2280), (1200, 1900)],
 2: [(555, 1755), (300, 1734), (315, 2109), (210, 2256)],                       # + overseas islands (oil)
 3: [(1110, 2160), (1500, 2280)],
 4: [(1296, 1560), (1350, 1410)],
 5: [(1056, 1686), (1035, 1560)],
 6: [(1044, 1365), (1080, 1140)],
 7: [(705, 1320)],
 8: [(435, 1299)],
 9: [(555, 1050)],
 10: [(465, 444), (315, 465), (465, 615), (465, 750), (330, 870), (645, 555)],
 11: [(1035, 765), (1140, 675), (840, 480), (954, 495), (900, 600), (900, 684), (870, 840), (1200, 921)],
 12: [(1680, 840), (1560, 540), (1500, 1140), (2070, 675)],
 13: [(2070, 1380)],                                                           # the star at (1884,1320) sits on the Tarkia coast
 14: [(2220, 1260)],
 15: [(2505, 870), (2565, 690), (2445, 660), (2745, 720), (2715, 990)],
 16: [(1665, 1680), (1800, 1680)],
 17: [(2115, 1890), (1995, 1830)],
 18: [(2298, 1989), (2280, 1920), (2490, 2220), (1980, 2280), (2760, 2100)],
 19: [(2574, 1854), (2610, 1920)],
}
comp, nc = nd.label(land)
# snap anchors that sit on a pen mark (number, star) to the nearest land pixel
_ys, _xs = np.nonzero(land)
for cn in A:
    snapped = []
    for (ax, ay) in A[cn]:
        if not land[ay, ax]:
            j = int(np.argmin((_xs - ax) ** 2 + (_ys - ay) ** 2)); ax, ay = int(_xs[j]), int(_ys[j])
        snapped.append((ax, ay))
    A[cn] = snapped
pix_owner = np.zeros((H, W), int)
all_anchors = [(cn, ax, ay) for cn, pts in A.items() for (ax, ay) in pts]
for k in range(1, nc + 1):
    ys, xs = np.nonzero(comp == k)
    inside_anchors = [a for a in all_anchors if comp[a[2], a[1]] == k]
    if not inside_anchors:
        cx, cy = xs.mean(), ys.mean()
        best = min(all_anchors, key=lambda a: math.hypot(a[1] - cx, a[2] - cy))
        if math.hypot(best[1] - cx, best[2] - cy) < 260: inside_anchors = [best]
        else: continue
    d = np.stack([np.hypot(xs - ax, ys - ay) for (_, ax, ay) in inside_anchors])
    pix_owner[ys, xs] = np.array([a[0] for a in inside_anchors])[d.argmin(0)]

# ---------------------------------------------------------------- 3. hex grid
HEX_W = 18.0
COLS = int(X1 / HEX_W)
ROWS = int((Y1 - Y0) / (HEX_W * 0.866))
terrain_ids = ["ocean", "plains", "grassland", "forest", "hills", "mountains", "desert", "marsh", "tundra"]
def terrain_at(px, py):
    patch = im[max(0, py - 6):py + 7, max(0, px - 6):px + 7].reshape(-1, 3)
    patch = patch[patch.mean(1) > 90]                    # ignore pen marks
    if len(patch) == 0: return "plains"
    R, G, B = patch.mean(0)
    if R - B > 55 and R >= G - 5: return "desert"        # yellow pencil
    if R - G > 25 and R - B > 25: return "hills"         # red / orange pencil = relief
    if G - R > 12 and G - B > 5: return "forest"         # strong green
    return "grassland" if G - B > 0 else "plains"         # light colouring / bare paper
def nbrs_raw(i):
    row, col = divmod(i, COLS); odd = row & 1
    for dc, dr in [(1, 0), (-1, 0), (odd, -1), (odd - 1, -1), (odd, 1), (odd - 1, 1)]:
        c2, r2 = col + dc, row + dr
        if 0 <= c2 < COLS and 0 <= r2 < ROWS: yield r2 * COLS + c2
terrain = []; owner = []
for row in range(ROWS):
    for col in range(COLS):
        px = min(int(col * HEX_W + (row & 1) * HEX_W / 2 + HEX_W / 2), W - 1)
        py = min(int(Y0 + row * HEX_W * 0.866 + HEX_W / 2), H - 1)
        if not land[py, px] or pix_owner[py, px] == 0:
            terrain.append("ocean"); owner.append(0); continue
        terrain.append(terrain_at(px, py)); owner.append(int(pix_owner[py, px]))
# fill 1-hex lakes left by labels and capital stars
for _ in range(2):
    for i in range(len(terrain)):
        if terrain[i] != "ocean": continue
        nb = list(nbrs_raw(i)); land_nb = [j for j in nb if terrain[j] != "ocean"]
        if len(nb) == 6 and len(land_nb) >= 5:
            owners = [owner[j] for j in land_nb]
            terrain[i] = terrain[land_nb[0]]; owner[i] = max(set(owners), key=owners.count)

# lore overrides
TAG = {c["n"]: c["tag"] for c in C}
cy = {}
for i, o in enumerate(owner):
    if o: cy.setdefault(o, []).append(i // COLS)
for i, o in enumerate(owner):
    t = terrain[i]
    if t == "ocean": continue
    row = i // COLS
    lo, hi = (min(cy[o]), max(cy[o])) if o in cy else (0, ROWS)
    rel = (row - lo) / max(1, hi - lo)
    if o in (16, 17) and t != "hills": terrain[i] = "desert"                               # Sandi (60 % uninhabitable), Saart
    if o == 10 and rel < 0.5 and t != "hills": terrain[i] = "tundra"                      # Grennordia: half under snow/ice
    if o == 18 and row > ROWS * 0.88: terrain[i] = "tundra"                               # Aklandia: icy south (Dark King's base)
    if o == 18 and row <= ROWS * 0.88 and t in ("plains", "grassland"): terrain[i] = "desert"  # Aklandia: hot desert part
    if o == 12 and rel < 0.15 and t != "hills": terrain[i] = "tundra"                     # Tarkia: far north (northern peoples)

# ---------------------------------------------------------------- 3b. naturalized geography (chosen variant)
# naturalize_map.py renders the climate model; build_world uses the chosen variant's rasters as the source of truth.
NATURAL = os.environ.get("NATURAL", os.path.join(os.path.dirname(__file__), "..", "Docs", "map_variants", "C_smelaya.npz"))
if NATURAL and os.path.exists(NATURAL):
    z = np.load(NATURAL)
    zo, ze, zt, zm = z["owner"], z["elev"].astype(float), z["temp"].astype(float), z["moist"].astype(float)
    S = 8
    for i in range(COLS * ROWS):
        row, col = divmod(i, COLS)
        y = min(int((row + 0.5) * S * 0.866), zo.shape[0] - 1); x = min(int((col + 0.5 * (row & 1) + 0.5) * S), zo.shape[1] - 1)
        o = int(zo[y, x])
        if o == 0: terrain[i] = "ocean"; owner[i] = 0; continue
        e, t, mo = ze[y, x], zt[y, x], zm[y, x]
        if e > 0.7: tt = "mountains"
        elif t < 0.2: tt = "tundra"
        elif e > 0.5: tt = "hills"
        elif e < 0.12 and mo > 0.6 and t > 0.3: tt = "marsh"
        elif t > 0.5 and mo < (-0.1 if o in (16, 17, 18) else -0.3): tt = "desert"   # true deserts only where the lore puts them
        elif mo > 0.45 or (t < 0.35 and mo > 0.2): tt = "forest"
        elif mo > 0.2: tt = "grassland"
        else: tt = "plains"
        terrain[i] = tt; owner[i] = o
    print("geography from", os.path.basename(NATURAL))

# ---------------------------------------------------------------- 3c. whole islands (no island is shared between countries)
def _components():
    seen = [False] * len(owner); out = []
    for i in range(len(owner)):
        if owner[i] == 0 or seen[i]: continue
        st = [i]; seen[i] = True; comp_ = []
        while st:
            t = st.pop(); comp_.append(t)
            for nb in nbrs_raw(t):
                if owner[nb] != 0 and not seen[nb]: seen[nb] = True; st.append(nb)
        out.append(comp_)
    return out
# overrides decided with the author: whole islands go to one owner (continents may stay shared)
ISLAND_OVERRIDE = {  # any hex of the island -> owner number
    "tug_hot": (7, 8),      # the island shared by Tugestansk and Hotastia
}
def _fix_islands(debug=False):
    comps = _components()
    for c_ in comps:
        cnt = collections.Counter(owner[t] for t in c_)
        if len(cnt) < 2: continue
        if len(c_) > 400:                       # continents: only remove lone stray hexes of foreign owners
            for t in c_:
                if cnt[owner[t]] <= 1 and cnt.most_common(1)[0][1] > 100:
                    nb_o = [owner[n] for n in nbrs_raw(t) if owner[n]]
                    if nb_o: owner[t] = collections.Counter(nb_o).most_common(1)[0][0]
            continue
        rows = [t // COLS for t in c_]; cols = [t % COLS for t in c_]
        if debug: print("SPLIT", len(c_), dict(cnt), "rows", min(rows), max(rows), "cols", min(cols), max(cols))
        win = cnt.most_common(1)[0][0]
        if 7 in cnt and 8 in cnt: win = 7                 # Tugestansk keeps the whole island (capital); Hotastia is compensated below
        if 19 in cnt and 18 in cnt: win = 19              # Konta: the whole eastern island (the only land of the republic)
        for t in c_: owner[t] = win
_fix_islands(bool(os.environ.get("DEBUG_ISLANDS")))
for c_ in _components():                               # Hotastia (a "Monaco") gets the free-standing island north of Vernamia instead
    if len(c_) == 51 and all(owner[t] == 6 for t in c_): 
        for t in c_: owner[t] = 8
if os.environ.get("DEBUG_ISLANDS"):
    for c_ in _components():
        cs=collections.Counter(owner[t] for t in c_)
        if 6 in cs and len(c_)<400: print("VER island", len(c_), dict(cs), min(t//COLS for t in c_), min(t%COLS for t in c_))
    sys.exit()

# ---------------------------------------------------------------- 4. regions (~22 hexes) per country, BFS growth
rng = np.random.default_rng(20261127)
def neighbors(i):
    row, col = divmod(i, COLS)
    odd = row & 1
    dirs = [(1, 0), (-1, 0), (0 if odd == 0 else 1, -1), (-1 if odd == 0 else 0, -1), (0 if odd == 0 else 1, 1), (-1 if odd == 0 else 0, 1)]
    for dc, dr in dirs:
        c2, r2 = col + dc, row + dr
        if 0 <= c2 < COLS and 0 <= r2 < ROWS: yield r2 * COLS + c2
def hexdist(a, b):
    ra, ca = divmod(a, COLS); rb, cb = divmod(b, COLS)
    qa = ca - (ra - (ra & 1)) // 2; qb = cb - (rb - (rb & 1)) // 2
    return max(abs(qa - qb), abs(ra - rb), abs((-qa - ra) - (-qb - rb)))
def hex_of_pixel(px, py):
    row = int(round((py - Y0 - HEX_W / 2) / (HEX_W * 0.866)))
    col = int(round((px - HEX_W / 2 - (row & 1) * HEX_W / 2) / HEX_W))
    return max(0, min(ROWS - 1, row)) * COLS + max(0, min(COLS - 1, col))

region_of = [-1] * len(owner); regions = []
REGION_SIZE = 22
for cn in sorted(set(owner)):
    if cn == 0: continue
    tiles = [i for i, o in enumerate(owner) if o == cn]
    if not tiles: continue
    cap_hex = hex_of_pixel(*A[cn][0])
    if owner[cap_hex] != cn: cap_hex = min(tiles, key=lambda t: hexdist(t, cap_hex))
    count = max(1, round(len(tiles) / REGION_SIZE))
    seeds = [cap_hex]
    while len(seeds) < count:
        cands = rng.choice(tiles, size=min(40, len(tiles)), replace=False)
        best = max(cands, key=lambda t: min(hexdist(t, s) for s in seeds))
        if best in seeds: break
        seeds.append(int(best))
    tileset = set(tiles); queue = []
    for s in seeds:
        region_of[s] = len(regions)
        regions.append(dict(id=f"{TAG[cn].lower()}_{len([r for r in regions if r['owner']==TAG[cn]])+1:02d}", owner=TAG[cn], seed=s))
        queue.append(s)
    while queue:
        nxt = []
        for cur in queue:
            for nb in neighbors(cur):
                if nb in tileset and region_of[nb] < 0: region_of[nb] = region_of[cur]; nxt.append(nb)
        queue = nxt
    for t in tiles:  # disconnected islands of the same country
        if region_of[t] >= 0: continue
        idx_r = len(regions); regions.append(dict(id=f"{TAG[cn].lower()}_{len([r for r in regions if r['owner']==TAG[cn]])+1:02d}", owner=TAG[cn], seed=t))
        stack = [t]; region_of[t] = idx_r
        while stack:
            cur = stack.pop()
            for nb in neighbors(cur):
                if nb in tileset and region_of[nb] < 0: region_of[nb] = idx_r; stack.append(nb)
# unclaimed land -> own regions (colonisable later)
for t, o in enumerate(owner):
    if o == 0 and terrain[t] != "ocean" and region_of[t] < 0:
        idx_r = len(regions); regions.append(dict(id=f"free_{idx_r}", owner=None, seed=t)); stack = [t]; region_of[t] = idx_r
        while stack:
            cur = stack.pop()
            for nb in neighbors(cur):
                if owner[nb] == 0 and terrain[nb] != "ocean" and region_of[nb] < 0: region_of[nb] = idx_r; stack.append(nb)

# resources from the lore: each country gets deposits of its listed resources, plus a few random ones
res_ids = ["steel", "coal", "oil", "aluminium", "tungsten"]
resource = [-1] * len(owner)
by_country = {}
for t, o in enumerate(owner):
    if o: by_country.setdefault(o, []).append(t)
for c in C:
    tiles = by_country.get(c["n"], [])
    if not tiles: continue
    for res in c.get("resources", []):
        n_dep = max(2, len(tiles) // 25)
        if c["tag"] in ("SAN", "SOI", "TAR") and res == "oil": n_dep *= 3       # "huge oil deposits"
        if c["tag"] == "LAT":  # tungsten in the south
            tiles_s = sorted(tiles, key=lambda t: -(t // COLS))[: max(3, len(tiles) // 3)]
            pick = rng.choice(tiles_s, size=min(n_dep, len(tiles_s)), replace=False)
        else:
            pick = rng.choice(tiles, size=min(n_dep, len(tiles)), replace=False)
        for t in pick: resource[int(t)] = res_ids.index(res)
    for t in rng.choice(tiles, size=max(1, len(tiles) // 60), replace=False):
        if resource[int(t)] < 0: resource[int(t)] = int(rng.integers(0, 2))  # a little steel/coal everywhere

# ---------------------------------------------------------------- 4b. sea zones (HoI4-like naval regions, ~30 ocean zones)
rng2 = np.random.default_rng(777)
sea_zone = [-1] * len(terrain)
ocean_idx = [i for i, t in enumerate(terrain) if t == "ocean"]
seen = set(); ocean_comps = []
for i in ocean_idx:
    if i in seen: continue
    comp = [i]; seen.add(i); st = [i]
    while st:
        cur = st.pop()
        for nb in neighbors(cur):
            if terrain[nb] == "ocean" and nb not in seen: seen.add(nb); st.append(nb); comp.append(nb)
    ocean_comps.append(comp)
SEA_TARGET = 30
big = sum(len(c_) for c_ in ocean_comps if len(c_) >= 8)
per_zone = max(1, big // SEA_TARGET)
n_zones = 0
for comp in sorted(ocean_comps, key=lambda c_: -len(c_)):
    if len(comp) < 8: continue            # ponds / lakes are not sea zones
    k = max(1, round(len(comp) / per_zone))
    comp_set = set(comp)
    seeds = [int(rng2.choice(comp))]
    while len(seeds) < k:               # farthest-point sampling keeps the zones evenly sized
        cands = rng2.choice(comp, size=min(60, len(comp)), replace=False)
        best = max(cands, key=lambda t: min(hexdist(int(t), s_) for s_ in seeds))
        if int(best) in seeds: break
        seeds.append(int(best))
    frontier = []
    for sd in seeds:
        sea_zone[sd] = n_zones; n_zones += 1; frontier.append(sd)
    while frontier:
        nxt = []
        for cur in frontier:
            for nb in neighbors(cur):
                if nb in comp_set and sea_zone[nb] < 0: sea_zone[nb] = sea_zone[cur]; nxt.append(nb)
        frontier = nxt
print("sea zones", n_zones)

# ---------------------------------------------------------------- 4c. tiles (irregular sub-regions; the hex raster above is only the authoring grid)
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_tiles
TILE_MODE = "uniform" if "uniform" in sys.argv[1:] or "--tiles=uniform" in sys.argv[1:] else "varied"
print("tile mode", TILE_MODE)
_R = make_tiles.generate(COLS, ROWS, terrain, region_of, [r["owner"] for r in regions], [r["seed"] for r in regions], mode=TILE_MODE)
mapdata, viewdata, city_tile = make_tiles.export_map(_R, terrain, terrain_ids, region_of, regions, resource, res_ids, sea_zone,
                                                      neighbors, COLS, ROWS, [r["owner"] for r in regions], TILE_MODE)
print("tiles", mapdata["tileCount"], "sea zones", len(mapdata["seaZones"]))

# ---------------------------------------------------------------- 5. scenario from the lore ranks
def rank(v, default=12): return default if v is None else v
def score(r): return (19 - r) / 18.0       # 1.0 for rank 1, 0.0 for rank 19
countries = []
techs = json.load(open(os.path.join(DATA, "defs/techs.json"), encoding="utf-8"))
for c in C:
    eco, army, tech, living = rank(c["eco"]), rank(c["army"]), rank(c["tech"]), rank(c["living"], 11 if c["tag"] != "VER" else 17)
    era = 2 if tech <= 4 else (1 if tech <= 12 else 0)
    start_techs = [t["id"] for t in techs if t["era"] < era]
    cur = [t["id"] for t in techs if t["era"] == era and not t["requires"] or (t["era"] == era and all(x in start_techs for x in t["requires"]))]
    start_techs += cur[: int(score(tech) * 4)]
    cs = dict(tag=c["tag"], color=c["color"], ideology=c["ideology"], minor=bool(c.get("minor")), startEra=era,
              startMoney=round(100 + score(eco) * 700), startPoliticalPower=50, startTechs=start_techs,
              population=c["pop"] or 5_000_000, startingUnits=1 + round(score(army) * 9),
              startStability=round(0.85 - (living - 1) * 0.03, 2), cannotDeclareWar=bool(c.get("cannot_war")),
              capitalBuildings={"civilian_industry": min(6, 1 + round(score(eco) * 5)), "military_industry": min(6, 1 + round(score(army) * 4)),
                                "market": round(score(eco) * 3), "farm": 1})
    if c["tag"] == "LAT": cs["spirits"] = ["spirit_lat_homeland"]   # sample national spirit (system test)
    if era >= 0: cs["capitalBuildings"]["university"] = 0  # requires a tech; ScenarioBuilder adds directly, keep 0 for clarity
    del cs["capitalBuildings"]["university"]
    cap_hex = hex_of_pixel(*A[c["n"]][0])
    cap_region = region_of[cap_hex] if owner[cap_hex] == c["n"] else None
    if cap_region is None:
        tiles = by_country.get(c["n"], [])
        cap_region = region_of[min(tiles, key=lambda t: hexdist(t, cap_hex))] if tiles else None
    if cap_region is not None: cs["capitalRegion"] = regions[cap_region]["id"]
    countries.append(cs)

rel = {"LAB|FOR": -40, "TNR|VAL": -30, "TNR|LAB": -30, "LAT|IST": -35, "LAT|TAR": -20, "TAR|SOI": -25, "TAR|IST": -20,
       "VER|TUG": -15, "VER|TNR": -15, "LAB|VAL": 60, "GRE|SOI": 60, "GRE|IST": 60}
for c in C:
    if c["tag"] != "TOM": rel[f"TOM|{c['tag']}"] = -25   # expeditions were attacked
# big cities: capital + 0..2 of the largest regions (by hexes), minors only their capital. "bigCity" regions get a city zone + siege.
region_tiles = collections.Counter(region_of)
cap_of = {cs["tag"]: cs.get("capitalRegion") for cs in countries}
eco_of = {cs["tag"]: cs for cs in countries}
by_tag = collections.defaultdict(list)
for i, rg in enumerate(regions):
    if rg["owner"]: by_tag[rg["owner"]].append(i)
big_city = set()
for tag, idxs in by_tag.items():
    cap = next((i for i in idxs if regions[i]["id"] == cap_of.get(tag)), None)
    if cap is not None: big_city.add(cap)
    minor = bool(eco_of[tag]["minor"])
    extra = 0 if minor else min(2, len(idxs) // 4)
    rest = sorted((i for i in idxs if i != cap), key=lambda i: -region_tiles[i])[:extra]
    big_city.update(rest)
region_setups = []
for i, rg in enumerate(regions):
    rs = dict(id=rg["id"], owner=rg["owner"], cityTile=city_tile[i], population=50000 if rg["owner"] is None else 0)
    if rg["owner"]:
        cs_ = eco_of[rg["owner"]]
        wealth = (cs_["startMoney"] - 100) / 700.0                    # 0..1 from the lore economy rank
        dev = round(wealth * 2.0) + (1 if i in big_city else 0)       # base development 0..2, big cities +1
        if cap_of.get(rg["owner"]) == rg["id"]: dev = 3 + (1 if wealth > 0.6 else 0)
        rs["development"] = min(5, dev)
        if i in big_city: rs["bigCity"] = True
        if dev > 0: rs["buildings"] = {"development": min(5, dev)}
    region_setups.append(rs)
# ---------------------------------------------------------------- 5b. start supply hubs (batch item 1: a lived-in world; rule in Tools/start_hubs.py, format of the lore list in Docs/START_HUBS.md)
LORE_PATH = os.path.join(DATA, "lore/zemlya_lore.json")
supply_sites = list(getattr(_lore, "SUPPLY_SITES", []))                 # optional: Tools/lore.py may define SUPPLY_SITES
if os.path.exists(LORE_PATH):                                            # optional: the author may also add "supply_sites" to zemlya_lore.json; read BEFORE it is rewritten below
    try: supply_sites += [x for x in json.load(open(LORE_PATH, encoding="utf-8")).get("supply_sites", []) if x not in supply_sites]
    except ValueError: pass
_terr_defs = json.load(open(os.path.join(DATA, "defs/terrain.json"), encoding="utf-8"))
_rules = json.load(open(os.path.join(DATA, "defs/rules.json"), encoding="utf-8"))
_hub_model = start_hubs.Model(mapdata, [dict(id=rg["id"], owner=rg["owner"]) for rg in regions], region_setups, countries, _terr_defs, _rules, techs)
start_hub_list = start_hubs.place(_hub_model, countries, supply_sites, budget=start_hubs.make_budget(_rules, start_hubs.load_income()))
start_hubs.selftest(_hub_model, countries)
print("start supply hubs", len(start_hub_list), "lore sites", len(supply_sites))
for _row in start_hubs.coverage(_hub_model, countries, start_hub_list):
    print("  hubs %-3s %2d  border %s  cities %s" % (_row["tag"], _row["hubs"], "-" if _row["border_pct"] is None else "%3.0f%%" % _row["border_pct"], "-" if _row["city_pct"] is None else "%3.0f%%" % _row["city_pct"]))

scenario = dict(id="zemlya", startYear=1345, startMonth=1, startDay=1, seed=20261127, map="map.json",
                countries=countries, regions=region_setups, wars=[], alliances=[a["members"] for a in ALLIANCES], relations=rel,
                supplyPoints=start_hub_list)
sc_dir = os.path.join(DATA, "scenarios/zemlya")
json.dump(scenario, open(os.path.join(sc_dir, "scenario.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
json.dump(mapdata, open(os.path.join(sc_dir, "map.json"), "w"), separators=(",", ":"))
json.dump(viewdata, open(os.path.join(sc_dir, "view.json"), "w"), separators=(",", ":"))

# ---------------------------------------------------------------- 6. lore + localization
lore = dict(world=WORLD, countries=C, seas=SEAS, alliances=ALLIANCES, events=EVENTS, separatists=SEPARATISTS,
            note="Транскрипция тетради. Поля uncertain — места, которые плохо читаются на фото; поправь прямо в этом файле.")
if supply_sites: lore["supply_sites"] = supply_sites                   # never lose the author's list when this file is rewritten
json.dump(lore, open(os.path.join(DATA, "lore/zemlya_lore.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
for lang in ("ru", "en"):
    p = os.path.join(DATA, f"localization/{lang}.json"); loc = json.load(open(p, encoding="utf-8"))
    for c in C: loc[c["tag"]] = c["name"]
    for s in SEAS: loc[f"sea_{s['n']}"] = s["name"]
    for a in ALLIANCES: loc[a["id"]] = a["name"]
    json.dump(loc, open(p, "w", encoding="utf-8"), ensure_ascii=False, indent=2)

# ---------------------------------------------------------------- 7. preview images
def hex_center(i, scale):
    row, col = divmod(i, COLS)
    return (col + 0.5 * (row & 1) + 0.5) * scale, (row * 0.866 + 0.5) * scale
def render(path, colorfn, scale=10, labels=True):
    img = Image.new("RGB", (int((COLS + 1) * scale), int((ROWS * 0.866 + 1) * scale)), (43, 74, 111))
    d = ImageDraw.Draw(img)
    for i in range(len(owner)):
        cx, cy = hex_center(i, scale); rr = scale * 0.58
        pts = [(cx + rr * math.cos(math.radians(30 + 60 * k)), cy + rr * math.sin(math.radians(30 + 60 * k))) for k in range(6)]
        d.polygon(pts, fill=colorfn(i))
    if labels:
        for c in C:
            tiles = by_country.get(c["n"], [])
            if not tiles: continue
            xs = [hex_center(t, scale)[0] for t in tiles]; ys = [hex_center(t, scale)[1] for t in tiles]
            x, y = sum(xs) / len(xs), sum(ys) / len(ys)
            d.rectangle([x - 14, y - 8, x + 16, y + 8], fill=(255, 255, 255)); d.text((x - 12, y - 6), f"{c['n']} {c['tag']}", fill=(0, 0, 0))
    img.save(path)
col_of = {c["n"]: tuple(int(c["color"][k:k + 2], 16) for k in (1, 3, 5)) for c in C}
tcol = {"ocean": (43, 74, 111), "plains": (184, 196, 122), "grassland": (127, 179, 90), "forest": (63, 122, 58), "hills": (165, 141, 90),
        "mountains": (138, 133, 128), "desert": (224, 204, 138), "marsh": (95, 127, 106), "tundra": (201, 214, 216)}
render(os.path.join(OUT, "zemlya_political.png"), lambda i: (43, 74, 111) if terrain[i] == "ocean" else col_of.get(owner[i], (200, 200, 200)))
render(os.path.join(OUT, "zemlya_terrain.png"), lambda i: tcol[terrain[i]], labels=False)

areas = sorted(((len(by_country.get(c["n"], [])), c["n"], c["name"], c["area"]) for c in C), reverse=True)
print("hex grid", COLS, "x", ROWS, "land hexes", sum(1 for t in terrain if t != "ocean"), "regions", len(regions),
      "unclaimed land", sum(1 for t, o in zip(terrain, owner) if o == 0 and t != "ocean"))
print("area check (hexes, n, name, notebook rank):")
for a in areas: print("  ", a)
