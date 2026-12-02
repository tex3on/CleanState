using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GS.Core;

// Balance / AI sanity report. Runs the Zemlya scenario headless for N seeds x Y game years with every country on AI,
// then a "passive human" probe (each country in turn is a player who never issues a command), and writes
// Tools/headless/out/balance_report.md. Usage:  dotnet run -c Release --project Tools/headless/BalanceReport.csproj -- [seeds=5] [years=5] [probeDays=365]
// Or:  bash Tools/headless/run_tests.sh balance [seeds] [years]
// If Tools/headless/balance_notes.md exists it is appended verbatim (hand-written analysis; the tool never overwrites it).
public static class BalanceReport
{
    // ---- pathology thresholds (stated BEFORE any fix; the report flags against these) ----
    const int ThrEnemiesVsPlayer = 3;     // > 3 distinct enemy countries at war with a (passive) player within the first 90 days
    const int ThrPlayerWindowDays = 90;
    const int ThrZeroIncomeDays = 60;     // alive country with money income <= 0 for more than 60 days in a row
    const int ThrStuckDays = 30;          // division with a move order that did not change tile for more than 30 days (not in battle)
    const int ThrNoSupplyDays = 30;       // AI at war for 30+ days, money >= 2 x point cost, owns no supply point, for more than 30 such days
    const int ThrEliminatedDays = 365;    // any country eliminated within the first year
    const int ThrPeaceLosses = 3;         // P6 (added after the first run): more than 3 divisions destroyed while the country was at peace, per 5-year game
    const int ThrSuicideDays = 180;       // P7: an AI-declared war ...
    const int ThrSuicideLossPercent = 25; // ... in which the declarer loses more than 25 % of its divisions within 180 days ...
                                          // ... without ever holding a region-worth (average tiles per region) of enemy-owned tiles

    sealed class Agg
    {
        public string Tag;
        public long StuckUnitDays; public int Lost, LostInPeace, Disbanded, SpBuilt, WarsAttacked, WarsDefended;
        public int ZeroIncomeStreak, ZeroIncomeMax, StuckUnits, StuckMax, NoSupplyDays, NoSupplyStreakMax;
        public int AtWarStreak;
        public int FirstDefeatDay = -1;
        public List<long> YearMoney = new List<long>(), YearManpower = new List<long>();
        public int MaxEnemiesFirst90;
        public List<EcoRow> Eco = new List<EcoRow>();      // Eco[0] = after day 1, Eco[y] = end of game year y
        public int PeaceZeroStreak, PeaceZeroMax, PeaceZeroDays, MoneyNegativeDays;
        public EconomyFlow Total;                           // money and manpower flows summed over the whole run (Simulation.FlowTotal)
        public int DefeatedAtWar = -1; public long DefeatedMoney;   // set when eliminated: was the country at war that day (1/0), its treasury
    }

    // Economy snapshot of one country on one day (money in Fx, manpower and population in people)
    sealed class EcoRow { public bool Alive; public long Money, Net, Gross, Manpower, Pop, BuildingValue; public int Units, Regions, Sp, Buildings, DevSum; }

    sealed class WarTrack
    {
        public int Id, Declarer, Target, StartDay, EndDay = -1, D0, Lost;
        public string Reason;
        public int PeakOcc, LastOccAtt, LastOccDef;        // tiles of the other side (by owner) held by the attackers / by the defenders
        public bool TargetDefeated, DeclarerDefeated, Finalized, Suicidal;
        public string Outcome = "ongoing";
        public int LostWindow;                              // divisions lost by the declarer inside the 180-day window
        public int DeclarerUncovered = -1, TargetUncovered = -1;   // other (non-allied, not the enemy) borders without a single own division near them at the declaration
        public int RepeatOfPair;                            // days since the previous war of the same declarer -> target pair started in this game (0 = first)
    }

    sealed class SeedResult
    {
        public List<WarTrack> Wars = new List<WarTrack>();
        public Dictionary<string, int> Rejects = new Dictionary<string, int>();
        public int RegionWorth;
        public int Seed; public ulong ScenarioSeed;
        public Agg[] A;
        public int FirstWarDay = -1; public string FirstWar = "none";
        public List<int> WarsPerYear = new List<int>(), TilesPerYear = new List<int>(), RegionsPerYear = new List<int>();
        public List<long> MsPerYear = new List<long>();
        public List<string> Declarations = new List<string>();
        public List<string> Defeated = new List<string>();
        public double SupplyOutShare, SupplyOutShareAtWar; public long UnitDaysAll, UnitDaysOut, UnitDaysWar, UnitDaysWarOut;
        public int Cascades, Declared, Joined; public double AvgSidesAttackers;
        public List<string> Flags = new List<string>();
        public int PlayerLikeEnemiesMax;
        public int PlansStarted, PlanDays, PlanWarsFromPlan; public long StuckPeaceDays;
        public Dictionary<string, StuckReason> StuckReasons = new Dictionary<string, StuckReason>();   // P3 classifier: reason -> counters of this seed
        public int Deals, WhitePeaces, Capitulations;                 // how wars ended (PeaceMade "deal" / "white_peace", CountryDefeated)
        public List<string> RegionMoves = new List<string>();         // "d123 TNR -> VAL tnr_05 (deal|capitulation)"
        public List<string> DealLines = new List<string>();           // the debug line of every deal: war id, scores
        public Dictionary<string, int> GainsPerCountryYear = new Dictionary<string, int>();   // "TAG:year" -> regions gained   // concentration plan: plans started, country-days with a plan, wars declared by a country that had a plan the day before
    }

    // One row of the P3 stuck-division classifier (per seed; the report sums seeds, distinct divisions are counted per seed because ids repeat between seeds)
    sealed class StuckReason { public long Days; public int Longest; public HashSet<int> Units = new HashSet<int>(); }

    // Order of the checks = priority of the reasons (a stuck division-day gets the FIRST one that matches)
    const string RTraining = "1 training", RRetreating = "2 retreating", ROrgZero = "3 organization 0 with an attack order", RFullTile = "4 next tile full (stack limit)",
        REnemy = "5 enemy division on the next tile", RAdvance = "6 advance rule refuses the next step", RNoSupply = "7 not supplied", RReplan = "8 order never re-planned by the front system",
        RPinned = "9 pinned manual order with auto-cover", ROther = "10 other";

    sealed class ProbeResult { public string Tag; public int Day1War = -1; public string Attacker = "-"; public int MaxEnemies90, MaxEnemies365, WarsAgainst365; public int DefeatedDay = -1; public string FirstReason = "-"; }

    public static int Main(string[] args)
    {
        int seeds = args.Length > 0 ? int.Parse(args[0]) : 5;
        string data = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        string outDir = Path.Combine("Tools", "headless", "out");
        Directory.CreateDirectory(outDir);

        var db = DataLoader.LoadDatabase(data);
        int years = args.Length > 1 ? int.Parse(args[1]) : db.Rules.TargetGameYears;   // default = rules.targetGameYears (a full playthrough)
        int probeDays = args.Length > 2 ? int.Parse(args[2]) : 365;
        MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
        ulong baseSeed = sc.Seed;

        var results = new List<SeedResult>();
        for (int i = 0; i < seeds; i++)
        {
            sc.Seed = baseSeed + (ulong)i * 7919UL;
            Console.WriteLine("[balance] seed " + i + " (" + sc.Seed + ") " + years + " years ...");
            results.Add(RunSeed(db, sc, map, i, years));
        }

        var probes = new List<List<ProbeResult>>();
        for (int i = 0; i < seeds; i++)
        {
            sc.Seed = baseSeed + (ulong)i * 7919UL;
            Console.WriteLine("[balance] passive-player probe, seed " + i + " ...");
            probes.Add(Probe(db, sc, map, probeDays));
        }
        sc.Seed = baseSeed;

        string path = Path.Combine(outDir, "balance_report.md");
        File.WriteAllText(path, Render(db, sc, results, probes, years, probeDays, baseSeed), new UTF8Encoding(false));
        Console.WriteLine("[balance] wrote " + path);
        int flags = results.Sum(r => r.Flags.Count);
        Console.WriteLine("[balance] pathology flags in the all-AI runs: " + flags);
        Console.WriteLine("[balance] P3 stuck divisions by reason:");
        Console.Write(StuckTable(results));
        return 0;
    }

