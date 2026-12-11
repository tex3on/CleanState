## Analysis (hand-written; `Tools/headless/balance_notes.md`, appended by the tool)

Date of the analysis: 2026-11-29. Numbers below compare the baseline (commit `Balance report tool`, before any behaviour change) with the code after the fixes, same tool, same 5 seeds x 5 years, same scenario.

### 1. "Everyone suddenly started attacking me at speed 5" — why it happens

**Who declares wars.** Only `AISystem.ThinkDiplomacy` (every 30 days per AI country, staggered by index). Every logged reason in this report is `ai:border_tension`: the target is a *neighbour* with relation <= -20, whose army power is below 2/3 of the attacker's, and a 15 % roll succeeds. Relations of every neighbour pair fall by 5 with a 30 % chance every 30 days and never recover (only a peace treaty gives +20), so by day 20-140 some pair always qualifies: the first war in all 5 seeds starts on day 20 to day 139. A human who has not built an army yet is the weakest neighbour of somebody.

**Why it looks like *everyone*.** `DeclareWarCommand` pulls **every living ally of both sides** into the war. Zemlya has two blocs: `LAB, VAL, VER, LIT` (4) and `GRE, SOI, IST` (3). When LAB declared on FOR the target had 4 enemies at once. Passive-player probe, baseline: FOR was attacked by the whole bloc on day 61 / 121 / 271 (3 of 5 seeds), `E90 = 4` and `E = 5` in seed 4 = the only case above the "more than 3 enemies in 90 days" threshold. Worse: the joining allies produced **no event at all**. `GameRoot.ConsumeEvents` logged one line and auto-paused only for the declarer and the target, so the player saw one declaration and then three more armies "from nowhere". That matches the report.

**Can game speed influence it? No.** `Simulation.Tick()` takes no time input; `GameRoot.RunClock` only decides how many `Tick()` calls happen per frame (1 day per 1 s at speed 1, 0.06 s at speed 5, at most 10 per frame). The AI keys on `State.Tick` and the shared deterministic `Rng`, so the same seed gives the same declaration on the same game day at any speed (the determinism check in `run_tests.sh` is exactly this property). What speed 5 changes is the *perceived* time: one game year takes about 22 s, so a first war on day 20-139 appears 1-8 real seconds after unpausing, and a passive player has no time to build anything. The only speed-dependent thing is the player's own commands (they land on whichever day the player acts).

Confidence: [Likely] for the bloc cascade as the cause for a player who sits next to a bloc (FOR; in the baseline all-AI games the bloc also declared on TNR); [Guessing] for other countries, because I do not know which country was played. The probe shows that every other country faces at most 1 enemy at a time in the first year.

### 2. Thresholds, stated before fixing (top of the report) and result

| Pathology | Before | After |
|---|---|---|
| P1 more than 3 enemies at once, first 90 days (passive-player probe, 95 cases) | 1 case (FOR, 4 enemies) | 0 |
| P2 income <= 0 for more than 60 days | 0 | 0 |
| P3 division with an order but same tile > 30 days: flagged country-runs / division-days | 61 / 1,013,445 | 28 / 39,866 (-96 % of division-days) |
| P4 a war-border region without supply point > 30 days while money allows (flagged country-runs) | 2 (TAR 56 d, OPA 35 d) | 0 |
| P5 country eliminated in year 1 | 0 | 0 |
| P6 (added after reading the first report, not in my original list) more than 3 divisions destroyed while their country is at peace | 18 country-runs, 674 divisions (TAR 209 in one 5-year game, SAN 42 in every seed) | 0 |

Side effects, honestly: wars declared (5 seeds x 5 years) 47 -> 32, divisions lost (all causes) 1,227 -> 595, supply points built 441 -> 297, average share of divisions out of supply 9.0 % -> 2.7 % overall (5.7 % -> 6.1 % at war, i.e. wartime supply is unchanged), tiles that changed hands 12,313 -> 12,868. Fewer wars is mostly the cap below (the 4-country bloc no longer declares), and a smaller part is the different course of the chaotic simulation. Eliminations: 0 before and after.

### 3. What was changed (all in Core, all deterministic; `determinism OK`, `ALL OK`, `VIEW OK` still hold)

1. **P6 + P3, peacetime AI spreading** (`AISystem.ThinkEconomy`): idle divisions walked to *any* empty border tile, ignoring supply, and several picked the same tile. Divisions on unsupplied border tiles starved to death (strength -0.5/day without supply), the AI recruited a replacement, which starved again: SAN lost 42 divisions in 5 years of peace in every seed. Now: only supplied border tiles, room counted including divisions already walking there, divisions beyond the soft stack limit move on.
2. **P3, `FrontSystem.Order`**: the "hold" and the "retreat to the rear" branches chose a tile without counting divisions already on their way, so dozens of divisions queued at one hex (hard stack cap, nobody moves). Both now count arrivals.
3. **P3, `MovementSystem`**: two full neighbouring hexes whose divisions wanted to swap (one side advancing, the other retreating) blocked each other forever. A head-on swap is now let through. This is a generic movement rule, so it also applies to a human player's divisions.
4. **P1, dog-pile guard** (`AISystem.ThinkDiplomacy`, new rule `aiMaxWarSide = 3` in `rules.json` via `Tools/gen_data.py`): the AI does not start a war when its side (itself + allies who would join) is bigger than 3. Consequence: the LAB bloc (4 members) never attacks any more, it only defends. See "Observations".
5. **P4** (`AISystem.ThinkEconomy`): supply points are bought before the construction queue can spend the money.
6. **Visibility** (`DeclareWarCommand`): every ally that joins a war now gets its own `WarDeclared` event (`Text = "joined:<tag>"`). The existing UI code logs it and auto-pauses when the player is involved, so the player is told who attacks. No state change.

### 4. Observations, not changed

- **Manpower and money balloon with no sink.** After 5 years: manpower median 10-19 million for LAB and TAR (start: 20,000), LAB treasury median 78,000, typically 5,000-80,000 for the big countries; the AI only keeps a 3-item building queue and recruits up to `2 + regions/2` divisions (x2 at war). Not a threshold pathology, but the economy has nothing to spend on.
- **Nobody is ever eliminated and no region changes owner in 5 years** (0 regions annexed in all 25 games). Wars are stalemates that end in a white peace after about a year; hundreds of tiles change hands per year and are handed back at peace.
- **Wars are rare:** 0-3 per year, the first one on day 20-139. Passive players are attacked at all within a year in 17 of 95 cases (median day 110).
- **Blocs only defend now.** A cap of 3 is a blunt rule. Alternatives for a design decision: only allies that border the target join, or a bigger cap for blocs. The value is `aiMaxWarSide` in `rules.json` (set it to 99 to get the old behaviour).
- **Relations only ever worsen** (-5 per roll, +20 only at peace), so over many years every neighbour pair ends up hostile. Only 5 years were simulated.
- **Wartime supply:** about 6 % of divisions at war are out of supply (unchanged by the fixes).
- **P3 leftover:** about 40,000 division-days remain (4 % of baseline); a few divisions (roughly 1-2 % of AI divisions) still wait more than 30 days, a handful for 800+ days. The last known pattern is idle divisions sitting over the soft stack limit on a full hex that other divisions want to enter. I did not find a root cause for these stragglers.
- **GRE** has a tiny treasury (year-end median 33-316 over the 5 seeds), income stays positive (no P2); worth a look when tuning the economy.
- **Speed of the simulation:** 0.2-1.1 s of wall-clock per game year for an all-AI game on this PC.
- The `tiles changed hands` counter includes controller resets after white peace and is only a relative indicator.

### 5. Not verified

- The user's own game (country, day, what exactly was seen) is unknown; the explanation above is built from the headless probe, not from their save.
- Behaviour with the player *acting* (building an army, alliances) is not simulated; the probe models a player who does nothing.
- Only 5 seeds, 5 years; all runs have the same scenario data.

---

## Front quality: pockets, isolated divisions, contiguous fronts (2026-11-29, session 8)

Report: `bash Tools/headless/run_tests.sh frontquality` -> `Tools/headless/out/frontquality_report.md`. The tool has its own flood fills (no Core cache), so the numbers below are comparable before and after; the baseline is `Tools/headless/frontquality_baseline.json` (measured on the old Core, commit "Front quality report"). Games: 5 seeds x 5 years all-AI, and 3 seeds x 8 countries x 365 days with a scripted human (declares war on the weakest neighbour before day 1, then: `idle` = nothing, `autoplan` = `FrontSystem.AutoPlan` every 2 days, `march` = every 10 days all idle divisions are sent to the enemy capital; `march` is my addition, it reproduces the reported symptom).

### Step 2: which rule let a division capture a tile with no contiguous own-controlled link  [Certain: read in the code, consistent with the pocket counts]

1. **`MovementSystem.Tick` -> `Logistics.Occupy` -> `Simulation.SetController`.** Every step into a tile whose controller is at war with the mover flips the controller at once. The only checks are `CanEnter` (passable, own/allied/enemy-at-war/uncontrolled land), the hard stack limit and big-city shielding. Nothing asks whether the tile the division comes from, or any neighbour of the tile it takes, is controlled by its country, let alone connected to a supply source. The mover's own tile may itself be a cut-off tile, so a cut-off division keeps capturing.
2. **The orders produce long chains of such steps.** `FrontSystem.Order` (attack mode) sends a division along `FindNearest(... controller == enemy && region == target, 40)`: up to 40 steps, every step through enemy land captures a tile. `AISystem.ThinkWar` (divisions without a direction) does the same for "nearest enemy city / 15 % of enemy tiles", up to 30 steps. `MoveUnitsCommand` accepts any A* path over `CanEnter`. `CombatSystem.EndBattle` walks the winner into the hex. The result is a corridor one tile wide and as long as the order, with the flanks untouched.
3. **Nothing ever gives a tile back.** A controller changes only by `Occupy`, `CaptureCity`, `TransferRegion` and `WhitePeace`. When the enemy retakes one neck tile of a corridor, the tail is cut off and stays that way: nobody has a reason to walk into it (AutoPlan targets the nearest tile of the target region, `ThinkWar` the nearest city), supply ends at the neck, the division inside starves slowly (`outOfSupplyStrengthLossPerDay` 0.5 = 200 days) and the pocket sits in the middle of enemy land for months (baseline: longest pocket 232-325 days).
4. **The same rule is symmetric,** so half of the pockets are the victim's own land: the enemy captures the tiles around an own tile (baseline all-AI: 2.0 of 3.9 pockets per game-month are made only of the holder's own land, 1.8 only of captured tiles).
5. **A cut-off division could always walk on.** `FrontSystem.Order` (retreat, hold) and the AI "recover" branch use `FindNearest`/`FindPath` through `CanEnter`, so a division in a pocket "retreated" through enemy tiles, capturing them on the way and building the next corridor.

Baseline numbers: 3.9 (all-AI) and 3.0-3.7 (human variants) pockets appear per game-month, 1.7-2.0 are present on an average day, the longest lives 232-325 days; own-tile cut-off division-days per game 1820 (AI) and 275 / 415 / 790 (idle / autoplan / march); the mean front has 2.8-3.1 disconnected pieces.

### Step 3: what was changed (deterministic, numbers in `rules.json` via `Tools/gen_data.py`, save version 2 -> 3)

* **Supply network** (`Sim/Advance.cs`, `SimCache.NetPen`; derived, rebuilt lazily when anything that can change it happens; never saved): tiles reachable from the supply sources (capital city tile, finished supply points on tiles the country controls) through tiles controlled by the country or an ally. A country without any source uses its largest connected group (so it can still fight, and small cut-off groups still collapse). Depth of a network tile = steps inside the network from the nearest tile that is not enemy-owned land.
* **a) Advance rule** (`Advance.CanCapture`, checked in `MovementSystem` for every step that would change a controller; entering without a change, i.e. the city hex and the shielded oblast of a held big city, is untouched): an enemy tile may be captured only if (1) a neighbour is in the network (adjacent AND connected), and (2) it is at most `frontMaxSalientDepth` (2) deeper than the least advanced front tile within `frontFlankRadius` (3) steps; a front tile is a network tile touching an enemy tile the country could capture. Liberating own or allied land is only subject to (1). My reading of "2 tiles beyond the nearest already-controlled tile" is depth beyond the *flank line*: with the literal reading (distance to the nearest controlled tile) the rule would be the same as "adjacent" and a column could still run on without limit. With the flank reading a lone spearhead gets 2 tiles ahead and stops; the neighbouring front tiles have to be taken first (a front tile stops counting once all enemy tiles next to it are captured). There is always a legal capture next to the globally least advanced front tile, so the front cannot deadlock.
* **c) Orders:** `MoveUnitsCommand` cuts the path before the first refused capture (as 4.13 does for closed borders) and fails only if no division may take a first step, with `advance_not_adjacent` (none of our tiles next to it), `advance_not_connected` (our tiles next to it are cut off) or `advance_too_deep` (flanks too far behind); the UI already shows `err_<key>` as a toast, the log gets a line too. `FrontSystem.Order` and `AISystem.ThinkWar` use `Advance.LegalPath` (the plain nearest path cut to its legal part, else the nearest tile that can be captured now, reached over tiles that are not captured on the way) and `Advance.SafePath` for retreats: they never issue an order the rule would refuse, and a division with nothing legal to do holds (no order, so it is not a P3 "stuck with an order" case). `MovementSystem` still refuses a step the state no longer allows (path cleared).
* **b) Enclave rule** (`Sim/Enclaves.cs`, `EnclaveSystem` after combat and siege): a group of at most `enclaveMaxTiles` (3) tiles of one controller, outside the controller's network, completely surrounded by ONE country the controller is at war with (impassable neighbours do not count), for `enclaveCollapseDays` (10) days in a row flips to the surrounding country. Divisions of the loser on it: break out instantly to the nearest tile of their own network within `enclaveRetreatSteps` (4) steps over tiles with no enemy division (the same instant move as `CombatSystem.Retreat`); otherwise `enclaveOrgLossPerDay` (5) organization and `enclaveStrengthLossPerDay` (2) strength per day and destruction after `enclaveSurrenderDays` (10) days (`UnitState.CutOffDays`). Supply points on flipped tiles are destroyed by the existing capture rule; city tiles of ordinary regions flip like any captured tile. Not touched: groups containing the city hex of a big city (sieges decide; encirclement of cities stays out of scope), groups containing a supply source (they are the network), peacetime exclaves (a war is required). State: `GameState.EnclaveTimers` (sparse), `UnitState.CutOffDays`; a collapse is announced by a `Message` event `enclave:<loser>` (log line "Cut-off pocket collapsed", visible in the `army` autotest screenshot).

