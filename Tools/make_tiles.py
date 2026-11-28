# -*- coding: utf-8 -*-
"""
Tile generator for Clean State ("Age of History"-style provinces).

Input : the hex raster build_world.py already produced (terrain / region per hex cell). The hex raster stays the
        *authoring* grid (countries, regions, resources, sea zones); it is NOT what the game simulates any more.
Output: irregular TILES inside every region.
        - map data for Core (centroids, areas, neighbours, terrain, region, resource, sea zones)  -> map.json
        - view data for Game (polygons, triangles, border polylines)                              -> view.json

Modes (--tiles):
  varied  : small tiles near the city and near country borders, large in the interior (default, "historical" look)
  uniform : roughly equal tiles (+-30 %), the fairest for front-width rules

Pipeline: hex raster -> pixel raster (S px per hex spacing) with domain-warp + per-region blur (organic borders)
          -> weighted Lloyd (centroidal Voronoi) per region -> connectivity / sliver fix -> adjacency
          -> boundary chains on the pixel-corner lattice (shared by both sides => no seams) -> simplify + Chaikin
          -> rings per tile -> earcut triangulation.
Deterministic: every random draw comes from numpy Generators with fixed seeds.
Requires: numpy scipy opencv-python mapbox-earcut  (pip install mapbox-earcut --break-system-packages)
"""
import math
import numpy as np
from scipy import ndimage as nd
from scipy.spatial import cKDTree
import cv2
from mapbox_earcut import triangulate_float32

S = 10                       # pixels per unit (1 unit = distance between two neighbouring hex centres)
HEXH = 0.8660254037844386    # hex row height in units; hex area = HEXH unit^2
REF_AREA = HEXH              # the "standard tile" = one old hex
MAX_DEGREE = 12              # Core's TileGraph.MaxDegree
SIG = 4.0                    # blur sigma (px) for border smoothing
O = (-1.0, -1.0)             # unit coordinates of the raster origin


def _label_neighbors(local, mask):
    """Counts of foreign tile labels touching `mask` (4-neighbourhood) inside the region."""
    ker = cv2.getStructuringElement(cv2.MORPH_CROSS, (3, 3))
    ring = cv2.dilate(mask.astype(np.uint8), ker).astype(bool) & ~mask & (local >= 0)
    labs, cnt = np.unique(local[ring], return_counts=True)
    return dict(zip(labs.tolist(), cnt.tolist()))


