# -*- coding: utf-8 -*-
"""Start supply hubs: a lived-in world (batch item 1).

Called by Tools/build_world.py after the tiles exist; the result goes into scenario.json as "supplyPoints" (ScenarioBuilder turns each entry into a FINISHED
supply point, DaysLeft 0, no money). The same rule for every country, the AI included. Deterministic: no random numbers, only a crc32 of stable strings.

The rule (all numbers are constants below, the supply rules come from defs/rules.json):
  lore      hubs the author lists in zemlya_lore.json "supply_sites" (see Docs/START_HUBS.md). Placed first.
  core      a hub on the city tile of every big-city region that is not the capital region (the capital city is a free source itself);
            then, until the capital region and the city tile of every owned region have supply, the city tile that supplies most of what is still missing.
  frontier  for every land border stretch (same definition as Core/Sim/BorderStretch.cs: connected own tiles that touch land of ONE neighbour) hubs are added until
            60-80 % of the stretch has supply (the share is a stable hash of the stretch, so stretches differ: natural gaps, not an even strip). Each hub is the
            candidate near the line that supplies most of the missing tiles; among the near-best ones a city, a port (coast) or a hill tile wins.
Range model = Core: a hub reaches `base + min(development of ITS region, cap)` standard steps (+ the country's supply_range modifier), counted in thousandths of a step
(Logistics.SupplyStepCost x distance between tile centres), 0 along a rail (two big-city regions that touch), 2 on hard terrain (move cost >= 1.5) in a region with
development < devEasySupplyLevel, else 1. Own land only (allies are ignored here: this is a lower bound; the C# report StartSupplyReport is the truth).
"""
import json, math, os, sys, zlib

MIN_SHARE, MAX_SHARE = 0.60, 0.80      # share of every border stretch that gets supply
NEAR_BEST = 0.75                       # candidates with at least this share of the best gain compete on place (city / port / hill)
CANDIDATE_HOPS = 2                     # hub candidates: own tiles within this many tile hops of the stretch


def _h(*parts):
    return zlib.crc32("|".join(str(p) for p in parts).encode("utf-8")) & 0xFFFFFFFF


