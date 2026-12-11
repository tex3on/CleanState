#!/usr/bin/env bash
# Headless checks without Unity. Run from the project root:  bash Tools/headless/run_tests.sh
# Needs EITHER .NET SDK 8 (Windows: winget install Microsoft.DotNet.SDK.8) OR mono+mcs (Linux/mac).
# Expected end result: "ALL OK", "VIEW OK" and "determinism OK".
set -e
if [ "$1" = "balance" ]; then   # bash Tools/headless/run_tests.sh balance [seeds] [years]: AI/economy report -> Tools/headless/out/balance_report.md
  export GS_DATA="$(pwd)/Assets/StreamingAssets/Data"
  dotnet run -c Release --project Tools/headless/BalanceReport.csproj -- "${2:-5}" "${3:-5}"; exit $?
fi
if [ "$1" = "peace" ]; then   # bash Tools/headless/run_tests.sh peace [tag=LAB] [days=120]: human army in peace, 4 scenarios -> Tools/headless/out/peace_army_report.md
  export GS_DATA="$(pwd)/Assets/StreamingAssets/Data"
  dotnet run -c Release --project Tools/headless/PeaceProbe.csproj -- "${2:-LAB}" "${3:-120}"; exit $?
fi
if [ "$1" = "peaceloss" ]; then   # bash Tools/headless/run_tests.sh peaceloss [hubs|nohubs] [seeds=10]: where divisions die in peace (balance flag P6)
  export GS_DATA="$(pwd)/Assets/StreamingAssets/Data"
  dotnet run -c Release --project Tools/headless/PeaceLoss.csproj -- "${2:-hubs}" "${3:-10}"; exit $?
fi
if [ "$1" = "tension" ]; then   # bash Tools/headless/run_tests.sh tension [seeds=10] [years=25]: world tension calibration (seeds in parallel processes) -> Tools/headless/out/tension_report.md
  export GS_DATA="$(pwd)/Assets/StreamingAssets/Data"; N="${2:-10}"; Y="${3:-25}"
  dotnet build -c Release Tools/headless/TensionProbe.csproj -o Tools/headless/bin/tension >/dev/null || exit 1
  for k in $(seq 0 $((N-1))); do dotnet Tools/headless/bin/tension/TensionProbe.dll seed $k $Y & done; wait
  dotnet Tools/headless/bin/tension/TensionProbe.dll report $N $Y; exit $?
fi
if [ "$1" = "cycles" ]; then   # bash Tools/headless/run_tests.sh cycles [seeds=10] [cycles=3] [capYears=40]: Cycles mode, all AI, seeds in parallel processes -> Tools/headless/out/cycle_report.md
  export GS_DATA="$(pwd)/Assets/StreamingAssets/Data"; N="${2:-10}"; C="${3:-3}"; Y="${4:-40}"
  dotnet build -c Release Tools/headless/CycleProbe.csproj -o Tools/headless/bin/cycles >/dev/null || exit 1
  for k in $(seq 0 $((N-1))); do dotnet Tools/headless/bin/cycles/CycleProbe.dll seed $k $C $Y & done; wait
  dotnet Tools/headless/bin/cycles/CycleProbe.dll report $N $C; exit $?
fi
if [ "$1" = "frontquality" ]; then   # bash Tools/headless/run_tests.sh frontquality [seeds=5] [years=5] [humanDays=365] [humanSeeds=3]: pockets / isolated divisions / front contiguity -> Tools/headless/out/frontquality_report.md
  export GS_DATA="$(pwd)/Assets/StreamingAssets/Data"
  dotnet run -c Release --project Tools/headless/FrontQuality.csproj -- "${2:-5}" "${3:-5}" "${4:-365}" "${5:-3}"; exit $?
fi
export GS_DATA="$(pwd)/Assets/StreamingAssets/Data"
# Localization check: every country tag and sea must have a name in en.json and ru.json. gen_data.py used to erase them (build_world.py appends them),
# which showed raw keys on the map. The one correct way to regenerate the data is: python Tools/regen_all.py [uniform]
LORE="$GS_DATA/lore/zemlya_lore.json"; MISSING=""
KEYS="LAB VAL TNR $(grep -o '"tag": *"[A-Z]*"' "$LORE" | grep -o '[A-Z][A-Z]*"$' | tr -d '"' | sort -u | tr '\n' ' ') sea_1"
for lang in en ru; do
  for k in $KEYS; do grep -q "\"$k\" *:" "$GS_DATA/localization/$lang.json" || MISSING="$MISSING ${lang}.json:${k}"; done
done
if [ -n "$MISSING" ]; then echo "LOCALIZATION FAILED: country/sea names missing from:$MISSING" >&2; echo "  Regenerate with ONE command: python Tools/regen_all.py   (never gen_data.py alone)" >&2; exit 1; fi
echo "[localization] country and sea names present in en.json and ru.json"
if command -v dotnet >/dev/null 2>&1 && [ -n "$(dotnet --list-sdks 2>/dev/null)" ]; then
  echo "[dotnet] FoundationTest"; dotnet run -c Release --project Tools/headless/Foundation.csproj
  echo "[dotnet] ViewTest (tile polygons / picking)"; dotnet run -c Release --project Tools/headless/View.csproj
  echo "[dotnet] HeadlessTest (5 years)"; dotnet run -c Release --project Tools/headless/Headless.csproj -- 1825 zemlya
elif command -v mcs >/dev/null 2>&1; then
  NJ="${NJ:-/tmp/hb/Newtonsoft.Json.dll}"; OUT=/tmp/hb; mkdir -p $OUT; cp "$NJ" $OUT/ 2>/dev/null || true
  CORE=$(find Assets/_Project/Scripts/Core -name '*.cs'); GAME=$(find Assets/_Project/Scripts/Game -name '*.cs')
  F="-nowarn:1591,0168,0219,0414,0649,0169 -r:$OUT/Newtonsoft.Json.dll"
  echo "[mono] build";   mcs $F -out:$OUT/f.exe $CORE Tools/headless/FoundationTest.cs Tools/headless/CommanderTests.cs Tools/headless/FrontRulesTests.cs Tools/headless/StandingFrontTests.cs Tools/headless/RetreatTests.cs Tools/headless/WarAiTests.cs Tools/headless/WarPlanTests.cs Tools/headless/PeaceDealTests.cs Tools/headless/EconomySinkTests.cs Tools/headless/StackShedTests.cs Tools/headless/BorderPickTests.cs Tools/headless/OrderSupplyTests.cs Tools/headless/StartHubTests.cs Tools/headless/CapturedHubTests.cs Tools/headless/GeneralLimitTests.cs Tools/headless/PeaceStarveTests.cs Tools/headless/TensionTests.cs Tools/headless/CycleTests.cs; mcs $F -out:$OUT/h.exe $CORE Tools/headless/HeadlessTest.cs
  echo "[mono] Game layer vs Core (UnityStub = type check only)"; mcs $F -target:library -out:$OUT/game_probe.dll Tools/headless/UnityStub.cs $CORE $GAME
  mcs $F -out:$OUT/v.exe Tools/headless/UnityStub.cs $CORE $GAME Tools/headless/ViewTest.cs
  echo "[mono] run"; (cd $OUT && mono f.exe && mono v.exe && mono h.exe 1825 zemlya)
else
  echo "No .NET SDK and no mono/mcs found. Install .NET SDK 8:  winget install Microsoft.DotNet.SDK.8" >&2; exit 1
fi
