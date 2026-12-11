using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Daily income. Civ5 part: hexes produce food/production/money, worked by population.
    /// HoI4 part: buildings give construction (civilian industry) and military production, plus political power.
    /// </summary>
    public sealed class EconomySystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State; var db = sim.Db; var rules = db.Rules;
            long baseConstruction = Fx.FromDouble(rules.BaseConstructionPerDay);
            long baseMilitary = Fx.FromDouble(rules.BaseMilitaryProductionPerDay);
            long basePP = Fx.FromDouble(rules.BasePoliticalPowerPerDay);
            long baseScience = Fx.FromDouble(rules.BaseSciencePerDay);
            long toIndustry = Fx.FromDouble(rules.ProductionToIndustry);
            long foodPerMillion = Fx.FromDouble(rules.FoodPerMillionPeople);

            int n = s.Countries.Count;
            var prod = new long[n]; var money = new long[n]; var science = new long[n]; var pp = new long[n];
            var construction = new long[n]; var military = new long[n]; var food = new long[n]; var manpower = new long[n]; var buildingUpkeep = new long[n];
            foreach (var c in s.Countries) c.ResourceIncome.Clear();
            for (int i = 0; i < n; i++) sim.Flow[i].Clear();

            foreach (var r in s.Regions)
            {
                int ctrl = r.Controller;
                if (ctrl < 0) { r.FoodFx = r.ProductionFx = r.MoneyFx = r.ScienceFx = 0; continue; }

                // Tile yields, only hexes the controller actually holds, scaled by how many hexes the population can work.
                long tFood = 0, tProd = 0, tMoney = 0, tSci = 0; int held = 0;
                foreach (int t in r.Tiles)
                {
                    var tile = s.Tiles[t];
                    if (tile.Controller != ctrl) continue;
                    held++;
                    var y = db.Terrains[tile.Terrain].Yields;
                    tFood += y.FoodFx; tProd += y.ProductionFx; tMoney += y.MoneyFx; tSci += y.ScienceFx;
                    if (tile.Resource >= 0)
                    {
                        var res = db.Resources[tile.Resource];
                        var inc = s.Countries[ctrl].ResourceIncome;
                        long cur; inc.TryGetValue(res.Id, out cur);
                        inc[res.Id] = cur + res.AmountPerTileFx;
                    }
                }
                long worked = held == 0 ? 0 : Fx.Clamp(r.Population * Fx.One / (rules.PopulationPerWorkedTile * held), 0, Fx.One);
                tFood = Fx.Mul(tFood, worked); tProd = Fx.Mul(tProd, worked); tMoney = Fx.Mul(tMoney, worked); tSci = Fx.Mul(tSci, worked);

                // Development: more developed regions earn and produce more (flat per level, not scaled by population).
                tMoney += Fx.FromDouble(rules.DevMoneyPerLevel) * r.Development;
                tProd += Fx.FromDouble(rules.DevProductionPerLevel) * r.Development;

                // A newly annexed region is restless for a while: its tile output is cut (peace deal / capitulation, see DiplomacySystem.TransferRegion).
                if (r.UnrestDays > 0)
                {
                    long keep = Fx.One - Fx.FromDouble(rules.WarAnnexOutputPenalty);
                    tProd = Fx.Mul(tProd, keep); tMoney = Fx.Mul(tMoney, keep); tSci = Fx.Mul(tSci, keep);
                    r.UnrestDays--;
                }

                // Buildings (occupied regions keep buildings but they work for the occupier at half output).
                long bCons = 0, bMil = 0, bMan = 0, bPP = 0;
                foreach (var kv in r.Buildings)
                {
                    BuildingDef b;
                    if (!db.BuildingById.TryGetValue(kv.Key, out b)) continue;
                    long k = kv.Value * Fx.One;
                    tFood += Fx.Mul(b.Yields.FoodFx, k); tProd += Fx.Mul(b.Yields.ProductionFx, k);
                    tMoney += Fx.Mul(b.Yields.MoneyFx, k); tSci += Fx.Mul(b.Yields.ScienceFx, k);
                    bPP += Fx.Mul(b.Yields.PoliticalPowerFx, k);
                    bCons += Fx.Mul(b.ConstructionFx, k); bMil += Fx.Mul(b.MilitaryProductionFx, k); bMan += Fx.Mul(b.ManpowerPerDayFx, k);
                }
                if (ctrl != r.Owner) { bCons /= 2; bMil /= 2; bMan = 0; }
                buildingUpkeep[ctrl] += Economy.RegionBuildingUpkeep(sim, r);   // paid by whoever gets the output (a peace deal moves both)

                long foodMod = s.Countries[ctrl].Mod(Modifiers.FoodFactor);
                if (foodMod != 0) tFood = Fx.Mul(tFood, Fx.One + foodMod);   // Legacy: Granaries
                r.FoodFx = tFood; r.ProductionFx = tProd; r.MoneyFx = tMoney; r.ScienceFx = tSci;
                prod[ctrl] += tProd; money[ctrl] += tMoney; science[ctrl] += tSci; pp[ctrl] += bPP;
                construction[ctrl] += bCons; military[ctrl] += bMil; manpower[ctrl] += bMan / Fx.One;
                food[ctrl] += tFood - Fx.Mul(foodPerMillion, r.Population * Fx.One / 1000000);
            }

            foreach (var c in s.Countries)
            {
                if (!c.Alive) continue;
                int i = c.Index;
                long stabilityPenalty = c.Stability < 300 ? 250 : 0; // -25 % when stability < 30 %
                long prodFactor = Fx.One + c.Mod(Modifiers.ProductionFactor) - stabilityPenalty;

                c.ConstructionRate = Fx.Mul(baseConstruction + construction[i] + Fx.Mul(prod[i], toIndustry), prodFactor + c.Mod(Modifiers.ConstructionSpeed));
                c.MilitaryProductionRate = Fx.Mul(baseMilitary + military[i] + Fx.Mul(prod[i], toIndustry), prodFactor + c.Mod(Modifiers.MilitaryProductionFactor));
                c.ScienceRate = Fx.Mul(baseScience + science[i], Fx.One + c.Mod(Modifiers.ResearchSpeed));
                c.PoliticalPowerRate = Fx.Mul(basePP + pp[i], Fx.One + c.Mod(Modifiers.PoliticalPowerGain));

                var flow = sim.Flow[i];
                flow.Revenue = Fx.Mul(money[i], Fx.One + c.Mod(Modifiers.MoneyFactor));
                flow.UnitUpkeep = Economy.UnitUpkeep(sim, i);
                flow.BuildingUpkeep = buildingUpkeep[i];
                flow.SupplyUpkeep = Economy.SupplyUpkeep(sim, i);
                c.MoneyRate = flow.Revenue - flow.MoneyUpkeep;
                c.FoodBalance = food[i];

                c.Money += c.MoneyRate;
                // a treasury above treasuryFreeMonths of revenue leaks away: a share of the excess per day (the soft ceiling that keeps savings finite)
                if (rules.TreasuryOverflowDecay > 0 && rules.TreasuryFreeMonths > 0)
                {
                    long excess = c.Money - Economy.TreasuryAllowance(rules, flow.Revenue);
                    if (excess > 0) { flow.Overflow = Fx.Mul(excess, Fx.FromDouble(rules.TreasuryOverflowDecay)); c.Money -= flow.Overflow; }
                }
                c.PoliticalPower += c.PoliticalPowerRate;
                if (c.PoliticalPower > 2000 * Fx.One) c.PoliticalPower = 2000 * Fx.One;

                foreach (var kv in c.ResourceIncome)
                {
                    long cur; c.ResourceStock.TryGetValue(kv.Key, out cur);
                    c.ResourceStock[kv.Key] = cur + kv.Value;
                }

                // Stability drifts slowly toward 50 % + modifiers; war weariness while at war; bankruptcy hurts.
                long devSum = 0; int regionCount = 0, restless = 0;
                foreach (var r in s.Regions) if (r.Owner == i) { devSum += r.Development; regionCount++; if (r.UnrestDays > 0) restless++; }
                long devStability = regionCount == 0 ? 0 : devSum * Fx.FromDouble(rules.DevStabilityPerLevel) / regionCount;   // per average level
                long target = 500 + c.Mod(Modifiers.StabilityDaily) * 30 + devStability + c.Mod(Modifiers.StabilityTarget);
                if (sim.IsAtAnyWar(i)) target -= 100;
                if (restless > 0) target -= Fx.Clamp(restless * Fx.FromDouble(rules.WarAnnexStabilityPenalty), 0, Fx.FromDouble(rules.WarAnnexStabilityMax));   // newly annexed regions
                if (c.Money < 0) target -= 200;
                if (c.Stability < target) c.Stability += 1; else if (c.Stability > target) c.Stability -= 1;
                c.Stability = Fx.Clamp(c.Stability, 0, Fx.One);

                c.ManpowerRate = manpower[i];
                c.Manpower += manpower[i];
                sim.Flow[i].ManpowerIntake = manpower[i];
            }
        }
    }

    /// <summary>Civ5-style growth from food surplus; HoI4-style recruitable manpower from population and conscription law.</summary>
    public sealed class PopulationSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            long recruitable = Fx.FromDouble(rules.RecruitableFraction);
            var poolBefore = new long[s.Countries.Count];
            foreach (var c in s.Countries) poolBefore[c.Index] = c.Manpower - sim.Flow[c.Index].ManpowerIntake;   // the pool as it was before today's barracks (EconomySystem already added them)

            foreach (var r in s.Regions)
            {
                if (r.Owner < 0 || r.Controller != r.Owner) continue;
                var c = s.Countries[r.Owner];
                long growth = Economy.RegionPopGrowth(sim, r, c);                   // people per day (the food rule lives in Economy so the HUD tooltip shows the same numbers)
                r.Population += growth;
                if (r.Population < 1000) r.Population = 1000;

                // yearly recruitable share, paid out daily
                long factor = recruitable + c.Mod(Modifiers.RecruitableFactor);
                long daily = r.Population * factor / Fx.One / 365;
                long gain = c.Mod(Modifiers.ManpowerGain);
                if (gain != 0) daily = Fx.Mul(daily, Fx.One + gain);   // Legacy: Granaries
                c.Manpower += daily;
                c.ManpowerRate += daily;
                sim.Flow[c.Index].ManpowerIntake += daily;
            }

            // upkeep of the divisions (people), then the pool cap: anything above manpowerPoolCapShare of the population is lost, except that a pool
            // that was already above the cap (a grant, or a region lost in a peace deal) only melts by manpowerOverCapDecay of the excess per day
            long decay = Fx.FromDouble(rules.ManpowerOverCapDecay);
            foreach (var c in s.Countries)
            {
                if (!c.Alive) continue;
                var flow = sim.Flow[c.Index];
                long up = Economy.UnitManpowerUpkeep(sim, c.Index);
                if (up > c.Manpower) up = c.Manpower;
                c.Manpower -= up; c.ManpowerRate -= up; flow.ManpowerUpkeep = up;
                long cap = Economy.PoolCap(sim, c.Index);
                if (cap <= 0) continue;
                long before = poolBefore[c.Index], carried = before > cap ? before - cap : 0;
                long limit = cap + carried - Fx.Mul(carried, decay);
                if (c.Manpower > limit) { long cut = c.Manpower - limit; c.Manpower = limit; c.ManpowerRate -= cut; flow.ManpowerTrim = cut; }
            }
            for (int i = 0; i < s.Countries.Count; i++) sim.FlowTotal[i].Add(sim.Flow[i]);
        }
    }

    /// <summary>HoI4-style national construction queue, paid by civilian industry (construction points).</summary>
    public sealed class ConstructionSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var db = sim.Db;
            foreach (var c in sim.State.Countries)
            {
                if (!c.Alive || c.Construction.Count == 0) continue;
                // drop items in regions we no longer control
                c.Construction.RemoveAll(it => sim.State.Regions[it.Region].Controller != c.Index);
                int active = c.Construction.Count < db.Rules.MaxConstructionItemsInProgress ? c.Construction.Count : db.Rules.MaxConstructionItemsInProgress;
                if (active == 0) continue;
                long share = c.ConstructionRate / active;
                for (int i = active - 1; i >= 0; i--)
                {
                    var it = c.Construction[i];
                    var b = db.BuildingById[it.Building];
                    it.Progress += share;
                    if (it.Progress >= (it.Cost > 0 ? it.Cost : b.CostFx))
                    {
                        var r = sim.State.Regions[it.Region];
                        r.Buildings[it.Building] = r.BuildingCount(it.Building) + 1;
                        c.Construction.RemoveAt(i);
                        Cycles.OnBuilding(sim, c.Index);
                        sim.Emit(SimEventType.BuildingCompleted, c.Index, it.Region, it.Building);
                    }
                }
            }
        }
    }

    /// <summary>Unit training queue, paid by military production. Manpower/money/resources are paid when ordering.</summary>
    public sealed class RecruitmentSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State; var db = sim.Db;
            foreach (var c in s.Countries)
            {
                if (!c.Alive || c.Recruitment.Count == 0) continue;
                int active = c.Recruitment.Count < 5 ? c.Recruitment.Count : 5;
                long share = c.MilitaryProductionRate / active;
                for (int i = active - 1; i >= 0; i--)
                {
                    var it = c.Recruitment[i];
                    var st = sim.Cache.Stats(c.Index, it.Template, null);
                    if (!st.Valid) { c.Recruitment.RemoveAt(i); continue; }
                    it.Progress += share;
                    if (it.Progress < st.CostProduction) continue;

                    int tile = SpawnTile(sim, c, it.Region);
                    if (tile < 0) continue; // nowhere to place it, wait
                    sim.SpawnUnit(c.Index, it.Template, tile);
                    c.Recruitment.RemoveAt(i);
                }
            }
        }

        static int SpawnTile(Simulation sim, CountryState c, int region)
        {
            var s = sim.State;
            if (region >= 0 && s.Regions[region].Controller == c.Index && s.Regions[region].CityTile >= 0) return s.Regions[region].CityTile;
            if (c.CapitalRegion >= 0 && s.Regions[c.CapitalRegion].Controller == c.Index) return s.Regions[c.CapitalRegion].CityTile;
            foreach (var r in s.Regions) if (r.Controller == c.Index && r.CityTile >= 0) return r.CityTile;
            return -1;
        }
    }

    /// <summary>HoI4-style research slots fed by a Civ5-style national science output. Techs ahead of your era cost double.</summary>
    public sealed class ResearchSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var db = sim.Db;
            foreach (var c in sim.State.Countries)
            {
                if (!c.Alive) continue;
                // Civ5 idea: the national science output is split between the active slots.
                // More slots = more flexibility, not more total speed (+10 % bonus per extra active slot).
                int active = 0;
                foreach (var slot in c.Research) if (slot.Tech != null) active++;
                if (active == 0) continue;
                long perSlot = c.ScienceRate * (Fx.One + (active - 1) * 100) / Fx.One / active;
                foreach (var slot in c.Research)
                {
                    if (slot.Tech == null) continue;
                    var tech = db.TechById[slot.Tech];
                    slot.Progress += perSlot;
                    long cost = tech.Era > c.Era ? tech.CostFx * 2 : tech.CostFx;
                    if (slot.Progress < cost) continue;
                    c.Techs.Add(tech.Id);
                    sim.ApplyEffects(c, tech.Effects);
                    sim.Emit(SimEventType.TechResearched, c.Index, 0, tech.Id);
                    slot.Tech = null; slot.Progress = 0;
                }
            }
        }

        public static bool CanResearch(Simulation sim, CountryState c, TechDef t)
        {
            if (c.Techs.Contains(t.Id)) return false;
            if (t.Era > c.Era + 1) return false;
            foreach (var r in t.Requires) if (!c.Techs.Contains(r)) return false;
            foreach (var slot in c.Research) if (slot.Tech == t.Id) return false;
            return true;
        }
    }

    /// <summary>HoI4 national focus: one at a time, takes N days, then applies its effects.</summary>
    public sealed class FocusSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            foreach (var c in sim.State.Countries)
            {
                if (!c.Alive || c.CurrentFocus == null) continue;
                c.FocusDaysLeft--;
                if (c.FocusDaysLeft > 0) continue;
                FocusDef f;
                if (sim.Db.FocusById.TryGetValue(c.CurrentFocus, out f))
                {
                    c.CompletedFocuses.Add(f.Id);
                    sim.ApplyEffects(c, f.Effects);
                    sim.Emit(SimEventType.FocusCompleted, c.Index, 0, f.Id);
                }
                c.CurrentFocus = null;
            }
        }

        public static bool CanTake(Simulation sim, CountryState c, FocusDef f)
        {
            if (c.CompletedFocuses.Contains(f.Id) || c.CurrentFocus != null) return false;
            var tree = sim.Db.FocusTreeFor(c.Tag, c.FocusTree);
            if (tree == null || !tree.Focuses.Contains(f)) return false;
            foreach (var r in f.Requires) if (!c.CompletedFocuses.Contains(r)) return false;
            if (f.RequiresAny.Count > 0)
            {
                bool any = false;
                foreach (var r in f.RequiresAny) if (c.CompletedFocuses.Contains(r)) { any = true; break; }
                if (!any) return false;
            }
            foreach (var ex in f.MutuallyExclusive) if (c.CompletedFocuses.Contains(ex) || c.CurrentFocus == ex) return false;
            return true;
        }
    }
}