class Model:
    def __init__(self, mapdata, regions, region_setups, countries, terrains, rules, techs):
        self.n = mapdata["tileCount"]
        self.cx, self.cy = mapdata["cx"], mapdata["cy"]
        self.adj_start, self.adj_to = mapdata["adjStart"], mapdata["adjTo"]
        pal = mapdata["terrainPalette"]
        tdef = {t["id"]: t for t in terrains}
        self.terr_id = [pal[i] for i in mapdata["terrain"]]
        self.water = [bool(tdef[x].get("isWater")) for x in self.terr_id]
        self.hard = [round(tdef[x].get("moveCost", 1.0) * 1000) >= 1500 for x in self.terr_id]
        self.region_of = mapdata["region"]
        self.regions = regions
        self.rs = {r["id"]: r for r in region_setups}
        self.region_idx = {r["id"]: i for i, r in enumerate(regions)}
        self.owner = [regions[r]["owner"] if r >= 0 else None for r in self.region_of]
        self.rules = rules
        self.base = int(rules["supplyPointBaseRange"]); self.per_dev = int(rules["supplyPointRangePerDevelopment"])
        self.max_bonus = int(rules["supplyPointMaxDevelopmentBonus"]); self.easy = int(rules["devEasySupplyLevel"])
        self.cap_range = int(rules["supplyRangeHexes"])
        self.max_region = int(rules["supplyPointMaxPerRegion"])
        self.dev = []                       # development of the region of each tile (0 without region)
        for i in range(self.n):
            r = self.region_of[i]
            self.dev.append(self._region_dev(r) if r >= 0 else 0)
        self.city_tile = {i: self.rs[r["id"]].get("cityTile", -1) for i, r in enumerate(regions)}
        self.big = {i for i, r in enumerate(regions) if self.rs[r["id"]].get("bigCity")}
        # rails at the start (ScenarioBuilder.BuildLinks): two touching big-city regions
        self.rail = set()
        for t in range(self.n):
            ra = self.region_of[t]
            if ra < 0: continue
            for k in range(self.adj_start[t], self.adj_start[t + 1]):
                rb = self.region_of[self.adj_to[k]]
                if rb >= 0 and rb != ra and ra in self.big and rb in self.big: self.rail.add((min(ra, rb), max(ra, rb)))
        self.step = {}                      # (tile, slot index) -> distance Fx
        self.coast = set()
        for z in mapdata.get("seaZones", []): self.coast.update(z.get("coastTiles", []))
        self.country_mod = {}
        tech_mod = {t["id"]: sum(int(e["value"]) for e in t.get("effects", []) if e.get("type") == "add_modifier" and e.get("key") == "supply_range") for t in techs}
        for c in countries:
            self.country_mod[c["tag"]] = sum(tech_mod.get(x, 0) for x in c.get("startTechs", []))

    def _region_dev(self, r):
        rs = self.rs[self.regions[r]["id"]]
        return int(rs.get("buildings", {}).get("development", 0)) if rs.get("buildings") else 0

    def neighbors(self, t):
        return self.adj_to[self.adj_start[t]:self.adj_start[t + 1]]

    def dist(self, a, b):
        dx, dy = self.cx[a] - self.cx[b], self.cy[a] - self.cy[b]
        return math.isqrt(dx * dx + dy * dy)

    def step_cost(self, a, b):
        ra, rb = self.region_of[a], self.region_of[b]
        if ra >= 0 and rb >= 0 and ra != rb and (min(ra, rb), max(ra, rb)) in self.rail: return 0
        if self.hard[b] and self.dev[b] < self.easy: return 2
        return 1

    def hub_range(self, tile, tag):
        return self.base + min(self.dev[tile] * self.per_dev, self.max_bonus) + self.country_mod.get(tag, 0)

    def reach(self, source, range_steps, tag):
        """Own land tiles a source supplies (SupplySystem / StretchSupply.Reach, allies ignored)."""
        best = {source: range_steps * 1000}; queue = [source]; reached = set(); i = 0
        while i < len(queue):
            cur = queue[i]; i += 1
            rem = best[cur]; reached.add(cur)
            if rem <= 0: continue
            for nb in self.neighbors(cur):
                if self.owner[nb] != tag or self.water[nb]: continue
                nr = rem - self.step_cost(cur, nb) * self.dist(cur, nb)
                if nr < 0: continue
                if nb in best and best[nb] >= nr: continue
                best[nb] = nr; queue.append(nb)
        return reached

    def stretches(self, tag):
        """[(neighbour tag, [tiles])] ordered by neighbour tag order of first appearance then lowest tile (Core orders by neighbour index; the order only fixes the output)."""
        per = {}
        for t in range(self.n):
            if self.owner[t] != tag or self.water[t]: continue
            for nb in self.neighbors(t):
                e = self.owner[nb]
                if e is None or e == tag or self.water[nb]: continue
                lst = per.setdefault(e, [])
                if not lst or lst[-1] != t: lst.append(t)
        out = []
        for e in sorted(per):
            s = set(per[e]); seen = set()
            for start in sorted(per[e]):
                if start in seen: continue
                comp = [start]; seen.add(start)
                for c in comp:
                    for nb in self.neighbors(c):
                        if nb in s and nb not in seen: seen.add(nb); comp.append(nb)
                out.append((e, sorted(comp)))
        return out


UPKEEP_SHARE = 0.07          # the start hubs of a country may cost at most this share of its gross income on the first day
INCOME_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "start_hub_income.json")


def load_income():
    """{tag: gross money per day on day 1} measured by the headless test StartHubTests (see Docs/START_HUBS.md for how to refresh the file)."""
    try: return {k: float(v) for k, v in json.load(open(INCOME_FILE, encoding="utf-8")).items() if not k.startswith("_")}
    except (IOError, OSError, ValueError): return {}


