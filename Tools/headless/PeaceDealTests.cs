using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// War score, peace deals, capitulation, truces, annexation unrest (WarScore.cs, PeaceDeal.cs, DiplomacySystem.cs). Called from FoundationTest.
// mcs-compatible: no FirstOrDefault(predicate, default), no lambda parameter that shadows an outer local.
public static class PeaceDealTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    sealed class World
    {
        public Simulation Sim; public GameState St; public int A, B, Third;
        public WarState War; public int R, R2, R3, Cap;      // regions of B: R = occupied, R2 = occupied in part, R3 = not occupied (all three: not B's capital), Cap = B's capital region
    }

    /// <summary>An all-human game without units or alliances; A declares war on its neighbour B (which owns at least five regions of at least six tiles).</summary>
    static World Build(Database db, ScenarioDef sc, MapData map)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        foreach (var c in st.Countries) c.IsAI = false;
        foreach (var u in st.Units.ToArray()) sim.DestroyUnit(u);
        st.Alliances.Clear();
        sim.Tick();
        int n = st.Countries.Count; var adj = WarEvaluation.OwnerAdjacency(sim);
        for (int a = 0; a < n; a++)
        {
            var ca = st.Countries[a];
            if (!ca.Alive || ca.Minor || ca.CannotDeclareWar) continue;
            for (int b = 0; b < n; b++)
            {
                if (b == a || !adj[a * n + b] || !st.Countries[b].Alive) continue;
                var big = new List<int>();
                for (int ri = 0; ri < st.Regions.Count; ri++)
                    if (st.Regions[ri].Owner == b && ri != st.Countries[b].CapitalRegion && st.Regions[ri].Tiles.Count >= 6) big.Add(ri);
                if (big.Count < 3) continue;
                int third = -1;
                for (int k = 0; k < n && third < 0; k++) if (k != a && k != b && st.Countries[k].Alive) third = k;
                ca.PoliticalPower = 500 * Fx.One; ca.Money = 100000 * Fx.One;
                string err = sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b });
                if (err != null) continue;
                return new World { Sim = sim, St = st, A = a, B = b, Third = third, War = st.Wars[st.Wars.Count - 1], R = big[0], R2 = big[1], R3 = big[2], Cap = st.Countries[b].CapitalRegion };
            }
        }
        return null;
    }

    static void Occupy(World w, int region, int by, int count)
    {
        var r = w.St.Regions[region]; int done = 0;
        foreach (int t in r.Tiles) { if (done++ >= count) break; w.Sim.SetController(t, by); }
    }

    static int CountRegions(GameState st, int owner) { int k = 0; foreach (var r in st.Regions) if (r.Owner == owner) k++; return k; }

    /// <summary>Owner of every tile equals the owner of its region; a living country owns at least one region; a region of a dead country does not exist.</summary>
    static string Consistency(GameState st)
    {
        for (int t = 0; t < st.Tiles.Length; t++)
        {
            int ri = st.Tiles[t].Region; if (ri < 0) continue;
            if (st.Tiles[t].Owner != st.Regions[ri].Owner) return "tile " + t + " owner " + st.Tiles[t].Owner + " vs region " + st.Regions[ri].Id + " owner " + st.Regions[ri].Owner;
        }
        foreach (var c in st.Countries) if (c.Alive && CountRegions(st, c.Index) == 0) return c.Tag + " is alive without a region";
        foreach (var r in st.Regions) if (r.Owner >= 0 && !st.Countries[r.Owner].Alive) return r.Id + " belongs to the dead " + st.Countries[r.Owner].Tag;
        return null;
    }

    static string Deal(World w, int issuer, params int[] regions)
    {
        return w.Sim.ExecuteNow(new PeaceDealCommand { CountryIndex = issuer, War = w.War.Id, Regions = new List<int>(regions) });
    }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[war score and peace deals]");
        var rl = db.Rules;
        Check(GameState.CurrentVersion >= 8, "save version is at least 8 (war score, truces, unrest)");
        Check(rl.WarScoreOccupyDays > 0 && rl.WarScoreTileRate > 0 && rl.WarCostBase > 0 && rl.WarCapitulationDays > 0 && rl.WarTruceDays > 0 && rl.AiDealMaxRegions >= 1,
            "rules loaded: occupy " + rl.WarScoreOccupyDays + " d, rate " + rl.WarScoreTileRate + ", truce " + rl.WarTruceDays + " d, capitulation " + rl.WarCapitulationDays + " d / " + rl.WarCapitulationShare);

        // ---------------------------------------------------------------- war score
        var W = Build(db, sc, map);
        Check(W != null, "found a war layout (neighbour with 3+ regions of 6+ tiles)");
        if (W == null) return fails;
        var sim = W.Sim; var st = W.St; int a = W.A, b = W.B;
        Console.WriteLine("  (" + st.Countries[a].Tag + " attacks " + st.Countries[b].Tag + "; regions " + st.Regions[W.R].Id + ", " + st.Regions[W.R2].Id + ", " + st.Regions[W.R3].Id + ")");
        Check(W.War.AttackerScore == 0 && W.War.DefenderScore == 0, "a new war starts at 0 : 0");
        Occupy(W, W.R, a, 1000);
        long expected = 0; foreach (int t in st.Regions[W.R].Tiles) expected += WarScore.TileValue(sim, t);
        for (int i = 0; i < rl.WarScoreOccupyDays; i++) sim.Tick();
        Check(W.War.AttackerScore == 0, "no points while the tiles were held for less than " + rl.WarScoreOccupyDays + " days (" + Fx.Format(W.War.AttackerScore, 2) + ")");
        sim.Tick();
        Check(W.War.AttackerScore == expected && expected > 0, "from day " + rl.WarScoreOccupyDays + " the whole region pays " + Fx.Format(expected, 2) + " a day (" + Fx.Format(W.War.AttackerScore, 2) + ")");
        sim.Tick();
        Check(W.War.AttackerScore == 2 * expected, "the next day adds the same again");
        Check(W.War.DefenderScore == 0, "the defender has nothing");

        // tile weights: development, city, capital
        {
            int plain = -1, city = st.Regions[W.R].CityTile;
            foreach (int t in st.Regions[W.R].Tiles) if (t != city) { plain = t; break; }
            long vp = WarScore.TileValue(sim, plain), vc = WarScore.TileValue(sim, city);
            long vcap = WarScore.TileValue(sim, st.Regions[W.Cap].CityTile);
            long vplainCap = -1; foreach (int t in st.Regions[W.Cap].Tiles) if (t != st.Regions[W.Cap].CityTile) { vplainCap = WarScore.TileValue(sim, t); break; }
            Check(vc == Fx.Mul(vp, Fx.FromDouble(rl.WarScoreCityMult)), "a region city tile counts " + rl.WarScoreCityMult + " times a plain tile of the region (" + Fx.Format(vc, 2) + " vs " + Fx.Format(vp, 2) + ")");
            Check(vcap == Fx.Mul(vplainCap, Fx.FromDouble(rl.WarScoreCapitalMult)) && vcap > vc, "the enemy capital city tile counts " + rl.WarScoreCapitalMult + " times (" + Fx.Format(vcap, 2) + ")");
            int ri = W.R; int dev0 = st.Regions[ri].Development;
            st.Regions[ri].Buildings["development"] = 3;
            long vdev = WarScore.TileValue(sim, plain);
            st.Regions[ri].Buildings["development"] = dev0;
            Check(dev0 < 3 && vdev > vp, "development raises the value (" + Fx.Format(vp, 3) + " -> " + Fx.Format(vdev, 3) + ")");
        }

        // kills and losses
        {
            long a0 = W.War.AttackerScore, d0 = W.War.DefenderScore;
            int tpl = st.Countries[b].Templates[0].Id;
            var ub = sim.SpawnUnit(b, tpl, st.Regions[W.R3].CityTile);
            sim.LoseUnit(ub, a);
            Check(W.War.AttackerScore == a0 + Fx.FromDouble(rl.WarScoreKill) && W.War.DefenderScore == 0, "a defender division destroyed by the attacker: attacker +" + rl.WarScoreKill + ", the defender cannot go below 0");
            W.War.DefenderScore = 10 * Fx.One; d0 = W.War.DefenderScore; a0 = W.War.AttackerScore;
            var ub2 = sim.SpawnUnit(b, st.Countries[b].Templates[0].Id, st.Regions[W.R3].CityTile);
            sim.LoseUnit(ub2, a);
            Check(W.War.DefenderScore == d0 - Fx.FromDouble(rl.WarScoreLoss) && W.War.AttackerScore == a0 + Fx.FromDouble(rl.WarScoreKill), "the loser side loses " + rl.WarScoreLoss + " for every destroyed division");
            var ub3 = sim.SpawnUnit(b, st.Countries[b].Templates[0].Id, st.Regions[W.R3].CityTile);
            d0 = W.War.DefenderScore; a0 = W.War.AttackerScore;
            sim.LoseUnit(ub3, -1);
            Check(W.War.DefenderScore == d0 - Fx.FromDouble(rl.WarScoreLoss) && W.War.AttackerScore == a0, "attrition (no killer) only costs the victim's side");
            var ua = sim.SpawnUnit(a, st.Countries[a].Templates[0].Id, st.Regions[st.Countries[a].CapitalRegion].CityTile);
            d0 = W.War.DefenderScore; a0 = W.War.AttackerScore;
            sim.LoseUnit(ua, b);
            Check(W.War.AttackerScore == a0 - Fx.FromDouble(rl.WarScoreLoss) && W.War.DefenderScore == d0 + Fx.FromDouble(rl.WarScoreKill), "an attacker division destroyed by the defender: defender +" + rl.WarScoreKill + ", attacker -" + rl.WarScoreLoss);
            var u3 = sim.SpawnUnit(W.Third, st.Countries[W.Third].Templates[0].Id, st.Regions[st.Countries[W.Third].CapitalRegion].CityTile);
            d0 = W.War.DefenderScore; a0 = W.War.AttackerScore;
            sim.LoseUnit(u3, -1);
            Check(W.War.AttackerScore == a0 && W.War.DefenderScore == d0, "a division of a country that is not in the war changes nothing");
            sim.DestroyUnit(sim.SpawnUnit(a, st.Countries[a].Templates[0].Id, st.Regions[st.Countries[a].CapitalRegion].CityTile));
            Check(W.War.AttackerScore == a0, "disbanding (DestroyUnit) is not a loss");
        }

        // ---------------------------------------------------------------- region price
        var winners = new List<int> { a };
        {
            long cost = PeaceDeal.RegionCost(sim, W.R, winners), costFar = PeaceDeal.RegionCost(sim, W.R3, winners);
            Check(PeaceDeal.OccupiedShare(sim, W.R, winners) == Fx.One && PeaceDeal.OccupiedShare(sim, W.R3, winners) == 0, "occupied share: whole region 100 %, untouched region 0 %");
            var rr = st.Regions[W.R]; var r3 = st.Regions[W.R3];
            long baseR = Fx.FromDouble(rl.WarCostBase) + Fx.FromDouble(rl.WarCostPerDev) * rr.Development + Fx.Mul(Fx.FromDouble(rl.WarCostPerMillionPop), rr.Population * Fx.One / 1000000) + (rr.BigCity ? Fx.FromDouble(rl.WarCostBigCity) : 0);
            Check(cost == Fx.Mul(baseR, Fx.FromDouble(rl.WarCostOccupiedMult)), "an occupied region costs base x " + rl.WarCostOccupiedMult + " (" + Fx.Format(cost, 1) + ")");
            long baseR3 = Fx.FromDouble(rl.WarCostBase) + Fx.FromDouble(rl.WarCostPerDev) * r3.Development + Fx.Mul(Fx.FromDouble(rl.WarCostPerMillionPop), r3.Population * Fx.One / 1000000) + (r3.BigCity ? Fx.FromDouble(rl.WarCostBigCity) : 0);
            Check(costFar == Fx.Mul(baseR3, Fx.FromDouble(rl.WarCostNotOccupiedMult)), "a region nobody holds costs base x " + rl.WarCostNotOccupiedMult + " (" + Fx.Format(costFar, 1) + ")");
            long capCost = PeaceDeal.RegionCost(sim, W.Cap, winners);
            Check(capCost >= Fx.Mul(Fx.FromDouble(rl.WarCostCapital), Fx.FromDouble(rl.WarCostOccupiedMult)), "the capital region carries the capital surcharge (" + Fx.Format(capCost, 1) + ")");
            // half occupied lies between the two
            Occupy(W, W.R2, a, st.Regions[W.R2].Tiles.Count / 2);
            long half = PeaceDeal.RegionCost(sim, W.R2, winners);
            long full = Fx.Mul(Fx.FromDouble(rl.WarCostBase) + Fx.FromDouble(rl.WarCostPerDev) * st.Regions[W.R2].Development, Fx.One);
            Check(PeaceDeal.OccupiedShare(sim, W.R2, winners) > 0 && PeaceDeal.OccupiedShare(sim, W.R2, winners) < Fx.One, "a half-occupied region has a share between 0 and 100 %");
        }

        // ---------------------------------------------------------------- validation
        {
            long c1 = PeaceDeal.RegionCost(sim, W.R, winners);
            W.War.AttackerScore = c1 - 1;
            Check(Deal(W, a, W.R) == "score_too_low", "one point short: score_too_low");
            W.War.AttackerScore = c1;
            Check(PeaceDeal.Validate(sim, a, W.War.Id, new List<int> { W.R }) == null, "score = cost is enough");
            Check(Deal(W, a, W.R, W.R) == "duplicate_region", "a region twice: duplicate_region");
            Check(Deal(W, a, -1) == "bad_region" && Deal(W, a, st.Regions.Count) == "bad_region", "unknown region index: bad_region");
            Check(Deal(W, a, st.Countries[a].CapitalRegion) == "not_enemy_region", "an own region: not_enemy_region");
            Check(Deal(W, W.Third, W.R) == "not_in_war", "a country outside the war: not_in_war");
            Check(sim.ExecuteNow(new PeaceDealCommand { CountryIndex = a, War = 9999, Regions = new List<int> { W.R } }) == "unknown_war", "unknown war id: unknown_war");
            Check(Deal(W, b, W.R) == "not_enemy_region", "the defender cannot ask for regions of its own country");
            W.War.AttackerScore = 1000000 * Fx.One;
            var all = new List<int>(); for (int ri = 0; ri < st.Regions.Count; ri++) if (st.Regions[ri].Owner == b) all.Add(ri);
            string err = sim.ExecuteNow(new PeaceDealCommand { CountryIndex = a, War = W.War.Id, Regions = all });
            Check(err == "leaves_nothing", "asking for every region of the loser: leaves_nothing (" + err + ")");
            all.RemoveAt(all.Count - 1);
            Check(PeaceDeal.Validate(sim, a, W.War.Id, all) == null, "all but one is allowed with enough score");
            W.War.AttackerScore = 0;
            Check(PeaceDeal.Validate(sim, a, W.War.Id, new List<int>()) == null, "an empty deal costs nothing (the war just ends)");
        }

        // ---------------------------------------------------------------- execution: ownership, supply points, queues, caches, units, truce, unrest
        {
            var X = Build(db, sc, map); var s2 = X.Sim; var g = X.St; int xa = X.A, xb = X.B;
            var cb = g.Countries[xb];
            // things of B in R3 (not occupied): a supply point, a queued building, a recruit, a division
            int city3 = g.Regions[X.R3].CityTile;
            cb.Money = 100000 * Fx.One; cb.Manpower = 10000000;
            string e1 = s2.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = xb, Tile = city3 });
            string e2 = s2.ExecuteNow(new BuildCommand { CountryIndex = xb, Region = X.R3, Building = "development" });
            string e3 = s2.ExecuteNow(new RecruitCommand { CountryIndex = xb, Region = X.R3, Template = cb.Templates[0].Id });
            Check((e1 == null || e1 == "already_has_point") && s2.Cache.SupplyPointAt(city3) != null, "setup: B has a supply point in R3 (" + (e1 ?? "built") + ")");
            Check(e2 == null && cb.Construction.Any(z => z.Region == X.R3), "setup: B queued a building in R3 (" + e2 + ")");
            Check(e3 == null && cb.Recruitment.Any(z => z.Region == X.R3), "setup: B queued a recruit in R3 (" + e3 + ")");
            Occupy(X, X.R, xa, 1000);                                                          // R occupied (and demanded)
            Occupy(X, X.R2, xa, 3);                                                            // R2 partly occupied (not demanded: goes back)
            for (int i = 0; i < rl.WarScoreOccupyDays + 5; i++) s2.Tick();
            // two divisions placed just before the deal (a division left alone on a cut-off tile would be broken out or surrender meanwhile): B's in R3 (it will be ceded), A's in R2 (B's land that is not asked for: A's army has to leave)
            var homeless = s2.SpawnUnit(xb, cb.Templates[0].Id, city3);
            var spy = s2.SpawnUnit(xa, g.Countries[xa].Templates[0].Id, g.Regions[X.R2].Tiles[0]);
            g.Countries[xa].Money = 100000 * Fx.One;
            int regionsBefore = CountRegions(g, xb), regionsA = CountRegions(g, xa);
            var winnersX = new List<int> { xa };
            long price = PeaceDeal.RegionCost(s2, X.R, winnersX) + PeaceDeal.RegionCost(s2, X.R3, winnersX);
            X.War.AttackerScore = price - 1;
            Check(Deal(X, xa, X.R, X.R3) == "score_too_low", "R + R3 cost " + Fx.Format(price, 1) + ": one point less is refused");
            X.War.AttackerScore = price + 5 * Fx.One;
            long netBefore = s2.Cache.NetVersion; s2.Events.Clear();
            string err = Deal(X, xa, X.R3, X.R);
            Check(err == null, "the deal is accepted with score " + Fx.Format(X.War.AttackerScore, 1) + " for a price of " + Fx.Format(price, 1) + " (" + err + ")");
            bool tilesOk = true;
            foreach (int t in g.Regions[X.R].Tiles) if (g.Tiles[t].Owner != xa || g.Tiles[t].Controller != xa) tilesOk = false;
            foreach (int t in g.Regions[X.R3].Tiles) if (g.Tiles[t].Owner != xa || g.Tiles[t].Controller != xa) tilesOk = false;
            Check(tilesOk && g.Regions[X.R].Owner == xa && g.Regions[X.R3].Owner == xa && g.Regions[X.R].Controller == xa && g.Regions[X.R3].Controller == xa, "every tile of both regions: owner and controller = the winner, regions owned and controlled");
            Check(CountRegions(g, xb) == regionsBefore - 2 && CountRegions(g, xa) == regionsA + 2, "B lost two regions, A gained two");
            bool backOk = true;
            foreach (int t in g.Regions[X.R2].Tiles) if (g.Tiles[t].Owner != xb || g.Tiles[t].Controller != xb) backOk = false;
            Check(backOk && g.Regions[X.R2].Owner == xb, "the partly occupied region that was not asked for goes back to B (owner and controller)");
            Check(s2.Cache.SupplyPointAt(city3) != null && s2.Cache.SupplyPointAt(city3).Owner == xa && g.Regions[X.R3].Tiles.All(t => s2.Cache.SupplyPointAt(t) == null || s2.Cache.SupplyPointAt(t).Owner == xa),
                  "the supply points of the ceded region pass to the winner (batch item 2: they are not destroyed)");
            Check(g.SupplyPoints.All(z => g.Tiles[z.Tile].Owner == z.Owner), "every point stands on its holder's land: no occupation debuff is left after the deal");
            Check(s2.Events.Any(z => z.Type == SimEventType.SupplyPointCaptured && z.Other == city3 && z.Country == xa && z.Text.StartsWith("annexed:")), "the change of hands is announced (annexed)");
            Check(!cb.Construction.Any(z => z.Region == X.R3) && !cb.Recruitment.Any(z => z.Region == X.R3), "B's queued building and recruit in the ceded region are cancelled");
            Check(g.Regions[X.R].UnrestDays == rl.WarAnnexUnrestDays && g.Regions[X.R3].UnrestDays == rl.WarAnnexUnrestDays && g.Regions[X.R2].UnrestDays == 0, "annexed regions are restless for " + rl.WarAnnexUnrestDays + " days, the others are not");
            Check(g.Wars.Count == 0 && !s2.AtWar(xa, xb), "the war is over for everybody");
            Check(s2.Truce(xa, xb) && !s2.Truce(xa, X.Third), "the two have a truce (the AI will not declare again for " + rl.WarTruceDays + " days)");
            Check(s2.Events.Any(z => z.Type == SimEventType.PeaceMade && z.Text == "deal") && s2.Events.Count(z => z.Type == SimEventType.RegionOwnerChanged) == 2, "events: PeaceMade 'deal' and one RegionOwnerChanged per region");
            Check(s2.Cache.FrontsDirty && s2.Cache.NetVersion != netBefore, "caches are marked dirty: fronts and supply network");
            Check(homeless.Tile == g.Regions[cb.CapitalRegion].CityTile && spy.Tile == g.Regions[g.Countries[xa].CapitalRegion].CityTile, "B's division in the ceded region and A's division on B's land went home (" + homeless.Tile + " / " + spy.Tile + ", homes " + g.Regions[cb.CapitalRegion].CityTile + " / " + g.Regions[g.Countries[xa].CapitalRegion].CityTile + ")");
            Check(Consistency(g) == null, "consistency: " + (Consistency(g) ?? "tile owners = region owners, nobody alive without land"));
            for (int i = 0; i < rl.FrontRefreshDays + 1; i++) s2.Tick();
            Check(!g.Fronts.Any(z => !z.Standing && ((z.Owner == xa && z.Enemy == xb) || (z.Owner == xb && z.Enemy == xa))), "no war front between the two after the next scheduled front refresh");
            Check(g.Regions[X.R].UnrestDays == rl.WarAnnexUnrestDays - rl.FrontRefreshDays - 1, "unrest counts down daily (" + g.Regions[X.R].UnrestDays + ")");
            // unrest costs money and stability target: compare the region's money with a region that has no unrest
            var rr = g.Regions[X.R];
            long moneyRestless = rr.MoneyFx + rr.ProductionFx + rr.ScienceFx; rr.UnrestDays = 0; s2.Tick(); long moneyCalm = rr.MoneyFx + rr.ProductionFx + rr.ScienceFx;
            Check(moneyRestless < moneyCalm, "a restless region earns less money + production + science (" + Fx.Format(moneyRestless, 2) + " < " + Fx.Format(moneyCalm, 2) + ")");
        }

        // ---------------------------------------------------------------- ceding the capital
        {
            var X = Build(db, sc, map); var g = X.St; var cb = g.Countries[X.B];
            long best = -1; int expect = -1;
            for (int ri = 0; ri < g.Regions.Count; ri++) if (g.Regions[ri].Owner == X.B && ri != X.Cap && g.Regions[ri].Population > best) { best = g.Regions[ri].Population; expect = ri; }
            X.War.AttackerScore = 1000000 * Fx.One;
            string err = Deal(X, X.A, X.Cap);
            Check(err == null && g.Regions[X.Cap].Owner == X.A, "the capital region can be bought (" + err + ")");
            Check(cb.Alive && cb.CapitalRegion == expect && g.Regions[cb.CapitalRegion].Owner == X.B, "B moves its capital to its most populous remaining region (" + (cb.CapitalRegion >= 0 ? g.Regions[cb.CapitalRegion].Id : "none") + ")");
        }

        // ---------------------------------------------------------------- capitulation
        {
            var X = Build(db, sc, map); var g = X.St; var s2 = X.Sim; var cb = g.Countries[X.B]; int total = 0;
            for (int t = 0; t < g.Tiles.Length; t++) if (g.Tiles[t].Owner == X.B) total++;
            int limit = (int)((long)total * Fx.FromDouble(rl.WarCapitulationShare) / Fx.One);        // occupying exactly this many is NOT more than the share
            int capTile = g.Regions[cb.CapitalRegion].CityTile; int taken = 0;
            s2.SetController(capTile, X.A); taken++;
            for (int t = 0; t < g.Tiles.Length && taken < limit; t++) if (g.Tiles[t].Owner == X.B && t != capTile) { s2.SetController(t, X.A); taken++; }
            g.Tiles[capTile].ControlSince = (int)(g.Tick - rl.WarCapitulationDays - 1);
            Check(DiplomacySystem.CapitalOccupier(s2, cb) == -1, "capital held long enough but only " + taken + " of " + total + " tiles occupied (limit " + limit + "): not defeated");
            // one more tile tips it
            for (int t = 0; t < g.Tiles.Length; t++) if (g.Tiles[t].Owner == X.B && g.Tiles[t].Controller == X.B) { s2.SetController(t, X.A); break; }
            Check(DiplomacySystem.CapitalOccupier(s2, cb) == X.A, "one more tile and the capital held for " + rl.WarCapitulationDays + "+ days: the occupier is A");
            g.Tiles[capTile].ControlSince = (int)g.Tick;
            Check(DiplomacySystem.CapitalOccupier(s2, cb) == -1, "capital held for less than " + rl.WarCapitulationDays + " days: not defeated");
            g.Tiles[capTile].ControlSince = (int)(g.Tick - rl.WarCapitulationDays - 1);
            var u = s2.SpawnUnit(X.B, cb.Templates[0].Id, g.Regions[X.R3].Tiles[0]);
            s2.Events.Clear();
            for (int i = 0; i < 8 && cb.Alive; i++) s2.Tick();
            Check(!cb.Alive, "B is defeated by the capital rule");
            Check(s2.Events.Any(z => z.Type == SimEventType.CountryDefeated && z.Country == X.B), "the defeat is announced (CountryDefeated)");
            Check(!g.Units.Any(z => z.Owner == X.B) && !g.Wars.Any(z => z.Defenders.Contains(X.B)), "its army is disbanded and the war is over");
            bool allA = true; foreach (var r in g.Regions) if (r.Owner == X.B) allA = false;
            Check(allA && CountRegions(g, X.A) > 0, "B owns nothing any more; its regions went to the occupier / to the holder of their city");
            Check(Consistency(g) == null, "consistency: " + (Consistency(g) ?? "ok"));
            bool restless = false; foreach (var r in g.Regions) if (r.UnrestDays > 0) restless = true;
            Check(restless, "annexed regions are restless after a capitulation too");
        }

        // ---------------------------------------------------------------- the AI winner and the loser's answer
        {
            var X = Build(db, sc, map); var g = X.St; var s2 = X.Sim; var ca = g.Countries[X.A]; var cb = g.Countries[X.B];
            X.War.Goals.Add(X.R); X.War.Goals.Add(X.R3);
            Occupy(X, X.R, X.A, 1000);
            for (int i = 0; i < rl.AiPeaceMinDays + 5; i++) s2.Tick();
            X.War.AttackerScore = 0; X.War.DefenderScore = 0;
            ca.IsAI = true; cb.IsAI = true;       // (set only now: the AI would have made the deal itself while the clock ran)
            Check(!PeaceDeal.AiTryDeal(s2, ca, X.War), "no score: no deal");
            long price = PeaceDeal.RegionCost(s2, X.R, new List<int> { X.A });
            X.War.AttackerScore = price + Fx.One; X.War.DefenderScore = price + 2 * Fx.One;
            Check(!PeaceDeal.AiTryDeal(s2, ca, X.War), "the attacker is not ahead: no deal");
            X.War.DefenderScore = 0;
            cb.IsAI = false;
            Check(!PeaceDeal.AiTryDeal(s2, ca, X.War), "a human on the other side: the AI never imposes a deal");
            cb.IsAI = true;
            var demands = PeaceDeal.AiDemands(s2, X.War, X.A);
            Check(demands.Count == 1 && demands[0] == X.R, "the AI asks for its first affordable war goal, at most " + rl.AiDealMaxRegions + " (" + string.Join(",", demands.Select(z => g.Regions[z].Id)) + ")");
            Check(PeaceDeal.AiTryDeal(s2, ca, X.War), "ahead, goal affordable, loser accepts (occupied at risk >= price): a deal is made");
            Check(g.Regions[X.R].Owner == X.A && g.Wars.Count == 0 && s2.Truce(X.A, X.B), "the goal region changed owner, the war ended, truce set");
            // the loser refuses when it is neither exhausted nor losing more than the deal asks
            var Y = Build(db, sc, map); var g2 = Y.St; var s3 = Y.Sim;
            Y.War.Goals.Add(Y.R3);
            for (int i = 0; i < rl.AiPeaceMinDays + 5; i++) s3.Tick();
            g2.Countries[Y.A].IsAI = true; g2.Countries[Y.B].IsAI = true;
            Y.War.AttackerScore = PeaceDeal.RegionCost(s3, Y.R3, new List<int> { Y.A }) + Fx.One;
            Check(PeaceDeal.Exhaustion(s3, Y.War, false) < Fx.FromDouble(rl.AiAcceptExhaustion), "a fresh war does not exhaust the defender (" + Fx.Format(PeaceDeal.Exhaustion(s3, Y.War, false), 2) + ")");
            Check(!PeaceDeal.AiTryDeal(s3, g2.Countries[Y.A], Y.War), "an unoccupied goal and an unexhausted loser: it refuses");
            long ex0 = PeaceDeal.Exhaustion(s3, Y.War, false);
            g2.Countries[Y.A].IsAI = false; g2.Countries[Y.B].IsAI = false;
            for (int i = 0; i < 100; i++) s3.Tick();
            g2.Countries[Y.A].IsAI = true; g2.Countries[Y.B].IsAI = true;
            Check(PeaceDeal.Exhaustion(s3, Y.War, false) > ex0, "exhaustion grows with the days at war (" + Fx.Format(ex0, 2) + " -> " + Fx.Format(PeaceDeal.Exhaustion(s3, Y.War, false), 2) + ")");
            // a long war: exhausted, the same deal is accepted
            Y.War.StartTick -= rl.AiExhaustionDays; Y.War.AttackerScore = PeaceDeal.RegionCost(s3, Y.R3, new List<int> { Y.A }) + Fx.One;
            Check(PeaceDeal.AiTryDeal(s3, g2.Countries[Y.A], Y.War) && g2.Regions[Y.R3].Owner == Y.A, "an exhausted loser accepts");
        }

        // ---------------------------------------------------------------- save / load, determinism
        {
            Func<World> script = () =>
            {
                var X = Build(db, sc, map); var s2 = X.Sim;
                Occupy(X, X.R, X.A, 1000); Occupy(X, X.R2, X.A, 4);
                for (int i = 0; i < rl.WarScoreOccupyDays + 20; i++) s2.Tick();
                return X;
            };
            var P = script(); var gP = P.St;
            Check(P.War.AttackerScore > 0 && gP.Tiles[gP.Regions[P.R].Tiles[0]].ControlSince > 0, "setup: score " + Fx.Format(P.War.AttackerScore, 1) + ", ControlSince " + gP.Tiles[gP.Regions[P.R].Tiles[0]].ControlSince);
            var loaded = SaveSystem.FromJson(SaveSystem.ToJson(gP)); var simL = new Simulation(db, loaded);
            var wl = loaded.Wars[0];
            Check(wl.AttackerScore == P.War.AttackerScore && wl.DefenderScore == P.War.DefenderScore && loaded.Tiles[gP.Regions[P.R].Tiles[0]].ControlSince == gP.Tiles[gP.Regions[P.R].Tiles[0]].ControlSince && loaded.Version == GameState.CurrentVersion,
                "the war score and the occupation start of tiles are part of the save (version " + loaded.Version + ")");
            for (int i = 0; i < 30; i++) { P.Sim.Tick(); simL.Tick(); }
            Check(SaveSystem.Checksum(gP) == SaveSystem.Checksum(loaded), "loaded and original stay identical for 30 days of war with score");
            P.War.AttackerScore = 1000000 * Fx.One;
            string e = Deal(P, P.A, P.R3, P.R);
            loaded.Wars[0].AttackerScore = 1000000 * Fx.One;
            string e2 = simL.ExecuteNow(new PeaceDealCommand { CountryIndex = P.A, War = loaded.Wars[0].Id, Regions = new List<int> { P.R3, P.R } });
            Check(e == null && e2 == null, "the same deal in both games works");
            for (int i = 0; i < 20; i++) { P.Sim.Tick(); simL.Tick(); }
            var l2 = SaveSystem.FromJson(SaveSystem.ToJson(gP)); var simL2 = new Simulation(db, l2);
            Check(l2.Regions[P.R].UnrestDays == gP.Regions[P.R].UnrestDays && l2.Regions[P.R].UnrestDays > 0 && l2.Truces.Count == gP.Truces.Count && l2.Truces.Count > 0 && simL2.Truce(P.A, P.B),
                "unrest days and truces are part of the save (unrest " + l2.Regions[P.R].UnrestDays + ", truces " + l2.Truces.Count + ")");
            for (int i = 0; i < 40; i++) { P.Sim.Tick(); simL.Tick(); simL2.Tick(); }
            ulong h = SaveSystem.Checksum(gP);
            Check(h == SaveSystem.Checksum(loaded) && h == SaveSystem.Checksum(l2), "after the deal both loaded games stay identical to the original");
            bool rejected = false; try { SaveSystem.FromJson(SaveSystem.ToJson(gP).Replace("\"Version\":" + GameState.CurrentVersion, "\"Version\":7")); } catch (SaveVersionException) { rejected = true; }
            Check(rejected, "a version-7 save is rejected with SaveVersionException");

            var Q1 = script(); Q1.War.AttackerScore = 1000000 * Fx.One; Deal(Q1, Q1.A, Q1.R3, Q1.R); for (int i = 0; i < 50; i++) Q1.Sim.Tick();
            var Q2 = script(); Q2.War.AttackerScore = 1000000 * Fx.One; Deal(Q2, Q2.A, Q2.R3, Q2.R); for (int i = 0; i < 50; i++) Q2.Sim.Tick();
            Check(SaveSystem.Checksum(Q1.St) == SaveSystem.Checksum(Q2.St), "the same war and the same deal give the same checksum");
        }

        // ---------------------------------------------------------------- 3 years, all AI: every change is a legal deal, invariants hold, no war inside a truce
        {
            var st3 = ScenarioBuilder.Build(db, sc, map); var sim3 = ScenarioBuilder.StartGame(db, st3, sc);
            int deals = 0, regionEvents = 0, truceBreaks = 0, maxPerDeal = 0, badScore = 0; string bad = null;
            for (int d = 0; d < 3 * 365; d++)
            {
                sim3.Tick();
                int inTick = 0; bool dealNow = false, defeatedNow = false;
                foreach (var ev in sim3.Events)
                {
                    if (ev.Type == SimEventType.PeaceMade && ev.Text == "deal") { deals++; dealNow = true; }
                    if (ev.Type == SimEventType.CountryDefeated) defeatedNow = true;
                    if (ev.Type == SimEventType.RegionOwnerChanged) { regionEvents++; inTick++; }
                    if (ev.Type == SimEventType.WarDeclared && (ev.Text == null || !ev.Text.StartsWith("joined")) && sim3.Truce(ev.Country, ev.Other)) truceBreaks++;
                }
                if (dealNow && !defeatedNow && inTick > maxPerDeal) maxPerDeal = inTick;
                foreach (var w3 in st3.Wars) if (w3.AttackerScore < 0 || w3.DefenderScore < 0) badScore++;
                if (d % 30 == 0 && bad == null) bad = Consistency(st3);
            }
            Console.WriteLine("  (3 years all AI: " + deals + " deals, " + regionEvents + " regions changed owner)");
            Check(deals >= 1, "the AI makes at least one peace deal in 3 years (" + deals + ")");
            Check(maxPerDeal <= Math.Max(rl.AiDealMaxRegions, 1), "an AI deal takes at most aiDealMaxRegions (" + rl.AiDealMaxRegions + ") regions (" + maxPerDeal + " in one tick)");
            Check(truceBreaks == 0, "no AI war is declared inside a truce (" + truceBreaks + ")");
            Check(badScore == 0, "the score never goes below 0");
            Check(bad == null, "owner consistency every 30 days: " + (bad ?? "ok"));
        }
        return fails;
    }
}
