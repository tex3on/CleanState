# Batch progress (three phases, items 1-15)

Read this first after a context loss. One commit per numbered item. After every PHASE: full gate (`bash Tools/headless/run_tests.sh` = ALL OK, VIEW OK, determinism OK) and `git push origin main` (never force).

Start: HEAD 87ab8d3 (main), save version 10, determinism hash 6871890345182763117 (5-year run).
Regenerating data: only `python Tools/regen_all.py` (it also rewrites Docs/zemlya_*.png: `git checkout` them, do not commit). The generator output is byte-identical to the committed data (checked).

| item | what | status | commit |
|---|---|---|---|
| 1 | Start hubs (build_world.py + Tools/start_hubs.py, scenario data `supplyPoints`, Docs/START_HUBS.md) | done (kept, 7 % budget; P6 flag for LAB open, see balance_notes) | 89ff251 |
| 2 | Captured hubs belong to the captor | done (kept; P6 flag worse, cause = stranded armies in an annexed capital region, see balance_notes) | 1cf4240 (+ c9858bd marker/tooling) |
| 7 | Map-data inventory in Docs/ROADMAP.md | done | 44f73ba |
| 3 | Grey plates on HUD buttons | done (cause [Likely]: default skin's high-DPI plate; not reproduced at 1x; styles built from empty GUIStyles) | c7f12dd |
| 4 | Border pick input | done | ee04685 |
| 5 | Start hint | done | 91dc652 |
| 6 | Division spread | done (peace probe: two divisions at 56 %, proposal not applied) | dc8b59e |
| 8 | Map borders | done | bdeaffa |
| 9 | Log dedupe | done | 5dbcbd4 |
| 10 | Army counters on the map | code written + compiles + autotest army_window passes; SCREENSHOTS NOT READ, not committed separately | WIP commit below |
| 11 | Army window | same as 10 (GameHud.ArmyUi.cs) | WIP commit below |
| 12 | Army strip | same as 10 | WIP commit below |
| 13 | General command limit | todo | |
| 14 | Tests + army_window autotest | GeneralLimitTests done (c1a7aaf); army_window.json passes at 1280/1920 EN; RU run and screenshot review not done | WIP commit below |
| 15 | ROADMAP + Bible + UI docs | NOT DONE (ROADMAP has only the section-1 inventory; Bible/UI_MAP/UI_STYLE not updated) | |

Phase gates: phase 1 = GATE GREEN (ALL OK, VIEW OK, determinism OK 1137229015304869464), autotests smoke/front_pick/army/war_peace/hubs_view passed at 1280x720 + 1920x1080 (EN) and 1280x720 (RU); phase 2 = GATE GREEN (ALL OK, VIEW OK, determinism OK 1137229015304869464), autotests smoke/front_pick/army/ui_tour/style_sample/food_tip/order_warning/start_hint/map_borders passed at 1280x720 + 1920x1080 (EN) and 1280x720 (RU; order_warning RU fails by design: the script asserts English text and switches language itself); phase 3 = not done.


## Notes for continuing
- Baseline (before item 1): gate green, 5-year determinism hash 8514887562001505491; balance 10x5 saved in the session scratchpad (balance_base10.md), peace probe too.
- Item 1 state: hash after = 8447107661029928384; 91 hubs; budget = 10 % of day-1 gross income / 0.5 upkeep (Tools/start_hub_income.json, test-checked).
- Legacy tests that assumed an empty supply map were adapted (FoundationTest supply section and AI-supply section start on a bare map; OrderSupply.NoSupply now follows the division rule: adjacent supply counts).
- Tools/headless/out/*.md are tracked: `git checkout` them after probes unless a report is meant to be committed.

## Where it stopped (usage limit)
- Phase 3 is NOT finished and NOT pushed: gate was green after items 10-12 compiled (ALL OK/VIEW OK before the army UI autotest), but the Phase 3 gate on the final tree, the RU/ui_tour/style_sample/smoke autotests, reading the army_window screenshots, item 15 docs and the final report are still to do.
- Items 10-12 + army_window autotest scripts are in one WIP commit (GameHud.ArmyUi.cs, compact bottom army panel in GameHud.ArmyBar.cs, army_window.json).