def make_budget(rules, income):
    """Most hubs the generator places for a country (lore sites and the capital region come on top): the share of its day-1 gross income that start hubs may cost, divided by
    the upkeep of one hub, at least one for a country with a land border. Without an income table: a quarter of the regions (2..14)."""
    each = float(rules.get("supplyPointUpkeepPerDay", 0.5)) or 0.5
    def budget(tag, model):
        if tag in income: return int(UPKEEP_SHARE * income[tag] / each)
        n = sum(1 for r in model.regions if r["owner"] == tag)
        return max(2, min(14, int(round(0.25 * n))))
    return budget


def share_of(tag, neighbour, first_tile):
    return MIN_SHARE + (MAX_SHARE - MIN_SHARE) * (_h("share", tag, neighbour, first_tile) % 1000) / 999.0


def place(model, countries, lore_sites=(), budget=None, log=None):
    """Returns [{"tile", "owner", "kind", ("note")}] for every country, in scenario order, kinds lore / frontier / core.
    `budget(tag, model)` (optional) = most hubs of the generator for that country (lore sites and the capital region always get theirs)."""
    M = model; out = []
    sites_by_tag = {}
    for s in lore_sites: sites_by_tag.setdefault(s["tag"], []).append(s)
    for c in countries:
        tag = c["tag"]; hubs = []; kinds = {}; notes = {}; per_region = {}
        covered = set(); memo = {}
        cap_region = M.region_idx.get(c.get("capitalRegion"), -1)
        cap_city = M.city_tile.get(cap_region, -1) if cap_region >= 0 else -1
        if cap_city >= 0: covered |= M.reach(cap_city, M.cap_range + M.country_mod.get(tag, 0), tag)
        limit = budget(tag, M) if budget else 10 ** 6
        has_border = bool(M.stretches(tag))
        if budget and has_border: limit = max(limit, 1)

        def reach_of(tile):
            r = memo.get(tile)
            if r is None: r = memo[tile] = M.reach(tile, M.hub_range(tile, tag), tag)
            return r

        def can_add(tile):
            return tile not in hubs and M.owner[tile] == tag and not M.water[tile] and per_region.get(M.region_of[tile], 0) < M.max_region

        def add(tile, kind, note=None):
            if not can_add(tile): return False
            hubs.append(tile); kinds[tile] = kind; r = M.region_of[tile]; per_region[r] = per_region.get(r, 0) + 1
            if note: notes[tile] = note
            covered.update(reach_of(tile))
            return True

        def place_rank(t):                       # lower wins among near-best candidates: a city, a port, a hill
            if M.city_tile.get(M.region_of[t], -1) == t: return 0
            if t in M.coast: return 1
            if M.terr_id[t] in ("hills", "mountains"): return 2
            return 3

        own_regions = [i for i, r in enumerate(M.regions) if r["owner"] == tag]
        # ---- lore sites (always placed)
        for s in sites_by_tag.get(tag, []):
            tile = s.get("tile")
            if tile is None and s.get("region") in M.region_idx: tile = M.city_tile.get(M.region_idx[s["region"]], -1)
            if tile is None or tile < 0 or tile >= M.n or not add(tile, "lore", s.get("note")):
                print("start_hubs: lore site skipped (not an own land tile / region full):", s, file=sys.stderr)
        # ---- the capital region has supply everywhere (the capital city is a free source; a hub only where its range falls short)
        cap_tiles = {t for t in range(M.n) if cap_region >= 0 and M.region_of[t] == cap_region and not M.water[t]}
        while cap_tiles - covered:
            miss = cap_tiles - covered
            cands = [t for t in sorted(cap_tiles) if can_add(t)]
            best = max(cands, key=lambda t: (len(reach_of(t) & miss), -t)) if cands else None
            if best is None or not reach_of(best) & miss: break
            add(best, "core")
        # ---- frontier: every stretch gets its 60-80 %. One hub per stretch per round (the longest border first), so a small budget is shared instead of
        #      being spent on the first stretch in alphabetical order.
        plans = []
        for nb_tag, tiles in M.stretches(tag):
            line = set(tiles); near = set(tiles); ring = list(tiles)
            for _ in range(CANDIDATE_HOPS):
                nxt = []
                for t in ring:
                    for nb in M.neighbors(t):
                        if nb not in near and M.owner[nb] == tag and not M.water[nb]: near.add(nb); nxt.append(nb)
                ring = nxt
            plans.append(dict(nb=nb_tag, line=line, near=near, need=math.ceil(share_of(tag, nb_tag, tiles[0]) * len(tiles)), done=False))
        plans.sort(key=lambda p: (-len(p["line"]), p["nb"], min(p["line"])))
        while len(hubs) < limit and any(not p["done"] for p in plans):
            for p in plans:
                if p["done"] or len(hubs) >= limit: continue
                line = p["line"]
                if len(line & covered) >= p["need"]: p["done"] = True; continue
                scored = []
                for cand in sorted(p["near"]):
                    if not can_add(cand): continue
                    gain = len(reach_of(cand) & line - covered)
                    if gain > 0: scored.append((gain, cand))
                if not scored: p["done"] = True; continue
                top = max(g for g, _ in scored)
                pool = [(g, t) for g, t in scored if g >= NEAR_BEST * top]
                pool.sort(key=lambda gt: (place_rank(gt[1]), _h("pick", tag, p["nb"], gt[1]), gt[1]))
                add(pool[0][1], "frontier")
        # ---- core: the city tiles that still have no supply (big cities count three times), best hub first, while the budget lasts
        weight = {}
        for r in own_regions:
            ct = M.city_tile.get(r, -1)
            if ct >= 0: weight[ct] = 3 if r in M.big else 1
        while len(hubs) < limit:
            missing = {t: w for t, w in weight.items() if t not in covered}
            if not missing: break
            near = set(missing)
            for t in list(missing):
                ring = [t]
                for _ in range(3):
                    nxt = []
                    for x in ring:
                        for nb in M.neighbors(x):
                            if nb not in near and M.owner[nb] == tag and not M.water[nb]: near.add(nb); nxt.append(nb)
                    ring = nxt
            scored = []
            for cand in sorted(near):
                if not can_add(cand): continue
                r = reach_of(cand)
                gain = sum(w for t, w in missing.items() if t in r)
                if gain > 0: scored.append((gain, cand))
            if not scored: break
            top = max(g for g, _ in scored)
            pool = [(g, t) for g, t in scored if g >= NEAR_BEST * top]
            pool.sort(key=lambda gt: (place_rank(gt[1]), -gt[0], gt[1]))
            add(pool[0][1], "core")
        for t in sorted(hubs, key=lambda x: (["lore", "frontier", "core"].index(kinds[x]), x)):
            e = {"tile": t, "owner": tag, "kind": kinds[t]}
            if t in notes: e["note"] = notes[t]
            out.append(e)
    return out