    // ------------------------------------------------------------------------------------------------ P3: why is a division with an order not moving
    // Evaluated on the end-of-day state of a division that has an order and did not change tile for more than ThrStuckDays days (not in battle).
    // Mirrors MovementSystem.Tick / CombatSystem.Collect / SupplySystem / FrontSystem.DistributeAndOrder; the checks are in the priority order of the task.
    static string ClassifyStuck(Simulation sim, UnitState u, int orderAge)
    {
        var s = sim.State; var rules = sim.Db.Rules;
        if (u.TrainingDays > 0) return RTraining;
        if (u.Retreating) return RRetreating;
        int next = u.Path[0];
        bool hostileNext = MovementSystem.HasEnemies(sim, u.Owner, next) || Advance.IsHostileCapture(sim, u.Owner, next);
        // CombatSystem.Collect drops an attacker with Organization <= 0 and keeps its Path; SupplySystem restores organization only with an empty Path
        if (u.Organization <= 0 && hostileNext) return ROrgZero;
        int friendly = 0; foreach (var o in sim.Cache.UnitsAt(next)) if (o.Owner == u.Owner || sim.Allied(o.Owner, u.Owner)) friendly++;
        bool swap = false; foreach (var o in sim.Cache.UnitsAt(next)) if (o.Owner == u.Owner && o.BattleId == 0 && o.Path.Count > 0 && o.Path[0] == u.Tile) swap = true;
        if (friendly >= sim.StackHard(next) && !swap)
        {
            // who fills the tile? idle = nobody there has an order, so nothing will ever leave; the rest have orders of their own
            int idle = 0, total = 0; foreach (var o in sim.Cache.UnitsAt(next)) if (o.Owner == u.Owner || sim.Allied(o.Owner, u.Owner)) { total++; if (o.Path.Count == 0 && o.BattleId == 0) idle++; }
            return RFullTile + (idle == total ? ", all occupants idle" : idle > 0 ? ", some occupants idle" : ", every occupant has an order");
        }
        // there is no zone of control in this game: "blocked by an enemy" = an enemy division stands on the next tile
        if (MovementSystem.HasEnemies(sim, u.Owner, next)) return REnemy;
        string adv = Advance.CanCapture(sim, u.Owner, next);
        if (adv != null) return RAdvance + " (" + adv + ")";
        // MovementSystem never blocks on supply, it only makes a step 1.5x slower; counted here because the task asks for it
        if (!u.Supplied) return RNoSupply;
        // FrontSystem.DistributeAndOrder gives orders only to divisions with an EMPTY path, so an order older than frontOrderDays is never re-planned
        if (orderAge > rules.FrontOrderDays && !(u.Pinned && u.Direction == 0)) return RReplan;
        if (u.Pinned && s.Countries[u.Owner].AutoCover) return RPinned;
        return ROther;
    }

