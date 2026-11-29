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
