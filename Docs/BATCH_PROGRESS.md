# Batch progress

Read this first after a context loss. One commit per numbered item. Gate after every item: `bash Tools/headless/run_tests.sh` = ALL OK, VIEW OK, determinism OK. After every PHASE: `git push origin main` (never force).

## Intro polish (frame rate, hint, logo, crumple transition, menu icons), started 2026-12-11

Start: HEAD c33ae05 (main), save version 14, determinism hash 6393239931746854090. View only (no Core change expected).
Gate per item: run_tests.sh ALL OK / VIEW OK / determinism OK; autotests intro, menu, smoke, style_sample x 1280x720, 1920x1080 x EN, RU (`bash Tools/autotest/run_matrix.sh "intro menu smoke style_sample" "1280x720 1920x1080" "en ru"`), frames read.

| item | what | status | commit |
|---|---|---|---|
| 1 | Frame rate and smoothness | done: cause measured (see below); Settings > Frame rate (Monitor / 120 / 60 / 30) | see git log (item 1) |
| 2 | The hint "Click the globe" | done: display face Caveat SemiBold (OFL, Latin + Cyrillic) 40 units, fade-in 0.8 s, breathing 100..40 % (3.2 s cosine), fade-out 0.35 s on the click; intro.json checks the opacity (40 % low, 100 % peak, fading) | see git log (item 2) |
| 3 | Logo (4 variants, Docs/ui/logo_variants.png; variant from data) | done: Tools/ui/logo/make_logo.py (inklib pen / pencil, Caveat, stamp), Resources/Ink/logo_a..d.png, StreamingAssets/Data/ui/logo.json "variant": "a"; top-left on the paper margin, ink reveal 1 s top-down with a soft edge, first menu only; assert logo_clear | see git log (item 3) |
| 4 | Crumpled paper transition (Docs/ui/crumple_frames.png) | done: NotebookGlobe.shader _Crumple (ridged 3D noise dents on the ball, decaying 2D wrinkle on the opening sheet, Voronoi facet + crease shading only while crumpled); IntroController stages Crumple 0.5 s / Uncrumple 1.2 s / Settle 0.3 s, CrossFade 0.35 s with Map animations off; autotest intro{transition_at p}; fix: anim_clock{release, animations} now applies the setting before releasing | see git log (item 4) |
| 5 | Menu icons (Docs/ui/menu_icons.png) | done: Tools/ui/icons/menu_icons.py (make_icons.py --menu), 6 icons in layers x normal / bold -> Resources/Ink/menu_*.png; GameHud.MenuIcons.cs (52 units, label tag in Caveat, hover 110 % + bold cross-fade, micro animations 0.4 s, panel slides down 0.35 s / up 0.25 s); menu.json frames of the gear click and the settings panel | see git log (item 5) |