    // ------------------------------------------------------------------------------------------------ one all-AI game
    static SeedResult RunSeed(Database db, ScenarioDef sc, MapData map, int seedIndex, int years)
    {
        var st = ScenarioBuilder.Build(db, sc, map);
        var sim = ScenarioBuilder.StartGame(db, st, sc);
        var r = new SeedResult { Seed = seedIndex, ScenarioSeed = sc.Seed, A = new Agg[st.Countries.Count] };
        for (int i = 0; i < r.A.Length; i++) r.A[i] = new Agg { Tag = st.Countries[i].Tag };
        long spCost = SupplyPointSystem.CostMoney(sim) * 2;
        var uncoveredSince = new Dictionary<int, int>[st.Countries.Count]; for (int i = 0; i < uncoveredSince.Length; i++) uncoveredSince[i] = new Dictionary<int, int>();
        var unitTile = new Dictionary<int, int>(); var unitSince = new Dictionary<int, int>(); var unitStuck = new HashSet<int>();
        var orderDest = new Dictionary<int, int>(); var orderSince = new Dictionary<int, int>();   // P3 classifier: when did the division get its current order (destination changed)
        int warsY = 0, tilesY = 0, regionsY = 0; var sw = Stopwatch.StartNew();
        int sidesSum = 0;
        var prevOwner = new int[st.Regions.Count]; for (int i = 0; i < prevOwner.Length; i++) prevOwner[i] = st.Regions[i].Owner;
        var planBefore = new int[st.Countries.Count]; for (int i = 0; i < planBefore.Length; i++) planBefore[i] = -1;
        var warBefore = new bool[st.Countries.Count]; var moneyBefore = new long[st.Countries.Count];
        int days = years * 365;
        int regionWorth = Math.Max(1, st.Tiles.Length / Math.Max(1, st.Regions.Count));   // average tiles per region = "a region-worth"
        r.RegionWorth = regionWorth;
        for (int d = 0; d < days; d++)
        {
            for (int i = 0; i < planBefore.Length; i++) { planBefore[i] = st.Countries[i].WarPlanTarget; warBefore[i] = sim.IsAtAnyWar(i); moneyBefore[i] = st.Countries[i].Money; }   // state a country had before today's tick
            sim.Tick();
            for (int i = 0; i < planBefore.Length; i++)
            {
                int pn = st.Countries[i].WarPlanTarget;
                if (pn >= 0) { r.PlanDays++; if (pn != planBefore[i]) r.PlansStarted++; }
            }
            var disbandedNow = new HashSet<int>();
            foreach (var ev in sim.Events) if (ev.Type == SimEventType.CountryDefeated) disbandedNow.Add(ev.Country);
            foreach (var ev in sim.Events)
            {
                switch (ev.Type)
                {
                    case SimEventType.WarDeclared:
                        if (ev.Text != null && ev.Text.StartsWith("joined")) { r.Joined++; break; }   // an ally pulled in, not a new war
                        warsY++; r.Declared++;
                        r.A[ev.Country].WarsAttacked++; r.A[ev.Other].WarsDefended++;
                        if (r.FirstWarDay < 0) { r.FirstWarDay = d + 1; r.FirstWar = st.Countries[ev.Country].Tag + " -> " + st.Countries[ev.Other].Tag; }
                        var war = st.Wars.LastOrDefault(w => w.Attackers.Contains(ev.Country) && w.Defenders.Contains(ev.Other));
                        if (war != null)
                        {
                            var line = sim.DebugLog.LastOrDefault(l => l.Contains("war#" + war.Id + " "));
                            int k = line == null ? -1 : line.IndexOf("reason=");
                            var track = new WarTrack { Id = war.Id, Declarer = ev.Country, Target = ev.Other, StartDay = d + 1, D0 = st.Units.Count(x => x.Owner == ev.Country), Reason = k >= 0 ? line.Substring(k + 7) : "-" };
                            track.DeclarerUncovered = UncoveredOthers(sim, ev.Country, ev.Other); track.TargetUncovered = UncoveredOthers(sim, ev.Other, ev.Country);
                            foreach (var prevWar in r.Wars) if (prevWar.Declarer == ev.Country && prevWar.Target == ev.Other) track.RepeatOfPair = d + 1 - prevWar.StartDay;
                            r.Wars.Add(track);
                            if (planBefore[ev.Country] == ev.Other) r.PlanWarsFromPlan++;
                        }
                        if (war != null) { sidesSum += war.Attackers.Count; if (war.Attackers.Count + war.Defenders.Count > 2) r.Cascades++; }
                        break;
                    case SimEventType.TileControllerChanged: tilesY++; break;
                    case SimEventType.RegionOwnerChanged:
                        regionsY++;
                        {
                            int from = prevOwner[ev.Other], to = ev.Country;
                            bool byDeal = sim.Events.Any(x => x.Type == SimEventType.PeaceMade && x.Text == "deal");
                            r.RegionMoves.Add("d" + (d + 1) + " " + (from >= 0 ? st.Countries[from].Tag : "-") + " -> " + (to >= 0 ? st.Countries[to].Tag : "-") + " " + ev.Text + (byDeal ? " (deal)" : " (capitulation)"));
                            if (to >= 0) { string gk = st.Countries[to].Tag + ":" + (d / 365 + 1); int gv; r.GainsPerCountryYear.TryGetValue(gk, out gv); r.GainsPerCountryYear[gk] = gv + 1; }
                        }
                        break;
                    case SimEventType.PeaceMade:
                        if (ev.Text == "deal") { r.Deals++; var dl = sim.DebugLog.LastOrDefault(l => l.Contains(" ends (deal)")); if (dl != null) r.DealLines.Add(dl); }
                        else if (ev.Text == "white_peace") r.WhitePeaces++;
                        break;
                    case SimEventType.UnitDestroyed:
                        if (disbandedNow.Contains(ev.Country) || ev.Text == "disbanded") r.A[ev.Country].Disbanded++;   // capitulation or an order in peace (the AI shedding an army it cannot pay for)
                        else
                        {
                            r.A[ev.Country].Lost++; if (!sim.IsAtAnyWar(ev.Country)) r.A[ev.Country].LostInPeace++;
                            foreach (var wt in r.Wars) if (!wt.Finalized && wt.Declarer == ev.Country) wt.Lost++;   // P7: only losses inside the window count (a track is finalized after 180 days or at the end of its war)
                        }
                        break;
                    case SimEventType.SupplyPointBuilt: r.A[ev.Country].SpBuilt++; break;
                    case SimEventType.CountryDefeated:
                        r.Capitulations++;
                        r.A[ev.Country].FirstDefeatDay = d + 1; r.A[ev.Country].DefeatedAtWar = warBefore[ev.Country] ? 1 : 0; r.A[ev.Country].DefeatedMoney = moneyBefore[ev.Country];
                        foreach (var wt in r.Wars) if (wt.EndDay < 0) { if (wt.Target == ev.Country) wt.TargetDefeated = true; if (wt.Declarer == ev.Country) wt.DeclarerDefeated = true; }
                        r.Defeated.Add(st.Date + " (day " + (d + 1) + ") " + st.Countries[ev.Country].Tag);
                        break;
                }
            }

            for (int i = 0; i < prevOwner.Length; i++) prevOwner[i] = st.Regions[i].Owner;
            TrackWars(st, r, d, regionWorth);
#if HAS_WAR_EVAL
            if (d % 30 == 15) TallyEvaluations(sim, r);
#endif

            // daily samplers
            foreach (var c in st.Countries)
            {
                var a = r.A[c.Index];
                if (!c.Alive) { a.ZeroIncomeStreak = 0; a.AtWarStreak = 0; continue; }
                if (c.MoneyRate <= 0) { if (++a.ZeroIncomeStreak > a.ZeroIncomeMax) a.ZeroIncomeMax = a.ZeroIncomeStreak; } else a.ZeroIncomeStreak = 0;
                bool war = sim.IsAtAnyWar(c.Index);
                if (c.Money < 0) a.MoneyNegativeDays++;
                if (!war && c.MoneyRate <= 0) { a.PeaceZeroDays++; if (++a.PeaceZeroStreak > a.PeaceZeroMax) a.PeaceZeroMax = a.PeaceZeroStreak; } else a.PeaceZeroStreak = 0;   // peace only: the streak restarts with a war
                a.AtWarStreak = war ? a.AtWarStreak + 1 : 0;
                // P4, sampled weekly: a specific own war-border region (next to an enemy-held tile) of an AI that has money for 2 points,
                // without a supply point although the limits allow one; the longest time any region stayed in that state
                if (c.IsAI && d % 7 == 0)
                {
                    var now = new HashSet<int>();
                    if (war && c.Money >= spCost) foreach (int ri in UncoveredWarBorder(sim, c)) now.Add(ri);
                    var dict = uncoveredSince[c.Index];
                    foreach (int ri in dict.Keys.ToList()) if (!now.Contains(ri)) dict.Remove(ri);
                    foreach (int ri in now)
                    {
                        int since; if (!dict.TryGetValue(ri, out since)) { since = d; dict[ri] = d; }
                        if (d - since > a.NoSupplyStreakMax) a.NoSupplyStreakMax = d - since;
                    }
                }
                if (d < ThrPlayerWindowDays) { int e = EnemyCount(sim, c.Index); if (e > a.MaxEnemiesFirst90) a.MaxEnemiesFirst90 = e; }
            }
            foreach (var u in st.Units)
            {
                r.UnitDaysAll++; bool atWar = sim.IsAtAnyWar(u.Owner);
                if (!u.Supplied) r.UnitDaysOut++;
                if (atWar) { r.UnitDaysWar++; if (!u.Supplied) r.UnitDaysWarOut++; }
                int prev;
                if (u.Path.Count == 0) orderDest.Remove(u.Id);
                else { int od; if (!orderDest.TryGetValue(u.Id, out od) || od != u.Path[u.Path.Count - 1]) { orderDest[u.Id] = u.Path[u.Path.Count - 1]; orderSince[u.Id] = d; } }
                if (!unitTile.TryGetValue(u.Id, out prev) || prev != u.Tile || u.Path.Count == 0 || u.BattleId != 0) { unitTile[u.Id] = u.Tile; unitSince[u.Id] = d; }
                else
                {
                    int stuck = d - unitSince[u.Id];
                    var a = r.A[u.Owner];
                    if (stuck > a.StuckMax) a.StuckMax = stuck;
                    if (stuck > ThrStuckDays)
                    {
                        if (!atWar) r.StuckPeaceDays++; a.StuckUnitDays++; if (unitStuck.Add(u.Id)) a.StuckUnits++;
                        string why = ClassifyStuck(sim, u, d - orderSince[u.Id]);
                        StuckReason sr; if (!r.StuckReasons.TryGetValue(why, out sr)) { sr = new StuckReason(); r.StuckReasons[why] = sr; }
                        sr.Days++; sr.Units.Add(u.Id); if (stuck > sr.Longest) sr.Longest = stuck;
                    }
                }
            }

            if (d == 0) foreach (var c in st.Countries) r.A[c.Index].Eco.Add(EcoSnap(sim, c));
            if (d % 365 == 364)
            {
                foreach (var c in st.Countries) r.A[c.Index].Eco.Add(EcoSnap(sim, c));
                r.WarsPerYear.Add(warsY); r.TilesPerYear.Add(tilesY); r.RegionsPerYear.Add(regionsY); r.MsPerYear.Add(sw.ElapsedMilliseconds);
                warsY = tilesY = regionsY = 0; sw.Restart();
                foreach (var c in st.Countries) { r.A[c.Index].YearMoney.Add(c.Alive ? c.Money : 0); r.A[c.Index].YearManpower.Add(c.Alive ? c.Manpower : 0); }
            }
        }
        for (int i = 0; i < r.A.Length; i++) r.A[i].Total = sim.FlowTotal[i];
        r.SupplyOutShare = r.UnitDaysAll == 0 ? 0 : (double)r.UnitDaysOut / r.UnitDaysAll;
        r.SupplyOutShareAtWar = r.UnitDaysWar == 0 ? 0 : (double)r.UnitDaysWarOut / r.UnitDaysWar;
        r.AvgSidesAttackers = r.Declared == 0 ? 0 : (double)sidesSum / r.Declared;
        foreach (var line in sim.DebugLog.Take(14)) r.Declarations.Add(line);

        // flags against the thresholds
        foreach (var a in r.A)
        {
            if (a.MaxEnemiesFirst90 > ThrEnemiesVsPlayer) r.Flags.Add(a.Tag + ": " + a.MaxEnemiesFirst90 + " enemy countries at once in the first " + ThrPlayerWindowDays + " days (threshold " + ThrEnemiesVsPlayer + ")");
            if (a.ZeroIncomeMax > ThrZeroIncomeDays) r.Flags.Add(a.Tag + ": income <= 0 for " + a.ZeroIncomeMax + " days in a row (threshold " + ThrZeroIncomeDays + ")");
            if (a.StuckUnits > 0) r.Flags.Add(a.Tag + ": " + a.StuckUnits + " division(s) stuck > " + ThrStuckDays + " days with a move order (longest " + a.StuckMax + ")");
            if (a.NoSupplyStreakMax > ThrNoSupplyDays) r.Flags.Add(a.Tag + ": at war, money available, one war-border region without a supply point for " + a.NoSupplyStreakMax + " days (threshold " + ThrNoSupplyDays + ")");
            if (a.LostInPeace > ThrPeaceLosses) r.Flags.Add(a.Tag + ": " + a.LostInPeace + " divisions destroyed while at peace (threshold " + ThrPeaceLosses + ")");
            if (a.FirstDefeatDay > 0 && a.FirstDefeatDay <= ThrEliminatedDays) r.Flags.Add(a.Tag + ": eliminated on day " + a.FirstDefeatDay + " (first year)");
        }
        foreach (var wt in r.Wars)
            if (wt.Suicidal) r.Flags.Add("P7 suicidal war #" + wt.Id + " " + st.Countries[wt.Declarer].Tag + " -> " + st.Countries[wt.Target].Tag + " (day " + wt.StartDay + "): lost " + wt.Lost + " of " + wt.D0 + " divisions, peak " + wt.PeakOcc + " tiles held (a region-worth is " + regionWorth + ")");
        return r;
    }

    static EcoRow EcoSnap(Simulation sim, CountryState c)
    {
        var e = new EcoRow { Alive = c.Alive };
        if (!c.Alive) return e;
        e.Money = c.Money; e.Net = c.MoneyRate; e.Gross = sim.Flow[c.Index].Revenue; e.Manpower = c.Manpower;
        foreach (var rg in sim.State.Regions) if (rg.Owner == c.Index) { e.Pop += rg.Population; e.Regions++; }
        foreach (var u in sim.State.Units) if (u.Owner == c.Index) e.Units++;
        e.Sp = SupplyPointSystem.CountOf(sim, c.Index);
        foreach (var rg in sim.State.Regions) if (rg.Owner == c.Index)
        {
            e.DevSum += rg.Development;
            foreach (var kv in rg.Buildings) { BuildingDef bd; if (sim.Db.BuildingById.TryGetValue(kv.Key, out bd)) { e.Buildings += kv.Value; e.BuildingValue += bd.CostMoneyFx * kv.Value; } }
        }
        return e;
    }

