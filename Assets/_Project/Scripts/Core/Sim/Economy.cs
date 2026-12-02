namespace GS.Core
{
    /// <summary>
    /// Money and manpower flows of one country for one day (and, in Simulation.FlowTotal, summed over the game). Transient: not saved, never read by
    /// the rules (the AI reads only Revenue of the same tick, which EconomySystem recomputes first thing every day). Used by the balance report and the UI.
    /// Money in Fx per day, manpower in people.
    /// </summary>
    public sealed class EconomyFlow
    {
        public long Revenue;                                        // tile and building yields x money_factor, before any upkeep
        public long UnitUpkeep, BuildingUpkeep, SupplyUpkeep;       // money sinks
        public long Overflow;                                       // money lost above the treasury allowance
        public long ManpowerIntake, ManpowerUpkeep, ManpowerTrim;   // people: recruits and barracks in, upkeep out, cut above the pool cap

        public void Clear() { Revenue = UnitUpkeep = BuildingUpkeep = SupplyUpkeep = Overflow = ManpowerIntake = ManpowerUpkeep = ManpowerTrim = 0; }
        public void Add(EconomyFlow o)
        {
            Revenue += o.Revenue; UnitUpkeep += o.UnitUpkeep; BuildingUpkeep += o.BuildingUpkeep; SupplyUpkeep += o.SupplyUpkeep; Overflow += o.Overflow;
            ManpowerIntake += o.ManpowerIntake; ManpowerUpkeep += o.ManpowerUpkeep; ManpowerTrim += o.ManpowerTrim;
        }
        public long MoneyUpkeep { get { return UnitUpkeep + BuildingUpkeep + SupplyUpkeep; } }
    }

    /// <summary>
    /// Money and manpower sinks and caps (all numbers in rules.json, "economy sinks and caps"):
    /// division upkeep grows with the army size and with experience (money and people), every finished building and supply point costs upkeep,
    /// the manpower pool is capped at a share of the population, and a treasury above a few months of income leaks away.
    /// Everything follows the region's controller, the same side that earns its output, so a peace deal moves income, upkeep and people together.
    /// </summary>
    public static class Economy
    {
        const long DaysPerMonthFx = 30417;   // 365 / 12 in Fx

        /// <summary>Every division costs more when the army is big: 1 + upkeepPerExtraDivision for every division above upkeepFreeDivisions.</summary>
        public static long CountMult(RulesDef r, int divisions)
        {
            int extra = divisions - r.UpkeepFreeDivisions; if (extra < 0) extra = 0;
            return Fx.One + Fx.FromDouble(r.UpkeepPerExtraDivision) * extra;
        }

        /// <summary>Veterans are dearer: 1 + upkeepExperienceFactor x experience / experienceMax.</summary>
        public static long ExperienceMult(RulesDef r, UnitState u)
        {
            return Fx.One + Fx.Mul(Fx.FromDouble(r.UpkeepExperienceFactor), Fx.Div(u.Experience, Fx.FromDouble(r.ExperienceMax)));
        }

        public static int DivisionCount(Simulation sim, int country)
        {
            int n = 0; foreach (var u in sim.State.Units) if (u.Owner == country) n++;
            return n;
        }

        /// <summary>Daily money upkeep of the divisions of a country: template upkeep x experience x army size (Fx).</summary>
        public static long UnitUpkeep(Simulation sim, int country)
        {
            var r = sim.Db.Rules; long sum = 0; int n = 0;
            foreach (var u in sim.State.Units)
            {
                if (u.Owner != country) continue;
                n++; sum += Fx.Mul(Divisions.StatsOf(sim, u).Upkeep, ExperienceMult(r, u));
            }
            return Fx.Mul(sum, CountMult(r, n));
        }

        /// <summary>Daily manpower upkeep of the divisions of a country in people: manpower cost x manpowerUpkeepPerYear / 365, x experience, x army size.</summary>
        public static long UnitManpowerUpkeep(Simulation sim, int country)
        {
            var r = sim.Db.Rules; long sum = 0; int n = 0;
            foreach (var u in sim.State.Units)
            {
                if (u.Owner != country) continue;
                n++; sum += Fx.Mul(Divisions.StatsOf(sim, u).Manpower * Fx.One, ExperienceMult(r, u));
            }
            sum = Fx.Mul(sum, CountMult(r, n));
            return Fx.Mul(sum, Fx.FromDouble(r.ManpowerUpkeepPerYear)) / 365 / Fx.One;
        }

        /// <summary>Daily money upkeep of `count` finished buildings of one type: money cost x buildingUpkeepPerYear / 365 (Fx).</summary>
        public static long BuildingUpkeep(RulesDef r, BuildingDef b, int count)
        {
            return b.CostMoneyFx * count * Fx.FromDouble(r.BuildingUpkeepPerYear) / Fx.One / 365;
        }

        /// <summary>
        /// Daily upkeep of all buildings standing in a region (Fx); the controller pays it, like it gets the output.
        /// A crowded region is dearer: x (1 + buildingUpkeepPerExtra) for every building beyond buildingUpkeepFreePerRegion (the early game stays cheap).
        /// </summary>
        public static long RegionBuildingUpkeep(Simulation sim, RegionState reg)
        {
            var rules = sim.Db.Rules; long sum = 0; int count = 0;
            foreach (var kv in reg.Buildings)
            {
                BuildingDef b;
                if (sim.Db.BuildingById.TryGetValue(kv.Key, out b)) { sum += BuildingUpkeep(rules, b, kv.Value); count += kv.Value; }
            }
            int extra = count - rules.BuildingUpkeepFreePerRegion;
            return extra <= 0 ? sum : Fx.Mul(sum, Fx.One + Fx.FromDouble(rules.BuildingUpkeepPerExtra) * extra);
        }

        /// <summary>Daily upkeep of the working (finished) supply points of a country (Fx).</summary>
        public static long SupplyUpkeep(Simulation sim, int country)
        {
            long each = Fx.FromDouble(sim.Db.Rules.SupplyPointUpkeepPerDay), sum = 0;
            foreach (var sp in sim.State.SupplyPoints) if (sp.Owner == country && sp.DaysLeft <= 0) sum += each;
            return sum;
        }

        /// <summary>Everything the country pays every day in money: divisions, buildings of the regions it controls, supply points (Fx).</summary>
        public static long MoneyUpkeep(Simulation sim, int country)
        {
            long sum = UnitUpkeep(sim, country) + SupplyUpkeep(sim, country);
            foreach (var reg in sim.State.Regions) if (reg.Controller == country) sum += RegionBuildingUpkeep(sim, reg);
            return sum;
        }

        /// <summary>People living in the regions the country owns and controls (the ones that feed its manpower pool).</summary>
        public static long PopulationUnderControl(Simulation sim, int country)
        {
            long pop = 0;
            foreach (var reg in sim.State.Regions) if (reg.Owner == country && reg.Controller == country) pop += reg.Population;
            return pop;
        }

        /// <summary>Manpower pool cap in people (manpowerPoolCapShare x population under control); 0 = no cap.</summary>
        public static long PoolCap(Simulation sim, int country)
        {
            long share = Fx.FromDouble(sim.Db.Rules.ManpowerPoolCapShare);
            return share <= 0 ? 0 : PopulationUnderControl(sim, country) * share / Fx.One;
        }

        /// <summary>The part of the treasury a country keeps without loss: treasuryFreeMonths of revenue.</summary>
        public static long TreasuryAllowance(RulesDef r, long revenue)
        {
            return Fx.Mul(revenue, Fx.Mul(Fx.FromDouble(r.TreasuryFreeMonths), DaysPerMonthFx));
        }
    }
}
