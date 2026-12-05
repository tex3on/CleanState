#!/usr/bin/env python
"""The ONE correct way to regenerate the game data.

    python Tools/regen_all.py [uniform]

Runs, in this order and from any folder:
  1. Tools/gen_data.py    defs/*.json, localization/*.json (strings, English first)
  2. Tools/build_world.py the Zemlya map and scenario, tiles (Tools/make_tiles.py), country / sea / alliance names appended to the localization

Never run gen_data.py or build_world.py alone for a data change: build_world.py only APPENDS names, gen_data.py rewrites the localization (it now keeps those
names, but the pair belongs together). `uniform` is passed to build_world.py (almost equal tiles instead of tiles of different sizes).
Afterwards it checks that every country tag and sea has a name in en.json and ru.json (the same check run_tests.sh does) and fails loudly if not.
"""
import json, os, re, subprocess, sys

# Windows consoles default to cp1251/cp866: force UTF-8 and never crash on an unencodable character.
os.environ["PYTHONUTF8"] = "1"
os.environ["PYTHONIOENCODING"] = "utf-8:replace"
for _s in (sys.stdout, sys.stderr):
    try:
        _s.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

HERE = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(HERE, "..", "Assets", "StreamingAssets", "Data")


def run(script, *args):
    print(">>", script, *args, flush=True)
    r = subprocess.run([sys.executable, os.path.join(HERE, script), *args], cwd=os.path.join(HERE, ".."))
    if r.returncode != 0:
        sys.exit("regen_all: %s failed (exit %d); the data is only partly regenerated" % (script, r.returncode))


def check_names():
    lore = json.load(open(os.path.join(DATA, "lore", "zemlya_lore.json"), encoding="utf-8"))
    want = [c["tag"] for c in lore["countries"]] + ["sea_%s" % s["n"] for s in lore["seas"]] + [a["id"] for a in lore["alliances"]]
    bad = []
    for lang in ("en", "ru"):
        loc = json.load(open(os.path.join(DATA, "localization", lang + ".json"), encoding="utf-8"))
        bad += ["%s.json: %s" % (lang, k) for k in want if not loc.get(k)]
    if bad:
        sys.exit("regen_all: country/sea names missing from the localization: " + ", ".join(bad))
    print("regen_all: %d country/sea/alliance names present in en.json and ru.json" % len(want))


if __name__ == "__main__":
    run("gen_data.py")
    run("build_world.py", *sys.argv[1:])
    check_names()
    print("regen_all: OK")