    // ---- wars: outcomes and the "suicidal war" pathology (P7). Works on events + tile data only, so it also runs on the code before the war evaluation.
    static void TrackWars(GameState st, SeedResult r, int d, int regionWorth)
    {
        foreach (var wt in r.Wars)
        {
            if (wt.EndDay >= 0) continue;
            var w = st.Wars.FirstOrDefault(x => x.Id == wt.Id);
            int age = d + 1 - wt.StartDay;
            if (w != null)
            {
                int occA = 0, occD = 0;
                var att = new bool[st.Countries.Count]; var def = new bool[st.Countries.Count];
                foreach (int x in w.Attackers) att[x] = true;
                foreach (int x in w.Defenders) def[x] = true;
                for (int t = 0; t < st.Tiles.Length; t++)
                {
                    int o = st.Tiles[t].Owner, c = st.Tiles[t].Controller;
                    if (o < 0 || c < 0 || o == c) continue;
                    if (def[o] && att[c]) occA++; else if (att[o] && def[c]) occD++;
                }
                wt.LastOccAtt = occA; wt.LastOccDef = occD;
                if (occA > wt.PeakOcc) wt.PeakOcc = occA;
            }
            else
            {
                wt.EndDay = d + 1;   // the war ended during this tick; the occupation sampled yesterday is the state before the peace reset the tiles
                int diff = wt.LastOccAtt - wt.LastOccDef;
                wt.Outcome = wt.TargetDefeated ? "attacker" : wt.DeclarerDefeated ? "defender" : diff >= regionWorth ? "attacker" : diff <= -regionWorth ? "defender" : "stalemate";
            }
            if (!wt.Finalized && (w == null || age >= ThrSuicideDays))
            {
                wt.Finalized = true;
                wt.LostWindow = wt.Lost;
                wt.Suicidal = wt.D0 > 0 && wt.Lost * 100 > wt.D0 * ThrSuicideLossPercent && wt.PeakOcc < regionWorth;
            }
        }
    }

#if HAS_WAR_EVAL
    // why the AI did not start a war: the first failed condition of every (AI country at peace, neighbour) pair, sampled every 30 days
    static void TallyEvaluations(Simulation sim, SeedResult r)
    {
        var s = sim.State; var adj = WarEvaluation.OwnerAdjacency(sim);
        foreach (var c in s.Countries)
        {
            if (!c.IsAI || !c.Alive || c.Minor) continue;
            var cx = new WarEvaluation.Context(sim, c.Index, adj);
            for (int n = 0; n < s.Countries.Count; n++)
            {
                if (n == c.Index || !s.Countries[n].Alive || cx.BorderTiles[n] == null || sim.Allied(c.Index, n)) continue;
                var ev = WarEvaluation.Evaluate(cx, n);
                string key = ev.Ok ? "ok" : ev.Fail; int k = key.IndexOf(':'); if (k > 0 && !key.StartsWith("not_declarable")) key = key.Substring(0, k);   // not_declarable keeps its reason (treaty, political power, ...)
                int cnt; r.Rejects.TryGetValue(key, out cnt); r.Rejects[key] = cnt + 1;
            }
        }
    }
#endif