### Step 4: result (same tool, same seeds; before -> after)

| | all-AI | human idle | human autoplan | human march |
|---|---|---|---|---|
| pockets appearing per game-month | 3.92 -> 1.52 (-61 %) | 3.37 -> 1.57 (-53 %) | 3.73 -> 1.91 (-49 %) | 3.02 -> 1.75 (-42 %) |
| pockets present on an average day | 1.74 -> 0.38 (-78 %) | 1.82 -> 0.38 (-79 %) | 2.02 -> 0.45 (-78 %) | 1.90 -> 0.42 (-78 %) |
| longest pocket (days) | 232 -> 126 | 325 -> 198 | 278 -> 109 | 236 -> 71 |
| isolated division-days per game, own tile cut off | 1820 -> 579 (-68 %) | 275 -> 106 (-62 %) | 415 -> 187 (-55 %) | 790 -> 389 (-51 %) |
| ... in a cut-off group bigger than 3 tiles (no rule covers it) | 636 -> 79 (-88 %) | 77 -> 48 | 194 -> 106 | 599 -> 279 |
| isolated division-days per game on enemy ground outside big-city regions | 0 -> 12 | 0 -> 0.6 | 0 -> 3 | 0 -> 4 |
| mean pieces of the own border line per front | 2.78 -> 2.17 (-22 %) | 2.86 -> 2.30 | 2.85 -> 2.34 | 3.10 -> 2.39 |
| tile controller changes per game (activity) | 2884 -> 2055 (-29 %) | 438 -> 316 | 511 -> 379 | 453 -> 382 |
| divisions destroyed per game | 115 -> 94 (-19 %) | 18.1 -> 14.3 | 19.5 -> 16.5 | 18.9 -> 16.1 |

Pockets cannot go to zero: a pocket lives `enclaveCollapseDays` before it collapses, and new ones appear (about 1.5 per game-month). The remaining long pockets are by design: a pocket with a supply point (the source keeps it "in supply") or a big-city hex. The "other" class (the rule should have taken them) is 0.01-0.02 per game-month; the cases I looked at are pockets whose composition changed (a tile joined or left) and so restarted the timer. In `march`, 5.3 orders per game are rejected with an advance key (the scripted human keeps ordering a march on the capital).

### What the numbers do not say / honest side effects