Item 1, the cause of the choppy intro (measured with `intro_perf.json`, 1920x1080, monitor 240 Hz): the frame pacing itself was even (vSync on in the Ultra quality level, so the old `targetFrameRate = 120` did nothing on this machine; it would have capped a monitor whose driver turns vSync off), but (1) a 47 ms hitch the moment the hint first showed (glyphs of a new font size rasterised in that frame), (2) an 18-23 ms hitch at the hand-over to the map menu (the menu file, the outline mesh and the plate's first draw), (3) stepped visuals: the map layers switched on in one frame at unroll 0.8 under a still-open globe, the ocean strokes boiled at 3 fps behind the unrolling globe, and the menu outlines and plate popped in. After: 0 frames over 2 monitor frames in 5520 frames (descent, rest, click to menu), frame 4.17 ms = 240 fps, drawing cost 0.22 ms (vSync off).

 (fixes from review, the cycle: Great Coming, summary, legacy cards, reset, scars), started 2026-12-11

Start: HEAD 28ba165 (main), save version 13, determinism hash 12903239801540715744.
Autotest matrix: `bash Tools/autotest/run_matrix.sh "<scripts>" "1280x720 1920x1080" "en ru"`; contact sheets for review: `python Tools/ui/contact_sheet.py OUT.png COLS WIDTH IMG[=label] ...`. Do not edit Assets/ while a matrix runs.

| item | what | status | commit |
|---|---|---|---|
| 1 | Globe: 340 deg of longitude, ink outline, pencil graticule; Docs/ui/globe_checks.png | done (view only, hash unchanged) | 763efe3 + check sheet in the phase A commit |
| 2 | Clock: minute hand fades out at speeds 4-5 | done (assert minute_hand in clock.json) | 612898f |
| 3 | Army window: General section trait line | done (line heights measured) | 2606d02 |
| A | Phase A gate + push | done: gate green (hash 12903239801540715744), 40 autotest runs green (globe clock army_window smoke ui_tour front_pick army style_sample intro menu x 2 res x EN/RU), screenshots read | see git log |
| 4 | Great Coming (Cycles: tension 100 ends the cycle, clock stops, erase sweep 2 s; Sandbox capped; DevForceTensionCommand) | done | core 5d69ddd, view 793a224 |
| 5 | Cycle summary page | done | 793a224 |
| 6 | Legacy cards (9 cards, style detection, offers, 4th replaces, AI picks, winner penalty) | done | core 5d69ddd, view 793a224 |
| 7 | Reset (Cycles.Rebuild, page turn, save v14) | done (hash 6393239931746854090) | core 5d69ddd, view 793a224 |
| 8 | Scars + ghost borders | done (+ fix: AddChainDashed endless loop at close zoom) | core 5d69ddd, view 793a224 |
| 9 | Balance 10 seeds x 3 cycles (`run_tests.sh cycles`) | done: length 20.3 / 23.9 / 23.5 y, snowball 0 of 10 over 25 %; style weights recalibrated, Old Oaths 10 years | a1fe5a8 |
| 10 | Tests (CycleTests 39 checks) + cycle_end autotest | done: 48 runs green (cycle_end smoke ui_tour front_pick army style_sample intro menu tension clock globe army_window x 2 res x EN/RU), screenshots read; fixes: page buttons in ink, dashed ghost borders over region borders, top 3 one per line, replacement rows | 5d69ddd, 793a224, see git log (item 10 commit) |
| 11 | Docs (Bible 4.27 + section 9, UI_MAP "The end of a cycle", UI_STYLE notebook pages and scars, CLAUDE.md save 14 + cycle_end + run_tests cycles) | done | see git log (item 11 commit) |
| B | Phase B gate + push | done: gate green (ALL OK, VIEW OK, determinism OK 6393239931746854090; cycles determinism 4156519149643131010), save version 14 | see git log |

Note on items 4-8: the core is ONE step (Cycles.EndCycle writes the record, the scars and the card offers together; Cycles.Rebuild applies cards and scars), so the core of 4, 6, 7, 8 is one commit and the view of 4-8 another; each commit compiles and passes the gate.

## Week 1 batch (notebook look, clock, world tension, globe intro, map menu), started 2026-12-10

Start: HEAD e52abf4 (main), save version 12, determinism hash 8328662476371110295.
Autotest matrix helper (any session): for each script x {1280x720, 1920x1080} x {en, ru}: `GS_LANG=ru powershell -ExecutionPolicy Bypass -File Tools/autotest/run.ps1 -Script <s> -Resolution <r>`. Do not edit Assets/ while a run is going (the player rebuilds on any change).

| item | what | status | commit |
|---|---|---|---|
| 0 | Notebook style rules (Docs/UI_STYLE.md section 10) | done | 645130b |
| 1 | Notebook map (view only) | done (hash unchanged 8328662476371110295; frame 1080p 0.68 -> 0.70 ms, 720p 0.67 -> 0.66 ms) | 7727657 |
| 2 | Clock in the top bar (view only) | done (hash unchanged) | bdc3627 |
| 3 | World tension (Core + UI, save version 12 -> 13) | done (hash 5852840223380431420; median day of 100 = year 20.3) | 7296ab1 |
| A | Phase A gate + push | done (gate green on 7296ab1) | see git log (push after this file) |
| 4 | GlobeView renderer | done | 7895084 |
| 5 | Intro | done | 2193099 |
| 6 | Map menu (GameState.GameMode, hash 12903239801540715744) | done | 91040a0 |
| 7 | Notebook polish (supply palette, tags off counters, page edge, grid check) | done | 802ef1c |
| B | Phase B gate + push | done (gate green on 802ef1c) | see git log |

---

## Earlier batch (session 22, items 1-15)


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
| 10 | Army counters, selection ring and plaque on the map | done (screenshots read at 1280/1920 EN, 1280 RU; overlaps fixed) | 2063b21 + follow-up |
| 11 | Army window | done (same commits) | 2063b21 + follow-up |
| 12 | Army strip | done (same commits) | 2063b21 + follow-up |
| 13 | General limit (save version 10 -> 11) | done | c1a7aaf |
| 14 | Tests + army_window autotest | done (GeneralLimitTests 18 checks; army_window.json) | c1a7aaf, 2063b21 |
| 15 | ROADMAP + Bible 4.25 + UI_MAP + UI_STYLE | done | see git log (docs commit) |

Phase gates: phase 1 = pushed (7a8616e), phase 2 = pushed (61497de), phase 3 = see the last commit of this file.