    /// <summary>Other borders of `a` (alive neighbours that are neither allied with it nor `enemy`) with no own division within AiWarBorderRadius of them.</summary>
    static int UncoveredOthers(Simulation sim, int a, int enemy)
    {
        var s = sim.State; int n = s.Countries.Count;
        var cx = new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim));
        int uncovered = 0;
        for (int o = 0; o < n; o++)
        {
            if (o == a || o == enemy || cx.BorderTiles[o] == null || !s.Countries[o].Alive || sim.Allied(a, o)) continue;
            var near = cx.Near(o); bool any = false;
            foreach (var u in s.Units) if (u.Owner == a && near[u.Tile]) { any = true; break; }
            if (!any) uncovered++;
        }
        return uncovered;
    }

    static List<int> UncoveredWarBorder(Simulation sim, CountryState c)
    {
        var s = sim.State;
        var list = new List<int>();
        if (SupplyPointSystem.CountOf(sim, c.Index) >= sim.Db.Rules.SupplyPointMaxPerCountry) return list;
        for (int ri = 0; ri < s.Regions.Count; ri++)
        {
            var r = s.Regions[ri];
            if (r.Owner != c.Index || r.Controller != c.Index || r.CityTile < 0) continue;
            if (sim.Cache.SupplyPointAt(r.CityTile) != null || SupplyPointSystem.CountInRegion(sim, ri) >= sim.Db.Rules.SupplyPointMaxPerRegion) continue;
            if (AISystem.IsWarBorderRegion(sim, c.Index, r)) list.Add(ri);
        }
        return list;
    }

    static int EnemyCount(Simulation sim, int country)
    {
        var set = new HashSet<int>();
        foreach (var w in sim.State.Wars)
        {
            if (w.Attackers.Contains(country)) foreach (int e in w.Defenders) set.Add(e);
            else if (w.Defenders.Contains(country)) foreach (int e in w.Attackers) set.Add(e);
        }
        return set.Count;
    }

    // ------------------------------------------------------------------------------------------------ passive human probe
    static List<ProbeResult> Probe(Database db, ScenarioDef sc, MapData map, int days)
    {
        var list = new List<ProbeResult>();
        int n = ScenarioBuilder.Build(db, sc, map).Countries.Count;
        for (int ci = 0; ci < n; ci++)
        {
            var st = ScenarioBuilder.Build(db, sc, map);
            var sim = ScenarioBuilder.StartGame(db, st, sc);
            st.PlayerCountry = ci; st.Countries[ci].IsAI = false;     // a human who does nothing at all (speed-5 AFK is the worst case)
            var p = new ProbeResult { Tag = st.Countries[ci].Tag };
            var seenWars = new HashSet<int>();
            for (int d = 0; d < days; d++)
            {
                sim.Tick();
                int e = EnemyCount(sim, ci);
                if (d < ThrPlayerWindowDays && e > p.MaxEnemies90) p.MaxEnemies90 = e;
                if (e > p.MaxEnemies365) p.MaxEnemies365 = e;
                foreach (var w in st.Wars) if ((w.Defenders.Contains(ci) || w.Attackers.Contains(ci)) && seenWars.Add(w.Id)) p.WarsAgainst365++;
                if (p.Day1War < 0 && e > 0)
                {
                    p.Day1War = d + 1;
                    var w0 = st.Wars.FirstOrDefault(w => w.Attackers.Contains(ci) || w.Defenders.Contains(ci));
                    if (w0 != null) p.Attacker = string.Join(",", (w0.Defenders.Contains(ci) ? w0.Attackers : w0.Defenders).Select(x => st.Countries[x].Tag));
                    var line = sim.DebugLog.LastOrDefault(l => l.Contains("-> " + p.Tag + " "));
                    if (line != null) { int k = line.IndexOf("reason="); p.FirstReason = k >= 0 ? line.Substring(k + 7) : line; }
                }
                if (!st.Countries[ci].Alive && p.DefeatedDay < 0) { p.DefeatedDay = d + 1; break; }
            }
            list.Add(p);
        }
        return list;
    }

    // ------------------------------------------------------------------------------------------------ rendering
    // P3 classifier table: every stuck division-day (order, same tile > ThrStuckDays days, not in battle) is in exactly one row
    static string StuckTable(List<SeedResult> results)
    {
        var sb = new StringBuilder();
        long total = results.Sum(x => x.StuckReasons.Values.Sum(v => v.Days));
        sb.AppendLine("| reason | division-days | share | distinct divisions (sum of seeds) | longest stuck (days) |");
        sb.AppendLine("|---|---|---|---|---|");
        var keys = results.SelectMany(x => x.StuckReasons.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
        foreach (var k in keys)
        {
            long days = 0; int units = 0, longest = 0;
            foreach (var r in results) { StuckReason sr; if (r.StuckReasons.TryGetValue(k, out sr)) { days += sr.Days; units += sr.Units.Count; if (sr.Longest > longest) longest = sr.Longest; } }
            sb.AppendLine("| " + k + " | " + days + " | " + (total == 0 ? "-" : (100.0 * days / total).ToString("0.0") + " %") + " | " + units + " | " + longest + " |");
        }
        sb.AppendLine("| **all** | **" + total + "** | 100 % | | |");
        return sb.ToString();
    }

    static void RenderWars(StringBuilder sb, List<SeedResult> results, int years)
    {
        sb.AppendLine("## Wars: outcomes, winners, suicidal wars (P7)");
        sb.AppendLine();
        sb.AppendLine("Outcome of a war (declarer = attacker): `attacker` if the target was eliminated or, just before the end, the attackers held at least a region-worth more enemy-owned tiles than the defenders; `defender` the same the other way round; `stalemate` otherwise (white peace after a stand-off); `ongoing` = still running when the game ended. Occupation is sampled every day; the peace resets the tiles, so the last sample before the end is used.");
        sb.AppendLine();
        sb.AppendLine("| seed | wars | per year | attacker won | defender won | stalemate | ongoing | median length (days) | futile | costly | suicidal (P7) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        int tw = 0, ta = 0, td = 0, ts = 0, to = 0, tsu = 0, tfu = 0, tco = 0; var lengths = new List<long>();
        foreach (var r in results)
        {
            var w = r.Wars; var ended = w.Where(x => x.EndDay >= 0).ToList();
            var len = ended.Select(x => (long)(x.EndDay - x.StartDay)).ToList(); lengths.AddRange(len);
            int a = w.Count(x => x.Outcome == "attacker"), dd = w.Count(x => x.Outcome == "defender"), s = w.Count(x => x.Outcome == "stalemate"), o = w.Count(x => x.EndDay < 0), su = w.Count(x => x.Suicidal);
            int fu = w.Count(x => x.Finalized && x.PeakOcc < r.RegionWorth), co = w.Count(x => x.Finalized && x.D0 > 0 && x.Lost * 100 > x.D0 * ThrSuicideLossPercent);
            tw += w.Count; ta += a; td += dd; ts += s; to += o; tsu += su; tfu += fu; tco += co;
            sb.AppendLine("| " + r.Seed + " | " + w.Count + " | " + string.Join(" / ", r.WarsPerYear) + " | " + a + " | " + dd + " | " + s + " | " + o + " | " + (len.Count == 0 ? "-" : Median(len).ToString()) + " | " + fu + " | " + co + " | " + su + " |");
        }
        sb.AppendLine("| **all** | **" + tw + "** | " + (results.Count == 0 ? "-" : ((double)tw / (results.Count * years)).ToString("0.00")) + " | " + ta + " | " + td + " | " + ts + " | " + to + " | " + (lengths.Count == 0 ? "-" : Median(lengths).ToString()) + " | " + tfu + " | " + tco + " | **" + tsu + "** |");
        sb.AppendLine();
        sb.AppendLine("Futile = the attackers never held a region-worth (average tiles per region) of enemy-owned tiles; costly = the declarer lost more than " + ThrSuicideLossPercent + " % of its divisions inside the " + ThrSuicideDays + "-day window (both only for wars whose window is complete). Suicidal (P7) = futile AND costly.");
        sb.AppendLine();

        sb.AppendLine("Who won: per country as declarer (attacker won / stalemate / defender won) and as target (defended successfully = `defender` outcome / stalemate / lost = `attacker` outcome), all seeds together.");
        sb.AppendLine();
        sb.AppendLine("| country | declared: won / stalemate / lost | targeted: held / stalemate / lost |");
        sb.AppendLine("|---|---|---|");
        var tags = results[0].A.Select(x => x.Tag).ToList();
        for (int i = 0; i < tags.Count; i++)
        {
            var asDecl = results.SelectMany(r => r.Wars).Where(x => x.Declarer == i && x.EndDay >= 0).ToList();
            var asTarget = results.SelectMany(r => r.Wars).Where(x => x.Target == i && x.EndDay >= 0).ToList();
            if (asDecl.Count + asTarget.Count == 0) continue;
            sb.AppendLine("| " + tags[i] + " | " + asDecl.Count(x => x.Outcome == "attacker") + " / " + asDecl.Count(x => x.Outcome == "stalemate") + " / " + asDecl.Count(x => x.Outcome == "defender")
                + " | " + asTarget.Count(x => x.Outcome == "defender") + " / " + asTarget.Count(x => x.Outcome == "stalemate") + " / " + asTarget.Count(x => x.Outcome == "attacker") + " |");
        }
        sb.AppendLine();
        sb.AppendLine("Only wars that ended inside the game are counted in the country table.");
        sb.AppendLine();

        sb.AppendLine("Every war (seed: day, declarer -> target, outcome, length, losses of the declarer inside the window / divisions at declaration, peak enemy-owned tiles held by the attackers):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var r in results)
            foreach (var x in r.Wars)
                sb.AppendLine("s" + r.Seed + " d" + x.StartDay + " " + r.A[x.Declarer].Tag + "->" + r.A[x.Target].Tag + " " + x.Outcome + (x.EndDay >= 0 ? " " + (x.EndDay - x.StartDay) + "d" : "") + " lost " + (x.Finalized ? x.LostWindow : x.Lost) + "/" + x.D0 + " peak " + x.PeakOcc + (x.Suicidal ? "  SUICIDAL" : ""));
        if (tw == 0) sb.AppendLine("(no wars)");
        sb.AppendLine("```");
        sb.AppendLine();

        var rej = new Dictionary<string, int>();
        foreach (var r in results) foreach (var kv in r.Rejects) { int c; rej.TryGetValue(kv.Key, out c); rej[kv.Key] = c + kv.Value; }
        if (rej.Count > 0)
        {
            sb.AppendLine("Why the AI did not declare (first failed condition of the war evaluation for every AI country at peace and every neighbour it is not allied with, sampled every 30 days, all seeds; `ok` = all conditions held at that moment):");
            sb.AppendLine();
            sb.AppendLine("| first failed condition | samples |");
            sb.AppendLine("|---|---|");
            foreach (var kv in rej.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal)) sb.AppendLine("| " + kv.Key + " | " + kv.Value + " |");
            sb.AppendLine();
        }
    }

    // ---- who starts wars, the concentration plan, uncovered borders, repeated wars
    static void RenderAttackers(StringBuilder sb, List<SeedResult> results, int years)
    {
        sb.AppendLine("## Attackers and the concentration plan");
        sb.AppendLine();
        sb.AppendLine("Uncovered = other borders (neighbours that are neither allied nor the enemy) with no own division within the border radius at the moment of the declaration; for the declarer the war evaluation makes this 0 by construction, so a non-zero value is a bug. Target uncovered is informational (how often the victim has an empty border). Repeat = a war of the same declarer -> target pair that started within 400 days after the previous one in the same game.");
        sb.AppendLine();
        sb.AppendLine("| seed | wars | wars per year | distinct attackers | plans started | plan country-days | wars from a plan | declarer with an uncovered border | target with an uncovered border | repeat wars (<= 400 d / all) | stuck division-days at peace (P3 part) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        var all = new SortedSet<string>(StringComparer.Ordinal); int tw = 0, tp = 0, tpd = 0, tpw = 0, tdu = 0, ttu = 0, trs = 0, tra = 0;
        foreach (var r in results)
        {
            var att = new SortedSet<string>(r.Wars.Select(x => r.A[x.Declarer].Tag), StringComparer.Ordinal); foreach (var t in att) all.Add(t);
            int du = r.Wars.Count(x => x.DeclarerUncovered > 0), tu = r.Wars.Count(x => x.TargetUncovered > 0);
            int rs = r.Wars.Count(x => x.RepeatOfPair > 0 && x.RepeatOfPair <= 400), ra = r.Wars.Count(x => x.RepeatOfPair > 0);
            tw += r.Wars.Count; tp += r.PlansStarted; tpd += r.PlanDays; tpw += r.PlanWarsFromPlan; tdu += du; ttu += tu; trs += rs; tra += ra;
            sb.AppendLine("| " + r.Seed + " | " + r.Wars.Count + " | " + string.Join(" / ", r.WarsPerYear) + " | " + att.Count + " (" + string.Join(",", att) + ") | " + r.PlansStarted + " | " + r.PlanDays + " | " + r.PlanWarsFromPlan + " | " + du + " | " + tu + " | " + rs + " / " + ra + " | " + r.StuckPeaceDays + " |");
        }
        sb.AppendLine("| **all** | **" + tw + "** | " + (results.Count == 0 ? "-" : ((double)tw / (results.Count * years)).ToString("0.00")) + " | **" + all.Count + "** (" + string.Join(",", all) + ") | " + tp + " | " + tpd + " | " + tpw + " | " + tdu + " | " + ttu + " | " + trs + " / " + tra + " | " + results.Sum(x => x.StuckPeaceDays) + " |");
        sb.AppendLine();
    }

    // ---- conquests: how wars end, regions that changed owner, land rush
    static void RenderConquests(StringBuilder sb, List<SeedResult> results, int years)
    {
        sb.AppendLine("## Conquests: war score, peace deals, regions that changed owner");
        sb.AppendLine();
        sb.AppendLine("A region change = a `RegionOwnerChanged` event (peace deal or capitulation). Target for an all-AI world: 0.2 - 1 region changes per game year. 'Deal' = peace deal with regions, 'white' = bilateral white peace. 'Biggest gain' = most regions one country gained in one game year (land rush if high).");
        sb.AppendLine();
        sb.AppendLine("| seed | wars | deals | white peaces | capitulations | regions changed | per year | countries that gained | biggest gain (one country, one year) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
        int tw = 0, td = 0, tp = 0, tc = 0, tr = 0; var gainers = new SortedSet<string>(StringComparer.Ordinal); int big = 0;
        foreach (var r in results)
        {
            var g = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var m in r.RegionMoves) { int k = m.IndexOf("-> "); g.Add(m.Substring(k + 3, 3)); }
            foreach (var t in g) gainers.Add(t);
            int bg = r.GainsPerCountryYear.Count == 0 ? 0 : r.GainsPerCountryYear.Values.Max(); if (bg > big) big = bg;
            tw += r.Wars.Count; td += r.Deals; tp += r.WhitePeaces; tc += r.Capitulations; tr += r.RegionMoves.Count;
            sb.AppendLine("| " + r.Seed + " | " + r.Wars.Count + " | " + r.Deals + " | " + r.WhitePeaces + " | " + r.Capitulations + " | " + r.RegionMoves.Count + " | " + ((double)r.RegionMoves.Count / years).ToString("0.00") + " | " + g.Count + " (" + string.Join(",", g) + ") | " + bg + " |");
        }
        sb.AppendLine("| **all** | " + tw + " | " + td + " | " + tp + " | " + tc + " | **" + tr + "** | **" + (results.Count == 0 ? "-" : ((double)tr / (results.Count * years)).ToString("0.00")) + "** | " + gainers.Count + " (" + string.Join(",", gainers) + ") | " + big + " |");
        sb.AppendLine();
        sb.AppendLine("Every region change (seed: day, old owner -> new owner, region, how):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var r in results) foreach (var m in r.RegionMoves) sb.AppendLine("s" + r.Seed + " " + m);
        if (tr == 0) sb.AppendLine("(none)");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("Every deal (war, final scores attacker:defender):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var r in results) foreach (var l in r.DealLines) sb.AppendLine("s" + r.Seed + " " + l);
        if (td == 0) sb.AppendLine("(none)");
        sb.AppendLine("```");
        sb.AppendLine();
    }

    // ---- economy: targets (report top), treasuries, manpower pool, peace income, tiny countries, side effects
    const double ThrTreasuryMonths = 12;      // T1: median treasury below this many months of (gross) income at the checkpoints
    const int ThrPeaceZeroDays = 60;          // T3: income <= 0 for more than this many days in a row, in peace
    const double ThrManpowerShare = 0.02;     // T2: manpower pool as a share of population, upper bound at the checkpoints (stated target)

    static double Months(EcoRow e) { return e.Gross <= 0 ? double.NaN : (double)e.Money / e.Gross / (365.0 / 12.0); }
    static double MonthsOrBig(EcoRow e) { double m = Months(e); return double.IsNaN(m) ? (e.Money > 0 ? 9999 : 0) : m; }
    static double Pct(List<double> v, double p) { if (v.Count == 0) return double.NaN; var s = v.OrderBy(x => x).ToList(); return s[Math.Min(s.Count - 1, (int)(p * s.Count))]; }
    static string F(double v, string f = "0.0") { return double.IsNaN(v) ? "-" : v.ToString(f); }
    static EcoRow EcoAt(SeedResult r, int c, int y) { var l = r.A[c].Eco; return y < l.Count && l[y].Alive ? l[y] : null; }

    static void RenderEconomy(StringBuilder sb, Database db, List<SeedResult> results, int years)
    {
        var rl = db.Rules;
        var cps = new List<int>(); foreach (int y in new[] { 5, 10, 20 }) if (y <= years) cps.Add(y); if (!cps.Contains(years)) cps.Add(years);
        int nc = results[0].A.Length;
        double brokeLine = rl.SupplyPointCostMoney * Fx.One;   // "broke" = cannot pay one supply point

        sb.AppendLine("## Economy targets (targetGameYears = " + rl.TargetGameYears + ", this run = " + years + " years x " + results.Count + " seeds)");
        sb.AppendLine();
        int detailStart = sb.Length;   // the target summary is inserted here at the end: results first, evidence below
        sb.AppendLine("Assumption: \"balanced for the length of a game\" = a full playthrough of `rules.json targetGameYears` years. Income = gross money per day (net rate + all money upkeep, before it reaches the treasury); months = treasury / (gross income x 365/12). Checkpoints are year-ends.");
        sb.AppendLine();

        // T1
        bool t1ok = true; var overCountries = new SortedSet<string>(StringComparer.Ordinal);
        sb.AppendLine("### T1 treasury: median below " + ThrTreasuryMonths + " months of income");
        sb.AppendLine();
        sb.AppendLine("| year | median months (all countries x seeds) | p90 | (country, seed) cases over " + ThrTreasuryMonths + " | countries whose own median over seeds is over " + ThrTreasuryMonths + " | result |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (int y in cps)
        {
            var all = new List<double>(); int over = 0; var oc = new List<string>();
            for (int c = 0; c < nc; c++)
            {
                var vs = new List<double>();
                foreach (var r in results) { var e = EcoAt(r, c, y); if (e != null) vs.Add(MonthsOrBig(e)); }
                foreach (double m in vs) { all.Add(m); if (m > ThrTreasuryMonths) over++; }
                if (vs.Count > 0) { double med = Pct(vs, 0.5); if (med > ThrTreasuryMonths) { oc.Add(results[0].A[c].Tag + " " + F(med)); overCountries.Add(results[0].A[c].Tag); } }
            }
            double medAll = Pct(all, 0.5); bool ok = medAll < ThrTreasuryMonths; if (!ok) t1ok = false;
            sb.AppendLine("| " + y + " | " + F(medAll) + " | " + F(Pct(all, 0.9)) + " | " + over + " of " + all.Count + " | " + (oc.Count == 0 ? "-" : string.Join(", ", oc)) + " | " + (ok ? "PASS" : "**FAIL**") + " |");
        }
        sb.AppendLine();

        // T2
        sb.AppendLine("### T2 manpower pool: at most " + (ThrManpowerShare * 100).ToString("0.0") + " % of the country's population (rules `manpowerPoolCapShare` = " + (rl.ManpowerPoolCapShare * 100).ToString("0.0") + " %, 0 = no cap)");
        sb.AppendLine();
        sb.AppendLine("| year | median share | max share (country, seed) | cases over target | result |");
        sb.AppendLine("|---|---|---|---|---|");
        bool t2ok = true;
        for (int y = 1; y <= years; y++)
        {
            var sh = new List<double>(); double mx = 0; string who = "-"; int over = 0;
            foreach (var r in results) for (int c = 0; c < nc; c++) { var e = EcoAt(r, c, y); if (e == null || e.Pop <= 0) continue; double v = (double)e.Manpower / e.Pop; sh.Add(v); if (v > mx) { mx = v; who = r.A[c].Tag + " s" + r.Seed; } if (v > ThrManpowerShare) over++; }
            bool ok = over == 0; if (!ok) t2ok = false;   // every year-end counts
            if (cps.Contains(y) || y <= 3 || !ok) sb.AppendLine("| " + y + " | " + F(Pct(sh, 0.5) * 100, "0.00") + " % | " + F(mx * 100, "0.00") + " % (" + who + ") | " + over + " | " + (ok ? "PASS" : "**FAIL**") + " |");
        }
        sb.AppendLine();

        // T3 + T4
        sb.AppendLine("### T3 income <= 0 in peace for more than " + ThrPeaceZeroDays + " days in a row; T4 economic collapse");
        sb.AppendLine();
        sb.AppendLine("| country | longest peace streak of income <= 0 (max over seeds, days) | seeds over " + ThrPeaceZeroDays + " | peace days with income <= 0 (sum over seeds) | days with negative treasury (sum) | longest streak incl. war (days) |");
        sb.AppendLine("|---|---|---|---|---|---|");
        bool t3ok = true;
        for (int c = 0; c < nc; c++)
        {
            int mxs = results.Max(r => r.A[c].PeaceZeroMax), ov = results.Count(r => r.A[c].PeaceZeroMax > ThrPeaceZeroDays), days = results.Sum(r => r.A[c].PeaceZeroDays), neg = results.Sum(r => r.A[c].MoneyNegativeDays), any = results.Max(r => r.A[c].ZeroIncomeMax);
            if (ov > 0) t3ok = false;
            string tag = results[0].A[c].Tag;
            if (mxs > 0 || neg > 0 || tag == "TNR" || any > ThrPeaceZeroDays) sb.AppendLine("| " + tag + (tag == "TNR" ? " (checked specifically)" : "") + " | " + mxs + " | " + ov + " | " + days + " | " + neg + " | " + any + " |");
        }
        sb.AppendLine();
        var elim = new List<string>(); bool t4ok = true;
        foreach (var r in results) foreach (var a in r.A) if (a.FirstDefeatDay > 0) { bool eco = a.DefeatedAtWar == 0 || a.DefeatedMoney < 0; if (eco) t4ok = false; elim.Add("seed " + r.Seed + " " + a.Tag + " day " + a.FirstDefeatDay + (a.DefeatedAtWar == 1 ? " (at war" : " (NOT at war") + ", treasury " + a.DefeatedMoney / Fx.One + (eco ? ", ECONOMIC?" : "") + ")"); }
        sb.AppendLine("Eliminated countries: " + (elim.Count == 0 ? "none" : string.Join("; ", elim)) + ". An elimination counts as economic collapse if the country was not at war that day or had a negative treasury.");
        sb.AppendLine();

        // T5 small countries
        sb.AppendLine("### T5 small countries: \"broke\" = year-end treasury below the price of one supply point (" + rl.SupplyPointCostMoney + ")");
        sb.AppendLine();
        sb.AppendLine("| country | start population | start regions | median treasury (year-ends, seeds) | share of year-ends broke | median net income/day | median gross income/day | median months at last year |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|");
        var order = Enumerable.Range(0, nc).OrderBy(c => results[0].A[c].Eco[0].Pop).ToList();
        int brokeCountries = 0;
        foreach (int c in order)
        {
            var rows = new List<EcoRow>(); foreach (var r in results) for (int y = 1; y < r.A[c].Eco.Count; y++) if (r.A[c].Eco[y].Alive) rows.Add(r.A[c].Eco[y]);
            if (rows.Count == 0) continue;
            double brokeShare = (double)rows.Count(e => e.Money < brokeLine) / rows.Count; bool perm = brokeShare >= 0.5; if (perm) brokeCountries++;
            var lastMonths = new List<double>(); foreach (var r in results) { var e = EcoAt(r, c, years); if (e != null) { double m = Months(e); if (!double.IsNaN(m)) lastMonths.Add(m); } }
            sb.AppendLine("| " + results[0].A[c].Tag + " | " + results[0].A[c].Eco[0].Pop + " | " + results[0].A[c].Eco[0].Regions + " | " + F(Pct(rows.Select(e => (double)e.Money / Fx.One).ToList(), 0.5), "0") + " | " + (brokeShare * 100).ToString("0") + " %" + (perm ? " **BROKE**" : "") + " | " + F(Pct(rows.Select(e => (double)e.Net / Fx.One).ToList(), 0.5), "0.0") + " | " + F(Pct(rows.Select(e => (double)e.Gross / Fx.One).ToList(), 0.5), "0.0") + " | " + F(Pct(lastMonths, 0.5)) + " |");
        }
        sb.AppendLine();
        sb.AppendLine("Countries broke at half of their year-ends or more: " + brokeCountries + ".");
        sb.AppendLine();

        // where the money and the people go
        sb.AppendLine("### Where the money and the people go (summed over all seeds and years, per country share of revenue)");
        sb.AppendLine();
        sb.AppendLine("Revenue = tile and building yields. Sinks: division / building / supply point upkeep, treasury overflow (the leak above " + rl.TreasuryFreeMonths + " months of revenue). 'Kept' = what is left for purchases (buildings, recruits, supply points, roads) and savings. Manpower: intake = recruits + barracks, upkeep = people the divisions cost, trim = cut at the pool cap.");
        sb.AppendLine();
        sb.AppendLine("| country | revenue / day (mean) | division upkeep | building upkeep | supply point upkeep | overflow lost | kept | manpower intake / day | manpower upkeep | trimmed at the cap |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        var tot = new EconomyFlow(); int totalDays = years * 365;
        for (int c = 0; c < nc; c++)
        {
            var t = new EconomyFlow(); foreach (var r in results) t.Add(r.A[c].Total);
            tot.Add(t);
            if (t.Revenue <= 0) continue;
            double rev = t.Revenue;
            sb.AppendLine("| " + results[0].A[c].Tag + " | " + F(rev / Fx.One / (totalDays * results.Count), "0.0") + " | " + (t.UnitUpkeep / rev * 100).ToString("0") + " % | " + (t.BuildingUpkeep / rev * 100).ToString("0") + " % | " + (t.SupplyUpkeep / rev * 100).ToString("0") + " % | " + (t.Overflow / rev * 100).ToString("0") + " % | " + ((rev - t.MoneyUpkeep - t.Overflow) / rev * 100).ToString("0") + " % | " + F((double)t.ManpowerIntake / (totalDays * results.Count), "0") + " | " + (t.ManpowerIntake == 0 ? 0 : t.ManpowerUpkeep * 100.0 / t.ManpowerIntake).ToString("0.0") + " % of intake | " + (t.ManpowerIntake == 0 ? 0 : t.ManpowerTrim * 100.0 / t.ManpowerIntake).ToString("0") + " % of intake |");
        }
        if (tot.Revenue > 0)
        {
            double rev = tot.Revenue;
            sb.AppendLine("| **all** | | " + (tot.UnitUpkeep / rev * 100).ToString("0.0") + " % | " + (tot.BuildingUpkeep / rev * 100).ToString("0.0") + " % | " + (tot.SupplyUpkeep / rev * 100).ToString("0.0") + " % | **" + (tot.Overflow / rev * 100).ToString("0.0") + " %** | " + ((rev - tot.MoneyUpkeep - tot.Overflow) / rev * 100).ToString("0.0") + " % | | " + (tot.ManpowerIntake == 0 ? 0 : tot.ManpowerUpkeep * 100.0 / tot.ManpowerIntake).ToString("0.0") + " % | " + (tot.ManpowerIntake == 0 ? 0 : tot.ManpowerTrim * 100.0 / tot.ManpowerIntake).ToString("0") + " % |");
        }
        sb.AppendLine();

        // Target summary (goes to the top of the section)
        var sum = new StringBuilder();
        sum.AppendLine("### Target summary");
        sum.AppendLine();
        sum.AppendLine("| target | result |");
        sum.AppendLine("|---|---|");
        sum.AppendLine("| T1 median treasury below " + ThrTreasuryMonths + " months of income at years " + string.Join(", ", cps) + " | " + (t1ok ? "PASS" : "**FAIL**") + (overCountries.Count > 0 ? " (countries over " + ThrTreasuryMonths + " months at some checkpoint: " + string.Join(", ", overCountries) + ")" : "") + " |");
        sum.AppendLine("| T2 manpower pool at most " + (ThrManpowerShare * 100).ToString("0.0") + " % of population at every year-end | " + (t2ok ? "PASS" : "**FAIL**") + " |");
        sum.AppendLine("| T3 no peace streak of income <= 0 over " + ThrPeaceZeroDays + " days (TNR included) | " + (t3ok ? "PASS" : "**FAIL**") + " |");
        sum.AppendLine("| T4 nobody eliminated by economic collapse | " + (t4ok ? "PASS" : "**FAIL**") + " |");
        sum.AppendLine("| T5 countries permanently broke (reported, not a pass/fail) | " + brokeCountries + " |");
        sum.AppendLine();
        sb.Insert(detailStart, sum.ToString());

        // Side effects
        sb.AppendLine("### Side effects (same runs)");
        sb.AppendLine();
        int totWars = results.Sum(r => r.Wars.Count), totMoves = results.Sum(r => r.RegionMoves.Count);
        sb.AppendLine("Wars per year: " + ((double)totWars / (results.Count * years)).ToString("0.00") + " (" + totWars + " in total); regions that changed owner per year: " + ((double)totMoves / (results.Count * years)).ToString("0.00") + " (" + totMoves + "); divisions destroyed: " + results.Sum(r => r.A.Sum(a => a.Lost)) + "; supply points built: " + results.Sum(r => r.A.Sum(a => a.SpBuilt)) + "; countries eliminated: " + results.Sum(r => r.A.Count(a => a.FirstDefeatDay > 0)) + ".");
        sb.AppendLine();
        sb.AppendLine("| year | wars started (mean over seeds) | divisions alive (sum over countries, mean over seeds) | supply points alive | buildings per country (median) | building value per country (median, money) | development levels per country (median) | treasury, median country | gross income/day, median country | net income/day, median country | countries with net income <= 0 (mean over seeds) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        for (int y = 1; y <= years; y++)
        {
            if (!(y <= 3 || y % 5 == 0 || y == years)) continue;
            double wars = results.Average(r => y - 1 < r.WarsPerYear.Count ? r.WarsPerYear[y - 1] : 0);
            double div = results.Average(r => r.A.Sum(a => a.Eco.Count > y && a.Eco[y].Alive ? a.Eco[y].Units : 0)), sp = results.Average(r => r.A.Sum(a => a.Eco.Count > y && a.Eco[y].Alive ? a.Eco[y].Sp : 0));
            var rows = results.SelectMany(r => r.A.Where(a => a.Eco.Count > y && a.Eco[y].Alive).Select(a => a.Eco[y])).ToList();
            double neg = results.Average(r => r.A.Count(a => a.Eco.Count > y && a.Eco[y].Alive && a.Eco[y].Net <= 0));
            sb.AppendLine("| " + y + " | " + F(wars) + " | " + F(div, "0") + " | " + F(sp, "0") + " | " + F(Pct(rows.Select(e => (double)e.Buildings).ToList(), 0.5), "0") + " | " + F(Pct(rows.Select(e => (double)e.BuildingValue / Fx.One).ToList(), 0.5), "0") + " | " + F(Pct(rows.Select(e => (double)e.DevSum).ToList(), 0.5), "0") + " | " + F(Pct(rows.Select(e => (double)e.Money / Fx.One).ToList(), 0.5), "0") + " | " + F(Pct(rows.Select(e => (double)e.Gross / Fx.One).ToList(), 0.5), "0.0") + " | " + F(Pct(rows.Select(e => (double)e.Net / Fx.One).ToList(), 0.5), "0.0") + " | " + F(neg) + " |");
        }
        sb.AppendLine();
    }

    static long Median(List<long> v) { if (v.Count == 0) return 0; var s = v.OrderBy(x => x).ToList(); return s[s.Count / 2]; }

    static string Render(Database db, ScenarioDef sc, List<SeedResult> results, List<List<ProbeResult>> probes, int years, int probeDays, ulong baseSeed)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Balance report");
        sb.AppendLine();
        sb.AppendLine("Generated by `Tools/headless/BalanceReport.cs` (`bash Tools/headless/run_tests.sh balance`). Scenario `zemlya`, " + results.Count + " seeds x " + years + " game years, all countries AI. Base seed " + baseSeed + ", seed i = base + i x 7919.");
        sb.AppendLine("Money in whole units, manpower in people. 'Lost' = divisions destroyed (combat or out-of-supply attrition); 'disbanded' = divisions removed because the country capitulated.");
        sb.AppendLine();
        RenderEconomy(sb, db, results, years);
        sb.AppendLine("## Pathology thresholds (fixed before any fix)");
        sb.AppendLine();
        sb.AppendLine("| # | Pathology | Threshold |");
        sb.AppendLine("|---|---|---|");
        sb.AppendLine("| P1 | Too many simultaneous enemies for one country (also for a passive player) | more than " + ThrEnemiesVsPlayer + " distinct enemy countries at once within the first " + ThrPlayerWindowDays + " days |");
        sb.AppendLine("| P2 | Dead economy | money income <= 0 for more than " + ThrZeroIncomeDays + " days in a row (alive country) |");
        sb.AppendLine("| P3 | Divisions stuck | a move order but the same tile for more than " + ThrStuckDays + " days, not in battle |");
        sb.AppendLine("| P4 | AI ignores supply points | AI at war for " + ThrNoSupplyDays + "+ days, money >= 2 x point cost, and one specific own war-border region (next to an enemy-held tile) stays without a supply point for more than " + ThrNoSupplyDays + " days although limits allow one (weekly samples) |");
        sb.AppendLine("| P5 | Early elimination | any country eliminated within the first " + ThrEliminatedDays + " days |");
        sb.AppendLine("| P6 | Peacetime attrition (added after the first run, see analysis) | more than " + ThrPeaceLosses + " divisions destroyed while their country was at peace (nothing to fight: out-of-supply starvation) |");
        sb.AppendLine("| P7 | Suicidal war (added with the AI war evaluation) | an AI-declared war in which the declarer loses more than " + ThrSuicideLossPercent + " % of its divisions (counted at the declaration) within " + ThrSuicideDays + " days (or until the war ends) and never holds a region-worth (average tiles per region) of enemy-owned tiles |");
        sb.AppendLine();

        sb.AppendLine("## Summary per seed");
        sb.AppendLine();
        sb.AppendLine("| seed | first war (day) | wars/year | tiles changed hands/year | regions annexed/year | out of supply (all / at war) | stuck division-days (P3) | eliminated | s per game year | flags |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var r in results)
            sb.AppendLine("| " + r.Seed + " | " + (r.FirstWarDay < 0 ? "none" : "day " + r.FirstWarDay + ": " + r.FirstWar) + " | " + string.Join(" / ", r.WarsPerYear) + " | " + string.Join(" / ", r.TilesPerYear)
                + " | " + string.Join(" / ", r.RegionsPerYear) + " | " + (r.SupplyOutShare * 100).ToString("0.0") + "% / " + (r.SupplyOutShareAtWar * 100).ToString("0.0") + "%" + " | " + r.A.Sum(x => x.StuckUnitDays)
                + " | " + (r.Defeated.Count == 0 ? "-" : string.Join("; ", r.Defeated)) + " | " + string.Join(" / ", r.MsPerYear.Select(m => (m / 1000.0).ToString("0.0"))) + " | " + r.Flags.Count + " |");
        sb.AppendLine();
        sb.AppendLine("Wars/year, tiles/year and s/year list years 1..N. 'Tiles changed hands' counts every controller change (also the reset after a white peace and annexation of whole regions).");
        sb.AppendLine();

        sb.AppendLine("## P3 stuck divisions by reason");
        sb.AppendLine();
        sb.AppendLine("Every stuck division-day (the division has an order, did not change tile for more than " + ThrStuckDays + " days, is not in battle) is counted once, under the FIRST matching reason. Sum of " + results.Count + " seeds x " + years + " years. Longest = the longest streak (days) that was in this reason on one of its days.");
        sb.AppendLine();
        sb.Append(StuckTable(results));
        sb.AppendLine();
        RenderWars(sb, results, years);
        RenderAttackers(sb, results, years);
        RenderConquests(sb, results, years);

        foreach (var r in results)
        {
            sb.AppendLine("## Seed " + r.Seed + " (scenario seed " + r.ScenarioSeed + ")");
            sb.AppendLine();
            sb.AppendLine("Wars declared " + r.Declared + " (" + r.Cascades + " of them pulled allies in, " + r.Joined + " join events); average attacker side size " + r.AvgSidesAttackers.ToString("0.00") + ".");
            sb.AppendLine();
            sb.AppendLine("| country | wars attacked / defended | divisions lost (in peace) | disbanded | supply points built | money min / med / max | manpower min / med / max | longest zero-income | stuck divisions | max enemies d1-90 |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
            foreach (var a in r.A)
            {
                sb.AppendLine("| " + a.Tag + " | " + a.WarsAttacked + " / " + a.WarsDefended + " | " + a.Lost + " (" + a.LostInPeace + ") | " + a.Disbanded + " | " + a.SpBuilt
                    + " | " + a.YearMoney.Min() / Fx.One + " / " + Median(a.YearMoney) / Fx.One + " / " + a.YearMoney.Max() / Fx.One
                    + " | " + a.YearManpower.Min() + " / " + Median(a.YearManpower) + " / " + a.YearManpower.Max()
                    + " | " + a.ZeroIncomeMax + " d | " + a.StuckUnits + " (max " + a.StuckMax + " d) | " + a.MaxEnemiesFirst90 + " |");
            }
            sb.AppendLine();
            sb.AppendLine("Money / manpower min, median, max are over the " + years + " year-end values of that country.");
            sb.AppendLine();
            sb.AppendLine("First war declarations (with the AI reason string and both sides after alliances joined):");
            sb.AppendLine();
            sb.AppendLine("```");
            foreach (var l in r.Declarations) sb.AppendLine(l);
            if (r.Declarations.Count == 0) sb.AppendLine("(no wars)");
            sb.AppendLine("```");
            sb.AppendLine();
            if (r.Flags.Count > 0) { sb.AppendLine("**Flags (thresholds above):**"); sb.AppendLine(); foreach (var f in r.Flags) sb.AppendLine("- " + f); sb.AppendLine(); }
            else { sb.AppendLine("No threshold exceeded."); sb.AppendLine(); }
        }

        sb.AppendLine("## Passive-player probe (\"everyone attacks me\")");
        sb.AppendLine();
        sb.AppendLine("Each country in turn is a human who issues no command at all (`IsAI = false`), " + probeDays + " days. This is the closest headless model of a player who is looking at the map at speed 5. Per cell: first day a country is at war with them / enemy countries at once in the first " + ThrPlayerWindowDays + " days (E90) / most enemies at once in the whole probe (E) / wars they were part of.");
        sb.AppendLine();
        sb.Append("| country |");
        for (int i = 0; i < probes.Count; i++) sb.Append(" seed " + i + " |");
        sb.AppendLine();
        sb.Append("|---|");
        for (int i = 0; i < probes.Count; i++) sb.Append("---|");
        sb.AppendLine();
        int nc = probes[0].Count;
        for (int c = 0; c < nc; c++)
        {
            sb.Append("| " + probes[0][c].Tag + " |");
            foreach (var pr in probes)
            {
                var p = pr[c];
                sb.Append(" " + (p.Day1War < 0 ? "no war" : "d" + p.Day1War + " by " + p.Attacker) + "; E90=" + p.MaxEnemies90 + ", E=" + p.MaxEnemies365 + ", wars " + p.WarsAgainst365 + (p.DefeatedDay > 0 ? ", **eliminated d" + p.DefeatedDay + "**" : "") + " |");
            }
            sb.AppendLine();
        }
        sb.AppendLine();
        int over = probes.Sum(pr => pr.Count(p => p.MaxEnemies90 > ThrEnemiesVsPlayer));
        int total = probes.Sum(pr => pr.Count);
        sb.AppendLine("P1 for a passive player: " + over + " of " + total + " (country, seed) cases exceed " + ThrEnemiesVsPlayer + " simultaneous enemies in the first " + ThrPlayerWindowDays + " days.");
        int early = probes.Sum(pr => pr.Count(p => p.Day1War >= 0));
        sb.AppendLine("Passive players attacked at all within " + probeDays + " days: " + early + " of " + total + ". Median first-war day (of those attacked): "
            + (early == 0 ? "-" : probes.SelectMany(pr => pr).Where(p => p.Day1War >= 0).Select(p => (long)p.Day1War).OrderBy(x => x).ElementAt(early / 2).ToString()) + ".");
        sb.AppendLine();
        sb.AppendLine("First-war reasons seen in the probe (first 20 distinct):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var l in probes.SelectMany(pr => pr).Where(p => p.Day1War >= 0).Select(p => p.Tag + " <- " + p.Attacker + ": " + p.FirstReason).Distinct().Take(20)) sb.AppendLine(l);
        sb.AppendLine("```");
        sb.AppendLine();

        string notes = Path.Combine("Tools", "headless", "balance_notes.md");
        if (File.Exists(notes)) { sb.AppendLine("---"); sb.AppendLine(); sb.AppendLine(File.ReadAllText(notes)); }
        return sb.ToString();
    }
}
