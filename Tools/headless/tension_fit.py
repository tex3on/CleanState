"""Replays the world-tension cause timelines (Tools/headless/out/tension_timeline_<k>.txt, written by
`bash Tools/headless/run_tests.sh tension`) with any weights. Tension has no effect on the game, so the
timeline of a seed is the same for every weight set; the replay follows TensionSystem exactly:
causes of a day in the order war, peace, region, capitulation, capital, food (1st of the month), then the
daily decay when the world has no war; clamp 0..100 after every change.

  python Tools/headless/tension_fit.py                      replay with the weights of rules.json
  python Tools/headless/tension_fit.py --search             search a scale for the rising weights (target: median day of 100 in years 15-25)
"""
import json, os, statistics, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Tools", "headless", "out")
RULES = os.path.join(ROOT, "Assets", "StreamingAssets", "Data", "defs", "rules.json")
TH = (25, 50, 75, 100)


def load(k):
    days = []
    with open(os.path.join(OUT, "tension_timeline_%d.txt" % k)) as f:
        for line in f:
            if line.startswith("#"): continue
            days.append(tuple(int(x) for x in line.split()))
    return days


def replay(tl, w, total_days):
    t = 0.0; first = [None] * 4; byday = {d[0]: d for d in tl}
    def ch(x):
        nonlocal t
        t = min(100.0, max(0.0, t + x))
    for day in range(total_days):
        d = byday.get(day)
        if d is None: continue                      # a war day with no event: nothing changes
        _, wars, peaces, regions, kap, caps, food, atwar = d
        for _ in range(wars): ch(w["war"])
        for _ in range(peaces): ch(-w["peace"])
        for _ in range(regions): ch(w["region"])
        for _ in range(kap): ch(w["capitulation"])
        for _ in range(caps): ch(w["capital"])
        if food: ch(w["food"] * food)
        if not atwar: ch(-w["decay"])
        for i, v in enumerate(TH):
            if first[i] is None and t >= v: first[i] = day
    return first


def medians(tls, w, total):
    res = [replay(tl, w, total) for tl in tls]
    meds = []
    for i in range(4):
        xs = sorted(r[i] if r[i] is not None else 10 ** 9 for r in res)
        meds.append(statistics.median(xs))
    return res, meds


def weights_from_rules():
    r = json.load(open(RULES, encoding="utf-8"))
    return {"war": r["tensionWarDeclared"], "region": r["tensionRegionTransferred"], "capital": r["tensionCapitalCaptured"],
            "capitulation": r["tensionCapitulation"], "food": r["tensionFoodDeficitRegion"], "peace": r["tensionPeace"], "decay": r["tensionDecayPerDay"]}


def year(d): return "never" if d is None or d >= 10 ** 9 else "%.1f" % (d / 365.0)


def main():
    k = 0; tls = []
    while os.path.exists(os.path.join(OUT, "tension_timeline_%d.txt" % k)): tls.append(load(k)); k += 1
    if not tls: print("no timelines: run  bash Tools/headless/run_tests.sh tension  first"); return 1
    total = max(d[0] for tl in tls for d in tl) + 1
    w = weights_from_rules()
    if "--search" in sys.argv:
        best = None
        for food in (0.0, 0.002, 0.004, 0.006, 0.008, 0.01):
            for war in (1.0, 1.5, 2.0, 2.5, 3.0, 4.0):
                for decay in (0.01, 0.02, 0.03):
                    ww = dict(w, war=war, food=food, decay=decay, region=war * 0.25, capital=war * 0.8, capitulation=war * 1.3, peace=war * 0.5)
                    _, m = medians(tls, ww, total)
                    score = abs(m[3] - 20 * 365) + 0.3 * abs(m[2] - 14 * 365) + 0.2 * abs(m[1] - 8 * 365) + 0.1 * abs(m[0] - 3 * 365)
                    if best is None or score < best[0]: best = (score, ww, m)
        print("best:", {k2: round(v, 4) for k2, v in best[1].items()}, "medians (years):", [year(x) for x in best[2]])
        w = best[1]
    res, m = medians(tls, w, total)
    print("weights:", w)
    print("| seed | 25 | 50 | 75 | 100 |")
    for i, r in enumerate(res): print("| %d | %s |" % (i, " | ".join("%s (y%s)" % (x, year(x)) if x is not None else "never" for x in r)))
    print("| median | %s |" % " | ".join("%s (y%s)" % (int(x) if x < 10 ** 9 else "never", year(x)) for x in m))
    return 0


if __name__ == "__main__":
    sys.exit(main())
