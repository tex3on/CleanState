# Start supply hubs: a lived-in world

Every country starts with finished supply hubs (supply points, `DaysLeft` 0, no money paid) instead of an empty supply map. The same rule for every country, the AI included. The rule is `Tools/start_hubs.py` (called by `Tools/build_world.py`, so `python Tools/regen_all.py` is the only command you run); the result is the list `supplyPoints` in `scenarios/zemlya/scenario.json`, which `ScenarioBuilder.PlaceStartSupplyPoints` turns into `GameState.SupplyPoints`. Nothing is saved differently: save version stays 10.

## The rule (in the order it is applied for each country)

1. **Lore sites** (optional, see below). Always placed.
2. **Capital region.** The capital city is a free supply source (range 8). If some tile of the capital region is out of its reach, a hub is added until the whole region has supply (never needed so far).
3. **Frontier.** For every land border stretch (same definition as `Core/Sim/BorderStretch.cs`: connected own tiles that touch land of ONE neighbour) hubs are added until a share of the stretch has supply. The share is 60-80 %, taken from a stable hash of the stretch (country, neighbour, first tile), so stretches differ and the line is not an even strip. Rounds go over the stretches from the longest to the shortest, one hub each, so a small budget is shared. A hub is the own tile within 2 steps of the line that supplies most of the missing tiles; among the near-best ones (75 % of the best gain) a city tile wins, then a port (coast) tile, then a hill / mountain tile, then a hash of the tile (natural look). The border with the country of the first war counts like any other.
4. **Core.** The city tile of every owned region should have supply (big cities count three times). The hub that supplies the most missing city tiles is added, until all are supplied or the budget is used. A country that is a chain of islands needs one hub per island: the budget stops that.
5. **Budget** (money): the upkeep of a hub is `supplyPointUpkeepPerDay` (0.5 a day). The start hubs of a country may cost at most 7 % of its gross income on day 1 (`UPKEEP_SHARE` in `start_hubs.py`), at least one hub for a country with a land border. Lore sites and the capital region come on top of the budget. Why: at day 1 gross incomes are small (TOM 6.3, GRE 5.5, VER 6.3 a day against LAB 87), and an uncapped placement that supplies every city needs 217 hubs for 19 countries; that would cost GRE 27 %, TOM 32 %, OPA 22 % of their income; with 10 % (91 hubs) TOM and GRE still lost 35-40 % of their net income in the 5-year runs, with 7 % (61 hubs) nobody lost more than about 8 %. The gross incomes come from `Tools/start_hub_income.json`.

Range model (the same as the game, `SupplySystem` / `StretchSupply.Reach`): a hub reaches `supplyPointBaseRange + min(development of ITS region, supplyPointMaxDevelopmentBonus)` standard steps, plus the country's `supply_range` modifier (techs); a step costs 1, 2 on hard terrain (move cost >= 1.5) in a region with development below `devEasySupplyLevel`, 0 along a rail (two touching big-city regions); at most `supplyPointMaxPerRegion` hubs per region. Allies are ignored by the generator (a lower bound); the headless test measures the real picture.

## The income table (`Tools/start_hub_income.json`)

Gross money per day on day 1 per country, used only to size the budget. It is measured by `Tools/headless/StartHubTests.cs`, which writes `Tools/headless/out/start_hub_income.json` on every `run_tests.sh` and **fails when the committed table is more than 5 % (or 1 coin) off** for any country. To refresh after an economy or map change: copy `Tools/headless/out/start_hub_income.json` over `Tools/start_hub_income.json`, run `python Tools/regen_all.py`, run `bash Tools/headless/run_tests.sh`. Without the file the generator falls back to a quarter of the regions (2..14 hubs).

## Lore: `supply_sites` (optional; for the author)

To put a hub where the story says there was one (an old battlefield, a long-settled frontier fort), add a list `supply_sites` to `Assets/StreamingAssets/Data/lore/zemlya_lore.json` (or `SUPPLY_SITES = [...]` in `Tools/lore.py`; both are read, and `build_world.py` writes the list back into the JSON, so it is never lost when the file is regenerated). Skipped when absent. Nothing is invented by the generator.

```json
"supply_sites": [
  {"tag": "LAB", "region": "lab_07", "note": "The old fort of the Fall Campaign"},
  {"tag": "FOR", "tile": 1234, "note": "Border watch of the first treaty"}
]
```

* `tag`: the country (it must own the place).
* `region`: a region id (`lab_07`); the hub goes on the city tile of that region. Or `tile`: a tile index (wins when both are given). `python Tools/start_hubs.py --region lab_07` lists the tiles of a region with their terrain.
* `note`: free text, copied into `scenario.json` (not shown in the game yet).
* A site that is not an own land tile, or whose region already has `supplyPointMaxPerRegion` hubs, is skipped with a message on stderr.
* Region ids and tile indices come from the generated map: if the map is regenerated with other settings (`uniform`), re-check them. `python Tools/start_hubs.py --selftest` (also run by `build_world.py`) checks that the format is honoured.

## Checking

* `bash Tools/headless/run_tests.sh` runs `StartHubTests`: soft thresholds on the scenario (capital region 100 %, border supply >= 50 % for every country with a land neighbour, hub upkeep <= 12 % of day-1 gross income, no country at the country limit so the build button keeps working, income table fresh, deterministic, save / load) and writes `Tools/headless/out/start_supply_report.md`: per country hubs, % of border tiles with supply, % of city tiles with supply, capital region, upkeep and gross income.
* `python Tools/start_hubs.py [--uncapped]` prints the same picture from the generator (own land only, fast: no game needed).
* Measurement of the effect on the AI: `Tools/headless/balance_notes.md`, section "Start hubs".