def generate(COLS, ROWS, terrain, region_of, region_owner, region_seed, mode='varied', seed=424242, log=print):
    idx = np.arange(COLS * ROWS); cx = (idx % COLS) + 0.5 * ((idx // COLS) & 1); cy = (idx // COLS) * HEXH
    n_hex = COLS * ROWS
    rng = np.random.default_rng(seed)
    Wp = int(math.ceil((COLS + 2.0) * S)); Hp = int(math.ceil((ROWS * HEXH + 2.0) * S))
    ys, xs = np.mgrid[0:Hp, 0:Wp]
    ux = (O[0] + (xs + 0.5) / S).astype(np.float32); uy = (O[1] + (ys + 0.5) / S).astype(np.float32)
    log("raster", Wp, "x", Hp)

    # ---- 1. domain warp -> nearest hex cell -> region label per pixel
    def field(sig):
        f = nd.gaussian_filter(rng.standard_normal((Hp, Wp)).astype(np.float32), sig)
        return f / f.std()
    px = ux + field(18) * 0.32; py = uy + field(18) * 0.32
    tree = cKDTree(np.c_[cx, cy])
    _, cell = tree.query(np.c_[px.ravel(), py.ravel()], workers=-1)
    cell = cell.reshape(Hp, Wp).astype(np.int32)
    is_ocean = np.array([t == "ocean" for t in terrain]); reg = np.array(region_of, dtype=np.int32)
    land_cell = (~is_ocean) & (reg >= 0)
    lab0 = np.where(land_cell[cell], reg[cell], -1).astype(np.int32)
    outside = (px < -0.5) | (px > COLS + 0.5) | (py < -0.577) | (py > (ROWS - 1) * HEXH + 0.577)
    lab0[outside] = -1

    # ---- 2. smooth borders: per-region blurred indicator, argmax (ocean competes too)
    best = nd.gaussian_filter((lab0 < 0).astype(np.float32), SIG)
    lab = np.full((Hp, Wp), -1, np.int32)
    n_reg = int(reg.max()) + 1
    objs = nd.find_objects(lab0 + 1, max_label=n_reg)
    m = int(3 * SIG) + 2
    for r in range(n_reg):
        sl0 = objs[r]
        if sl0 is None: continue
        sl = (slice(max(0, sl0[0].start - m), min(Hp, sl0[0].stop + m)), slice(max(0, sl0[1].start - m), min(Wp, sl0[1].stop + m)))
        b = nd.gaussian_filter((lab0[sl] == r).astype(np.float32), SIG)
        upd = b > best[sl]
        lab[sl][upd] = r; best[sl][upd] = b[upd]
    for r in range(n_reg):                                   # tiny islands must survive the blur
        if objs[r] is not None and not (lab == r).any(): lab[lab0 == r] = r

    # ---- 3. density (varied mode) ingredients
    owner_id = {}
    reg_owner = np.full(n_reg, -1, np.int32)
    for r in range(n_reg):
        o = region_owner[r] if r < len(region_owner) else None
        if o is not None: reg_owner[r] = owner_id.setdefault(o, len(owner_id))
    own_img = np.where(lab >= 0, reg_owner[np.clip(lab, 0, None)], -1)
    brd = np.zeros((Hp, Wp), bool)
    for a_, b_ in ((own_img[:, :-1], own_img[:, 1:]), (own_img[:-1, :], own_img[1:, :])):
        d = (a_ != b_) & (a_ >= 0) & (b_ >= 0)
        if a_.shape[0] == Hp and a_.shape[1] == Wp - 1: brd[:, :-1] |= d; brd[:, 1:] |= d
        else: brd[:-1, :] |= d; brd[1:, :] |= d
    d_border = nd.distance_transform_edt(~brd).astype(np.float32) / S

    # ---- 4. tiles per region: weighted Lloyd
    objs2 = nd.find_objects(lab + 1, max_label=n_reg)
    tilelab = np.full((Hp, Wp), -1, np.int32)
    tile_region = []
    cells_per_region = np.bincount(reg[land_cell], minlength=n_reg)
    next_id = 0
    ker4 = cv2.getStructuringElement(cv2.MORPH_CROSS, (3, 3))
    for r in range(n_reg):
        sl = objs2[r]
        if sl is None: continue
        sub = lab[sl] == r
        yy, xx = np.nonzero(sub)
        gy = yy + sl[0].start; gx = xx + sl[1].start
        P = np.c_[O[0] + (gx + 0.5) / S, O[1] + (gy + 0.5) / S]
        k = int(max(1, cells_per_region[r]))
        if len(P) < 40: k = 1
        k = min(k, max(1, len(P) // 25))
        rr = np.random.default_rng(seed * 1000 + r)
        sd = region_seed[r]
        if mode == "varied":
            dc = np.hypot(P[:, 0] - cx[sd], P[:, 1] - cy[sd])
            w = 1.0 + 14.0 * np.exp(-(dc / 1.3) ** 2) + 5.0 * np.exp(-(d_border[gy, gx] / 0.9) ** 2)
        else:
            w = np.ones(len(P))
        if k == 1:
            a = np.zeros(len(P), np.int32)
        else:
            seeds = P[rr.choice(len(P), size=k, replace=False, p=w / w.sum())].copy()
            for it in range(24):
                _, a = cKDTree(seeds).query(P)
                cw = np.bincount(a, weights=w, minlength=k)
                sx = np.bincount(a, weights=w * P[:, 0], minlength=k); sy = np.bincount(a, weights=w * P[:, 1], minlength=k)
                ok = cw > 0
                seeds[ok] = np.c_[sx[ok] / cw[ok], sy[ok] / cw[ok]]
                for j in np.nonzero(~ok)[0]: seeds[j] = P[rr.integers(len(P))]
            _, a = cKDTree(seeds).query(P)
        local = np.full(sub.shape, -1, np.int32); local[yy, xx] = a
        nloc = int(a.max()) + 1
        # connectivity: every tile = ONE connected piece; stray pieces join their best neighbour (or become tiles of their own)
        changed = True; guard = 0
        while changed and guard < 6:
            changed = False; guard += 1
            for j in range(nloc):
                mj = local == j
                if not mj.any(): continue
                ncomp, comp = cv2.connectedComponents(mj.astype(np.uint8), connectivity=4)
                if ncomp <= 2: continue
                sizes = np.bincount(comp.ravel())[1:]
                keep = int(np.argmax(sizes)) + 1
                for c in range(1, ncomp):
                    if c == keep: continue
                    mc = comp == c
                    nb = _label_neighbors(local, mc | (mj & ~mc) * 0)   # neighbours of this fragment only
                    nb.pop(j, None)
                    if nb: local[mc] = max(nb, key=nb.get)
                    else: local[mc] = nloc; nloc += 1
                    changed = True
        # slivers: tiles far smaller than the average merge into the neighbour they share the longest border with
        total = int((local >= 0).sum()); mean = total / max(1, len(np.unique(local[local >= 0])))
        thr = (0.10 if mode == "varied" else 0.35) * mean
        for _ in range(20):
            labs, cnt = np.unique(local[local >= 0], return_counts=True)
            if len(labs) <= 1: break
            j = labs[int(np.argmin(cnt))]
            if cnt.min() >= thr: break
            nb = _label_neighbors(local, local == j)
            nb.pop(int(j), None)
            if not nb: break
            local[local == j] = max(nb, key=nb.get)
        labs = np.unique(local[local >= 0])
        remap = {int(l): next_id + i for i, l in enumerate(labs)}
        lut = np.full(int(labs.max()) + 2, -1, np.int32)
        for l, g in remap.items(): lut[l] = g
        tl = tilelab[sl]
        tl[sub] = lut[local[sub]]
        tile_region.extend([r] * len(labs)); next_id += len(labs)
    N = next_id
    log("tiles", N)

    # ---- 5. tile attributes
    valid = tilelab >= 0
    tl_f = tilelab[valid]
    px_x = (O[0] + (xs[valid] + 0.5) / S); px_y = (O[1] + (ys[valid] + 0.5) / S)
    cnt = np.bincount(tl_f, minlength=N).astype(np.float64)
    tcx = np.bincount(tl_f, weights=px_x, minlength=N) / cnt
    tcy = np.bincount(tl_f, weights=px_y, minlength=N) / cnt
    area = cnt / (S * S)
    terr_pal = sorted(set(terrain), key=lambda t: (t != "ocean", t))   # caller overrides via palette param below
    return dict(N=N, tilelab=tilelab, tile_region=np.array(tile_region, np.int32), cx=tcx, cy=tcy, area=area,
                cell=cell, valid=valid, Wp=Wp, Hp=Hp, cells_xy=(cx, cy), lab=lab)


# ------------------------------------------------------------------------------------------------ adjacency
def adjacency(tilelab, N, min_px=2):
    pairs = {}
    for a, b in ((tilelab[:, :-1], tilelab[:, 1:]), (tilelab[:-1, :], tilelab[1:, :])):
        mk = (a != b) & (a >= 0) & (b >= 0)
        lo = np.minimum(a[mk], b[mk]).astype(np.int64); hi = np.maximum(a[mk], b[mk]).astype(np.int64)
        key = lo * N + hi
        u, c = np.unique(key, return_counts=True)
        for kk, cc in zip(u.tolist(), c.tolist()): pairs[kk] = pairs.get(kk, 0) + cc
    nb = [dict() for _ in range(N)]
    for kk, cc in pairs.items():
        if cc < min_px: continue
        a, b = divmod(kk, N)
        nb[a][b] = cc; nb[b][a] = cc
    # degree cap, symmetric
    keep = [set(sorted(d, key=lambda j: -d[j])[:MAX_DEGREE]) for d in nb]
    out = []
    for i in range(N):
        out.append(sorted(j for j in nb[i] if j in keep[i] and i in keep[j]))
    return out, nb


# ------------------------------------------------------------------------------------------------ boundary chains
def trace_chains(tilelab):
    """Boundary chains between different labels on the pixel-corner lattice. Returns list of (points[n,2] lattice, L, R)
    where L / R are the labels on the left / right of the walking direction (image coords, y down)."""
    H, W = tilelab.shape
    Pm = np.pad(tilelab, 1, constant_values=-1)
    WV = W + 3
    E = []   # (v0, v1, labLeft, labRight) canonical direction
    # horizontal edges: line Y between padded rows Y-1 and Y, from (X,Y) to (X+1,Y); travelling +x: left = above
    above = Pm[:-1, :]; below = Pm[1:, :]
    mk = (above != below) & ((above >= 0) | (below >= 0))
    ys_, xs_ = np.nonzero(mk)
    for y, x in zip(ys_.tolist(), xs_.tolist()):
        Y = y + 1; X = x
        E.append((Y * WV + X, Y * WV + X + 1, int(above[y, x]), int(below[y, x])))
    # vertical edges: line X between padded cols X-1 and X, from (X,Y) to (X,Y+1); travelling +y (down): left = east pixel
    west = Pm[:, :-1]; east = Pm[:, 1:]
    mk = (west != east) & ((west >= 0) | (east >= 0))
    ys_, xs_ = np.nonzero(mk)
    for y, x in zip(ys_.tolist(), xs_.tolist()):
        X = x + 1; Y = y
        E.append((Y * WV + X, (Y + 1) * WV + X, int(east[y, x]), int(west[y, x])))
    adj = {}
    for ei, (a, b, l, r) in enumerate(E):
        adj.setdefault(a, []).append(ei); adj.setdefault(b, []).append(ei)
    used = np.zeros(len(E), bool)
    chains = []

    def walk(start, ei):
        pts = [start]; cur = start; e = ei
        a, b, l, r = E[e]
        L, R = (l, r) if a == cur else (r, l)
        while True:
            used[e] = True
            a, b, _, _ = E[e]
            nxt = b if a == cur else a
            pts.append(nxt)
            if len(adj[nxt]) != 2 or nxt == start: break
            e1, e2 = adj[nxt]
            e = e2 if e1 == e else e1
            if used[e]: break
            cur = nxt
        return pts, L, R

    for v, es in adj.items():
        if len(es) == 2: continue
        for ei in es:
            if used[ei]: continue
            pts, L, R = walk(v, ei)
            chains.append((pts, L, R))
    for ei in range(len(E)):                   # closed loops without any junction
        if used[ei]: continue
        pts, L, R = walk(E[ei][0], ei)
        chains.append((pts, L, R))
    out = []
    for pts, L, R in chains:
        arr = np.array([(p % WV - 1, p // WV - 1) for p in pts], np.float64)   # lattice -> original pixel corner coords
        out.append((arr, L, R))
    return out


def smooth_chain(arr, eps=1.6):
    n = len(arr)
    if n <= 2: return arr
    closed = bool(np.all(arr[0] == arr[-1]))
    s = cv2.approxPolyDP(arr.astype(np.float32).reshape(-1, 1, 2), eps, False).reshape(-1, 2).astype(np.float64)
    if closed and len(s) < 4: s = arr[:: max(1, n // 6)]
    if closed and not np.all(s[0] == s[-1]): s = np.vstack([s, s[0]])
    if len(s) < 3: return s
    q = 0.75 * s[:-1] + 0.25 * s[1:]; r_ = 0.25 * s[:-1] + 0.75 * s[1:]
    mid = np.empty((2 * len(q), 2)); mid[0::2] = q; mid[1::2] = r_
    if closed:
        # closed loop: no fixed endpoints; keep the first vertex so the ring still closes on itself
        res = np.vstack([mid, mid[:1]])
    else:
        res = np.vstack([s[:1], mid, s[-1:]])
    return res


def polygons_and_lines(tilelab, N, tile_region, region_owner, log=print):
    chains = trace_chains(tilelab)
    log("chains", len(chains))
    sm = [(smooth_chain(a), L, R) for a, L, R in chains]
    # classify for border drawing
    lines = {0: [], 1: [], 2: [], 3: []}   # 0 tile edge, 1 region border, 2 country border, 3 coast
    seen = set()
    for pts, L, R in sm:
        if L >= 0 and R >= 0:
            ra, rb = int(tile_region[L]), int(tile_region[R])
            if ra == rb: kind = 0
            else:
                oa, ob = region_owner[ra], region_owner[rb]
                kind = 2 if (oa != ob) else 1
        else: kind = 3
        lines[kind].append(pts)
    # rings per tile
    by_tile = [[] for _ in range(N)]
    for ci, (pts, L, R) in enumerate(sm):
        if L >= 0: by_tile[L].append((pts, True))
        if R >= 0: by_tile[R].append((pts[::-1], True))   # reversed so that the tile is on the left again
    polys = []
    for t in range(N):
        segs = by_tile[t]
        start = {}
        for i, (pts, _) in enumerate(segs): start.setdefault((round(pts[0][0], 4), round(pts[0][1], 4)), []).append(i)
        used = [False] * len(segs); rings = []
        for i0 in range(len(segs)):
            if used[i0]: continue
            ring = []; i = i0
            while i is not None and not used[i]:
                used[i] = True
                pts = segs[i][0]; ring.extend(pts[:-1].tolist())
                key = (round(pts[-1][0], 4), round(pts[-1][1], 4))
                nxt = [j for j in start.get(key, []) if not used[j]]
                i = nxt[0] if nxt else None
            if len(ring) >= 3: rings.append(np.array(ring))
        polys.append(rings)
    return polys, lines, sm


def signed_area(ring):
    x = ring[:, 0]; y = ring[:, 1]
    return 0.5 * float(np.sum(x * np.roll(y, -1) - np.roll(x, -1) * y))


def to_units(a):
    return np.c_[O[0] + a[:, 0] / S, O[1] + a[:, 1] / S]


def triangulate(polys):
    """-> flat vertex list (units*100 ints), per-tile (vertex start, vertex count, tri start, tri count), flat tri indices (global)."""
    V = []; T = []; meta = []
    vbase = 0
    for rings in polys:
        if not rings: meta.append((vbase, 0, len(T) // 3, 0)); continue
        areas = [signed_area(r) for r in rings]
        outer = int(np.argmax(np.abs(areas))); sgn = np.sign(areas[outer]) or 1.0
        ordered = [rings[outer]] + [r for i, r in enumerate(rings) if i != outer and np.sign(areas[i]) != sgn]
        ordered = [to_units(r) for r in ordered]
        verts = np.vstack(ordered).astype(np.float32)
        ends = np.cumsum([len(r) for r in ordered]).astype(np.uint32)
        try: tri = triangulate_float32(verts, ends)
        except Exception: tri = np.array([], np.uint32)
        V.append(verts); meta.append((vbase, len(verts), len(T) // 3, len(tri) // 3))
        T.extend((tri.astype(np.int64) + vbase).tolist()); vbase += len(verts)
    allv = np.vstack(V) if V else np.zeros((0, 2), np.float32)
    return allv, meta, T


# ------------------------------------------------------------------------------------------------ export
def export_map(R, terrain, terrain_ids, region_of, regions, resource, res_ids, sea_zone, hex_neighbors, COLS, ROWS,
               region_owner_tag, mode, log=print):
    """-> (mapdata for Core, viewdata for Game, city tile per region)."""
    N = R["N"]; tilelab = R["tilelab"]; cell = R["cell"]; tile_region = R["tile_region"]
    nb, edge_px = adjacency(tilelab, N)
    # terrain = majority of the hex cells under the tile's pixels
    tl = tilelab[R["valid"]]; ce = cell[R["valid"]]
    tid = np.array([terrain_ids.index(t) for t in terrain], np.int32)
    cnt = np.bincount(tl.astype(np.int64) * len(terrain_ids) + tid[ce], minlength=N * len(terrain_ids)).reshape(N, -1)
    t_terrain = cnt.argmax(axis=1).astype(int)
    # a tile is land: never "ocean" (a coastal tile whose pixels were mostly warped into sea hexes takes the next best)
    oc = terrain_ids.index("ocean")
    for i in np.nonzero(t_terrain == oc)[0]:
        c = cnt[i].copy(); c[oc] = -1; t_terrain[i] = int(c.argmax()) if c.max() > 0 else terrain_ids.index("plains")
    # tile that contains a given hex centre
    def tile_at_hex(h):
        x = (hex_cx[h] - O[0]) * S; y = (hex_cy[h] - O[1]) * S
        xi = int(min(R["Wp"] - 1, max(0, x))); yi = int(min(R["Hp"] - 1, max(0, y)))
        return int(tilelab[yi, xi])
    idx = np.arange(COLS * ROWS); hex_cx = (idx % COLS) + 0.5 * ((idx // COLS) & 1); hex_cy = (idx // COLS) * HEXH
    tcx, tcy = R["cx"], R["cy"]
    by_region = {}
    for t in range(N): by_region.setdefault(int(tile_region[t]), []).append(t)

    def nearest_in_region(r, x, y, taken=None):
        c = [t for t in by_region.get(r, []) if taken is None or t not in taken]
        if not c: return -1
        return min(c, key=lambda t: (tcx[t] - x) ** 2 + (tcy[t] - y) ** 2)
    # city tile per region = the tile holding the region's seed hex
    city_tile = []
    for r, rg in enumerate(regions):
        h = rg["seed"]; t = tile_at_hex(h)
        if t < 0 or int(tile_region[t]) != r: t = nearest_in_region(r, hex_cx[h], hex_cy[h])
        city_tile.append(t)
    # resources: every hex deposit lands on the tile that holds its centre (next free tile of the region otherwise)
    t_res = [-1] * N; taken = set()
    for h in range(COLS * ROWS):
        if resource[h] < 0 or region_of[h] < 0: continue
        r = region_of[h]; t = tile_at_hex(h)
        if t < 0 or int(tile_region[t]) != r or t in taken: t = nearest_in_region(r, hex_cx[h], hex_cy[h], taken)
        if t < 0: continue
        t_res[t] = resource[h]; taken.add(t)
    # sea zones as a pure graph
    nz = max(sea_zone) + 1
    zn = [set() for _ in range(nz)]
    for h in range(COLS * ROWS):
        z = sea_zone[h]
        if z < 0: continue
        for h2 in hex_neighbors(h):
            z2 = sea_zone[h2]
            if z2 >= 0 and z2 != z: zn[z].add(z2); zn[z2].add(z)
    szone = np.array(sea_zone, np.int32)
    pairs = []
    for a, b, ca in ((tilelab[:, :-1], tilelab[:, 1:], cell[:, 1:]), (tilelab[:, 1:], tilelab[:, :-1], cell[:, :-1]),
                     (tilelab[:-1, :], tilelab[1:, :], cell[1:, :]), (tilelab[1:, :], tilelab[:-1, :], cell[:-1, :])):
        mk = (a >= 0) & (b < 0)
        z = szone[ca[mk]]; ok = z >= 0
        pairs.append(z[ok].astype(np.int64) * N + a[mk][ok])
    pairs = np.concatenate(pairs) if pairs else np.zeros(0, np.int64)
    u, c = np.unique(pairs, return_counts=True)
    coast = [set() for _ in range(nz)]
    for kk, cc in zip(u.tolist(), c.tolist()):
        if cc >= 2: coast[kk // N].add(kk % N)
    seas = [dict(neighbors=sorted(zn[z]), coastTiles=sorted(coast[z])) for z in range(nz)]
    # CSR adjacency
    adj_start = [0]; adj_to = []; adj_edge = []
    for i in range(N):
        for j in nb[i]:
            adj_to.append(j); adj_edge.append(int(round(edge_px[i][j] / S * 1000)))
        adj_start.append(len(adj_to))
    mapdata = dict(version=2, tileMode=mode, tileCount=N, terrainPalette=terrain_ids, resourcePalette=res_ids,
                   terrain=t_terrain.tolist(), region=tile_region.tolist(), resource=t_res,
                   cx=np.round(tcx * 1000).astype(int).tolist(), cy=np.round(tcy * 1000).astype(int).tolist(),
                   area=np.round(R["area"] * 1000).astype(int).tolist(),
                   adjStart=adj_start, adjTo=adj_to, adjEdge=adj_edge, seaZones=seas)
    # view data
    polys, lines, chains = polygons_and_lines(tilelab, N, tile_region, region_owner_tag, log)
    V, meta, T = triangulate(polys)
    r2 = lambda a: [round(float(v), 2) for v in np.asarray(a).ravel()]
    # chains = every boundary polyline once, with the tile on its left / right (-1 = open sea). Game classifies them LIVE
    # (tile edge / region border / country border by the current controller / coast), so conquests redraw correctly.
    cmeta = []; cpts = []
    for pts, L, R in chains:
        u = to_units(pts)
        cmeta.append([int(L), int(R), len(cpts) // 2, len(u)])
        cpts.extend(r2(u))
    viewdata = dict(version=3, vertices=r2(V), tiles=[list(m) for m in meta], triangles=[int(x) for x in T],
                    chainMeta=cmeta, chainPts=cpts)
    return mapdata, viewdata, city_tile
