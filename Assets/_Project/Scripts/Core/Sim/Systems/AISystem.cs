using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// MVP AI. Each AI country "thinks" every AiThinkIntervalDays (staggered by index so the cost is spread)
    /// and issues the same commands a player would. Military orders are reissued every 2 days during war.
    /// Replace piece by piece later (utility AI, front lines, strategic goals).
    /// </summary>
    public sealed class AISystem : ISimSystem
    {
        static readonly string[] EconomyPriority = { "civilian_industry", "military_industry", "market", "university", "farm" };

        public void Tick(Simulation sim)
        {
            var s = sim.State;
            int interval = sim.Db.Rules.AiThinkIntervalDays;
            foreach (var c in s.Countries)
            {
                if (!c.IsAI || !c.Alive) continue;
                if ((s.Tick + c.Index) % interval == 0) ThinkEconomy(sim, c);
                if (sim.IsAtAnyWar(c.Index) && (s.Tick + c.Index) % 2 == 0) ThinkWar(sim, c);
                if ((s.Tick + c.Index) % 30 == 0) ThinkDiplomacy(sim, c);
            }
        }

        // ------------------------------------------------------------------ economy, research, focus, army size
        void ThinkEconomy(Simulation sim, CountryState c)
        {
            var db = sim.Db; var s = sim.State;

            // research: fill free slots with the cheapest available tech of the lowest era
            int used = 0; foreach (var slot in c.Research) if (slot.Tech != null) used++;
            while (used < c.ResearchSlots)
            {
                TechDef best = null;
                foreach (var t in db.Techs)
                    if (ResearchSystem.CanResearch(sim, c, t) && (best == null || t.Era < best.Era || (t.Era == best.Era && t.CostFx < best.CostFx))) best = t;
                if (best == null) break;
                sim.ExecuteNow(new StartResearchCommand { CountryIndex = c.Index, Tech = best.Id });
                used++;
            }

            // focus: random available
            if (c.CurrentFocus == null)
            {
                var tree = db.FocusTreeFor(c.Tag, c.FocusTree);
                if (tree != null)
                {
                    var options = new List<FocusDef>();
                    foreach (var f in tree.Focuses) if (FocusSystem.CanTake(sim, c, f)) options.Add(f);
                    if (options.Count > 0) sim.ExecuteNow(new StartFocusCommand { CountryIndex = c.Index, Focus = options[s.Rng.Range(0, options.Count)].Id });
                }
            }

            sim.ExecuteNow(new AdvanceEraCommand { CountryIndex = c.Index });

            // laws: mobilize for war, relax in peace (only when political power allows)
            bool war = sim.IsAtAnyWar(c.Index);
            sim.ExecuteNow(new SetLawCommand { CountryIndex = c.Index, Law = war ? "war_economy" : "partial_mobilization" });
            sim.ExecuteNow(new SetLawCommand { CountryIndex = c.Index, Law = war ? "extensive_conscription" : "limited_conscription" });

            // at war the front comes first: supply points are bought before the building queue can spend the money
            // (balance report P4: a border region stayed without a point for 35-56 days while the queue ate the budget); in peace only a just-annexed region gets one (P6)
            ThinkSupplyPoints(sim, c, war);
            // in peace with a war plan: the border of the target needs supply too; while the treasury cannot pay for the point nothing new is queued (saving)
            bool saving = !war && WarPlan.Prepare(sim, c);

            // construction: keep 3 items queued
            int guard = 0;
            while (c.Construction.Count < 3 && guard++ < 6 && !saving)
            {
                string building = c.FoodBalance < 0 ? "farm" : EconomyPriority[s.Rng.Range(0, EconomyPriority.Length)];
                int region = BestRegionFor(sim, c, building);
                if (region < 0) break;
                if (!(c.FoodBalance < 0 && building == "farm") && !CanMaintain(sim, c, building))   // never build what the budget cannot keep running:
                {
                    building = "market";                                                              // a thin budget builds a market, which pays for itself
                    region = BestRegionFor(sim, c, building);
                    if (region < 0) break;
                }
                sim.ExecuteNow(new BuildCommand { CountryIndex = c.Index, Region = region, Building = building });
            }

            ThinkArmy(sim, c);

            // army size target grows with territory, doubles at war
            int regions = 0; foreach (var r in s.Regions) if (r.Owner == c.Index) regions++;
            int target = 2 + regions / 2;
            if (sim.IsAtAnyWar(c.Index)) target *= 2;
            int units = c.Recruitment.Count; foreach (var u in s.Units) if (u.Owner == c.Index) units++;
            if (units < target && c.Recruitment.Count < 3 && c.CapitalRegion >= 0)
            {
                Divisions.EnsureDefaults(sim, c);   // picks up newly unlocked battalions
                int tpl = Divisions.BestTemplate(sim, c, (int)(s.Tick / 7));
                // in peace a division is only raised if its upkeep leaves the budget the income floor (at war the army target doubles and the floor does not apply)
                if (tpl >= 0 && (sim.IsAtAnyWar(c.Index) || CanAffordDivision(sim, c, tpl, units))) sim.ExecuteNow(new RecruitCommand { CountryIndex = c.Index, Region = c.CapitalRegion, Template = tpl });
            }

            // peace with a budget below the income floor (a wartime army it cannot pay for): one division per think above the peace army target is disbanded,
            // the least experienced first, until the net income is back above the floor
            if (!sim.IsAtAnyWar(c.Index) && sim.Db.Rules.AiMinNetIncomeShare > 0 && c.MoneyRate < Fx.Mul(sim.Flow[c.Index].Revenue, Fx.FromDouble(sim.Db.Rules.AiMinNetIncomeShare)))
            {
                int peaceTarget = 2 + regions / 2, have = 0; UnitState worst = null;
                foreach (var u in s.Units)
                {
                    if (u.Owner != c.Index) continue;
                    have++;
                    if (u.BattleId == 0 && (worst == null || u.Experience < worst.Experience || (u.Experience == worst.Experience && u.Id > worst.Id))) worst = u;
                }
                if (have > peaceTarget && worst != null) sim.ExecuteNow(new DisbandUnitsCommand { CountryIndex = c.Index, UnitIds = new List<int> { worst.Id } });
            }

            // peacetime: spread idle units to border hexes
            // Only to border tiles that are inside the supply range (balance report P6: divisions starved to death on unsupplied border
            // tiles in peacetime) and that still have room counting the divisions already walking there (P3: several divisions picked the
            // same empty tile and the extra ones waited for it for hundreds of days).
            if (!sim.IsAtAnyWar(c.Index))
            {
                // a country with a war plan first sends divisions to the border of its target (WarPlan); divisions standing in that staging zone are left alone below
                bool[] staging = WarPlan.Concentrate(sim, c);
                var reserved = new Dictionary<int, int>();
                foreach (var u in s.Units)
                    if (u.Owner == c.Index && u.Path.Count > 0) { int end = u.Path[u.Path.Count - 1]; int n; reserved.TryGetValue(end, out n); reserved[end] = n + 1; }
                int homeAfter = sim.Db.Rules.AiPeaceUnsuppliedDays;
                foreach (var u in s.Units)
                {
                    if (u.Owner != c.Index || u.Path.Count > 0) continue;
                    // an idle division that has stood without supply for aiPeaceUnsuppliedDays walks to the nearest supplied tile it controls (balance report P6: divisions left on a
                    // just-annexed region beyond every hub starved to death in peace); the target needs room under the soft stack limit, counting the divisions already walking there
                    if (homeAfter > 0 && u.UnsuppliedDays >= homeAfter && u.TrainingDays == 0 && !u.Retreating)
                    {
                        var home = sim.Paths.FindNearest(c.Index, u.Tile, t =>
                        {
                            if (s.Tiles[t].Controller != c.Index || !sim.Cache.IsSupplied(c.Index, t)) return false;
                            int n; reserved.TryGetValue(t, out n);
                            return sim.Cache.UnitsAt(t).Count + n < sim.StackSoft(t);
                        }, 200);
                        if (home != null && home.Count > 0)
                        {
                            u.Path = home;
                            int end = home[home.Count - 1]; int n; reserved.TryGetValue(end, out n); reserved[end] = n + 1;
                            continue;
                        }
                        // No supplied tile of its own can be reached at all, full or not (200 steps): typically two countries fought the same war against a third, the peace deal gave the
                        // region to the OTHER one, and this division stands on land of a country it is neither allied nor at war with (CanEnter is false on every side). It goes
                        // home like an army on the other side's land after a white peace (DiplomacySystem.WhitePeace), to the city tile of the capital.
                        if (home == null && c.CapitalRegion >= 0 && sim.Paths.FindNearest(c.Index, u.Tile, t => s.Tiles[t].Controller == c.Index && sim.Cache.IsSupplied(c.Index, t), 200) == null)
                        {
                            u.Path.Clear(); sim.Cache.MoveUnit(u, s.Regions[c.CapitalRegion].CityTile);
                            continue;
                        }
                    }
                    if (staging != null && staging[u.Tile]) continue;
                    // stay when on a supplied border tile and within its soft stack limit (the divisions beyond the limit move on)
                    if (IsBorder(sim, c.Index, u.Tile) && sim.Cache.IsSupplied(c.Index, u.Tile) && sim.Cache.UnitsAt(u.Tile).IndexOf(u) < sim.StackSoft(u.Tile)) continue;
                    var path = sim.Paths.FindNearest(c.Index, u.Tile, t =>
                    {
                        if (s.Tiles[t].Controller != c.Index || !IsBorder(sim, c.Index, t) || !sim.Cache.IsSupplied(c.Index, t)) return false;
                        int n; reserved.TryGetValue(t, out n);
                        return sim.Cache.UnitsAt(t).Count + n < sim.StackSoft(t);
                    }, 25);
                    if (path != null && path.Count > 0)
                    {
                        u.Path = path;
                        int end = path[path.Count - 1]; int n; reserved.TryGetValue(end, out n); reserved[end] = n + 1;
                    }
                }
            }
        }

        /// <summary>
        /// Minimal army management (every think): all divisions go into one army group, the best free commander leads it, and damaged
        /// divisions get the reinforcement priority while the manpower pool can afford it (switched off again when it cannot).
        /// No training logic. Goes through the same commands as a player.
        /// </summary>
        static void ThinkArmy(Simulation sim, CountryState c)
        {
            var s = sim.State;
            bool any = false;
            foreach (var u in s.Units) if (u.Owner == c.Index) { any = true; break; }
            if (!any) return;
            if (c.Groups.Count == 0) { sim.ExecuteNow(new CreateGroupCommand { CountryIndex = c.Index, Name = "Army 1" }); if (c.Groups.Count == 0) return; }
            int army = c.Groups[0].Id;

            var loose = new List<int>(); var on = new List<int>(); var off = new List<int>();
            foreach (var u in s.Units)
            {
                if (u.Owner != c.Index) continue;
                if (u.Group == 0) loose.Add(u.Id);
                var st = Divisions.StatsOf(sim, u);
                bool affordable = c.Manpower > (long)st.Manpower * 3;
                if (!u.Reinforce && affordable && u.Strength * 10 < st.MaxStrength * 9) on.Add(u.Id);
                else if (u.Reinforce && !affordable) off.Add(u.Id);
            }
            if (loose.Count > 0) sim.ExecuteNow(new AssignGroupCommand { CountryIndex = c.Index, GroupId = army, UnitIds = loose });
            if (Commanders.OfArmy(c, army) == null)
            {
                var best = Commanders.BestFree(c);
                if (best != null) sim.ExecuteNow(new AssignCommanderCommand { CountryIndex = c.Index, Commander = best.Id, Army = army });
            }
            if (on.Count > 0) sim.ExecuteNow(new ReinforceCommand { CountryIndex = c.Index, UnitIds = on, On = true });
            if (off.Count > 0) sim.ExecuteNow(new ReinforceCommand { CountryIndex = c.Index, UnitIds = off, On = false });
        }

        /// <summary>
        /// One supply point on the city tile of every own region that needs one, only while money >= 2 x cost: at war every border region (a region with a tile next to an
        /// enemy-held tile), at any time a region annexed within the last aiAnnexHubDays (balance report P6: the old owner's capital region came with no hub at all and the
        /// armies left on it starved). "Annexed recently" is read from the region's unrest timer (set only by TransferRegion, counts down daily): nothing new is saved.
        /// </summary>
        static void ThinkSupplyPoints(Simulation sim, CountryState c, bool war)
        {
            var s = sim.State;
            long reserve = SupplyPointSystem.CostMoney(sim) * 2;
            int annexDays = sim.Db.Rules.AiAnnexHubDays;
            int unrestFloor = sim.Db.Rules.WarAnnexUnrestDays - annexDays;
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                if (c.Money < reserve) return;
                var r = s.Regions[ri];
                if (r.Owner != c.Index || r.Controller != c.Index || r.CityTile < 0) continue;
                bool annexed = annexDays > 0 && r.UnrestDays > 0 && r.UnrestDays > unrestFloor;
                if (!annexed && !(war && IsWarBorderRegion(sim, c.Index, r))) continue;
                sim.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = c.Index, Tile = r.CityTile });   // validation rejects duplicates and limits
            }
        }

        public static bool IsWarBorderRegion(Simulation sim, int country, RegionState r)
        {
            foreach (int t in r.Tiles)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb >= 0 && sim.State.Tiles[nb].Controller >= 0 && sim.AtWar(country, sim.State.Tiles[nb].Controller)) return true;
                }
            return false;
        }

        /// <summary>
        /// Budget check for a new building (economy sinks): its upkeep, plus the upkeep of everything already queued, must leave a net income of at least
        /// aiMinNetIncomeShare of the revenue. Without it the AI builds until upkeep eats the income (balance report T3).
        /// </summary>
        static bool CanMaintain(Simulation sim, CountryState c, string building)
        {
            var rules = sim.Db.Rules;
            if (rules.AiMinNetIncomeShare <= 0 || rules.BuildingUpkeepPerYear <= 0) return true;
            var def = sim.Db.BuildingById[building];
            long own = Economy.BuildingUpkeep(rules, def, 1);
            if (Fx.Mul(def.Yields.MoneyFx, Fx.One + c.Mod(Modifiers.MoneyFactor)) >= own) return true;   // pays for itself in money: always fine (markets fix a thin budget)
            long up = own;
            foreach (var it in c.Construction) up += Economy.BuildingUpkeep(rules, sim.Db.BuildingById[it.Building], 1);
            long floor = Fx.Mul(sim.Flow[c.Index].Revenue, Fx.FromDouble(rules.AiMinNetIncomeShare));
            return c.MoneyRate - up >= floor;
        }

        static bool CanAffordDivision(Simulation sim, CountryState c, int template, int unitsAfterwards)
        {
            var rules = sim.Db.Rules;
            if (rules.AiMinNetIncomeShare <= 0) return true;
            var st = sim.Cache.Stats(c.Index, template, null);
            long up = Fx.Mul(st.Upkeep, Economy.CountMult(rules, unitsAfterwards + 1));
            return c.MoneyRate - up >= Fx.Mul(sim.Flow[c.Index].Revenue, Fx.FromDouble(rules.AiMinNetIncomeShare));
        }

        static int BestRegionFor(Simulation sim, CountryState c, string building)
        {
            var cmd = new BuildCommand { CountryIndex = c.Index, Building = building };
            int best = -1; long bestScore = long.MinValue;
            for (int i = 0; i < sim.State.Regions.Count; i++)
            {
                var r = sim.State.Regions[i];
                if (r.Owner != c.Index) continue;
                cmd.Region = i;
                if (cmd.Validate(sim) != null) continue;
                long score = r.Population / 1000 - r.BuildingCount(building) * 200 + (i == c.CapitalRegion ? 100 : 0);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        static bool IsBorder(Simulation sim, int country, int tile)
        {
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = sim.Graph.Neighbor(tile, d);
                if (nb < 0) continue;
                int ctrl = sim.State.Tiles[nb].Controller;
                if (ctrl >= 0 && ctrl != country) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ war
        void ThinkWar(Simulation sim, CountryState c)
        {
            var s = sim.State;
            FrontSystem.AutoPlan(sim, c);   // directions, hold/attack modes, main operation; FrontSystem moves the divisions
            foreach (var u in s.Units)
            {
                // divisions without a direction (no border, or all pinned) fall back to "go for the nearest enemy city"
                if (u.Owner != c.Index || u.Path.Count > 0 || u.BattleId != 0 || u.Direction != 0 || u.Pinned || u.Retreating) continue;
                var stats = Divisions.StatsOf(sim, u);
                bool healthy = u.Organization * 2 >= stats.MaxOrganization && u.Strength * 2 >= stats.MaxStrength;

                List<int> path;
                if (healthy && u.RetreatCooldown == 0)   // right after a retreat: no attack orders (Retreat.cs)
                {
                    // attack: nearest hex controlled by an enemy (prefer region cities: they decide capitulation)
                    path = Advance.LegalPath(sim, u, t =>
                    {
                        int ctrl = s.Tiles[t].Controller;
                        if (ctrl < 0 || !sim.AtWar(c.Index, ctrl)) return false;
                        int reg = s.Tiles[t].Region;
                        return reg >= 0 && (s.Regions[reg].CityTile == t || s.Rng.Chance(150));
                    }, 30);
                }
                else
                {
                    // recover: step back to the nearest supplied own hex without enemies around
                    path = Advance.SafePath(sim, u, t => s.Tiles[t].Controller == c.Index && sim.Cache.IsSupplied(c.Index, t) && !IsBorder(sim, c.Index, t), 12);
                }
                if (path != null && path.Count > 0) u.Path = path;
            }
        }

        // ------------------------------------------------------------------ diplomacy
        void ThinkDiplomacy(Simulation sim, CountryState c)
        {
            var s = sim.State;
            // make peace when losing or exhausted
            foreach (var w in s.Wars.ToArray())
            {
                bool att = w.Attackers.Contains(c.Index), def = w.Defenders.Contains(c.Index);
                if (!att && !def) continue;
                // the winning attacker asks for its war goal when its score pays for it and the loser would accept (PeaceDeal)
                if (att && PeaceDeal.AiTryDeal(sim, c, w)) continue;
                var enemies = att ? w.Defenders : w.Attackers;
                foreach (int e in enemies.ToArray())
                    if (WouldAcceptPeace(sim, c.Index, e) && (!s.Countries[e].IsAI || WouldAcceptPeace(sim, e, c.Index)))
                    {
                        if (!s.Countries[e].IsAI) continue; // the player decides about peace with the player
                        DiplomacySystem.WhitePeace(sim, c.Index, e);
                    }
            }

            // start a war only with a real advantage and a plan (WarEvaluation: ready army, power ratio, war goal, sustainability, cooldown, side cap);
            // no random roll, relations only nudge the power ratio. The best candidate (highest effective ratio, lowest index on a tie) is declared.
            if (c.Minor || sim.IsAtAnyWar(c.Index)) { WarPlan.Clear(sim, c, "at_war"); return; }
            var cx = new WarEvaluation.Context(sim, c.Index, WarEvaluation.OwnerAdjacency(sim));
            WarEvaluation best = null; var evals = new List<WarEvaluation>();
            for (int n = 0; n < s.Countries.Count; n++)
            {
                if (n == c.Index || !s.Countries[n].Alive || cx.BorderTiles[n] == null || sim.Allied(c.Index, n)) continue;
                var ev = WarEvaluation.Evaluate(cx, n);
                evals.Add(ev);
                if (ev.Ok && (best == null || ev.EffectiveRatio > best.EffectiveRatio)) best = ev;
            }
            if (best != null)
            {
                WarPlan.Clear(sim, c, "declared");
                sim.ExecuteNow(new DeclareWarCommand
                {
                    CountryIndex = c.Index, Target = best.Target, Goals = best.Goals,
                    Reason = best.Breakdown + (s.Countries[best.Target].IsAI ? "" : " target_is_player")
                });
            }
            else WarPlan.Update(sim, c, evals);   // nothing to declare yet: keep or pick the target to mass divisions against
        }

        public static bool WouldAcceptPeace(Simulation sim, int country, int enemy)
        {
            WarState war = null;
            foreach (var w in sim.State.Wars)
                if ((w.Attackers.Contains(country) && w.Defenders.Contains(enemy)) || (w.Attackers.Contains(enemy) && w.Defenders.Contains(country))) { war = w; break; }
            if (war == null) return false;
            int days = DaysBetween(war.Started, sim.State.Date);
            long held = DiplomacySystem.HeldShare(sim, country);
            long enemyHeld = DiplomacySystem.HeldShare(sim, enemy);
            // war exhaustion (time, own land lost, score deficit) of the whole side
            if (PeaceDeal.Exhaustion(sim, war, war.Attackers.Contains(country)) >= Fx.FromDouble(sim.Db.Rules.AiWhitePeaceExhaustion)) return true;
            if (held < 700 && held < enemyHeld) return true;          // losing badly
            if (days > 365 && held >= enemyHeld - 100) return true;   // stalemate after a year
            if (sim.State.Countries[country].Stability < 200) return true;
            return false;
        }

        static int DaysBetween(GameDate a, GameDate b)
        {
            return (b.Year - a.Year) * 365 + DayOfYear(b) - DayOfYear(a);
        }

        static int DayOfYear(GameDate d)
        {
            int n = d.Day;
            for (int m = 1; m < d.Month; m++) n += GameDate.DaysIn(m);
            return n;
        }
    }
}
