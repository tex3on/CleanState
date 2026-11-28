using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Computed stats of a division template. Never saved: always derived from the template + unit defs,
    /// so balance patches apply to existing divisions.
    /// </summary>
    public sealed class DivisionStats
    {
        public bool Valid;
        public int Battalions, Support;
        public string Category = "infantry";   // dominant battalion category (used for AoE-style counters)
        public string DefId;                   // a representative battalion def (UI icon / name)
        public long Attack, Defense, MaxStrength, MaxOrganization, DaysPerHex, Upkeep, TrenchRate;
        public int Manpower;
        public long CostProduction, CostMoney;
        public readonly Dictionary<string, long> BonusVs = new Dictionary<string, long>();
        public readonly Dictionary<string, long> Resources = new Dictionary<string, long>();
    }

    /// <summary>Division designer logic: stats, validation, default templates. Pure functions over Database/state.</summary>
    public static class Divisions
    {
        public static DivisionTemplate Find(CountryState c, int id)
        {
            for (int i = 0; i < c.Templates.Count; i++) if (c.Templates[i].Id == id) return c.Templates[i];
            return null;
        }

        public static DivisionStats Compute(Database db, DivisionTemplate t)
        {
            var rules = db.Rules;
            var st = new DivisionStats();
            long factor = Fx.FromDouble(rules.DivisionCostFactor);
            int refN = rules.DivisionMaxBattalions < 1 ? 1 : rules.DivisionMaxBattalions;

            long sumAtk = 0, sumDef = 0, sumStr = 0, sumOrg = 0, maxDays = 0, upkeep = 0, cost = 0, money = 0, manpower = 0;
            long addAtk = 0, addDef = 0, addOrg = 0, addSpeed = 0, addTrench = 0;
            var bonusSum = new Dictionary<string, long>();
            var catCount = new Dictionary<string, int>();
            var catOrder = new List<string>();
            string firstOfBest = null;
            int n = 0;

            foreach (var id in t.Battalions)
            {
                UnitDef u;
                if (!db.UnitById.TryGetValue(id, out u) || u.Support) continue;
                n++;
                sumAtk += u.AttackFx; sumDef += u.DefenseFx; sumStr += u.MaxStrengthFx; sumOrg += u.MaxOrganizationFx;
                if (u.DaysPerHexFx > maxDays) maxDays = u.DaysPerHexFx;
                upkeep += u.UpkeepMoneyFx; cost += u.CostFx; money += u.CostMoneyFx; manpower += u.Manpower;
                foreach (var kv in u.ResourcesFx) { long cur; st.Resources.TryGetValue(kv.Key, out cur); st.Resources[kv.Key] = cur + kv.Value; }
                int cc; catCount.TryGetValue(u.Category, out cc); catCount[u.Category] = cc + 1;
                if (cc == 0) catOrder.Add(u.Category);
            }
            // counters: average over battalions, a battalion without a bonus for that category counts as x1.0
            foreach (var id in t.Battalions)
            {
                UnitDef u;
                if (!db.UnitById.TryGetValue(id, out u) || u.Support) continue;
                foreach (var kv in u.BonusVsFx) { long cur; bonusSum.TryGetValue(kv.Key, out cur); bonusSum[kv.Key] = cur + (kv.Value - Fx.One); }
            }
            foreach (var id in t.Support)
            {
                UnitDef u;
                if (!db.UnitById.TryGetValue(id, out u) || !u.Support) continue;
                st.Support++;
                addAtk += u.AddAttackFx; addDef += u.AddDefenseFx; addOrg += u.AddOrganizationFx; addSpeed += u.AddSpeedFx; addTrench += u.AddTrenchFx;
                upkeep += u.UpkeepMoneyFx; cost += u.CostFx; money += u.CostMoneyFx; manpower += u.Manpower;
                foreach (var kv in u.ResourcesFx) { long cur; st.Resources.TryGetValue(kv.Key, out cur); st.Resources[kv.Key] = cur + kv.Value; }
            }
            if (n == 0) return st; // invalid: no battalions

            st.Valid = true;
            st.Battalions = n;
            string best = catOrder[0];
            foreach (var cat in catOrder) if (catCount[cat] > catCount[best]) best = cat;
            st.Category = best;
            foreach (var id in t.Battalions) { UnitDef u; if (db.UnitById.TryGetValue(id, out u) && !u.Support && u.Category == best) { st.DefId = id; break; } }

            st.Attack = Fx.Mul(sumAtk / refN, Fx.One + addAtk);
            st.Defense = Fx.Mul(sumDef / refN, Fx.One + addDef);
            st.MaxStrength = sumStr / n;
            st.MaxOrganization = Fx.Mul(sumOrg / n, Fx.One + addOrg);
            long days = Fx.Mul(maxDays, Fx.One - Fx.Clamp(addSpeed, 0, 600));
            st.DaysPerHex = days < 300 ? 300 : days;
            st.TrenchRate = Fx.One + addTrench;
            st.Upkeep = Fx.Mul(upkeep, factor);
            st.CostProduction = Fx.Mul(cost, factor);
            st.CostMoney = Fx.Mul(money, factor);
            st.Manpower = (int)(manpower * factor / Fx.One);
            var keys = new List<string>(st.Resources.Keys);
            foreach (var k in keys) st.Resources[k] = Fx.Mul(st.Resources[k], factor);
            foreach (var kv in bonusSum) st.BonusVs[kv.Key] = Fx.One + kv.Value / n;
            return st;
        }

        /// <summary>Stats of a unit's division (cached per template; falls back to its battalion def if the template is gone).</summary>
        public static DivisionStats StatsOf(Simulation sim, UnitState u)
        {
            return sim.Cache.Stats(u.Owner, u.TemplateId, u.Def);
        }

        public static bool BattalionAvailable(Simulation sim, CountryState c, string unitId)
        {
            UnitDef u;
            return sim.Db.UnitById.TryGetValue(unitId, out u) && RecruitCommand.UnitAvailable(sim, c, u);
        }

        /// <summary>Returns null when the template is valid for this country, else a short error key.</summary>
        public static string Validate(Simulation sim, CountryState c, List<string> battalions, List<string> support)
        {
            var rules = sim.Db.Rules;
            if (battalions == null || battalions.Count == 0) return "tpl_no_battalions";
            if (battalions.Count > rules.DivisionMaxBattalions) return "tpl_too_many_battalions";
            if (support != null && support.Count > rules.DivisionMaxSupport) return "tpl_too_many_support";
            foreach (var id in battalions)
            {
                UnitDef u;
                if (!sim.Db.UnitById.TryGetValue(id, out u) || u.Support) return "tpl_bad_battalion";
                if (!RecruitCommand.UnitAvailable(sim, c, u)) return "locked";
            }
            if (support != null)
                foreach (var id in support)
                {
                    UnitDef u;
                    if (!sim.Db.UnitById.TryGetValue(id, out u) || !u.Support) return "tpl_bad_support";
                    if (!RecruitCommand.UnitAvailable(sim, c, u)) return "locked";
                }
            return null;
        }

        public static DivisionTemplate AddTemplate(Simulation sim, CountryState c, string name, List<string> battalions, List<string> support, bool auto)
        {
            var t = new DivisionTemplate
            {
                Id = c.NextTemplateId++, Name = name, Auto = auto,
                Battalions = new List<string>(battalions), Support = support != null ? new List<string>(support) : new List<string>()
            };
            c.Templates.Add(t);
            return t;
        }

        static string BestOf(Simulation sim, CountryState c, string category, bool support = false)
        {
            UnitDef best = null;
            foreach (var u in sim.Db.Units)
            {
                if (u.Support != support || (!support && u.Category != category)) continue;
                if (!RecruitCommand.UnitAvailable(sim, c, u)) continue;
                if (best == null || u.Era > best.Era) best = u;
            }
            return best == null ? null : best.Id;
        }

        /// <summary>
        /// Makes sure the country has the standard templates for what it has unlocked. Auto templates are keyed by composition,
        /// so calling this again after new techs only adds the new ones. Returns the id of the plain infantry template (or -1).
        /// </summary>
        public static int EnsureDefaults(Simulation sim, CountryState c)
        {
            string inf = BestOf(sim, c, "infantry"), rng = BestOf(sim, c, "ranged"), mob = BestOf(sim, c, "mobile"), arm = BestOf(sim, c, "armor");
            string eng = BestOf(sim, c, "support", true);
            int infantryId = -1;
            if (inf != null)
            {
                var b = new List<string>(); for (int i = 0; i < 9; i++) b.Add(inf);
                infantryId = AddIfNew(sim, c, "tpl_infantry", b, eng != null ? new List<string> { eng } : null);
                var m = new List<string>();
                for (int i = 0; i < 5; i++) m.Add(inf);
                m.Add(rng ?? inf); m.Add(rng ?? inf); m.Add(mob ?? inf); m.Add(arm ?? inf);
                AddIfNew(sim, c, "tpl_combined", m, eng != null ? new List<string> { eng } : null);
            }
            if (arm != null || mob != null)
            {
                var f = new List<string>();
                for (int i = 0; i < 5; i++) f.Add(mob ?? arm);
                for (int i = 0; i < 4; i++) f.Add(arm ?? mob);
                AddIfNew(sim, c, "tpl_mobile", f, null);
            }
            return infantryId;
        }

        static int AddIfNew(Simulation sim, CountryState c, string name, List<string> battalions, List<string> support)
        {
            string key = string.Join(",", battalions.ToArray()) + "|" + (support == null ? "" : string.Join(",", support.ToArray()));
            foreach (var t in c.Templates)
                if (t.Auto && t.Name == name && string.Join(",", t.Battalions.ToArray()) + "|" + string.Join(",", t.Support.ToArray()) == key) return t.Id;
            return AddTemplate(sim, c, name, battalions, support, true).Id;
        }

        /// <summary>Infantry template with the highest total stats among the country's templates (AI / starting armies).</summary>
        public static int BestTemplate(Simulation sim, CountryState c, int rotation)
        {
            var ok = new List<DivisionTemplate>();
            foreach (var t in c.Templates)
            {
                if (Validate(sim, c, t.Battalions, t.Support) != null) continue;
                ok.Add(t);
            }
            if (ok.Count == 0) return -1;
            // newest compositions first (most recently added auto templates are the strongest)
            return ok[(ok.Count - 1) - (rotation % ok.Count)].Id;
        }
    }
}
