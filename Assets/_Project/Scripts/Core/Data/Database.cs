using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace GS.Core
{
    /// <summary>
    /// All definitions, indexed. Built once by DataLoader, then read-only.
    /// </summary>
    public sealed class Database
    {
        public RulesDef Rules = new RulesDef();
        public List<TerrainDef> Terrains = new List<TerrainDef>();
        public List<ResourceDef> Resources = new List<ResourceDef>();
        public List<BuildingDef> Buildings = new List<BuildingDef>();
        public List<UnitDef> Units = new List<UnitDef>();
        public List<TechDef> Techs = new List<TechDef>();
        public List<EraDef> Eras = new List<EraDef>();
        public List<IdeologyDef> Ideologies = new List<IdeologyDef>();
        public List<LawDef> Laws = new List<LawDef>();
        public List<FocusTreeDef> FocusTrees = new List<FocusTreeDef>();
        public List<SpiritDef> Spirits = new List<SpiritDef>();
        public readonly Dictionary<string, SpiritDef> SpiritById = new Dictionary<string, SpiritDef>();
        /// <summary>Commander traits in file order (the order matters: it is what the deterministic generator indexes into).</summary>
        public List<TraitDef> Traits = new List<TraitDef>();
        public readonly Dictionary<string, TraitDef> TraitById = new Dictionary<string, TraitDef>();
        public List<string> CommanderNames = new List<string>();

        public readonly Dictionary<string, TerrainDef> TerrainById = new Dictionary<string, TerrainDef>();
        public readonly Dictionary<string, ResourceDef> ResourceById = new Dictionary<string, ResourceDef>();
        public readonly Dictionary<string, BuildingDef> BuildingById = new Dictionary<string, BuildingDef>();
        public readonly Dictionary<string, UnitDef> UnitById = new Dictionary<string, UnitDef>();
        public readonly Dictionary<string, TechDef> TechById = new Dictionary<string, TechDef>();
        public readonly Dictionary<string, IdeologyDef> IdeologyById = new Dictionary<string, IdeologyDef>();
        public readonly Dictionary<string, LawDef> LawById = new Dictionary<string, LawDef>();
        public readonly Dictionary<string, FocusTreeDef> FocusTreeById = new Dictionary<string, FocusTreeDef>();
        public readonly Dictionary<string, FocusDef> FocusById = new Dictionary<string, FocusDef>();

        public long RulesFx(double v) { return Fx.FromDouble(v); }

        /// <summary>Converts authoring doubles to fixed-point and builds lookups. Call once after loading.</summary>
        public void Bake()
        {
            TerrainById.Clear(); ResourceById.Clear(); BuildingById.Clear(); UnitById.Clear(); TechById.Clear();
            IdeologyById.Clear(); LawById.Clear(); FocusTreeById.Clear(); FocusById.Clear(); SpiritById.Clear();

            for (int i = 0; i < Terrains.Count; i++)
            {
                var t = Terrains[i];
                t.Index = i; t.MoveCostFx = Fx.FromDouble(t.MoveCost); t.DefenseBonusFx = Fx.FromDouble(t.DefenseBonus);
                if (t.Yields == null) t.Yields = new YieldsDef();
                t.Yields.Bake();
                TerrainById[t.Id] = t;
            }
            for (int i = 0; i < Resources.Count; i++)
            {
                var r = Resources[i];
                r.Index = i; r.AmountPerTileFx = Fx.FromDouble(r.AmountPerTile);
                ResourceById[r.Id] = r;
            }
            foreach (var b in Buildings)
            {
                b.CostFx = Fx.FromDouble(b.Cost); b.CostMoneyFx = Fx.FromDouble(b.CostMoney); b.ConstructionFx = Fx.FromDouble(b.Construction);
                b.MilitaryProductionFx = Fx.FromDouble(b.MilitaryProduction); b.ManpowerPerDayFx = Fx.FromDouble(b.ManpowerPerDay);
                b.FortLevelFx = Fx.FromDouble(b.FortLevel); b.CostGrowthFx = Fx.FromDouble(b.CostGrowth);
                if (b.Yields == null) b.Yields = new YieldsDef();
                b.Yields.Bake();
                BuildingById[b.Id] = b;
            }
            foreach (var u in Units)
            {
                u.CostFx = Fx.FromDouble(u.Cost); u.CostMoneyFx = Fx.FromDouble(u.CostMoney);
                u.AttackFx = Fx.FromDouble(u.Attack); u.DefenseFx = Fx.FromDouble(u.Defense);
                u.MaxStrengthFx = Fx.FromDouble(u.MaxStrength); u.MaxOrganizationFx = Fx.FromDouble(u.MaxOrganization);
                u.DaysPerHexFx = Fx.FromDouble(u.DaysPerHex); u.UpkeepMoneyFx = Fx.FromDouble(u.UpkeepMoney);
                u.AddAttackFx = Fx.FromDouble(u.AddAttack); u.AddDefenseFx = Fx.FromDouble(u.AddDefense); u.AddOrganizationFx = Fx.FromDouble(u.AddOrganization);
                u.AddSpeedFx = Fx.FromDouble(u.AddSpeed); u.AddTrenchFx = Fx.FromDouble(u.AddTrench);
                u.BonusVsFx.Clear(); u.ResourcesFx.Clear();
                if (u.BonusVs != null) foreach (var kv in u.BonusVs) u.BonusVsFx[kv.Key] = Fx.FromDouble(kv.Value);
                if (u.Resources != null) foreach (var kv in u.Resources) u.ResourcesFx[kv.Key] = Fx.FromDouble(kv.Value);
                UnitById[u.Id] = u;
            }
            foreach (var t in Techs) { t.CostFx = Fx.FromDouble(t.Cost); BakeEffects(t.Effects); TechById[t.Id] = t; }
            Eras.Sort((a, b) => a.Index.CompareTo(b.Index));
            foreach (var e in Eras) { e.AdvanceMoneyFx = Fx.FromDouble(e.AdvanceMoney); e.AdvanceScienceFx = Fx.FromDouble(e.AdvanceScience); BakeEffects(e.Effects); }
            foreach (var i in Ideologies) { BakeEffects(i.Effects); IdeologyById[i.Id] = i; }
            foreach (var l in Laws) { l.PoliticalPowerCostFx = Fx.FromDouble(l.PoliticalPowerCost); BakeEffects(l.Effects); LawById[l.Id] = l; }
            foreach (var sp in Spirits) { BakeEffects(sp.Effects); SpiritById[sp.Id] = sp; }
            TraitById.Clear();
            foreach (var tr in Traits)
            {
                tr.AttackFx = Fx.FromDouble(tr.Attack); tr.DefenseFx = Fx.FromDouble(tr.Defense); tr.OrgRecoveryFx = Fx.FromDouble(tr.OrgRecovery);
                tr.TrenchFx = Fx.FromDouble(tr.Trench); tr.SupplyEfficiencyFx = Fx.FromDouble(tr.SupplyEfficiency);
                TraitById[tr.Id] = tr;
            }
            foreach (var tree in FocusTrees)
            {
                FocusTreeById[tree.Id] = tree;
                foreach (var f in tree.Focuses) { BakeEffects(f.Effects); FocusById[f.Id] = f; }
            }
        }

        static void BakeEffects(List<EffectDef> effects)
        {
            if (effects == null) return;
            foreach (var e in effects) e.ValueFx = Fx.FromDouble(e.Value);
        }

        public FocusTreeDef FocusTreeFor(string tag, string explicitId)
        {
            FocusTreeDef t;
            if (!string.IsNullOrEmpty(explicitId) && FocusTreeById.TryGetValue(explicitId, out t)) return t;
            foreach (var tree in FocusTrees) if (tree.Countries != null && tree.Countries.Contains(tag)) return tree;
            foreach (var tree in FocusTrees) if (tree.Generic) return tree;
            return null;
        }

        public TerrainDef TerrainAt(int index) { return Terrains[index]; }
    }

    /// <summary>
    /// Loads Data/defs/*.json and optional mod folders on top (same Id = replace, new Id = add).
    /// Pure System.IO so it runs in the Editor, in builds (desktop) and in headless tests.
    /// </summary>
    public static class DataLoader
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
        };

        /// <param name="dataRoot">Folder that contains defs/, localization/, scenarios/.</param>
        /// <param name="modRoots">Optional mod folders with the same layout, applied in order.</param>
        public static Database LoadDatabase(string dataRoot, IList<string> modRoots = null)
        {
            var db = new Database();
            var roots = new List<string> { dataRoot };
            if (modRoots != null) roots.AddRange(modRoots);

            foreach (var root in roots)
            {
                string defs = Path.Combine(root, "defs");
                if (!Directory.Exists(defs)) continue;

                var rules = ReadOptional<RulesDef>(Path.Combine(defs, "rules.json"));
                if (rules != null) db.Rules = rules;

                Merge(db.Terrains, ReadList<TerrainDef>(defs, "terrain.json"), x => x.Id);
                Merge(db.Resources, ReadList<ResourceDef>(defs, "resources.json"), x => x.Id);
                Merge(db.Buildings, ReadList<BuildingDef>(defs, "buildings.json"), x => x.Id);
                Merge(db.Units, ReadList<UnitDef>(defs, "units.json"), x => x.Id);
                Merge(db.Techs, ReadList<TechDef>(defs, "techs.json"), x => x.Id);
                Merge(db.Eras, ReadList<EraDef>(defs, "eras.json"), x => x.Id);
                Merge(db.Ideologies, ReadList<IdeologyDef>(defs, "ideologies.json"), x => x.Id);
                Merge(db.Laws, ReadList<LawDef>(defs, "laws.json"), x => x.Id);
                Merge(db.FocusTrees, ReadList<FocusTreeDef>(defs, "focus_trees.json"), x => x.Id);
                Merge(db.Spirits, ReadList<SpiritDef>(defs, "spirits.json"), x => x.Id);
                Merge(db.Traits, ReadList<TraitDef>(defs, "traits.json"), x => x.Id);
                var names = ReadOptional<CommanderNamesDef>(Path.Combine(defs, "commander_names.json"));
                if (names != null && names.Names != null && names.Names.Count > 0) db.CommanderNames = names.Names;
            }
            db.Bake();
            return db;
        }

        public static ScenarioDef LoadScenario(string dataRoot, string scenarioId, out MapData map)
        {
            string dir = Path.Combine(Path.Combine(dataRoot, "scenarios"), scenarioId);
            var scenario = JsonConvert.DeserializeObject<ScenarioDef>(File.ReadAllText(Path.Combine(dir, "scenario.json")), Settings);
            map = null;
            if (!string.IsNullOrEmpty(scenario.Map) && scenario.Map != "procedural")
            {
                string mapPath = Path.Combine(dir, scenario.Map);
                map = JsonConvert.DeserializeObject<MapData>(File.ReadAllText(mapPath), Settings);
            }
            return scenario;
        }

        public static Dictionary<string, string> LoadLocalization(string dataRoot, string language)
        {
            string path = Path.Combine(Path.Combine(dataRoot, "localization"), language + ".json");
            if (!File.Exists(path)) return new Dictionary<string, string>();
            return JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path), Settings);
        }

        static T ReadOptional<T>(string path) where T : class
        {
            if (!File.Exists(path)) return null;
            try { return JsonConvert.DeserializeObject<T>(File.ReadAllText(path), Settings); }
            catch (Exception e) { throw new InvalidDataException("JSON error in " + path + ": " + e.Message, e); }
        }

        static List<T> ReadList<T>(string defsDir, string file)
        {
            string path = Path.Combine(defsDir, file);
            if (!File.Exists(path)) return new List<T>();
            try { return JsonConvert.DeserializeObject<List<T>>(File.ReadAllText(path), Settings) ?? new List<T>(); }
            catch (Exception e) { throw new InvalidDataException("JSON error in " + path + ": " + e.Message, e); }
        }

        static void Merge<T>(List<T> target, List<T> incoming, Func<T, string> id)
        {
            foreach (var item in incoming)
            {
                int idx = target.FindIndex(x => id(x) == id(item));
                if (idx >= 0) target[idx] = item; else target.Add(item);
            }
        }
    }

    /// <summary>Checks cross-references in the data so typos show up as clear errors, not as crashes mid-game.</summary>
    public static class DataValidator
    {
        public static List<string> Validate(Database db, ScenarioDef scenario = null)
        {
            var errors = new List<string>();
            Action<bool, string> check = (ok, msg) => { if (!ok) errors.Add(msg); };

            if (db.Terrains.Count == 0) errors.Add("terrain.json: no terrains");
            foreach (var r in db.Resources)
                foreach (var t in r.GenTerrains) check(db.TerrainById.ContainsKey(t), "resource " + r.Id + ": unknown terrain " + t);
            foreach (var b in db.Buildings)
                check(string.IsNullOrEmpty(b.RequiredTech) || db.TechById.ContainsKey(b.RequiredTech), "building " + b.Id + ": unknown tech " + b.RequiredTech);
            foreach (var u in db.Units)
            {
                check(string.IsNullOrEmpty(u.RequiredTech) || db.TechById.ContainsKey(u.RequiredTech), "unit " + u.Id + ": unknown tech " + u.RequiredTech);
                foreach (var res in u.Resources.Keys) check(db.ResourceById.ContainsKey(res), "unit " + u.Id + ": unknown resource " + res);
                check(u.DaysPerHex > 0, "unit " + u.Id + ": DaysPerHex must be > 0");
            }
            foreach (var t in db.Techs)
            {
                foreach (var req in t.Requires) check(db.TechById.ContainsKey(req), "tech " + t.Id + ": unknown prerequisite " + req);
                ValidateEffects(db, "tech " + t.Id, t.Effects, errors);
            }
            foreach (var tree in db.FocusTrees)
                foreach (var f in tree.Focuses)
                {
                    foreach (var req in f.Requires) check(db.FocusById.ContainsKey(req), "focus " + f.Id + ": unknown prerequisite " + req);
                    foreach (var req in f.RequiresAny) check(db.FocusById.ContainsKey(req), "focus " + f.Id + ": unknown prerequisite " + req);
                    foreach (var ex in f.MutuallyExclusive) check(db.FocusById.ContainsKey(ex), "focus " + f.Id + ": unknown exclusive " + ex);
                    ValidateEffects(db, "focus " + f.Id, f.Effects, errors);
                }
            foreach (var sp in db.Spirits) ValidateEffects(db, "spirit " + sp.Id, sp.Effects, errors);
            var groups = new HashSet<string>();
            foreach (var l in db.Laws) { if (l.Default) check(groups.Add(l.Group), "laws: two defaults in group " + l.Group); ValidateEffects(db, "law " + l.Id, l.Effects, errors); }
            var rl = db.Rules;
            check(rl.SupplyPointCostMoney >= 0 && rl.SupplyPointBuildDays >= 0, "rules: supply point cost/days must be >= 0");
            check(rl.SupplyPointMaxPerRegion >= 1 && rl.SupplyPointMaxPerCountry >= 1, "rules: supply point limits must be >= 1");
            check(rl.AiWarMinDivisions >= 1 && rl.AiWarPowerRatio > 0 && rl.AiWarReadyFraction > 0 && rl.AiWarReadyFraction <= 1 && rl.AiWarBorderRadius >= 1, "rules: AI war readiness rules invalid");
            check(rl.AiGoalMaxRegions >= 1 && rl.AiGoalMinValue >= 0 && rl.AiWarReserveDays >= 0 && rl.AiOtherBorderCover >= 0 && rl.AiWarCooldownDays >= 0 && rl.AllyJoinDelayDays >= 0, "rules: AI war goal and cooldown rules invalid");
            check(rl.AiWarSideBase >= 1 && rl.AiWarSideMax >= rl.AiWarSideBase && rl.AiWarSideRatioStep > 0, "rules: AI war side cap invalid");
            check(rl.WarScoreOccupyDays >= 0 && rl.WarScoreTileRate >= 0 && rl.WarScoreKill >= 0 && rl.WarScoreLoss >= 0 && rl.WarScoreCityMult >= 1 && rl.WarScoreCapitalMult >= 1, "rules: war score rates invalid");
            check(rl.WarCostBase >= 0 && rl.WarCostPerDev >= 0 && rl.WarCostPerMillionPop >= 0 && rl.WarCostNotOccupiedMult >= rl.WarCostOccupiedMult && rl.WarCostOccupiedMult > 0 && rl.WarCostCityTileWeight >= 1, "rules: war cost invalid");
            check(rl.WarCapitulationDays >= 0 && rl.WarCapitulationShare >= 0 && rl.WarCapitulationShare < 1 && rl.WarTruceDays >= 0 && rl.WarAnnexUnrestDays >= 0 && rl.WarAnnexOutputPenalty >= 0 && rl.WarAnnexOutputPenalty < 1, "rules: capitulation, truce or annexation numbers invalid");
            check(rl.AiPeaceMinDays >= 0 && rl.AiDealMaxRegions >= 1 && rl.AiExhaustionDays >= 1 && rl.AiExhaustionScore > 0 && rl.AiAcceptExhaustion >= 0 && rl.AiWhitePeaceExhaustion >= 0, "rules: AI peace numbers invalid");
            check(rl.AiPlanGarrison >= 0 && rl.AiPlanMovesPerThink >= 1 && rl.AiPlanMaxDays >= 1 && rl.AiPlanCooldownDays >= 0 && rl.AiPlanWalkSteps >= 1, "rules: AI concentration plan rules invalid");
            check(rl.FrontMaxSalientDepth >= 1 && rl.FrontFlankRadius >= 1, "rules: frontMaxSalientDepth and frontFlankRadius must be >= 1");
            check(rl.EnclaveMaxTiles >= 1 && rl.EnclaveCollapseDays >= 1 && rl.EnclaveSurrenderDays >= 1 && rl.EnclaveRetreatSteps >= 0, "rules: enclave limits invalid");
            check(rl.EnclaveOrgLossPerDay >= 0 && rl.EnclaveStrengthLossPerDay >= 0, "rules: enclave losses must be >= 0");
            check(rl.RetreatOrgThreshold >= 0 && rl.RetreatOrgThreshold <= 1 && rl.RetreatCutoffDays >= 0 && rl.RetreatSiegeDays >= 0 && rl.RetreatMaxSteps >= 1 && rl.RetreatCooldownDays >= 0, "rules: retreat limits invalid");
            check(rl.StackShedMaxSteps >= 0 && rl.StuckResetDays >= 0, "rules: stackShedMaxSteps and stuckResetDays must be >= 0");
            check(rl.SupplyPointBaseRange >= 0 && rl.SupplyPointRangePerDevelopment >= 0 && rl.SupplyPointMaxDevelopmentBonus >= 0, "rules: supply point ranges must be >= 0");
            check(rl.TargetGameYears >= 1, "rules: targetGameYears must be >= 1");
            check(rl.ManpowerPoolCapShare >= 0 && rl.ManpowerPoolCapShare < 1 && rl.ManpowerOverCapDecay >= 0 && rl.ManpowerOverCapDecay <= 1 && rl.ManpowerUpkeepPerYear >= 0, "rules: manpower pool cap, decay or upkeep invalid");
            check(rl.UpkeepFreeDivisions >= 0 && rl.UpkeepPerExtraDivision >= 0 && rl.UpkeepExperienceFactor >= 0 && rl.BuildingUpkeepPerYear >= 0 && rl.BuildingUpkeepFreePerRegion >= 0 && rl.BuildingUpkeepPerExtra >= 0 && rl.SupplyPointUpkeepPerDay >= 0, "rules: upkeep numbers must be >= 0");
            check(rl.TensionWarDeclared >= 0 && rl.TensionRegionTransferred >= 0 && rl.TensionCapitalCaptured >= 0 && rl.TensionCapitulation >= 0 && rl.TensionFoodDeficitRegion >= 0 && rl.TensionPeace >= 0 && rl.TensionDecayPerDay >= 0, "rules: tension weights must not be negative");
            check(rl.TreasuryFreeMonths >= 0 && rl.TreasuryOverflowDecay >= 0 && rl.TreasuryOverflowDecay <= 1 && rl.AiMinNetIncomeShare >= 0 && rl.AiMinNetIncomeShare < 1, "rules: treasury overflow or AI income floor invalid");
            check(rl.AiAnnexHubDays >= 0 && rl.AiPeaceUnsuppliedDays >= 0, "rules: aiAnnexHubDays / aiPeaceUnsuppliedDays must not be negative");
            check(rl.CommanderBaseCount >= 0 && rl.CommanderRegionsPerExtra >= 1, "rules: commander count rules invalid");
            check(rl.CommanderMaxLevel >= 1 && rl.CommanderXpLevels != null && rl.CommanderXpLevels.Count >= rl.CommanderMaxLevel - 1, "rules: commanderXpLevels needs one entry per level above 1");
            check(rl.CommanderDivisionLimit != null && rl.CommanderDivisionLimit.Count >= rl.CommanderMaxLevel && rl.CommanderDivisionLimit.TrueForAll(x => x >= 1), "rules: commanderDivisionLimit needs one entry (>= 1) per commander level");
            if (rl.CommanderXpLevels != null)
                for (int i = 1; i < rl.CommanderXpLevels.Count; i++) check(rl.CommanderXpLevels[i] > rl.CommanderXpLevels[i - 1], "rules: commanderXpLevels must increase");
            check(rl.TrainingMinDays >= 1 && rl.TrainingMaxDays >= rl.TrainingMinDays, "rules: training day limits invalid");
            check(rl.TrainingExperienceCap > 0 && rl.TrainingExperienceCap <= rl.ExperienceMax, "rules: trainingExperienceCap must be in (0, experienceMax]");
            check(rl.TrainingMoneyPerDay >= 0 && rl.TrainingManpowerPerDay >= 0 && rl.ReinforceStrengthPerDay >= 0, "rules: training/reinforce costs must be >= 0");
            foreach (var tr in db.Traits) check(tr.SupplyEfficiency <= 1.0, "trait " + tr.Id + ": supplyEfficiency above 1.0");
            check(db.Traits.Count == db.TraitById.Count, "traits.json: duplicate trait id");
            for (int i = 0; i < db.Eras.Count; i++) check(db.Eras[i].Index == i, "eras: indexes must be 0..N-1 without gaps");

            if (scenario != null)
            {
                var tags = new HashSet<string>();
                foreach (var c in scenario.Countries)
                {
                    check(!string.IsNullOrEmpty(c.Tag), "scenario: country without tag");
                    check(tags.Add(c.Tag), "scenario: duplicate tag " + c.Tag);
                    check(db.IdeologyById.ContainsKey(c.Ideology), "country " + c.Tag + ": unknown ideology " + c.Ideology);
                    foreach (var t in c.StartTechs) check(db.TechById.ContainsKey(t), "country " + c.Tag + ": unknown tech " + t);
                    foreach (var kv in c.Laws) check(db.LawById.ContainsKey(kv.Value), "country " + c.Tag + ": unknown law " + kv.Value);
                }
                foreach (var c in scenario.Countries) foreach (var sp in c.Spirits) check(db.SpiritById.ContainsKey(sp), "country " + c.Tag + ": unknown spirit " + sp);
                foreach (var r in scenario.Regions)
                {
                    check(r.Owner == null || tags.Contains(r.Owner), "region " + r.Id + ": unknown owner " + r.Owner);
                    foreach (var b in r.Buildings.Keys) check(db.BuildingById.ContainsKey(b), "region " + r.Id + ": unknown building " + b);
                }
            }
            return errors;
        }

        static readonly HashSet<string> EffectTypes = new HashSet<string>
        {
            "add_money", "add_political_power", "add_manpower", "add_stability", "add_science", "add_modifier",
            "add_building", "unlock_unit", "unlock_building", "add_research_slot", "set_ideology", "add_spirit", "remove_spirit"
        };

        static void ValidateEffects(Database db, string owner, List<EffectDef> effects, List<string> errors)
        {
            if (effects == null) return;
            foreach (var e in effects)
            {
                if (!EffectTypes.Contains(e.Type)) { errors.Add(owner + ": unknown effect type " + e.Type); continue; }
                if (e.Type == "unlock_unit" && !db.UnitById.ContainsKey(e.Key)) errors.Add(owner + ": unlock_unit unknown " + e.Key);
                if ((e.Type == "unlock_building" || e.Type == "add_building") && !db.BuildingById.ContainsKey(e.Key)) errors.Add(owner + ": unknown building " + e.Key);
                if (e.Type == "set_ideology" && !db.IdeologyById.ContainsKey(e.Key)) errors.Add(owner + ": unknown ideology " + e.Key);
                if ((e.Type == "add_spirit" || e.Type == "remove_spirit") && !db.SpiritById.ContainsKey(e.Key)) errors.Add(owner + ": unknown spirit " + e.Key);
                if (e.Type == "add_modifier" && !Modifiers.Known.Contains(e.Key)) errors.Add(owner + ": unknown modifier " + e.Key);
            }
        }
    }
}