def coverage(model, countries, hubs):
    """Per country: hubs, % of border tiles with supply, % of city tiles with supply, capital region % (own-land reach, allies ignored)."""
    M = model; rows = []
    by_tag = {}
    for h in hubs: by_tag.setdefault(h["owner"], []).append(h["tile"])
    for c in countries:
        tag = c["tag"]; covered = set()
        cap_region = M.region_idx.get(c.get("capitalRegion"), -1)
        cap_city = M.city_tile.get(cap_region, -1) if cap_region >= 0 else -1
        if cap_city >= 0: covered |= M.reach(cap_city, M.cap_range + M.country_mod.get(tag, 0), tag)
        for t in by_tag.get(tag, []): covered |= M.reach(t, M.hub_range(t, tag), tag)
        border = set(); stretches = M.stretches(tag)
        for _, tiles in stretches: border.update(tiles)
        cities = [M.city_tile[i] for i, r in enumerate(M.regions) if r["owner"] == tag and M.city_tile.get(i, -1) >= 0]
        capt = [t for t in range(M.n) if cap_region >= 0 and M.region_of[t] == cap_region]
        rows.append(dict(tag=tag, hubs=len(by_tag.get(tag, [])), regions=sum(1 for r in M.regions if r["owner"] == tag), border=len(border),
                         border_pct=100.0 * len(border & covered) / len(border) if border else None,
                         city_pct=100.0 * len([t for t in cities if t in covered]) / len(cities) if cities else None,
                         cap_pct=100.0 * len([t for t in capt if t in covered]) / len(capt) if capt else None, stretches=len(stretches)))
    return rows