* **Sieges dominate what is left of "isolated divisions".** Divisions standing on the city hex or the shielded oblast of a held big city count as "on a tile held by someone else" (4168 -> 5061 division-days per all-AI game, +21 %); that is the big-city rule, unchanged on purpose. In the baseline this whole category was sieges (no division could stand on enemy ground outside a big-city region, because entering captured the tile). The longest isolation of one division in all-AI (1052 days; the baseline's 151 days was the same class) is such a case: a healthy LAT division on a shielded tile of LAT's own region lat_10 held by TAR, in `Hold` mode, hold tile far away. Under the old rule it could leave by capturing tiles on the way; now a path that captures a tile it may not capture is not issued, so it stays. I tried a fallback (a capture-free path to the hold tile): it made P3 (stuck with an order) four times worse (161,109 division-days) and I took it out. A real fix is a design question: should a division stranded on shielded ground be allowed to walk home?
* **P3 (division has an order but stays on its tile > 30 days), balance report, 5 seeds x 5 years:** 39,866 -> 47,354 division-days (+19 %); per seed 5,016 / 6,615 / 6,157 / 16,249 / 5,829 -> 1,548 / 8,473 / 3,932 / 9,495 / 23,906. The big cases I traced (TAR, seed 4: 7 divisions, 1100+ days) are not new: a division with organization 0 and an attack order against an enemy stack does not start a battle (`CombatSystem.Collect` drops attackers with 0 organization), keeps its path, and `SupplySystem` only recovers organization for divisions without a path, so it waits forever. The baseline had it too (TAR 1459 days, LAT 1282 days). A one-line fix exists (clear the path when `Collect` drops an attacker with 0 organization) but it changes combat, so I did not do it; ask Daniil.
* **War dynamics changed a little, not much:** fewer tile flips per game (-29 % AI, -16..-28 % human), 12-20 city falls in the 5-year headless run (11 before), nobody eliminated, 24 vs 28 pathology flags in the balance report (the same kind: stuck divisions), wars per year similar. The offensive is slower on purpose (a column waits for its flanks); in the headless AI games the front still moves.
* **Interpretations of mine (Daniil can overrule):** "supply network" = connectivity to a source through own/allied tiles, not the supply *range* (a range-based rule would stop every offensive 4-8 steps from a source); salient depth = depth beyond the flank line (above); a partly legal order is cut, not rejected (the spec says orders that violate the rule return an error: that is what happens when nothing at all is legal); breakout is an instant move (marching through enemy tiles is what the rule itself forbids); the numbers `enclaveSurrenderDays` 10, `enclaveRetreatSteps` 4, `enclaveOrgLossPerDay` 5, `enclaveStrengthLossPerDay` 2, `frontFlankRadius` 3 are my choices; big-city hexes are excluded from enclaves.
* **Not verified by me:** a real mouse-driven game (the autotests `war` and `army` pass, no errors in the player log, the new log line shows up, but a rejected-order toast was not triggered in a screenshot); games longer than 5 years; mixed human + AI wars with the human actively managing fronts.

---

## Retreat mode (2026-11-30, session 10)

Rules and numbers: Bible 4.17 (`Core/Sim/Retreat.cs`, `RetreatCommand`, `RetreatSystem`; `retreat*` keys in `rules.json`). Same tool, same 5 seeds x 5 years all-AI (and 3 seeds x 8 countries x 365 days for the human variants). "Before" = commit `6ae0037` (HEAD before this change, measured again today); "after" = this change with the defaults (retreatMaxSteps 8). `GS_NO_RETREAT=1 bash Tools/headless/run_tests.sh frontquality` runs the same code with retreat mode off, `GS_RETREAT_STEPS=<n>` overrides retreatMaxSteps.

| all-AI, per game | before | after (8 steps) | after (16 steps, experiment) |
|---|---|---|---|
| isolated division-days in big-city regions | 3505 | 3578 | 3137 |
| ... of them on the city hex itself (a siege) | 110 (retreat off, same code) | 160 | 107 |
| ... of them on a shielded tile with no direction or order | 266 (retreat off, same code) | 265 | 302 |
| longest isolation of one division (days) | 483 | 61 | 78 |
| distinct isolated divisions | 152 | 156 | 150 |
| divisions destroyed | 57.6 | 53.0 | 51.8 |
| retreats started / finished / given up | 0 | 843 / 789 / 8.8 | 1106 / 1054 / 1.2 |
| P3 stuck division-days (balance report, sum of 5 seeds) | 61,586 | 65,708 (an earlier build of the same rules: 39,799) | not measured |

Reading (honest):
* The long strandings are gone: the longest isolation drops from 483 to 61 days. Of the 840 division-days per game spent in a closed big-city region for more than `retreatSiegeDays`, 728 are now spent retreating and 93 are exempt (the division is part of the siege or its direction attacks that region).
* The headline "isolated division-days in big-city regions" did NOT move (3505 -> 3578, inside the run-to-run noise: the simulation is chaotic, a different rule changes every later war). Only about a quarter of those days are stays longer than 10 days; the rest are short stays and the normal siege traffic around a big city, which the retreat rules deliberately do not touch. So "5000+ isolated division-days" is not a measure that retreat mode can bring to zero; the stays that were pathological (long ones) are what changed.
* P3 (division with an order stays on its tile for more than 30 days) is NOT improved: 61.6k before, 39.8k and 65.7k in two builds of this change (the second differs by one small rule: a retreat only ends on a tile that is still supplied). The spread between the two builds is as large as the effect I would have claimed, so I do not claim one. The stuck divisions that remain are the organization-0 ones below.
* 8 steps leave some divisions with no way home: 40 division-days per game in all-AI games meet a retreat condition with no supplied own land within `retreatMaxSteps` (and 150-190 in the human variants, whose enemy is AI). With 16 steps the longest isolation is 78 days, `given up` falls from 8.8 to 1.2 per game and `stranded on a shielded tile` is unchanged. Doubling the range is a one-number change in `gen_data.py` (`retreatMaxSteps`) if Daniil wants it; I kept the specified default.
* Human divisions (AutoCover off, so no automatic retreat) are unaffected by the rule itself; the difference in the human columns comes from the AI enemy retreating.

### "Organization 0 with an attack order never recovers" - NOT fixed (as requested)

Mechanism: `CombatSystem.Collect` drops an attacker with `Organization <= 0` from the battle but leaves its `Path`; `SupplySystem` restores organization only for divisions with an empty `Path`, so a division that stands on supplied own land with org 0 and an attack path waits for ever. Retreat mode does not touch it on purpose: a division on own, connected, supplied land is "at home" and `retreat_not_needed`. A division with org 0 standing on enemy ground does retreat (that is part of the request), which clears its path.
What the fix would take: in `Collect`, when an attacker is dropped for `Organization <= 0`, also clear `u.Path` and `u.MoveProgress` (one line, `MilitarySystems.cs`), or let `SupplySystem` recover organization for divisions whose first step is blocked. Either changes combat and front behaviour (the division stops attacking until it has recovered) and needs a balance run. Decision left to Daniil.

---

## AI war evaluation and coalitions (2026-11-30, session 11)

Rules: Bible 4.18 (`Core/Sim/WarEvaluation.cs`, `WarCoalitions.cs`; `ai*` and `allyJoinDelayDays` keys in `rules.json` via `Tools/gen_data.py`). Same tool, same 5 seeds x 5 years, same scenario. "Before" = commit `876f796` (HEAD before this change) run with the new `BalanceReport.cs` (it only reads events and tile data, so it measures old and new code the same way); "after" = this change. The report has new sections: wars per year, outcomes, who won, a per-war list, P7 and "why the AI did not declare".

| | before | after |
|---|---|---|
| wars declared (5 seeds x 5 years) | 25 | 25 (exactly 1 per seed-year) |
| who declares | TAR, LAT, OPA (targets LAT, IST, SAA, FOR) | VAL 23, LAB 2, always against TNR |
| ended wars: attacker won / stalemate / defender won | 9 / 6 / 1 (+9 still running) | 20 / 0 / 0 (+5 still running) |
| futile wars (the attackers never held a region-worth, 20 tiles) | 5 | 0 |
| costly wars (declarer lost > 25 % of its divisions in 180 days) | 1 (LAT -> IST, 8 of 11 divisions) | 0 |
| **P7 suicidal wars (costly AND futile)** | **0** | **0** |
| first war (median over seeds) | day 80 | day 58 |
| passive player attacked within 365 days (95 cases) | 16, median day 110 | 15, median day 58 |
| P1 (more than 3 enemies at once in the first 90 days) | 0 of 95 | 0 of 95 |
| pathology flags in the all-AI runs | 22 | 7 |

Reading (honest):
* **P7 as specified was 0 before and 0 after**: the old AI's wars were not suicidal in the sense "lose 25 % and gain nothing" (the loss in LAT -> IST was bought with 118 tiles). What the old rule did produce are *futile* wars: 5 of 25 never held a region-worth, 6 ended in a stalemate, 1 was lost by the attacker (a 2/3 power ratio at best, a 15 % roll). After the change none of the 20 finished wars is futile, stalemate or lost, so the rule does what was asked, but the pathology the tool measures was not the one that was present.
* **The price is variety.** Every war in all 25 games is VAL or LAB (with their bloc) against TNR, starting on day 58 and then once per year (cooldown 365 days, wars last about 388 days). `why the AI did not declare` shows the reason: of the sampled AI-country/neighbour pairs the first failed condition is `no_ready_army` 1377, `other_border_uncovered` 903, `power` 470, `offensive_war_running` 244, cooldown 24; only 22 samples had every condition true. The AI spreads idle divisions over *all* its borders (peacetime logic, unchanged), so only the biggest armies (VAL 22+ divisions, LAB 42) have 4 ready divisions at one border AND a cover division at every other one. A country with several neighbours almost never qualifies. The five seeds are almost identical for the same reason: the evaluation uses no random numbers.
* **TNR is farmed.** It cannot declare war (treaty), is the weakest neighbour of the strongest bloc, and the wars end in a white peace that returns every tile, so the same war repeats every year. TNR's income stays <= 0 for 95 days in one seed (P2 threshold 60). The war goals are recorded with the war but nothing acts on them yet (peace is still white peace); that is the missing half of "a war with a goal".
* **Allies:** all 25 wars pulled allies in (average attacking side 3.0): VAL and LAB each have two bordering allies who join at once (cap 3 at ratio < 2.5, up to 6 above). LIT (borders nobody involved) stays pending in all 25 wars: it joins only when the attackers lose on some front, and they never do. Losing is evaluated per enemy member: the summed power of the side's members that border it against its own power. The first version compared single members and let LIT in on day 34 because weak VER alone was weaker than TNR; the aggregated form is closer to "some front".
* Divisions stuck with an order (P3) fell from about 11.7k / 22.4k / 1.3k / 16.0k / 14.3k division-days per seed to 12 / 1261 / 0 / 154 / 35, only because TAR/LAT/SAA wars (where most stuck divisions were) no longer happen. Not a fix of the stuck divisions; the cause of P3 is still unknown.
* Out of supply at war went up from about 3 % (3.1 % mean over seeds) to about 13 % (13.4 %) (VAL/LAB fight far from their capitals and the war lasts a year). Nothing in this change touches supply.

Interpretations of mine (Daniil can overrule):
* "or the ally was attacked": understood as *the partner of the joining country was attacked*. A defender's far ally joins after `allyJoinDelayDays` because the target was attacked; an attacker's far ally joins only when its side is losing on some front.
* "Allies that would actually join" in the power ratio = the allies that border an enemy (join at once). The defence counts the target's whole coalition, including far allies who would come later.
* The relation modifier is `-relation x 0.004`, capped at +-0.25, applied to the power ratio (a hated target looks up to 25 % easier). At relation 0 the ratio is untouched, so relations are never needed to declare.
* Industrial base = (construction + military production per day) x 0.5; one division is about 16 attack points, so the industry is 10-20 % of a country's power.
* "Manpower reserve for N days of upkeep": there is no manpower upkeep in the game, so it is modelled as 1 % of each division's manpower cost per day (replacements) for 60 days; money needs 60 days of the real division upkeep. Both numbers are in `rules.json`.
* "Other borders still covered by Hold divisions": at least `aiOtherBorderCover` (1) division within 4 tile steps of every other non-allied neighbour border, not counting the divisions that make up the ready army. The AI has no Hold stance in peace, so any division there counts.
* A war goal = a region of the target within 4 steps of the border worth at least 350 (development x 40 + 60 for a big city + 15 per resource tile + 0.4 per 1000 inhabitants; the median region is worth about 360); the best 3 are recorded.
* Max one offensive war is checked together with "in a defensive war": a country at any war does not declare (`at_war`), because its army is committed.

Not done (needs a decision): (1) a staging plan for the AI (collect divisions at the border of its best candidate, keep one at the others) so that more countries than VAL and LAB can qualify; (2) acting on the war goal at peace (annex or cede the goal regions held by the attacker instead of a white peace), which also stops the same war repeating every year; (3) both change the game noticeably, so I did not do them unasked.

---

## AI concentration plan (2026-11-30, session 12, part A)

Rules: Bible 4.19 (`Core/Sim/WarPlan.cs`; `aiPlan*` keys in `rules.json` via `Tools/gen_data.py`). Same tool, same 5 seeds x 5 years. "Before" = commit `3eead2c` (HEAD before this change, numbers from the session-11 section above); "after" = this change. The report has a new section "Attackers and the concentration plan".

| | before | after |
|---|---|---|
| wars declared (5 seeds x 5 years) | 25 (1.00 per year) | 41 (1.64 per year; per seed 7-9) |
| distinct attackers | 2 (VAL, LAB) | **4** (VAL, TAR, OPA, LAB) |
| declarations where the declarer had an other border with no division near it | 0 | 0 of 41 (the evaluation makes it 0; measured at the declaration) |
| wars that came from a plan (the declarer had a plan the day before) | - | 34 of 41 |
| plans started / country-days with a plan | - | 57 / 3,208 |
| war outcomes (ended): attacker won / defender won / stalemate / running | 20 / 0 / 0 / 4 | 23 / 0 / 3 / 15 (3 stalemates are OPA -> SAA) |
| futile / costly / P7 suicidal wars | 0 / 0 / 0 | 1 / 0 / 0 |
| same declarer -> target pair again within 400 days / ever | - | 2 / 25 of 41 |
| passive player attacked within 365 days (95 cases), median day | 15, day 58 | 22, day 58 |
| P1 (more than 3 enemies at once, first 90 days) | 0 of 95 | 0 of 95 |
| pathology flags in the all-AI runs | 7 | 21 (all P3 "stuck divisions", see below) |

Reading (honest):
* **The target "at least 5 distinct attackers" is NOT reached: 4.** TAR (ratio 3-4.6 against LAT, was blocked because its border with LAT lies outside its supply range and 29 divisions stood in a stack on the capital at organization 0), OPA (against SAA; needed one cover division at its FOR border that lies in a part of the country cut off from the rest by foreign land, so the cover is recruited there) and LAB (only in one of five seeds: it is busy with the war against TNR whose 388 days outlast its own 365-day cooldown) joined VAL. The other countries fail on the power ratio, not on the army layout: SAN -> SAA about 1.0 (needs 1.5), IST -> LAT 0.6, FOR -> OPA 0.7-1.4, LAT -> TAR 0.3; LIT, SOI, TUG, HOT, FES, GRE, TOM, KON, VER have only allied or no neighbours. I did not lower `aiWarPowerRatio` (a design number, not mine). Peace deals and a truce (part B) free LAB and move the power ratios, so the count is measured again after part B.
* **What made the difference was supply, not the walking.** The first version (divisions walk to the border) changed nothing for TAR: no tile near the LAT border was supplied, so no destination existed. A plan now buys a supply point at that border (and holds the building queue while the treasury cannot pay it or the 60-day upkeep reserve), and OPA's cover division is recruited where it is needed.
* **P3 grew (division with an order stays on its tile > 30 days): about 1.4k -> 94k division-days over the 5 seeds**, TAR (23-30 divisions per seed, up to 1,440 days) and OPA. Only about 560 of them are in peace (so not the plan walking); the rest are war-time stuck divisions of the TAR -> LAT and OPA -> SAA wars, i.e. the known cause (organization-0 attackers, see "Retreat mode" above). It was invisible before because those wars did not happen. Not fixed.
* **Wars are no longer all against TNR.** Targets now LAT (TAR), SAA (OPA), FOR (LAB), TNR (VAL, LAB). Every war is still a white peace after about a year and the same pair returns every year (25 of 41 wars repeat a pair, 2 within 400 days): the cooldown is 365 days and the wars last 388. Acting on the war goal at peace (part B) is the answer to that.
* **Interpretations of mine (Daniil can overrule):** plan target = the best plan candidate by effective power ratio; the reserve of money and manpower is not a plan blocker (the AI saves for it); garrison per other border = 1; quietest border = the weakest neighbour; three divisions per weekly think; a plan is dropped after 365 days with a 180-day pause.

---

## War score, peace deals, truce (2026-11-30, session 12, part B)

Rules: Bible 4.20 (`Core/Sim/WarScore.cs`, `PeaceDeal.cs`, `DiplomacySystem.cs`; `war*` and `aiPeace*`/`aiExhaustion*` keys in `rules.json` via `Tools/gen_data.py`). Same tool, same 5 seeds x 5 years. The report has a new section "Conquests: war score, peace deals, regions that changed owner". "Before" = part A (the commit "AI concentration plan"), "after" = this change.

| | part A (before) | after |
|---|---|---|
| wars declared (5 seeds x 5 years) | 41 (1.64 per year) | 33 (1.32 per year) |
| distinct attackers | 4 (VAL, TAR, OPA, LAB) | 4 (VAL, TAR, OPA, LAB) |
| how the wars ended | all white peace (about 388 days) | 23 deals, 7 white peaces, 0 capitulations, 3 still running |
| **regions that changed owner** | **0** | **23 in 25 game years = 0.92 per game year** (0.8-1.0 per seed) |
| countries that gained a region | 0 | 5 (VAL, TAR, OPA, LAB, VER: VER as an ally that held the city) |
| most regions one country gained in one year (land rush) | 0 | 1 |
| median war length | 388 days | 210 days |
| outcomes: attacker won / defender won / stalemate / running | 23 / 0 / 3 / 15 | 27 / 0 / 3 / 3 |
| same declarer -> target again within 400 days / ever (inside the game) | 2 / 25 of 41 | 0 / 13 of 33 (the truce is 1095 days, so every repeat comes 1100+ days later) |
| passive player attacked within 365 days (95 cases) | 22 | 24, median day 58 |
| P1, P7 | 0, 0 | 0, 0 |
| pathology flags in the all-AI runs | 21 | 10 (P3 stuck divisions: 94k -> 1.4k division-days over 5 seeds, wars are shorter) |

Reading (honest):
* **The region-change target (0.2 - 1 per game year) is met only after tuning, and the number depends on three of my choices.** First run with the numbers I wrote down first: 1.48 per year (TAR took 3 regions of LAT at once). `aiDealMaxRegions` 3 -> 1: 1.24. Score rate 0.05 -> 0.025 per tile per day: 2.12 (wars were longer, the capital rule fired and two defeated countries gave 40 regions at once). Capitulation after 120 days and above 60 % of the tiles instead of 60 days / 50 %: 0.92. If Daniil wants more conquest, those three numbers are the knobs.
* **Four attackers, five gainers; the "5 distinct attackers" target is still not reached.** The truce frees LAB (it now attacks FOR in every seed, TNR is left to VAL) but the other countries still fail on the power ratio (SAN -> SAA 1.0, IST -> LAT 0.6, FOR -> OPA 0.7-1.4, needed 1.5). Five countries gained land. Changing `aiWarPowerRatio` is a design decision I did not take.
* **TNR and LAT are still the victims** (they are the weak neighbours of the strong blocs); the second war on the same pair comes after the truce (about day 1340-1410), then each of them loses one more region. A longer truce would remove it inside 5 years.
* **Wars end sooner:** the attacker asks for its goal once its score pays for it (typically after 90-240 days). Stalemates (3) are OPA/LAB wars against SAA/FOR where the score never reached the price and the exhaustion rule gave a white peace after about 390 days.
* **Stuck divisions fell from 94k to 1.4k division-days** because the TAR/OPA wars no longer last a year (it is the same unfixed cause, see "Retreat mode" above).
* **Not checked:** a human playing against these rules (the AI never imposes a deal on a human; a human winner dictates, the AI loser has no vote); wars with more than two members were only tested at the unit level (`PeaceDealTests` uses a two-country war; the "recipient = holder of the city" rule and the whole-war peace for coalitions are untested in a long game).

---

## Economy sinks and caps (2026-12-02, session 13)

Rules: Bible 4.22 (`Core/Sim/Economy.cs`, `EconomySystem`, `PopulationSystem`, `DisbandUnitsCommand`; keys in `rules.json` via `Tools/gen_data.py`). Report: `bash Tools/headless/run_tests.sh balance 5 20` (the default length is now `rules.targetGameYears` = 20); the targets T1-T5 are the first thing in `balance_report.md`. "Before" = the same tool on the code before this change (`Tools/headless/out/balance_report_baseline_20y.md`, 5 seeds x 20 years), "after" = this change (5 seeds x 20 years; a 10-seed run was also made as a hold-out, seeds 5-9 were never used for tuning, and all targets pass there too).

**Assumption (the user may correct it):** "balanced for the length of a game" = one full playthrough = `targetGameYears` = 20 years.

| target | before | after (5 seeds x 20 years) |
|---|---|---|
| T1 median treasury < 12 months of gross income, years 5 / 10 / 20 | 25.7 / 75.9 / 174.2 months (every country over 12 at every checkpoint) | 7.3 / 7.6 / 7.5 months (p90 7.9-8.0; 0 of 95 cases over 12) |
| T2 manpower pool <= 2 % of population at every year-end | median 18 % (y5), 37 % (y10), 74 % (y20); worst FOR 98 % | median 1.0 %, worst 1.55 % (KON, year 1, a focus grant still melting) |
| T3 income <= 0 for more than 60 days in peace | 0 countries (see the next paragraph) | 0 countries; longest streak 17 days (OPA, 10 seeds), TNR 1 day |
| T4 eliminated by economic collapse | none | none (nobody is eliminated at all) |
| T5 countries permanently broke (treasury under one supply point on half of the year-ends) | 0 | 0 (GRE: 20 % of year-ends under 120, median treasury 8,544) |

**The premise about TNR and GRE does not reproduce on current HEAD.** The old observation "TNR income <= 0 for 95 days" came from the 5-year report of 2026-11-30 (when TNR was farmed by one war a year); with the war score, peace deals and truces in place, TNR had **no** day of income <= 0 in 20 years x 5 seeds before this change, and GRE's median treasury was 86,567, not tiny. The tool now measures both specifically and they stay clean. The first version of the new sinks did break the weak countries (next list), which is why T3 and T5 matter.

**What it took (each step measured; every number is in `rules.json`):**
1. First try (building upkeep 40 %/yr of price, +2 % per division above 6): T1 and T2 passed but T3 failed for GRE, TAR, TOM, OPA (income <= 0 for the whole game) and TNR (1110 days in one seed). Cause: the poorest start (GRE: 5.5 revenue a day, 6 divisions costing 2.7, net +2.7) cannot bootstrap: its income grows by compounding (markets), building upkeep took the whole margin, and it stayed at revenue 6-7 for 20 years (before: 41). So building upkeep had to be small early and grow with density (12 %/yr of price, +6 % per building above 4 in the region).
2. The AI built random building types and stopped when the budget did not allow the chosen one, although a market would pay for itself. It now builds a market instead (without this GRE and TOM never left zero).
3. The big armies of war time stayed in peace (OPA, seed 3: 26 divisions on 16 revenue, income <= 0 for 6656 days). The AI now disbands surplus divisions in peace when its net income is below the floor, down to its peace target `2 + regions/2`. There was no disband command at all (a human could not shrink an army either); `DisbandUnitsCommand` is new, without a UI button.
4. Division count scaling from 2 % per division above 6 to 1 % above 8: with 2 % TAR (52 divisions) paid 68 % of its revenue for the army and ended in permanent minus.

**Where the money goes (all seeds, all years, share of revenue = tile and building yields):** divisions 19.0 %, buildings 32.3 %, supply points 1.7 %, **treasury overflow 34.9 %**, left for purchases and savings 12.1 %. Read this before trusting T1: the real sinks take about 53 % of revenue, and the rest of the hoarding is handled by the leak above 6 months of revenue (1 % of the excess per day), which is why the treasury sits at 7-8 months almost everywhere. With the leak switched off (`treasuryOverflowDecay` 0, measured) the real sinks alone give a median of 12.0 / 40.2 / 93.9 months at years 5 / 10 / 20 (before: 25.7 / 75.9 / 174.2): they halve the hoard but do not stop it, T1 fails. I added the leak on purpose: for a median country with 50 net income a day the treasury only stays under 12 months for 20 years if net income is below about 3 a day, i.e. the real sinks would have to eat 95 % of revenue in each of 19 very different countries, and the weak ones go bankrupt long before that (steps 1-3 above). If Daniil prefers a hard cap, or a fatter upkeep instead of the leak, `treasuryFreeMonths` and `treasuryOverflowDecay` are the knobs.

**Manpower:** 97 % of the intake is cut at the pool cap (1 % of the population under control); the people upkeep of divisions is 1.9 % of the intake (5-7 % for VER, SAA, TNR, 0.3 % for TUG). Honest, but not "meaningful scarcity": a division costs about 1,100 people and a country has 1-110 million, so manpower is never what limits an army at this scale, money and production are. I did not rescale division manpower or `recruitableFraction` (that is a rebalance of recruitment). Existing sinks I reused instead of adding new ones: the division money upkeep, `development` cost growth (+60 % per level, so "construction cost grows with development" already exists), the food/population link.

**Side effects (same tool, 5 seeds x 20 years, before -> after):**

| | before | after |
|---|---|---|
| wars declared (per year) | 116 (1.16) | 115 (1.15) |
| regions that changed owner (per year) | 99 (0.99) | 102 (1.02) |
| peace deals / white peaces | 99 / 17 | 102 / 11 |
| divisions destroyed (all causes) | 766 | 724 |
| supply points built / alive at year 20 | 655 / 61 | 638 / 60 |
| divisions alive (all countries, mean over seeds) at years 1 / 5 / 20 | 281 / 313 / 360 | 280 / 309 / 361 |
| median country: treasury at years 1 / 5 / 20 | 666 / 37,743 / 269,290 | 192 / 10,293 / 11,937 |
| median country: gross income per day at years 1 / 5 / 20 | 30.4 / 60.1 / 54.0 | 28.8 / 67.0 / 54.0 |
| median country: net income per day at years 1 / 5 / 20 | 24.6 / 50.6 / 49.0 | 19.3 / 33.8 / 23.8 |
| median country: building value at year 5 (money) | 31,600 | 28,120 |
| countries eliminated | 0 | 0 |
| passive player attacked within 365 days / median first-war day (95 cases) | 24 / day 58 | 27 / day 140 |
| first war of every all-AI game | day 58 VAL -> TNR | day 58 VAL -> TNR |
| simulation speed, s per game year | 0.4-0.7 | 0.4-0.7 |

Reading: the war game is unchanged in count (wars, regions, supply points, army size within 1-2 %); what changed is what is left over: net income halves in the long run and the treasury stays at about 7 months. The one number that moved without a clear reason is the passive-player probe (median first-war day 58 -> 140; the `reserves` condition fails in 34 samples against 27, so it is not the money reserve; [Guessing] it is the chaotic difference of a 365-day probe: 95 cases, 3 more of them attacked). P3 flags (stuck divisions, a known unfixed cause) went 29 -> 36, P6 (peace losses) 3 -> 2, P7 1 -> 0; none of them is connected to money.

**Consistency after a peace deal** (`EconomySinkTests`): the region's upkeep moves with it (winner +x, loser -x, the world total does not change), the pool cap follows the population, no people teleport on the day, the loser's pool above its new cap melts at 5 % a day (968,953 -> 939,166 within 200 days in the test) instead of vanishing, and the next day's flows agree. An occupied (not annexed) region pays its upkeep to whoever controls it and gives that country its yields, so occupation is not free. A freshly annexed region pays full upkeep but yields 75 % of its output for 180 days (the existing unrest rule), so it costs the winner a little for half a year.

**Not done / not verified:**
- No "disband" button for the human player, and no explanation of the new costs in the HUD beyond the two tooltip texts (`ui_tip_money`, `ui_tip_manpower`). Screenshots at 1280x720 were read (autotest `economy_tips`): no overlap or cut text; the money tooltip covers the arrows of the side buttons while hovered, as every tooltip does. The 20-year targets were measured with all countries on AI, not with a human who plays differently (never builds, or recruits aggressively).
- The AI war evaluation still uses `aiWarManpowerUpkeepPerDay` (1 %/day) for its manpower reserve, which is 5x the real rate (`manpowerUpkeepPerYear` 0.75 = 0.2 %/day); it only makes the AI a bit more careful with people, so I left it. Its money reserve now uses the real division upkeep.
- T1 is measured on gross income; on net income the median treasury at year 20 is about 16 months (net is half of gross), which would not pass a net-income reading of the target.
- Only the Zemlya scenario, 5 seeds (10 for the hold-out), 20 years.

---

## P3 stuck divisions: classification and the organization-0 fix (2026-12-02, session 14)

Tool: `BalanceReport.cs` section "P3 stuck divisions by reason" (every stuck division-day lands in exactly one reason, first match wins: training, retreating, org 0 + attack order, next tile full, enemy on the next tile, advance rule refuses, not supplied, order never re-planned, pinned + auto-cover, other). There is no zone of control in the game, so "enemy or ZOC" is "enemy division on the next tile". "Below an attack threshold" has no counterpart in `CombatSystem.Collect`: it drops attackers only at organization <= 0 (the 50 % "healthy" check in `FrontSystem.Order` is applied when an order is issued, never later).

Commits: `0192e98` classifier, `f5c222e` fix (`CombatSystem.Collect` clears `Path` and `MoveProgress` of an attacker dropped for organization 0). The simulation is deterministic, so the same build gives the same table; a different rule changes every later war, so small deltas below are noise.

| 5 seeds | before the fix | after the fix |
|---|---|---|
| 5 years: stuck division-days | 1,885 (org 0: 1,849 = 98.1 %) | 0 |
| 20 years: stuck division-days | 143,835 | 44,226 (-69 %) |
| 20 years: org 0 + attack order | 19,540 (160 divisions, longest 375 d) | 0 |
| 20 years: retreating | 2,663 (21 divisions, longest 407 d) | 0 |
| 20 years: next tile full (stack limit) | 120,859 (288 divisions, longest 3,055 d) | 44,152 (73 divisions, longest 2,503 d) |
| 20 years: order never re-planned | 748 | 71 |
| 20 years: not supplied / other | 17 / 8 | 3 / 0 |
| 20 years: wars (sum of seeds) | 115 | 123 |
| 20 years: tile controller changes | 28,207 | 32,207 (+14 %) |
| 20 years: regions changing owner | 102 | 107 |
| 20 years: divisions lost | 724 | 969 (+34 %) |
| 20 years: pathology flags | 38 | 22 |

Reading (honest):
* Reason 3 was the one clear bug and it is gone: the target (-80 % of the stuck division-days that are bugs) is met for it (-100 %, 20 years and 5 years). Total stuck division-days fell by 69 % over 20 years, **not** by 80 %, because 84 % of the old total (and 99.8 % of the new one) is reason 4, which was left alone on purpose (design choice).
* Reason 4 split (after the fix, 20 years): 41,112 division-days (93 %) are "every division on the full tile is idle" (nobody there has an order, so nobody ever leaves; 49 divisions, up to 2,432 days), 2,713 "some occupants idle", 327 "every occupant has an order". So it is a permanent standoff, not a queue. By the "never resolves" definition that looks like a bug, but fixing it changes stack rules / `FrontSystem.Order`, so I did not. One-line recommendation: let `FrontSystem.Order` (and the AI hold logic) move an idle division off a tile that holds more than `StackSoft` divisions when a tile with room exists, or let a division that waits at the hard cap for more than N days re-plan its order.
* Reason 7: `MovementSystem` never blocks on supply, it only makes a step 1.5x slower, so "no supply (cannot move)" is a handful of division-days (17 / 3). Not a problem.
* Reason 8 ("order never re-planned"): `FrontSystem.DistributeAndOrder` orders only divisions with an empty `Path`, so a path that stops progressing is never replaced. Tiny now (71), recommendation only: clear the `Path` of a division that has not changed tile for 30 days.
* More divisions are lost after the fix (+34 % in 20 years, +26 % in 5 years): attackers that used to stand idle at organization 0 now retreat or hold, are re-ordered and fight again. Plausible, but the chaotic run-to-run difference is of the same order of magnitude for the 5-year numbers; the 20-year number is what I would trust. Wars per year, regions changing owner: no real change.
* Front quality (`frontquality`, all-AI): pockets per game-month 1.81 -> 1.58, longest pocket 22 -> 72 days, isolated division-days per game 606 now; the tests are green (`ALL OK`, `VIEW OK`, `determinism OK`). The save version stays 8.

---

## P3 stack-limit deadlock: shedding idle divisions, resetting stale orders (2026-12-02, session 15)

Two commits: "Shed idle divisions from overfull tiles" (`FrontSystem.ShedOverfull`, new rule `stackShedMaxSteps` = 4) and "Reset stale paths" (`MovementSystem` + `UnitState.StillDays`, new rule `stuckResetDays` = 30, save version 8 -> 9). Same tool as session 14: `bash Tools/headless/run_tests.sh balance 5 20` (5 seeds x 20 years) and `frontquality`. The simulation is deterministic, so "before" is the session 14 build re-run today (it reproduced the 44,226 of the table above exactly).

| 5 seeds x 20 years | before | after commit 1 (shed) | after commit 2 (reset) |
|---|---|---|---|
| stuck division-days, all | 44,226 | 7 (-99.98 %) | 7 |
| of which "next tile full (stack limit)" | 44,152 | 1 | 1 |
| of which "order never re-planned" | 71 | 0 | 0 |
| wars (sum of seeds), per year | 123 (1.23) | 119 (1.19) | 119 |
| divisions lost | 969 | 911 (-6 %) | 911 |
| tile controller changes | 32,207 | 29,947 (-7 %) | 29,947 |
| regions changing owner, per year | 107 (1.07) | 101 (1.01) (-6 %) | 101 |
| pockets per game-month (frontquality, all-AI) | 1.58 | 1.75 (+11 %) | 1.75 |
| longest pocket life (days) | 72 | 31 | 31 |
| isolated division-days per game (all-AI) | 606 | 669 (+10 %) | 669 |
| pathology flags (all-AI) | 22 (21 P3 + 1 P7) | 6 (5 P3 + 1 P7) | 6 |

Reading (honest):
* Target met: stack-limit stuck division-days -99.998 % (needed -80 %). The remaining 7 are one retreating division waiting 36 days and one division at a hard cap whose occupants all have orders (31 days, a real queue).
* **Nothing moved by more than 15 % except the pocket rate (+11 %, inside 15 %) and isolated division-days (+10 %).** Wars, divisions lost, tile changes and region changes moved by 3-7 %. The runs diverge as soon as the first shed happens (different divisions in different places -> different battles), so changes of this size are noise, not an effect. The one suspicious number was the pockets: 1.58 -> 1.75 per game-month, with the longest pocket life down from 72 to 31 days; I read that as more divisions standing where they were previously deadlocked, not as a rule regression, and did not chase it further.
* P7: the one "suicidal war" flag is a different war (TAR -> IST day 6830 instead of LAB -> FOR day 5281): same count, no new kind of flag.
* **The stale-path reset never fired in the all-AI games**: commit 2 gives byte-identical balance tables to commit 1 (only the `s per game year` timings differ). Reason 8 ("order never re-planned") was already 0 after commit 1 (it was 71 division-days; I did not trace why it went away, likely the same waits at full tiles). The reset is a safety net, covered by tests, not a measured gain. Its price is one `int` per division in the save (version 9).
* Not touched, as asked: advance, enclave and retreat rules.
* Pinned divisions are never shed (spec). The classifier does not split pinned from unpinned occupants; after commit 1 it finds no "all occupants idle" case left, so pinned idle divisions are not a visible source of deadlocks in these games.
* Two decisions to confirm (Bible 10): a human country without auto-cover only has divisions shed that sit on a direction (what the player never assigned stays where it stands), and the reset also cancels a manual (Pinned) order that has been blocked for 30 days.
* `Tools/gen_data.py` is changed, `defs/rules.json` was edited by hand with the same two lines because this machine has no Python; regenerate once with `python3 Tools/gen_data.py` (it should produce no diff).

---

## Peace army: organization 21 % / 3 % and the food shortage (2026-12-05, session 19)

Tool: `bash Tools/headless/run_tests.sh peace [tag=LAB] [days=120]` (`Tools/headless/PeaceArmyProbe.cs`) -> `out/peace_army_report.md` (after) and `out/peace_army_report_before.md` (before any fix). The human country (= `GameRoot.StartAs`: no AI, no auto-cover) plays 120 days from 02.01.1345 in four ways while every other country stays AI; the day-by-day timeline, organization of every division every 10 days, tile stacks against `StackSoft`, organization lost per cause, retreat starts and a food section are in the report. The simulation is deterministic, so the same seed gives the same war: **VAL attacks TNR on day 59 (02.03.1345) and LAB takes part in it** (the other members in the probe's log: VAL, VER, TNR), so "peacetime" in the user's screenshots was peace only until 02.03.

### Step 1: reproduction (before any fix)

| scenario | org min / mean at day 30 | at day 40 | at day 120 (min / mean, strength mean) | retreats started | division-days unsupplied / over the soft stack limit |
|---|---|---|---|---|---|
| a nothing touched | 100 / 100 % | 100 / 100 % | 100 / 100 %, 100 % | 0 | 0 / 0 |
| b auto-cover on (SetAutoCover + a standing front against every neighbour, what the Army button does) | 6 / 45 % | 0 / 26 % | 0 / 24 %, 78 % | 71 (all `org`, all in the war) | 448 / 45 |
| c all nine divisions ordered to ONE own border tile | 0 / 12 % | 0 / 1 % | 0 / 0 %, 50 % | 0 | 884 / 900 (83 %) |
| d a standing front against the biggest neighbour with directions, then auto-cover | same as b (same numbers) | | 0 / 24 %, 78 % | 71 | 448 / 45 |

The user's numbers (21 % and 3 % organization, strength 93 %, three "Division retreating" lines) have the shape of b/d: day 35 (05.02) is mean 26-45 % with strength 93-96 %; the three retreat lines of 07.04 (day 94-96) are exactly the three `retreat:auto:org` starts of the report in the war.

### Step 2: cause (evidence)

1. **Not the start deployment.** Day 0 stacks of LAB: 2/2, 2/2, 2/2, 1/2, 2/2 divisions against `StackSoft` (tile 9, 10, 14, 24, 37): nobody is over the limit, scenario a stays at 100 % for 120 days (it is also at 100 % during the war: divisions "at home" on supplied own land never retreat).
2. **Not the stack soft limit** (in b: 45 of 1080 division-days = 4 %; the loss attributed to it is 2-18 organization points per division against 60-100 points lost to supply) and **not movement** (nothing in `MovementSystem` costs organization; walking only makes a step 1.5x slower out of supply).
3. **Not RetreatSystem starting retreats at home**: `Retreat.Need` returns null in peace (`!IsAtAnyWar`) and for any division that is "home" (own tile, in the network, supplied). In the log every start has `home False supplied False` and `war=True`; the retreat is the *consequence* (organization already below 20 %).
4. **The cause: supply.** At day 1 LAB has supply on 127 of 820 own tiles and on 3 of its 80 border tiles (FOR 3 of 38, LIT 0 of 12, VAL 0 of 9, TNR 0 of 21; the capital range is 8 steps, the nearest border is 7-30 steps away; there are no starting supply points). `FrontSystem.Order` (hold branch, directions without `Group`, i.e. every auto-cover direction) picked the best tile of the direction line by friends, distance and terrain, **without asking for supply**. The division walks to an unsupplied border tile; `SupplySystem` takes `outOfSupplyOrgLossPerDay` 3 organization (and 0.5 strength) a day: 100 % -> 0 % in about 33 days, strength -0.5 %/day. Organization lost to supply in b: 32-84 points per division, to the stack limit: 0-18. At the war start three more divisions leave for the unsupplied line (tiles 717, 721) and reach 0 % within 20 days. Scenario c is the same with the player as the author of the order (and nine divisions on a tile with `StackSoft` 2).
5. In the hold branch of `Order` a division standing on the unsupplied line tile also counted as "already on the line" and never moved on; only a group direction (4.23) already restricted itself to supplied tiles.

### Step 3: fix (commits "Auto-cover holds only supplied line tiles" and "Supplied-hold rule for human countries only")

`FrontSystem.Order`, hold branch: a division of a **human** country stays on a supplied line tile; on an unsupplied line tile it moves to a supplied one with room (stack soft limit counting the divisions already on their way); with no supplied tile it does not move. Applies in peace and war (supply must be known: `SimCache.SupplyReady`); AI countries are unchanged (see the table below). Test (`StandingFrontTests`): no idle division on a direction ever stands on an unsupplied tile in 90 days, none below 90 % organization after spreading out. Save version unchanged (no state changed), `determinism OK` hash unchanged.

Organization over 120 days, before -> after the final rule (full timelines in the two reports):

| scenario | min org at day 30 / 60 / 120 | mean org day 120 | retreats | unsupplied division-days |
|---|---|---|---|---|
| a nothing | 100 / 100 / 100 -> same | 100 -> 100 | 0 -> 0 | 0 -> 0 |
| b auto-cover | 6 / 0 / 0 -> **100 / 100 / 100** | 24 -> **100** | 71 -> **0** | 448 -> **0** |
| c manual move to one border tile | 0 / 0 / 0 -> 0 / 0 / 0 (unchanged) | 0 -> 0 | 0 -> 0 | 884 -> 884 |
| d front + auto-cover | 6 / 0 / 0 -> **100 / 100 / 100** | 24 -> **100** | 71 -> **0** | 448 -> **0** |

**Scenario c is NOT fixed on purpose.** It is a manual order: the division goes where the player sends it. Out of supply a division bleeds 3 organization a day (HoI4 rule), stacks above `StackSoft` lose 2 per division above the limit. What the game does not do is tell the player: a proposal (not done): a toast and a line in the army panel when the destination of a move order has no supply or already holds `StackSoft` divisions ("this tile has no supply: organization falls by 3 per day"), the one-click supply point of 4.23 already exists. Also not done: with auto-cover on and no supplied tile on a border, the army stays away from it (the border is held by nobody) and the player gets no hint; the 4.23 warning ("No supply on this border") is only for stretches given to an army.

Which countries the rule applies to (a measured decision, three variants, balance 5 seeds x 20 years, all-AI; before = commit `0d92371` re-run today):

| | before (HEAD) | rule for everyone, peace and war | rule for everyone in peace only | **kept: human countries only** |
|---|---|---|---|---|
| wars / per year | 119 / 1.19 | 117 / 1.17 | 119 / 1.19 | 119 / 1.19 |
| regions that changed owner per year | 1.01 | 1.01 | 1.03 | 1.01 |
| divisions destroyed | 911 | 902 | 1008 | 911 |
| war outcomes: attacker won / stalemate | 105 / 10 | 98 / **17** | 106 / 9 | 105 / 10 |
| futile / costly / suicidal (P7) wars | 2 / 4 / 1 | **6 / 8 / 3** | 3 / 4 / 2 | 2 / 4 / 1 |
| stuck division-days (P3) | 7 | 28 | 10 | 7 |
| T1 / T3 / T4 | PASS | PASS | PASS | PASS |
| T2 | **FAIL** (VER, seed 2, year 1: 2.01 % against 2.00 %) | PASS | FAIL (same case) | **FAIL** (same case) |

Reading (honest):
* The rule for everyone makes the AI's wars worse (stalemates 10 -> 17, futile 2 -> 6, costly 4 -> 8, P7 1 -> 3): an AI division on the front line is worth more there than its organization, and the AI buys supply points on its own schedule. So the rule is for **human countries only** (`!IsAI`); the balance report of the kept variant is identical to HEAD (119 / 1.01 / 911 / 631 supply points), because the AI does not take this branch with the new condition.
* "Peace only" for everyone is not neutral either (+11 % divisions destroyed): the front object of a finished war lives a few days until the next refresh, and the first days of a new war, so the rule fires for the AI in short windows and the chaotic run diverges. That is my reading [Likely], not something I traced.
* **T2 FAILS at HEAD already** (before this session's change): one case, VER seed 2 year 1, 2.01 % of the population in the pool (limit 2.00 %), a grant still melting at 5 % a day. It flips between PASS and FAIL with every variant (the all-time rule happened to give 1.55 %), so it is a knife-edge in year 1, not an effect of the supply rule. I did not touch economy rules; flagged, not fixed.
* A war of a human with auto-cover is covered by the peace probe (scenario b and d, days 59-120 are war): 0 retreats, 0 unsupplied division-days, organization 100 %.

### Step 4: food

**What a food shortage does in the simulation** (code: `EconomySystem`, `PopulationSystem`, `Economy.RegionPopGrowth/Food`; every use of `FoodBalance`: the HUD chip and the AI choosing a `farm` when it is negative):
* Food of a region = tile yields (scaled by how many tiles the population can work) + building yields (`farm` +3, max 4 per region). It eats `foodPerMillionPeople` (4) per million inhabitants. **Regions do not share food**; the country balance is only the sum for the HUD.
* A region below zero loses `peoplePerFoodSurplus` (5) people per day per missing food point; a region above zero gains the same (growth, not loss, is multiplied by development and growth modifiers). That is the whole effect. The loss lowers the manpower pool through the population (`recruitableFraction`, pool cap 1 % of the population), nothing else.
* **No effect** on stability (the stability code has no food term), unrest, money, production, divisions, supply or recruitment speed. Verified by grep (no other reader of the number) and by the year run below.
* The numbers for LAB: balance -205.7/day, 38 of 38 regions in shortage, population 97,998,972 -> -1,008 people per day = -0.38 % per year; after a full year of doing nothing the population is 360,848 lower (97,638,124). TAR -278/day (-0.3 %/year), TUG -133/day. **The shortage is numerically harmless**: 5 people per food point is tiny against 98 million.
* **Stability 75 -> 69 % is not food.** `EconomySystem` moves stability 0.1 % per day toward `50 % + modifiers x 3 + development bonus`, minus 10 points while at war, minus 20 with a negative treasury, minus for freshly annexed regions. LAB starts at 78 % (scenario value) above its target, so it drifts down in peace (day 30: 76 %), and the war from day 59 lowers the target by 10 more (day 120: 67 %, day 240: 55 %, back in peace at day 365: 56 %). The probe shows the same fall with food ignored.

**Why LAB starts at about -200/day: unintentional.** Population comes from the author's figures (LAB 98.0M, TAR 110M, TUG 40M) and the generic tile yields (0.1-0.4 food per tile) cannot feed them: LAB eats 392 and grows 186 (47 %); TAR 440 / 162 (37 %), TUG 160 / 27 (17 %), HOT 56 / 14, GRE 44 / 11. Small countries with 2-20M people are in surplus (LIT +40, FOR +28, VAL +23, IST +54, LAT +53, KON +20). Nowhere does the Bible or the generator say that large countries should start starving; the "risk (3)" of section 9 (strange population density of TUG/HOT) is the same thing.
* **Proposal, not applied** (data, `Tools/gen_data.py` rules): `foodPerMillionPeople` 4.0 -> 2.0. Then LAB -9.7/day (from -205.7), TAR -58 (-278), TUG -53 (-133), HOT -14, GRE -11, every other country stays in surplus (and grows faster: a +40 country goes to +66, +330 people per day on 13M = 0.9 %/year). With the 5-people factor none of this matters for the economy, so the other option is to leave the numbers and only stop the HUD from painting a harmless shortage red (a design decision).
* **Tooltip** of the Food chip (`GameHud.TopBar.FoodTip`, keys `ui_tip_food`, `ui_tip_food_short`, `ui_tip_food_spare`, `ui_tip_food_ok` in `gen_data.py`, en + ru): the rule in plain words, then the current numbers per day (shortage, regions in shortage, population change per day and per year). Seen on screenshots at 1600x900 and 1280x720 (`food_tip` autotest): readable, nothing overlaps or is cut. The formula lives in `Economy.RegionPopGrowth` and is shared with `PopulationSystem` (refactor: the hash of the 5-year determinism run is unchanged); `EconomySinkTests` checks that the tooltip numbers equal what the population system does the next day.

---

## Start supply point experiment: one ready point per country (2026-12-05, session 21) - NOT KEPT

Question (Daniil): at the start LAB has supply on 3 of its 79 border tiles, so a human army cannot spread along a border. Experiment: EVERY country (AI too, same rule) starts with ONE ready supply point (`DaysLeft` 0, no money) on its own tile facing its largest land neighbour (largest = land area at the start, lower country index on a tie; tile = the own tile touching the most tiles of that neighbour, lowest tile index on a tie; no land neighbour = no point, 7 of 19 countries are islands). Code, data rule `startSupplyPoint` and test `StartSupplyTests.cs` are kept on the local branch `exp-start-supply` (commit b30d5fa, not on main). The decision rule of the task: keep only if no balance metric gets worse than the baseline by more than its threshold.

**Day-1 border supply** (own border tiles with supply / own border tiles; `StartSupplyTests`, first tick):

| country | rule off | rule on | | country | rule off | rule on |
|---|---|---|---|---|---|---|
| LAB | 3/79 | 13/79 | | TAR | 0/25 | 9/25 |
| LIT | 0/11 | 8/11 | | LAT | 10/61 | 19/61 |
| FOR | 6/49 | 11/49 | | IST | 23/36 | 30/36 |
| VAL | 6/34 | 12/34 | | SAN | 0/20 | 10/20 |
| TNR | 11/65 | 19/65 | | SAA | 15/39 | 15/39 |
| VER | 15/24 | 17/24 | | OPA | 6/32 | 11/32 |

All together 95 -> 174 of 475 border tiles. LAB (peace probe, per neighbour): FOR 3 -> 13 of 38, LIT 0/12, VAL 0/9, TNR 0/21 unchanged: the point faces only the largest neighbour, so the other three borders stay unsupplied. Own tiles with supply 127 -> 150 of 820.

**Balance report, 5 seeds x 5 years, all AI** (before = HEAD `b146bae`, after = same plus the rule; the 5-year determinism hash changed 8955366678045792144 -> 2800816661249608320, as expected):

| metric | before | after |
|---|---|---|
| wars (per year) | 34 (1.36) | 30 (1.20) |
| aggressors | LAB, OPA, TAR, VAL | LAB, TAR, VAL |
| outcomes: attacker won / stalemate / defender won / ongoing | 27 / 3 / 0 / 4 | 26 / 2 / 0 / 2 |
| futile / costly / suicidal (P7) wars | 0 / 0 / 0 | 0 / **2** / 0 |
| regions that changed owner per year | 1.00 (25) | 1.08 (27) |
| divisions destroyed | 162 | **188** (+16 %) |
| supply points built (5 seeds) | 323 | 299 |
| T1 treasury (year 5 median, months) | 7.2 PASS | 7.3 PASS |
| T2 manpower pool <= 2 % | FAIL (VER s2, year 1, 2.01 %) | PASS (max 1.40 %) |
| T3 income <= 0 in peace > 60 days (TNR longest streak) | PASS (0) | PASS (1) |
| T4 / T5 | PASS / 2 broke (TOM, GRE) | PASS / 2 broke (TOM, GRE) |
| P1 (> 3 enemies in 90 days, passive probe) | 0 of 95 | 0 of 95 |
| **P3 flags (a division with an order on one tile > 30 days)** | **0 seeds flagged** | **1 seed flagged** (seed 4: one retreating division, 3 division-days, 33 days) |
| P5 / P6 / P7 | 0 / 0 / 0 | 0 / 0 / 0 |

Peace probe (LAB, 4 scenarios, 120 days): a, b, d unchanged (organization 100 %, 0 retreats), c unchanged (the manual order goes to an unsupplied tile: 0 % in 35 days).

**Reading, honestly.** By the rule of the task the experiment is NOT kept: a pathology threshold is crossed (P3 flagged in one seed where the baseline had none), "costly" wars 0 -> 2 and divisions destroyed +16 %. Two cautions: (1) the runs diverge from day 80 (a different set of wars), so one extra flag or two costly wars cannot be attributed to a mechanism; T2 flipping FAIL -> PASS is the same chaos (notes of session 19: a knife-edge in year 1). (2) The benefit is small for the case that started this: LAB gains 10 supplied border tiles, all against FOR. Open alternatives (not done, not asked): a point for human countries only (the AI balance would stay byte-identical, as with the supplied-hold rule of session 19), or one point per neighbour for a human country; or a bigger `supplyRangeHexes` for the capital. Daniil decides.

---

## Food: foodPerMillionPeople 4.0 -> 2.0 (2026-12-05, session 21)

Change (the proposal of session 19, done at Daniil's request): `Tools/gen_data.py` `foodPerMillionPeople` 4.0 -> 2.0, regenerated with `python Tools/regen_all.py` (the only diff in generated data: that one line of `defs/rules.json`). The probe (`run_tests.sh peace`, `PeaceArmyProbe.FoodSection`) now also prints per country the people per day of day 1 and the population of the regions owned on day 1 after a real year of the same simulation (others on AI).

Food balance of EVERY country, before -> after (balance = food per day, summed over regions; regions in deficit / regions; people per day on day 1; population change over 365 days in the simulated year):

| country | before: balance | regions in deficit | people/day | pop. in a year | after: balance | regions in deficit | people/day | pop. in a year |
|---|---|---|---|---|---|---|---|---|
| LAB | -205.7 | 38 / 38 | -1008 | -0.36 % | -9.7 | 16 / 38 | -19 | 0.00 % |
| LIT | 40.4 | 4 / 18 | 240 | 0.94 % | 66.4 | 0 / 18 | 393 | 1.44 % |
| FOR | 27.8 | 7 / 21 | 165 | 0.55 % | 61.8 | 0 / 21 | 367 | 1.06 % |
| VAL | 23.5 | 7 / 19 | 142 | 0.64 % | 63.5 | 1 / 19 | 385 | 1.02 % |
| TNR | 44.7 | 1 / 17 | 241 | 1.46 % | 62.7 | 0 / 17 | 343 | 1.73 % |
| VER | 12.2 | 0 / 6 | 71 | 7.20 % | 14.2 | 0 / 6 | 83 | 6.55 % |
| TUG | -132.8 | 6 / 6 | -661 | -0.32 % | -52.8 | 6 / 6 | -262 | 0.04 % |
| HOT | -41.8 | 3 / 3 | -206 | -0.07 % | -13.8 | 2 / 3 | -65 | 0.20 % |
| FES | -24.3 | 9 / 11 | -118 | 0.30 % | 7.7 | 0 / 11 | 34 | 0.43 % |
| GRE | -33.1 | 13 / 13 | -160 | -0.13 % | -11.1 | 12 / 13 | -51 | 0.26 % |
| SOI | 1.5 | 9 / 20 | 9 | 0.75 % | 19.5 | 0 / 20 | 104 | 1.07 % |
| TAR | -278.1 | 68 / 74 | -1351 | -0.09 % | -58.2 | 61 / 74 | -211 | 0.07 % |
| LAT | 53.3 | 2 / 18 | 339 | 1.51 % | 79.3 | 0 / 18 | 514 | 1.91 % |
| IST | 54.4 | 0 / 14 | 358 | 2.87 % | 68.4 | 0 / 14 | 459 | 3.85 % |
| TOM | -1.5 | 13 / 18 | 1 | 0.93 % | 8.5 | 0 / 18 | 40 | 0.88 % |
| SAN | 7.9 | 5 / 9 | 60 | 1.32 % | 15.9 | 5 / 9 | 105 | 2.64 % |
| SAA | 15.1 | 2 / 12 | 79 | 2.58 % | 20.0 | 2 / 12 | 107 | 3.49 % |
| OPA | -10.4 | 23 / 29 | -42 | 0.38 % | 12.6 | 6 / 29 | 62 | 0.35 % |
| KON | 20.4 | 0 / 7 | 109 | 3.30 % | 24.4 | 0 / 7 | 131 | 3.72 % |

Countries with a negative balance: 8 of 19 (LAB, TUG, HOT, FES, GRE, TAR, TOM, OPA) -> 5 of 19 (LAB -9.7, TUG -52.8, HOT -13.8, GRE -11.1, TAR -58.2). Regions in deficit in LAB 38 -> 16 of 38 (the biggest, lab_01, still -11.5). Over a simulated year nobody loses population any more (LAB -0.006 %, TUG +0.04 %); before, LAB lost 0.36 %, TUG 0.32 %, TAR 0.09 %. Surpluses grow the population faster (IST 2.87 -> 3.85 %, SAN 1.32 -> 2.64 % a year).

**Does food stop mattering?** For the player: yes, in practice. LAB's chip shows -9.7 instead of -205.7, its population is flat, stability is not touched (it never was). For the five countries that stay negative the shortage still means one thing, and it is not the population: **the AI builds only `farm` while `FoodBalance < 0`** (`AISystem.ThinkEconomy`: `building = FoodBalance < 0 ? "farm" : random economy building`; the only reader of the number besides the HUD). Balance report 5 seeds x 5 years, before -> after: revenue per day LAB 132.9 -> 145.7, TUG 9.5 -> 19.8, HOT 8.6 -> 12.9, GRE 17.7 -> 23.3, TAR 124.4 -> 132.6 (the countries that stopped being forced into farms build income buildings; [Likely], not traced building by building). Other numbers, same runs (they diverge from day 80 as every change does): wars 34 -> 36, regions that changed owner per year 1.00 -> 1.20, divisions destroyed 162 -> 158, T1 PASS, T3 PASS, T4 PASS, T5 broke 2 (TOM, GRE) -> 2 (TOM, OPA), P1 0 of 95; **P3: one seed flagged (seed 3, 49 division-days "next tile full", 3 + 4 divisions, longest 67 days; before 0 flagged)**; **T2 still FAIL**: 2.02 % (VER seed 0, year 1) instead of 2.01 % (VER seed 2), see the T2 section below. The 5-year determinism hash changed 8955366678045792144 -> 6871890345182763117 (food changes population, so everything downstream).

### T2 (manpower pool at most 2 % of the population): is 2.01 % a rounding of the cap? (session 21)

**No. It is a real overshoot by a flat grant, caught 12 days after it landed.** Traced day by day (scratch probe, VER seed 2, data as of HEAD `b146bae`, food 4.0): the cap is 1.00 % of the population (10,661 people on day 365), the pool is 21,441 = **2.01 %**. On day 353 the pool jumps +20,004 (30,617 = 2.88 %): the national focus `f_army_3` (`gen_data.py` line 254, `{"type":"add_manpower","value":20000}`) completes and adds a flat 20,000 people to a country of 1.06 million (2 % of its population, twice the cap). `PopulationSystem` lets an over-cap pool melt by `manpowerOverCapDecay` (5 %) of the excess per day, so 12 days later it is cap + 20,000 x 0.95^12 = 10,661 + 10,800 = about 21,460 (observed 21,441). The 2.01 % is simply where that curve happens to be on the year-end day; there is nothing to round (the cap itself is exact: `PoolCap` = share x population, integer arithmetic). With the food change of this session the same focus lands on the same day 353 (VER seed 0: 21,350 = **2.02 %**), so T2 stays red; it is the grant, not the seed or the food.

Proposal (one number, NOT applied: it is not a rounding bug and it changes the balance of the focus): `f_army_3` `add_manpower` 20000 -> 10000. For VER (1.0 M people) the worst year-end value is then cap + 10,000 x 0.95^n <= 1.00 % + 1.00 % = 2.00 %, which does not exceed the 2.0 % target; bigger countries are far below. Alternatives: a faster melt (`manpowerOverCapDecay` 0.05 -> 0.10 makes the same case 1.53 %, but a grant landing within 7 days before a year-end still fails), or a grant that scales with the population (a new effect type; the right fix if the focus is meant to mean "+x % of the pool", not "+20,000 people").

---

## Start hubs: a lived-in world (2026-12-05, batch item 1) - KEPT (7 % budget), one flag open

Rule (`Tools/start_hubs.py`, called by `build_world.py`; format and lore list `Docs/START_HUBS.md`): the SAME rule for every country, AI included. Finished hubs (DaysLeft 0, no money): lore sites (none yet) -> capital region covered -> every border stretch up to a stable-hash share of 60-80 % (city / port / hill tiles preferred) -> city tiles that still have no supply, best first -> all inside a **budget** = 7 % of the country's day-1 gross income / 0.5 upkeep per hub (`Tools/start_hub_income.json`, checked by `StartHubTests`, at least 1 for a country with a land border). Range model = the game's. Save version unchanged (10). 5-year determinism hash: HEAD before the batch 8514887562001505491 (the Bible's 6871890345182763117 predates the T2 grant cap) -> **8890932285773144276**.

**Why a budget.** Gross income on day 1 is tiny (GRE 5.5, TOM 6.3, VER 6.3, HOT 8.1 a day; LAB 87) and a hub costs 0.5 a day. The rule without a budget (every city tile supplied) needs **217 hubs** in 19 countries, island chains need one per island, and costs GRE 27 %, TOM 32 %, OPA 22 %, VER 16 % of their day-1 income. Variant 1 (budget 10 %, 91 hubs): 10 seeds x 5 years, TOM net income 15.8 -> 9.2 a day (-42 %), GRE 17.1 -> 11.5 (-33 %), several treasuries -30 to -85 % (SOI 7510 -> 1188, LIT 8804 -> 3516). Variant 2 (7 %, **61 hubs, kept**): TOM and GRE get no hub (the capital supplies the capital region anyway), TOM 15.8 -> 12.9, GRE 17.1 -> 19.2, VAL 48.8 -> 49.4, LAB 101.0 -> 101.2, TAR 59.2 -> 53.9, SOI 40.8 -> 37.8, LAT 48.1 -> 44.0, TNR 29.6 -> 24.0 (TNR is conquered in most seeds: noise), nobody else more than 8 % off. Hub upkeep is 4.7-7.9 % of day-1 income in every country that has hubs (soft test limit 12 %).

**Coverage on day 1** (`Tools/headless/out/start_supply_report.md`, own tiles with supply after the first tick; before: LAB border 3 of 79 tiles):

| country | regions | hubs | border tiles | border supplied | cities supplied | capital region | upkeep share of income |
|---|---|---|---|---|---|---|---|
| LAB | 38 | 12 | 79 | 87 % | 84 % | 100 % | 6.9 % |
| LIT | 18 | 4 | 11 | 100 % | 61 % | 100 % | 6.4 % |
| FOR | 21 | 4 | 49 | 88 % | 38 % | 100 % | 5.8 % |
| VAL | 19 | 5 | 34 | 88 % | 79 % | 100 % | 6.0 % |
| TNR | 17 | 3 | 65 | 62 % | 53 % | 100 % | 5.3 % |
| VER | 6 | 1 | 24 | 92 % | 50 % | 100 % | 7.9 % |
| TUG | 6 | 1 | 0 | - | 17 % | 100 % | 5.7 % |
| HOT | 3 | 1 | 0 | - | 67 % | 100 % | 6.2 % |
| FES | 11 | 2 | 0 | - | 36 % | 100 % | 6.9 % |
| GRE | 13 | 0 | 0 | - | 8 % | 100 % | 0 % |
| SOI | 20 | 2 | 0 | - | 15 % | 100 % | 5.8 % |
| TAR | 74 | 10 | 25 | 88 % | 53 % | 100 % | 6.5 % |
| LAT | 18 | 6 | 61 | 90 % | 72 % | 100 % | 6.4 % |
| IST | 14 | 4 | 36 | 97 % | 57 % | 100 % | 6.2 % |
| TOM | 18 | 0 | 0 | - | 6 % | 100 % | 0 % |
| SAN | 9 | 2 | 20 | 100 % | 78 % | 100 % | 5.1 % |
| SAA | 12 | 1 | 39 | 72 % | 42 % | 100 % | 4.7 % |
| OPA | 29 | 2 | 32 | 63 % | 21 % | 100 % | 6.4 % |
| KON | 7 | 1 | 0 | - | 57 % | 100 % | 5.7 % |

The border share lands at 62-100 % (mean about 87 %): every stretch gets at least its 60-80 %, the hubs placed for cities and the capital's range add more where the border is short. Island chains keep low city coverage on purpose (that is what the budget costs).

**10 seeds x 5 years, all AI** (baseline = HEAD `87ab8d3`; variant 1 = 10 % budget; **variant 2 = 7 %, kept**):

| metric | baseline | variant 1 (91 hubs) | variant 2 (61 hubs) |
|---|---|---|---|
| wars (per year) | 71 (1.42) | 64 (1.28) | 70 (1.40) |
| outcomes attacker won / defender won / stalemate (draw) / ongoing | 62 / 0 / 5 / 4 | 61 / 0 / 1 / 2 | 61 / 0 / 1 / 8 |
| futile / costly / suicidal (P7) wars | 0 / 1 / 0 | 0 / 0 / 0 | 0 / 1 / 0 |
| aggressors | LAB, OPA, TAR, VAL | same | same |
| regions that changed owner per year | 1.14 (57) | 1.22 (61) | 1.10 (55) |
| divisions destroyed | 313 | 290 | 331 |
| stuck division-days (P3) | 50 | 0 | 1 |
| supply points built by the AI (10 seeds) | 617 | 372 | 446 |
| pathology flags (seeds) | 2 (P3 OPA 4 divisions, P3 TNR 1) | 2 (**P6 LAB 6 and 4 divisions destroyed at peace**) | 4 (P3 LAB 1; **P6 LAB 6, 4, 4**) |
| passive player attacked within 365 days / median first-war day | 53 of 190 / 58 | 56 / 61 | 54 / 61 |
| P1 (more than 3 enemies in 90 days) | 0 of 190 | 0 | 0 |
| T1 / T2 / T3 / T4 | PASS | PASS | PASS |
| T5 countries broke (TOM) | 1 | 1 | 1 |

Reading (honest). Aggregates are within the thresholds: wars per year 1.42 -> 1.40, draws 5 -> 1, no futile or suicidal wars, the same four aggressors, region changes 1.14 -> 1.10, stuck division-days 50 -> 1, passive-player first war day 58 -> 61. The AI builds 28 % fewer hubs itself (it starts with some). **One metric crosses its threshold: P6 (more than 3 divisions destroyed while at peace) fires for LAB in 3 of 10 seeds (baseline: 0).** Traced (`P6Probe`, scratch tool): LAB's divisions stand on tiles of the annexed TNR capital region (`tnr_01`, controller LAB) with `supplied = false`, organization and strength 0, and starve to death 100+ days after the peace deal; they were left there beyond the range of LAB's hubs, and (by the code, `TransferRegion`) the hubs of the old owner in an annexed region are destroyed, so nothing supplies the region. Total divisions destroyed at peace over all countries and 10 seeds: 27 (baseline) against 17 (variant 1); LAB 9 -> 15. The fix that belongs to this finding is item 2 of the batch (captured hubs belong to the captor, an annexed region keeps its hubs): measured there. I did NOT try the 50 % border variant: the flags exist in variants 1 and 2 alike and the cause is not the amount of border supply. If P6 survives item 2, the 50 % variant is the next step.

**Peace probe, LAB human, 120 days** (`run_tests.sh peace`): border supply on day 1 70 of 80 tiles (before 3 of 79). Scenario a (nothing touched) 100 % / 100 % / 100 %, unchanged. b auto-cover and d front + auto-cover: before 100 % for 120 days (the divisions never left the capital's supply), now the armies really walk to the border: minimum organization 86 % on day 10, 73 % on day 20, **60 % on day 30-60**, back to 100 % on day 80; 0 unsupplied division-days; the loss is while walking (tiles over the soft stack limit in transit, 36 division-days = 3 %), not supply. On day 120 one division is at 0 %: lost in the battles of the war that starts on day 59 (VAL attacks TNR, LAB joins; 59 organization points to battle). c (manual order of all nine to one tile) unchanged in kind: mean 32 % (before 0 %) because that tile is now next to supply.

---

## Captured hubs belong to the captor (2026-12-05, batch item 2) - KEPT, one flag worse

Rule (`Simulation.SetController`, `SupplyPointSystem.Occupied/EffectiveRange/CountOf`, `DiplomacySystem.TransferRegion`): a FINISHED hub follows the controller of its tile (`sp.Owner = controller`, one `SupplyPointCaptured` event "captured | returned | annexed : old holder"). While the holder does not own the tile (`tile.Owner != sp.Owner`, derived, **nothing saved, save version stays 10**) the hub has `max(1, (base + supply_range modifier) / 2)` range and no development bonus. It goes back with the tile (white peace, liberation, an ally's liberation gives the tile to its OWNER, not the ally: `LiberatorOr`), becomes fully the holder's when the land does (`TransferRegion` moves the hubs of the region to the new owner BEFORE the tiles, so an annexation announces "annexed"). A hub under construction is destroyed with the tile, as before. The country limit counts only hubs on own land (a captured hub does not use up what the captor may build); the per-region limit counts every hub in the region; upkeep follows the holder; only the holder can demolish. Log line ("Supply hub captured / returned / lost to the enemy / passes with the region: region"), map marker (a triangle in the holder's colour with the land owner's colour as a dot; an own hub is a square, a city a diamond), tile panel line, legend entry in the Supply map mode. Tests: `Tools/headless/CapturedHubTests.cs` (28 checks: capture, debuff, minimum 1, return on peace, liberation, annexation, under construction, region limit, country limit, simultaneous capture, captured twice in one tick, allied access, upkeep, determinism, save / load). 5-year determinism hash (items 1 + 2) **1137229015304869464**.

**10 seeds x 5 years, all AI** (item 1 = budget 7 %, 61 hubs; item 2 = item 1 plus the rule):

| metric | baseline | item 1 | item 2 |
|---|---|---|---|
| wars (per year) | 71 (1.42) | 70 (1.40) | 67 (1.34) |
| outcomes attacker won / defender won / stalemate / ongoing | 62 / 0 / 5 / 4 | 61 / 0 / 1 / 8 | 61 / 0 / 2 / 4 |
| futile / costly / suicidal wars | 0 / 1 / 0 | 0 / 1 / 0 | 1 / 1 / 0 |
| median war length (days) | 120 | 120 | 90 |
| aggressors | LAB, OPA, TAR, VAL | same | same |
| **regions that changed owner per year (conquest tempo)** | 1.14 (57) | 1.10 (55) | **1.18 (59)** |
| divisions destroyed | 313 | 331 | 307 |
| AI supply points built (10 seeds) | 617 | 446 | 383 |
| stuck division-days (P3) | 50 | 1 | 0 |
| pathology flags (seeds) | 2 (P3) | 4 (P3 1, **P6 3**) | 6 (**P6 6**: LAB 5, 4, 6, **17**, 4; VAL 5) |
| passive player attacked / median first-war day | 53 of 190 / 58 | 54 / 61 | 60 / 61 |
| T1 / T2 / T3 / T4 / T5 | PASS x4 / 1 | same | same |

Conquest tempo: +7 % against item 1 (1.10 -> 1.18), +4 % against the baseline (1.14); wars are 4 % fewer and 25 % shorter in median (90 days against 120). Income: nothing moves more than the noise (LAB 101.2 -> 101.9 net a day, VAL 49.4 -> 47.4, TAR 53.9 -> 49.7, SOI 37.8 -> 40.5, TOM 12.9 -> 15.2). Peace probe (LAB human, 120 days): identical to item 1 (nothing is captured in the first 120 days).

**P6 got worse and the cause is neither item.** `bash Tools/headless/run_tests.sh peaceloss hubs` (new probe, `PeaceLossProbe.cs`; counts every division destroyed in peace and says where it stood): in the item 2 build 57 of the divisions that starved in peace died **in the region `tnr_01`** (the capital region of TNR), idle (`dir=False`, in an army, supply false, strength 0), on tiles owned and controlled by LAB or VAL (or by VAL while LAB's divisions stood there as an ally): seed 7 has 15 LAB divisions dying together 1600-1700 days into the game. The mechanism is geometry: the capital city is a free supply source only for its own country, none of the three start hubs of TNR stands in `tnr_01` (they are in tnr_04, tnr_08, tnr_17), so when a winner annexes the capital region nothing supplies it, the AI keeps its armies there after the peace, and an idle division out of supply loses 3 organization and 0.5 strength a day until it is dead. The baseline has the same weakness (its LAB lost 1-3 divisions per seed in peace; the flag needs more than 3), more or less often depending on who happens to annex the region and how many divisions are there. Not fixed here (an AI rule, not asked); two one-line proposals: (a) the AI builds a hub on the city tile of a region it just annexed (`ThinkSupplyPoints` for regions annexed in the last 60 days); (b) in peace an idle division without supply for 5 days walks to the nearest supplied own tile (the war-only `RetreatSystem` rule for peace). Option (c) at generation time: give the capital city tile of every country a hub too (19 hubs, 9.5 coins a day in all, 8 % of TOM's or GRE's income): then a conquered capital region comes with a working hub, now that hubs change hands.

---

## Division spread over the whole line (2026-12-05, batch item 6)

Rule (`StretchSupply.SpreadPlan`, `FrontSystem.Order`): the divisions of a stretch given to an army, and of the auto-cover lines of a HUMAN country, stand spread at equal intervals over the WHOLE line, supplied or not (before: only over the supplied tiles: a 21-tile stretch with 3 supplied tiles got 9 divisions on those 3 tiles and 18 tiles uncovered). With fewer divisions than tiles the i-th of n gets tile floor((2i+1)m/(2n)) of the line (`SpreadSlots`, kept); each place then snaps to a better tile within one third of the spacing (spacing = m / n rounded down, window = spacing / 3 tiles either side; the windows never overlap, so the order and "never two on one tile while a free tile exists" hold): a supplied tile first, then an important one (`StretchSupply.Importance`: city 8, supply hub 4, port = coast tile 2, high-defence terrain >= 0.30 (hills, mountains) 1, added; rail junctions are NOT used: rails exist only between regions, not on tiles), then the lowest tile index. With more divisions than tiles every tile gets its share. Stack soft limits, enemies on a tile, other armies' divisions and orders on their way are respected as before. A division that already stands on its place stays even without supply (no walk to the rear and back). The AI keeps its own lines (unchanged, 5-year hash unchanged: 1137229015304869464). `outOfSupplyOrgLossPerDay` and every other number are unchanged, no peace floor. Replaces the supplied-only hold of session 19 (`FrontSystem.Order` hold branch for human countries) and the supplied-only places of session 18 for stretches.

Tests: `BorderPickTests` (properties of the spread on real supply: one division per tile, every place within a third of the spacing of its slot, the best tile inside each window; the reported case: nine divisions, a long line, supply crafted onto three tiles, places cover the whole line; a stretch with no supply at all: the divisions still walk to it and spread), `StandingFrontTests` (the old "never on an unsupplied tile" check is now a report), `SpreadSlots` unit checks unchanged.

**Peace probe, LAB human, 120 days, after the rule** (`bash Tools/headless/run_tests.sh peace LAB 120`; with the start hubs of item 1, 70 of 80 LAB border tiles have supply):

| scenario | min organization day 10 / 20 / 30 / 40 / 60 / 80 / 120 | per division (min, day) | lost: stack / supply / battle / other |
|---|---|---|---|
| a nothing | 100 all | 100 | 0 |
| b auto-cover, d front + auto-cover (same numbers) | 86 / 70 / **56** / **56** / **56** / 100 / 99 | div 5, 6: **56 % (day 23)**; div 3, 4, 9: 73 %; div 8: 68 % (day 93, battle in the war from day 59); div 1, 2, 7: 100 | stack 12, supply **0**, battle 0-31, other 10-16 (div 5, 6: 12 / 0 / 0 / 14) |
| c all nine ordered to one border tile (manual) | 53 / 10 / 0 / 0 / 0 / 0 / 0 | 7 of 9 at 0 % | stack 24-60, supply 0 (probe counts the unsupplied tile as stack), other 0-36; 89-109 unsupplied division-days each |

Two divisions fall under 60 % in peace (56 %, day 23). Reading: **not supply** (supply loss 0, unsupplied division-days 0 in b / d: the places prefer supplied tiles and a division next to a supplied tile counts as supplied); the nine divisions start on five tiles of the capital region (2 / 2 / 2 / 1 / 2 against a soft limit of 2) and walk to the border as a column: 10 division-days over the soft stack limit at 2 organization per division above the limit and day, plus "other" (the probe's remainder: [Likely] the same stack loss on the tile just left, applied before the step). It is back to 100 % by day 80 (they stand spread, supplied, and recover). The numbers for the proposal, NOT applied: (a) no soft-limit loss for a division that is walking (`u.Path.Count > 0`) would remove the 12 + 14 points; (b) `stackOrgLossPerDay` 2.0 -> 1.0 halves them; (c) staggering the order (the front system sends 3 divisions a day) would also do it. Scenario c is a manual order to one tile and is unchanged by this item. Unspoken effect of the spread: with 18 of 21 tiles supplied the divisions that snap to a supplied tile are always supplied (the supplied-first rule), so the "unsupplied place" case only appears on lines with long gaps.

---

## P6: armies starving after an annexation (2026-12-06, batch 2 item 1) - rule (b) KEPT, rule (a) measured and switched OFF

Two AI rules from the P6 analysis above, both deterministic, AI countries only, numbers in `rules.json` (`gen_data.py`): **(a) `aiAnnexHubDays` = 0 (off; was 60 when measured)**: `ThinkSupplyPoints` also buys a hub on the city tile of every own region annexed within that many days (read from the region's unrest timer `UnrestDays > warAnnexUnrestDays - N`, set only by `TransferRegion`, so nothing new is saved), also in peace, only while money >= 2 x cost. **(b) `aiPeaceUnsuppliedDays` = 5**: in peace an idle AI division that has been without supply for 5 days walks to the nearest supplied tile its country controls (room under the soft stack limit, divisions already walking there counted, 200 steps). New saved field `UnitState.UnsuppliedDays` (any time, reset when supplied or adjacent to supply): **save version 11 -> 12**. No start hub on every capital tile.

**What the first (b) did not solve, and what was added to it.** After (a) + plain (b) 2 seeds still flagged P6 (LAB 4, VAL 5). The remaining deaths are **not starvation on own land**: two aggressors fight the same war against a third (LAB and VAL both against TNR), the peace deal gives `tnr_01` to the OTHER one, and the division stands on land of a country it is neither allied nor at war with. `Simulation.CanEnter` is false on every side, so the division cannot take a single step (trace: `FindNearest` finds nothing in 300 steps, 177-338 unsupplied days). So (b) has a second branch, modelled on `DiplomacySystem.WhitePeace` ("armies standing on the other side's land go home"): if no supplied own tile is reachable at all (200 steps, room ignored), the division is recalled to the city tile of the capital. This is a teleport, not a walk: an addition to the proposal as written; remove the `home == null` branch in `AISystem.ThinkEconomy` to drop it (P6 then returns to 2 of 10 seeds). A human country's trapped divisions are NOT recalled (the rule is AI only).

**10 seeds x 5 years, all AI** (baseline = HEAD `d51a327`, which is the old behaviour; a = annex hub only; b = peace rule only; a+b; **kept = b**):

| metric | baseline | a | b = kept | a + b |
|---|---|---|---|---|
| wars (per year) | 67 (1.34) | 70 (1.40) | 68 (1.36) | 69 (1.38) |
| outcomes attacker won / defender won / stalemate / ongoing | 61 / 0 / 2 / 4 | 59 / 0 / 4 / 7 | 59 / 0 / 5 / 4 | 62 / 0 / 2 / 5 |
| futile / costly / suicidal wars | 1 / 1 / 0 | 0 / 1 / 0 | 0 / 2 / 0 | 0 / 1 / 0 |
| aggressors | LAB, OPA, TAR, VAL | same | same | same |
| regions that changed owner per year | 1.18 (59) | 1.14 (57) | 1.20 (60) | 1.14 (57) |
| divisions destroyed | 307 | 281 | 292 | 271 |
| stuck division-days (P3) | 0 | 2 | 0 | 0 |
| AI hubs built | 383 | 394 | 381 | 395 |
| divisions destroyed in peace (PeaceLossProbe 5 years, the 10 seeds) | 63 | - | 6 | 2 (balance table) |
| **P6 flagged seeds** | **5** (LAB 5, 4, 6, **17**, 4; VAL 5) | 2 | **0** | 0 |
| pathology flags in total | 6 | 4 | **0** | 1 (**P2: OPA income <= 0 for 108 days, seed 7**) |
| net / gross income a day, median country, year 5 | 33.1 / 62.2 | 33.6 / 63.3 | 31.4 / 66.0 | 29.7 / 60.8 |
| T1 / T2 / T3 / T4 | PASS / FAIL (VER s2, 2.01 %, as before) / PASS / PASS | same | same | same |

**Why (a) is off.** a + b crosses a threshold the baseline does not: P2 (income <= 0 for more than 60 days in a row) fires for OPA in seed 7 (108 days). The attribution runs put it on (a): with (a) alone it is there, with (b) alone it is not. What it is: from day 420 the seed-7 world diverges (OPA's war against SAA runs longer, its revenue stays at 20 instead of 28 a day), and OPA then runs a wartime deficit, because in war the AI's recruiting ignores the income floor (existing, see `ThinkEconomy`: "at war the army target doubles and the floor does not apply"). It is NOT the hub upkeep: an income guard on the annex hub (`c.MoneyRate - upkeep >= floor`, tried) changed no number. So (a) is a chaos trigger rather than the cause, but the rule of the task is "no new metric over its threshold, else revert", and (b) alone already brings P6 to 0, so (a) gains little (divisions lost in peace 6 -> 2). The code stays, switched off by data (`aiAnnexHubDays` 0): `PeaceStarveTests` covers it with the rule enabled.

**20 seeds x 5 years** (the 10 above plus 10 more; old behaviour = both rules 0, kept = b): wars 136 -> 137, regions changed 120 -> 120, draws 5 -> 5, futile / costly / suicidal 1 / 2 / 1 -> 1 / 3 / 0, divisions destroyed 670 -> 607, P6 flagged seeds **9 of 20 -> 0**, divisions lost in peace 105 -> 6, income (year 5, net / gross) 33.1 / 62.4 -> 31.0 / 61.8, pathology flags 11 -> **0**. a + b at 20 seeds: 1 flag (the same OPA seed 7), the other 19 seeds clean.

**Reading, honestly.** On 10 seeds the kept rule has stalemates 2 -> 5 and costly wars 1 -> 2 (20 seeds: 5 -> 5 and 2 -> 3): all runs diverge from about day 80 and these small counts move with every change, no pattern attributable to a mechanism. Net income of the median country is -5 % (31.0 against 33.1 on 20 seeds); per country it moves +-5 % with TAR (+20 %) and OPA (-25 %) the outliers, the usual reshuffle of who wins which war. Peace probe (LAB human, 120 days) is not touched by this item.

---

## Walking column pays no soft-stack-limit loss (2026-12-06, batch 2 item 2) - measured, NOT applied

Proposal: a division with `Path.Count > 0` pays no soft-stack-limit organization loss (`SupplySystem`, "soft stack limit" block in `MilitarySystems.cs`: `if (over > 0 && u.Owner >= 0 && u.Path.Count == 0)`). Target: the two divisions that fall to 56 % in the peace probe.

**It fixes its target.** Peace probe (LAB human, 120 days, `bash Tools/headless/run_tests.sh peace LAB 120`), scenarios b and d: minimum organization of every division in peace (days 1-58) **100 %** (before: 86 / 70 / 56 / 56 / 56 on days 10-60; divisions 5 and 6 at 56 %, 3, 4, 9 at 73 %); org lost to stack 0 and to "other" 0 (before 12 / 14 for divisions 5 and 6). From day 59 the war with VAL starts and the minimum is battle damage (53-87 %, as before: 68 % in the old run).

**It does not pass the war-metric check.** All on top of item 1 (rule `aiPeaceUnsuppliedDays` 5) unless marked, 5 game years, all AI; pathology flags (thresholds at the top of the report):

| variant | seeds | flags | what | other numbers |
|---|---|---|---|---|
| item 1 only (committed) | 10 | 0 | - | wars 1.36, regions 1.20, stuck division-days 0, destroyed 292 |
| literal rule (`Path.Count == 0`) | 10 | 2 | P3 OPA: one division stuck 32 and 31 days | wars 1.34, regions 1.16, stuck 3, destroyed 297 |
| refined: pays when blocked (`Path.Count == 0 \|\| StillDays > 0`) | 10 | 1 | P3 LAB: one division stuck 38 days | wars 1.32, regions 1.12, stuck 8, destroyed 283 |
| item 1 only | 20 | 0 | - | wars 1.37, regions 1.20, stalemates 5, destroyed 607 |
| literal rule | 20 | **4** | P3 OPA x2 (32, 31 days), **P2 OPA income <= 0 for 79 and 86 days** | wars 1.36, regions 1.16, stalemates 3, stuck 3 |
| refined | 20 | **2** | P3 LAB 38 days, **P2 OPA income <= 0 for 207 days** | wars 1.31, regions 1.12, stalemates 0, stuck 8 |
| literal rule on the OLD baseline (before item 1), 10 seeds | 10 | 11 | P6 + P3 + P2 | divisions destroyed 307 -> 426 (+39 %), stuck 0 -> 20 |

Every variant I measured crosses P3 (a division with an order on the same tile for more than 30 days) and, at 20 seeds, P2 (income <= 0 for more than 60 days) in at least one seed, where the committed state has none. Reading: the runs diverge from day 80 on and single flags move with any change (the item 1 variants went 0-3 stuck division-days from run to run), so no single flag proves the mechanism; but the pattern is in all six runs and always the same two kinds, and the one mechanism I can name is that a blocked division with an order stops paying for an overfull tile (the refined variant, which makes it pay again, still has a flag, so that is not all of it). The rule of the task is "war metrics must not change by more than the thresholds", so the change is NOT in the code. If the 56 % column loss matters more than these flags, the one-line change above fixes it (peace probe 100 %); alternatives not tried: stagger the order (the front system sends 3 divisions a day), or `stackOrgLossPerDay` 2.0 -> 1.0 (halves the 12 + 14 points).

---

## World tension calibration (2026-12-10, week 1 batch item 3) - weights KEPT

Goal: with every country on AI, the **median day of reaching 100 falls between game year 15 and 25** (week 2 adds the Great Coming at 100; this batch gives the thresholds no effect). Method: `bash Tools/headless/run_tests.sh tension 10 25` runs 10 seeds x 25 years in parallel processes and writes, per seed, the day each threshold is first reached (`Tools/headless/out/tension_report.md`) and a **cause timeline** (`tension_timeline_<k>.txt`: per day the wars declared, peaces signed, regions changing owner, capitulations, capitals captured, regions short of food on the 1st, war or peace). Tension changes nothing in the simulation, so the timeline is the same for every weight set: `python Tools/headless/tension_fit.py [--search]` replays it exactly like `TensionSystem` (it reproduced the real run: median day of 100 = 554 vs 555). The grid search picked the weights, the real run below confirmed them.

**What the AI world does in 25 years (per seed, 10 seeds):** 28-33 wars declared (allies joining not counted), the same number of peaces signed (deal or white peace), 27-30 regions changing owner, 5-11 capitals captured, **no capitulation**; food: about 95 regions short a month in year 1 (the start is out of balance), about 25 in year 2, then a steady 3; the world is without any war on 55-73 % of the days.

**First weights (guessed): war +6, region +1.5, capital +5, capitulation +8, food +0.05 per region per month, peace -3, decay -0.02 per day without war: 100 in 1.5 years** (median day 555; the year-1 food shortage alone gave about +55).

**Kept weights (`rules.json`): war +5, region +1.5, capital +3, capitulation +8, food +0.003 per region per month, peace -2.5, decay -0.006 per day without war.**

| seed | 25 | 50 | 75 | 100 |
|---|---|---|---|---|
| 0 | day 1460 (y4.0) | 3868 (y10.6) | 5810 (y15.9) | 7010 (y19.2) |
| 1 | 1378 (y3.8) | 4018 (y11.0) | 6448 (y17.7) | 8060 (y22.1) |
| 2 | 1430 (y3.9) | 3898 (y10.7) | 6268 (y17.2) | 7484 (y20.5) |
| 3 | 639 (y1.8) | 3808 (y10.4) | 6451 (y17.7) | 8540 (y23.4) |
| 4 | 1348 (y3.7) | 3050 (y8.4) | 5960 (y16.3) | 7408 (y20.3) |
| 5 | 1381 (y3.8) | 3890 (y10.7) | 6238 (y17.1) | 7514 (y20.6) |
| 6 | 882 (y2.4) | 2302 (y6.3) | 5080 (y13.9) | 7158 (y19.6) |
| 7 | 517 (y1.4) | 3838 (y10.5) | 5501 (y15.1) | 7378 (y20.2) |
| 8 | 1471 (y4.0) | 3614 (y9.9) | 5491 (y15.0) | 6751 (y18.5) |
| 9 | 1396 (y3.8) | 2881 (y7.9) | 5281 (y14.5) | 6764 (y18.5) |
| **median** | **1379 (y3.8)** | **3823 (y10.5)** | **5885 (y16.1)** | **7393 (y20.3)** |

Every seed reaches 100 (between year 18.5 and 23.4). Points summed over the 10 seeds: wars +1376, regions +345, capitals +213, food +134, peace -740, calm (decay) -351.

**Reading.** Wars and their peaces dominate: a war nets +2.5 once it ends in peace, plus what it moves (regions, capitals). The decay is small on purpose (about -1.4 per peaceful year): with -0.02 the world sat near 0 for long peaceful stretches and some seeds never reached 100. Food is a whisper after year 2 (+0.1 a year); in year 1 it gives about +3.4 (the start imbalance). Capitulations never happened in 250 AI years, so their weight is untested by the AI; the unit test checks it. If the Great Coming should come earlier or later, scale war and peace together (the replay answers in seconds: edit the weights in `tension_fit.py` or `rules.json`, no new simulation needed as long as the AI does not change).

## Cycles: length, snowball, legacy cards (2026-12-11, week 2 batch item 9) - Old Oaths limited to 10 years, style weights recalibrated

Tool: `bash Tools/headless/run_tests.sh cycles 10 3 40` (`Tools/headless/CycleProbe.cs`): 10 seeds x 3 cycles, every country on AI, Cycles mode, natural tension (the Great Coming at 100), each cycle capped at 40 years (a capped cycle is ended by hand and counted). Per cycle: length, wars declared per year (allies joining not counted), region owner changes per year, peace deals, the card every country took, scars made, and the snowball check (the largest country's share of all owned regions at the end of each cycle must not grow by more than 25 % relative per cycle). Report: `Tools/headless/out/cycle_report.md`. Diagnosis switches (probe only): `GS_BAN_CARDS=<id,...>` takes the listed cards away after every cycle end, `GS_CYCLE_TAG=<x>` keeps the files apart.

**Run 1 (first weights): every country-cycle was a Builder.** Style weights conquer 1.0 / build 0.25 / diplomat 1.5. What the AI does in a 20-year cycle (190 country-cycles): buildings median 349 (p90 797, TAR about 1500), regions conquered median 0 (p90 6, only LAB, TAR, VAL, OPA, VER ever conquer), peace deals median 2 (p90 7), **alliances always 0** (the AI never forms one). 0.25 x 349 buried everything. **Kept: conquer 2.5 per region, build 0.01 per building, diplomat 1.0 per peace deal or alliance** (a typical AI cycle: about 3.5 for building; LAB / TAR / VAL above it by conquest, FOR / LAT / TNR / VER / SAA by peace deals).

**Run 2 (new weights, Old Oaths permanent): the cycles got longer and longer**: median 20.3 -> 29.4 -> 40.0 years, 7 of 10 seeds hit the 40-year cap in cycle 3, wars per year 1.19 -> 0.78. Diagnosis, 6 seeds x 3 cycles with one card banned each (cycle 1 / 2 / 3 median length):

| banned | cycle 1 | cycle 2 | cycle 3 | wars / year, cycle 3 |
|---|---|---|---|---|
| none (run 2) | 20.3 | 29.4 | 40.0 (7 capped) | 0.78 |
| legacy_peacemaker | 20.5 | 24.2 | 32.7 | 0.93 |
| legacy_trusted_name | 20.5 | 29.7 | 35.8 | 0.98 |
| **legacy_old_oaths** | 20.5 | **24.0** | **23.4** | **1.24** |

The cause is **Old Oaths**: its alliance was permanent and the card stays with the country, so every cycle added alliances (about 2-3 a world) and a world full of alliances stops declaring wars. **Kept: the Old Oaths alliance lasts `legacyOathsYears` = 10 years of the cycle** (then it breaks, a log line tells the player). Peacemaker (-10 % on every rise while a holder lives, no stacking) is the designed plus and stays; Trusted Name stays.

**Run 3 (kept numbers): final tables.**

| cycle | length, years | wars / year | region changes / year | peace deals | capitulations | largest share of regions | battlefield / frontier scars | capped |
|---|---|---|---|---|---|---|---|---|
| 1 | 20.3 (18.5..23.4) | 1.19 (1.09..1.35) | 1.1 (1.0..1.1) | 23 (22..26) | 0 (0..0) | 23.2 (22.7..23.5) % | 17 (16..21) / 57 (54..61) | 0 |
| 2 | 23.9 (20.6..28.7) | 1.25 (1.15..1.36) | 1.1 (1.0..1.2) | 29 (24..33) | 0 (0..0) | 23.5 (22.9..24.4) % | 11 (6..16) / 40 (32..44) | 0 |
| 3 | 23.5 (19.8..26.5) | 1.24 (1.17..1.37) | 1.1 (0.9..1.3) | 27 (25..30) | 0 (0..0) | 23.2 (22.4..23.8) % | 1 (0..7) / 9 (5..14) | 0 |

Snowball check (the largest country is always TAR, which starts with 74 of 353 regions = 21 %):

| seed | cycle 1 | cycle 2 | cycle 3 | growth 1->2 | growth 2->3 | over 25 % |
|---|---|---|---|---|---|---|
| 0 | 23.2 % TAR | 23.8 % TAR | 23.2 % TAR | +2 % | -2 % | no |
| 1 | 22.9 % TAR | 23.2 % TAR | 23.2 % TAR | +1 % | +0 % | no |
| 2 | 23.5 % TAR | 23.5 % TAR | 22.7 % TAR | +0 % | -4 % | no |
| 3 | 23.5 % TAR | 24.4 % TAR | 22.7 % TAR | +4 % | -7 % | no |
| 4 | 23.2 % TAR | 24.1 % TAR | 22.4 % TAR | +4 % | -7 % | no |
| 5 | 23.2 % TAR | 23.2 % TAR | 22.9 % TAR | +0 % | -1 % | no |
| 6 | 22.7 % TAR | 23.5 % TAR | 23.8 % TAR | +4 % | +1 % | no |
| 7 | 23.5 % TAR | 22.9 % TAR | 23.2 % TAR | -2 % | +1 % | no |
| 8 | 22.9 % TAR | 23.5 % TAR | 23.5 % TAR | +2 % | +0 % | no |
| 9 | 22.7 % TAR | 23.2 % TAR | 23.8 % TAR | +2 % | +2 % | no |

**No seed breaks the 25 % rule** (largest growth +4 %), so neither the strongest card nor the winner penalty needed weakening. The winner penalty (-20 opinion with the land neighbours) hits TAR every cycle.

Cards taken (by the end of cycle 1 / 2 / 3):

| card | style | cycle 1 | cycle 2 | cycle 3 | total |
|---|---|---|---|---|---|
| legacy_veterans | conqueror | 18 | 16 | 6 | 40 |
| legacy_old_trenches | conqueror | 14 | 20 | 2 | 36 |
| legacy_revanche | conqueror | 0 | 0 | 0 | 0 |
| legacy_factories | builder | 28 | 30 | 45 | 103 |
| legacy_old_roads | builder | 37 | 26 | 35 | 98 |
| legacy_granaries | builder | 38 | 34 | 24 | 96 |
| legacy_old_oaths | diplomat | 14 | 21 | 27 | 62 |
| legacy_peacemaker | diplomat | 24 | 16 | 26 | 66 |
| legacy_trusted_name | diplomat | 17 | 27 | 25 | 69 |

Play styles found (country-cycles):

| style | cycle 1 | cycle 2 | cycle 3 | total |
|---|---|---|---|---|---|
| legacy_veterans | conqueror | 18 | 16 | 6 | 40 |
| legacy_old_trenches | conqueror | 14 | 20 | 2 | 36 |
| legacy_revanche | conqueror | 0 | 0 | 0 | 0 |
| legacy_factories | builder | 28 | 30 | 45 | 103 |
| legacy_old_roads | builder | 37 | 26 | 35 | 98 |
| legacy_granaries | builder | 38 | 34 | 24 | 96 |
| legacy_old_oaths | diplomat | 14 | 21 | 27 | 62 |
| legacy_peacemaker | diplomat | 24 | 16 | 26 | 66 |
| legacy_trusted_name | diplomat | 17 | 27 | 25 | 69 |

## Play styles found (country-cycles)

| style | cycle 1 | cycle 2 | cycle 3 |
|---|---|---|---|
| conqueror | 32 | 36 | 33 |
| builder | 103 | 90 | 93 |
| diplomat | 55 | 64 | 64 |

**Reading.** The world does not snowball: TAR holds 22-25 % in every cycle, region changes stay about 1 a year. Cycle 2 and 3 are about 3 years longer than cycle 1 (Peacemaker holders, Trusted Name opinion, Old Oaths for 10 years); acceptable, but if the Great Coming should come at about 20 years in every cycle, raise `tensionWarDeclared` slightly from cycle 2 or shorten Old Oaths further - Daniil's call. **Revanche is never taken by the AI**: it needs a country that took our regions, and the AI's own style comes first in the offer (conquerors rarely lose regions); it is a card for the player. Scars: cycle 1 leaves about 17 battlefield and 57 frontier scars, later cycles fewer (the regions on the old front lines are full, 2 scars each). "Card holders vs the rest" in the report (conqueror holders +6.5 regions per cycle, diplomat holders -4) is selection, not the card: the same countries conquer or lose every cycle.
