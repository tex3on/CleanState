using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Cycles (week 2 batch, items 4-8): the Great Coming only in Cycles mode, the cycle's stats in the summary, play-style detection, the card offer rules
// (3 cards, at least one of another style, none held), the 4th card replacing a held one, the reset (the scenario again + legacy + scars + ghost borders),
// deterministic AI picks, save / load in the middle of a cycle, while the cards wait and right after a reset, determinism across 3 cycles.
// Called from FoundationTest.
public static class CycleTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    static Simulation NewGame(Database db, ScenarioDef sc, MapData map, string mode, int player = -1)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        st.GameMode = mode;
        if (player >= 0) { st.PlayerCountry = player; st.Countries[player].IsAI = false; st.Countries[player].AutoCover = false; }
        return sim;
    }

    static int Regions(GameState s, int c) { int n = 0; foreach (var r in s.Regions) if (r.Owner == c) n++; return n; }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[cycles: Great Coming, summary, legacy, scars, reset]");
        var r = db.Rules;
        Check(GameState.CurrentVersion >= 14, "save version " + GameState.CurrentVersion + " (cycles: CycleNumber, Cycle, CycleHistory, Scars, GhostOwners, CycleOver, LegacyOffers, CountryState.Legacy)");
        Check(r.LegacyMaxCards == 3 && r.ScarMaxPerRegion == 2 && r.ScarFrontierDays >= 180, "rules: legacyMaxCards " + r.LegacyMaxCards + ", scarMaxPerRegion " + r.ScarMaxPerRegion + ", scarFrontierDays " + r.ScarFrontierDays);
        Check(Legacy.Cards.Length == 9 && Legacy.Styles.All(st => Legacy.Cards.Count(c => Legacy.StyleOf(c) == st) == 3), "9 cards, 3 per style");

        // ---- 1. the Great Coming only in Cycles mode
        var sb = NewGame(db, sc, map, GameModes.Sandbox);
        for (int i = 0; i < 5; i++) sb.Tick();
        string err = sb.ExecuteNow(new DevForceTensionCommand { CountryIndex = 0, Value = 100 });
        bool at100 = sb.State.Tension == TensionSystem.Max;
        var d0 = sb.State.Date; sb.Tick();
        Check(err == null && at100 && !sb.State.CycleOver && !sb.State.Date.Equals(d0) && sb.State.CycleHistory.Count == 0,
              "Sandbox: tension forced to 100, no Great Coming, the clock runs on");
        TensionSystem.Add(sb, "tension_cause_war", 0, 1, 10 * Fx.One);
        Check(sb.State.Tension <= TensionSystem.Max && !sb.State.CycleOver, "Sandbox: tension is capped at 100 (" + Fx.Format(sb.State.Tension, 1) + ")");

        int player = 0;
        while (player < 0 || !sb.State.Countries[player].Alive || Regions(sb.State, player) < 3) player++;
        var cy = NewGame(db, sc, map, GameModes.Cycles, player);
        for (int i = 0; i < 30; i++) cy.Tick();
        // ---- 2. summary stats: a region transfer, a building, a white peace, an alliance (the hooks the systems call)
        var s = cy.State;
        int victim = -1, region = -1;
        foreach (var l in s.Links) { int oa = s.Regions[l.A].Owner, ob = s.Regions[l.B].Owner; if (oa == player && ob >= 0 && ob != player && Regions(s, ob) > 2) { victim = ob; region = l.B; break; } if (ob == player && oa >= 0 && oa != player && Regions(s, oa) > 2) { victim = oa; region = l.A; break; } }
        int regionsBefore = Regions(s, player);
        DiplomacySystem.TransferRegion(cy, region, player);
        var stP = s.Cycle.Countries[player]; var stV = s.Cycle.Countries[victim];
        Check(stP.RegionsConquered == 1 && stV.RegionsLost == 1, "region transfer: " + s.Countries[player].Tag + " conquered 1, " + s.Countries[victim].Tag + " lost 1");
        DiplomacySystem.WhitePeace(cy, player, victim);
        Check(stP.WarsDrawn == 1 && stP.PeaceDeals == 1 && stV.WarsDrawn == 1, "white peace: a draw and a signed peace for both");
        int b0 = stP.Buildings; Cycles.OnBuilding(cy, player);
        Check(stP.Buildings == b0 + 1, "a finished building is counted");

        // ---- 3. the Great Coming in Cycles mode
        err = cy.ExecuteNow(new DevForceTensionCommand { CountryIndex = player, Value = 100 });
        Check(err == null && s.CycleOver && s.CycleHistory.Count == 1 && cy.Events.Any(e => e.Type == SimEventType.Message && e.Text == "cycle:end:1"),
              "Cycles: tension 100 ends the cycle at once (CycleOver, a record, event cycle:end:1)");
        var date = s.Date; long tick = s.Tick; cy.Tick(); cy.Tick();
        Check(s.Date.Equals(date) && s.Tick == tick, "after the Great Coming the clock stands still (" + date + ")");
        var rec = s.CycleHistory[0];
        Check(rec.Countries[player].RegionsStart == regionsBefore && rec.Countries[player].RegionsEnd == Regions(s, player) && rec.Countries[player].RegionsConquered == 1 && rec.Countries[player].WarsDrawn == 1,
              "summary: regions " + rec.Countries[player].RegionsStart + " -> " + rec.Countries[player].RegionsEnd + ", conquered " + rec.Countries[player].RegionsConquered + ", draws " + rec.Countries[player].WarsDrawn + ", days " + rec.Days);
        Check(rec.Biggest != null && rec.Biggest.Amount > 0, "summary: the biggest event = the largest tension cause (" + (rec.Biggest != null ? rec.Biggest.Key + " +" + Fx.Format(rec.Biggest.Amount, 1) : "none") + ")");
        int top = Enumerable.Range(0, s.Countries.Count).OrderByDescending(i => rec.Countries[i].RegionsEnd).ThenBy(i => i).First();
        Check(rec.Winner == top && rec.EndOwners.Count == s.Regions.Count, "the winner = the most regions at the end (" + s.Countries[top].Tag + ", " + rec.Countries[top].RegionsEnd + ")");

        // ---- 4. style detection
        Check(Legacy.DetectStyle(r, new CycleCountryStats { RegionsConquered = 6, Buildings = 4, PeaceDeals = 1 }) == Legacy.Conqueror, "style: 6 regions conquered -> conqueror");
        Check(Legacy.DetectStyle(r, new CycleCountryStats { RegionsConquered = 0, Buildings = 400, PeaceDeals = 1 }) == Legacy.Builder, "style: 400 buildings, 1 peace -> builder");
        Check(Legacy.DetectStyle(r, new CycleCountryStats { RegionsConquered = 1, Buildings = 4, PeaceDeals = 3, Alliances = 2 }) == Legacy.Diplomat, "style: 3 peace deals + 2 alliances -> diplomat");
        Check(Legacy.DetectStyle(r, new CycleCountryStats()) == Legacy.Builder, "style: a cycle with nothing -> builder");

        // ---- 5. offer rules: every country got 3 cards, at least one of another style, none it holds; the AI chose at once, the human waits
        bool offersOk = true; string bad = "";
        var mine = Legacy.OfferOf(s, player);
        foreach (var o in new[] { mine }.Where(x => x != null))
        {
            if (o.Cards.Count != 3 || o.Cards.Distinct().Count() != 3) { offersOk = false; bad += " count"; }
            if (!o.Cards.Any(c => Legacy.StyleOf(c) != o.Style)) { offersOk = false; bad += " no-other-style"; }
            if (o.Cards.Count(c => Legacy.StyleOf(c) == o.Style) > 2) { offersOk = false; bad += " own>2"; }
        }
        Check(mine != null && offersOk, "the human offer: 3 different cards, 1-2 of its style (" + (mine != null ? mine.Style : "?") + "), at least one other (" + (mine != null ? string.Join(", ", mine.Cards) : "") + ")" + bad);
        Check(s.LegacyOffers.Count == 1 && s.Countries.Where(c => c.IsAI).All(c => c.Legacy.Count == 1), "AI countries took one card each at once; only the human offer waits");
        Check(!Cycles.ReadyToReset(s), "not ready to reset while the human has not chosen");
        // many offers: the rule holds for every style and when cards are already held
        int offerChecks = 0, offerBad = 0;
        foreach (var st in Legacy.Styles)
            for (int held = 0; held <= 3; held++)
            {
                var c = s.Countries[player]; var saved = c.Legacy; c.Legacy = new List<LegacyCard>();
                foreach (var id in Legacy.Cards.Where(x => Legacy.StyleOf(x) == st).Take(Math.Min(held, 2))) c.Legacy.Add(new LegacyCard { Id = id });
                if (held == 3) c.Legacy.Add(new LegacyCard { Id = Legacy.Cards.First(x => Legacy.StyleOf(x) != st) });
                var o = Legacy.MakeOffer(cy, player, st, 1, 1);
                offerChecks++;
                if (o.Cards.Count != 3 || !o.Cards.Any(x => Legacy.StyleOf(x) != st) || o.Cards.Any(x => Legacy.Has(c, x))) offerBad++;
                c.Legacy = saved;
            }
        Check(offerBad == 0, "offer rules in " + offerChecks + " cases (each style, 0-3 cards held): 3 cards, one of another style, none held");

        // ---- 6. the 4th card replaces one the player chooses
        var me = s.Countries[player];
        me.Legacy = new List<LegacyCard> { new LegacyCard { Id = mine.Cards.Contains(Legacy.Veterans) ? Legacy.Granaries : Legacy.Veterans }, new LegacyCard { Id = mine.Cards.Contains(Legacy.OldRoads) ? Legacy.Peacemaker : Legacy.OldRoads }, new LegacyCard { Id = mine.Cards.Contains(Legacy.TrustedName) ? Legacy.Revanche : Legacy.TrustedName, Target = victim } };
        string pick = mine.Cards[0], drop = me.Legacy[1].Id;
        err = cy.ExecuteNow(new ChooseLegacyCommand { CountryIndex = player, Card = pick });
        Check(err == "legacy_full", "a 4th card without a card to give up is refused (" + err + ")");
        err = cy.ExecuteNow(new ChooseLegacyCommand { CountryIndex = player, Card = pick, Replace = "legacy_nonsense" });
        Check(err == "card_not_held", "giving up a card it does not hold is refused (" + err + ")");
        err = cy.ExecuteNow(new ChooseLegacyCommand { CountryIndex = player, Card = "legacy_peacemaker_x" });
        Check(err == "card_not_offered", "a card that was not offered is refused (" + err + ")");

        // save while the cards wait: the offer survives the round trip
        var waiting = SaveSystem.FromJson(SaveSystem.ToJson(s));
        Check(waiting.CycleOver && waiting.LegacyOffers.Count == 1 && waiting.LegacyOffers[0].Cards.SequenceEqual(mine.Cards) && waiting.CycleHistory.Count == 1, "save / load while the card waits: CycleOver, the offer and the history survive");

        err = cy.ExecuteNow(new ChooseLegacyCommand { CountryIndex = player, Card = pick, Replace = drop });
        Check(err == null && me.Legacy.Count == 3 && Legacy.Has(me, pick) && !Legacy.Has(me, drop) && rec.Countries[player].Card == pick && rec.Countries[player].Replaced == drop,
              "the 4th card " + pick + " replaces " + drop + " (3 held, booked in the record)");
        Check(Cycles.ReadyToReset(s), "every offer answered: ready to reset");

        // ---- 7. the reset: the scenario again, plus the legacy, the scars and the ghost borders
        s.Scars.Add(new ScarState { Tile = s.Regions[s.Countries[player].CapitalRegion].CityTile, Type = Scars.Battlefield, Cycle = 1, Weight = 99 });
        int scarsBefore = s.Scars.Count;
        var fresh = ScenarioBuilder.Build(db, sc, map); var freshSim = ScenarioBuilder.StartGame(db, fresh, sc);
        var next = Cycles.Rebuild(db, sc, map, s); var n = next.State;
        bool ownersBack = true; for (int i = 0; i < n.Regions.Count; i++) if (n.Regions[i].Owner != fresh.Regions[i].Owner) ownersBack = false;
        Check(n.CycleNumber == 2 && n.Date.Equals(fresh.Date) && n.Tick == 0 && !n.CycleOver && n.Tension == 0 && ownersBack && n.Wars.Count == fresh.Wars.Count,
              "reset: cycle 2 starts on " + n.Date + ", tension 0, every region back with its 1345 owner");
        Check(n.PlayerCountry == player && !n.Countries[player].IsAI && n.GameMode == GameModes.Cycles, "reset: the same country, no country pick, still Cycles mode");
        Check(n.CycleHistory.Count == 1 && n.Scars.Count == scarsBefore && n.GhostOwners.SequenceEqual(rec.EndOwners), "reset: history (1), scars (" + n.Scars.Count + ") and ghost borders (owners at the end of cycle 1) kept");
        Check(n.Countries[player].Legacy.Select(x => x.Id).SequenceEqual(me.Legacy.Select(x => x.Id)) && n.Countries.Where(c => c.IsAI).All(c => c.Legacy.Count == 1), "reset: every country keeps its legacy cards");
        // card effects at the start
        int ai = Enumerable.Range(0, n.Countries.Count).First(i => n.Countries[i].IsAI && n.Countries[i].Alive);
        bool effects = true; string effLog = "";
        foreach (var c in n.Countries)
        {
            if (!c.Alive) continue;
            var f = fresh.Countries[c.Index];
            int units = n.Units.Count(u => u.Owner == c.Index), units0 = fresh.Units.Count(u => u.Owner == c.Index);
            foreach (var l in c.Legacy)
            {
                bool ok = true;
                switch (l.Id)
                {
                    case Legacy.Factories: ok = c.Mod(Modifiers.ProductionFactor) == f.Mod(Modifiers.ProductionFactor) + Fx.FromDouble(r.LegacyFactoriesProduction) && units == Math.Max(0, units0 - r.LegacyFactoriesDivisions); break;
                    case Legacy.OldRoads: ok = c.Mod(Modifiers.MoneyFactor) == f.Mod(Modifiers.MoneyFactor) + Fx.FromDouble(r.LegacyRoadsIncome) && n.SupplyPoints.Count(p => p.Owner == c.Index) > fresh.SupplyPoints.Count(p => p.Owner == c.Index); break;
                    case Legacy.Granaries: ok = c.Mod(Modifiers.FoodFactor) == Fx.FromDouble(r.LegacyGranariesFood) && c.Mod(Modifiers.ManpowerGain) == Fx.FromDouble(r.LegacyGranariesManpower); break;
                    case Legacy.Veterans: ok = n.Units.Where(u => u.Owner == c.Index).All(u => u.Experience >= Fx.FromDouble(r.LegacyVeteransExperience)); break;
                    case Legacy.OldTrenches: ok = c.Mod(Modifiers.ConstructionSpeed) == f.Mod(Modifiers.ConstructionSpeed) + Fx.FromDouble(r.LegacyTrenchesConstruction); break;
                    case Legacy.Revanche: ok = c.Mod(Modifiers.StabilityTarget) == Fx.FromDouble(r.LegacyRevancheStability) && l.Target >= 0; break;
                    case Legacy.OldOaths: ok = l.Target >= 0 && next.Allied(c.Index, l.Target); break;
                    case Legacy.TrustedName: ok = c.Mod(Modifiers.UnitUpkeepFactor) == Fx.FromDouble(r.LegacyTrustedUpkeep); break;
                }
                if (!ok) { effects = false; effLog += " " + c.Tag + ":" + l.Id; }
            }
        }
        Check(effects, "reset: every held card's start effect is in place" + effLog);
        var oath = n.Countries.FirstOrDefault(c => Legacy.Find(c, Legacy.OldOaths) != null && next.Allied(c.Index, Legacy.Find(c, Legacy.OldOaths).Target));
        if (oath != null)
        {
            int partner = Legacy.Find(oath, Legacy.OldOaths).Target;
            var trial = SaveSystem.FromJson(SaveSystem.ToJson(n)); var trialSim = new Simulation(db, trial);
            trial.Tick = r.LegacyOathsYears * 365L; trialSim.Tick();   // the day the cycle reaches N years
            Check(!trialSim.Allied(oath.Index, partner) && trialSim.Events.Any(e => e.Text == "oaths_end"), "Old Oaths: the alliance " + oath.Tag + " + " + n.Countries[partner].Tag + " ends after " + r.LegacyOathsYears + " years");
        }
        else Check(true, "Old Oaths: no holder with a partner in this run (skipped)");
        Check(Scars.DefenceBonus(next, player, s.Scars[0].Tile) >= Fx.FromDouble(r.ScarBattleDefence), "reset: a battlefield scar gives +" + Fx.Format(Scars.DefenceBonus(next, player, s.Scars[0].Tile) * 100, 0) + " % defence on its tile");
        int w = rec.Winner; var adj = WarEvaluation.OwnerAdjacency(next); int nc = n.Countries.Count;
        int wn = Enumerable.Range(0, nc).First(o => o != w && adj[w * nc + o]);
        Check(next.Relation(w, wn) < freshSim.Relation(w, wn), "the world remembers the winner: " + n.Countries[w].Tag + " starts with " + n.Countries[wn].Tag + " at " + next.Relation(w, wn) + " (fresh " + freshSim.Relation(w, wn) + ")");

        // ---- 8. save / load right after the reset and in the middle of a cycle
        var json = SaveSystem.ToJson(n);
        for (int i = 0; i < 40; i++) next.Tick();
        ulong cont = SaveSystem.Checksum(n);
        var loaded = new Simulation(db, SaveSystem.FromJson(json));
        for (int i = 0; i < 40; i++) loaded.Tick();
        Check(SaveSystem.Checksum(loaded.State) == cont, "save right after the reset, load, 40 days: the same state as playing on");
        var mid = SaveSystem.ToJson(n);
        for (int i = 0; i < 40; i++) next.Tick();
        var loaded2 = new Simulation(db, SaveSystem.FromJson(mid));
        for (int i = 0; i < 40; i++) loaded2.Tick();
        Check(SaveSystem.Checksum(loaded2.State) == SaveSystem.Checksum(n) && loaded2.State.CycleNumber == 2, "save in the middle of cycle 2, load, 40 days: the same state");

        // ---- 9. AI picks deterministic, 3 cycles deterministic
        ulong h1 = ThreeCycles(db, sc, map), h2 = ThreeCycles(db, sc, map);
        Check(h1 == h2, "3 cycles (all AI, Great Coming forced at day 120 of each), twice: same checksum " + h1);
        Console.WriteLine("cycles determinism " + (h1 == h2 ? "OK" : "FAIL") + " " + h1);
        return fails;
    }

    static ulong ThreeCycles(Database db, ScenarioDef sc, MapData map)
    {
        var sim = NewGame(db, sc, map, GameModes.Cycles);
        ulong h = 1469598103934665603UL;
        for (int c = 0; c < 3; c++)
        {
            for (int d = 0; d < 120; d++) sim.Tick();
            sim.ExecuteNow(new DevForceTensionCommand { CountryIndex = 0, Value = 100 });
            foreach (var x in sim.State.Countries) foreach (var l in x.Legacy) foreach (char ch in l.Id) { h ^= ch; h *= 1099511628211UL; }
            h ^= SaveSystem.Checksum(sim.State); h *= 1099511628211UL;
            sim = Cycles.Rebuild(db, sc, map, sim.State);
        }
        for (int d = 0; d < 30; d++) sim.Tick();
        h ^= SaveSystem.Checksum(sim.State);
        return h;
    }
}