def load_model(data_dir):
    sc = json.load(open(os.path.join(data_dir, "scenarios/zemlya/scenario.json"), encoding="utf-8"))
    mp = json.load(open(os.path.join(data_dir, "scenarios/zemlya/map.json")))
    terr = json.load(open(os.path.join(data_dir, "defs/terrain.json"), encoding="utf-8"))
    rules = json.load(open(os.path.join(data_dir, "defs/rules.json")))
    techs = json.load(open(os.path.join(data_dir, "defs/techs.json"), encoding="utf-8"))
    regions = [dict(id=r["id"], owner=r["owner"]) for r in sc["regions"]]
    return sc, Model(mp, regions, sc["regions"], sc["countries"], terr, rules, techs)


def selftest(model, countries):
    """Checks the lore-site handling on the real map (called by build_world.py, so a broken format fails the data generation loudly)."""
    c = next(x for x in countries if sum(1 for r in model.regions if r["owner"] == x["tag"]) >= 4)
    tag = c["tag"]; budget = lambda t, m: 0
    mine = [i for i, r in enumerate(model.regions) if r["owner"] == tag and i != model.region_idx.get(c.get("capitalRegion"))]
    region_id = model.regions[mine[0]]["id"]; city = model.city_tile[mine[0]]
    other = next(i for i, r in enumerate(model.regions) if r["owner"] not in (None, tag))
    sites = [{"tag": tag, "region": region_id, "note": "selftest by region"},
             {"tag": tag, "tile": model.city_tile[mine[1]], "note": "selftest by tile"},
             {"tag": tag, "tile": model.city_tile[other], "note": "a tile of another country: must be skipped"}]
    import io, contextlib
    with contextlib.redirect_stderr(io.StringIO()):
        out = [h for h in place(model, [c], sites, budget=budget) if h["kind"] == "lore"]
    tiles = sorted(h["tile"] for h in out)
    assert tiles == sorted([city, model.city_tile[mine[1]]]), ("start_hubs selftest: lore sites not honoured", tiles)
    assert {h.get("note") for h in out} == {"selftest by region", "selftest by tile"}, "start_hubs selftest: notes lost"
    assert all(h["owner"] == tag for h in out)


def describe_region(model, region_id):
    """For the author: the tiles of a region (to write a lore site by tile id)."""
    i = model.region_idx[region_id]
    print("region", region_id, "owner", model.regions[i]["owner"], "development", model._region_dev(i), "city tile", model.city_tile[i])
    for t in range(model.n):
        if model.region_of[t] == i: print("  tile", t, model.terr_id[t], "(coast)" if t in model.coast else "")


if __name__ == "__main__":
    data = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "StreamingAssets", "Data")
    sc, M = load_model(data)
    if "--selftest" in sys.argv: selftest(M, sc["countries"]); print("start_hubs selftest OK"); sys.exit(0)
    if "--region" in sys.argv: describe_region(M, sys.argv[sys.argv.index("--region") + 1]); sys.exit(0)
    hubs = place(M, sc["countries"], budget=(None if "--uncapped" in sys.argv else make_budget(M.rules, load_income())))
    rows = coverage(M, sc["countries"], hubs)
    print("%-4s %5s %7s %8s %7s %7s %6s" % ("tag", "hubs", "regions", "border", "bord%", "city%", "cap%"))
    for r in rows:
        f = lambda v: "-" if v is None else "%.0f" % v
        print("%-4s %5d %7d %8d %7s %7s %6s  stretches %d" % (r["tag"], r["hubs"], r["regions"], r["border"], f(r["border_pct"]), f(r["city_pct"]), f(r["cap_pct"]), r["stretches"]))
    print("total hubs", len(hubs))
