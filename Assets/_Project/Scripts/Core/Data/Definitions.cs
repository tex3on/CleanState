using System.Collections.Generic;
using Newtonsoft.Json;

namespace GS.Core
{
    // ==========================================================================================
    //  DEFINITIONS = static game data loaded from StreamingAssets/Data/defs/*.json.
    //  They never change during a game. Runtime values live in State/*.cs.
    //  Every def has a string Id; display names come from localization/<lang>.json (key = Id).
    //  Doubles are for authoring only: Database.Bake() converts them to fixed-point longs.
    // ==========================================================================================

    /// <summary>Per-day output. Used by terrain, buildings and resources.</summary>
    public sealed class YieldsDef
    {
        public double Food, Production, Money, Science, PoliticalPower;

        [JsonIgnore] public long FoodFx, ProductionFx, MoneyFx, ScienceFx, PoliticalPowerFx;

        public void Bake()
        {
            FoodFx = Fx.FromDouble(Food); ProductionFx = Fx.FromDouble(Production); MoneyFx = Fx.FromDouble(Money);
            ScienceFx = Fx.FromDouble(Science); PoliticalPowerFx = Fx.FromDouble(PoliticalPower);
        }
    }

    /// <summary>
    /// One effect. Types: add_money, add_political_power, add_manpower, add_stability, add_science,
    /// add_modifier (Key, Value), add_building (Key = building id, Value = count, in capital region),
    /// unlock_unit (Key), unlock_building (Key), add_research_slot, set_ideology (Key).
    /// </summary>
    public sealed class EffectDef
    {
        public string Type;
        public string Key;
        public double Value;
        [JsonIgnore] public long ValueFx;
    }

    public sealed class TerrainDef
    {
        public string Id;
        public string Color = "#808080";
        public bool IsWater;
        public bool Passable = true;
        /// <summary>Multiplier on the days a unit needs to cross this hex (1.0 = plains).</summary>
        public double MoveCost = 1.0;
        /// <summary>Defender bonus, e.g. 0.25 = +25 %.</summary>
        public double DefenseBonus;
        /// <summary>Weight used by the placeholder map generator.</summary>
        public double GenWeight = 1.0;
        public YieldsDef Yields = new YieldsDef();

        [JsonIgnore] public long MoveCostFx, DefenseBonusFx;
        [JsonIgnore] public int Index;
    }

    /// <summary>Strategic resource found on hexes (iron, oil...). Produced per day by the owner of the hex.</summary>
    public sealed class ResourceDef
    {
        public string Id;
        public string Color = "#ffffff";
        public double AmountPerTile = 1.0;
        /// <summary>Chance (0..1) that a land hex of an allowed terrain gets this resource in the generator.</summary>
        public double GenChance = 0.02;
        public List<string> GenTerrains = new List<string>();

        [JsonIgnore] public long AmountPerTileFx;
        [JsonIgnore] public int Index;
    }

    public sealed class BuildingDef
    {
        public string Id;
        public string Category = "economy"; // economy | military | infrastructure | science
        /// <summary>Construction points needed.</summary>
        public double Cost = 100;
        /// <summary>Money paid when the order is placed.</summary>
        public double CostMoney;
        public int MaxPerRegion = 5;
        public int RequiredEra;
        public string RequiredTech;
        /// <summary>Output per building per day (before population scaling).</summary>
        public YieldsDef Yields = new YieldsDef();
        /// <summary>Construction points / day this building adds to the national pool (civilian industry).</summary>
        public double Construction;
        /// <summary>Military production points / day (military industry).</summary>
        public double MilitaryProduction;
        public double ManpowerPerDay;
        public double FortLevel;
        public bool SupplyHub;
        public bool Unlocked = true;
        /// <summary>Each building already in the region makes the next one this much more expensive (0.5 = +50 % per level). Used by "development".</summary>
        public double CostGrowth;

        [JsonIgnore] public long CostFx, CostMoneyFx, ConstructionFx, MilitaryProductionFx, ManpowerPerDayFx, FortLevelFx, CostGrowthFx;
    }

    /// <summary>
    /// A BATTALION type (or a support company when Support = true). Divisions are built from these in the division editor:
    /// up to Rules.DivisionMaxBattalions battalions + Rules.DivisionMaxSupport support companies.
    /// </summary>
    public sealed class UnitDef
    {
        public string Id;
        public string Category = "infantry"; // infantry | mobile | ranged | armor | support
        /// <summary>Support company: adds only the AddXxx fractions below to the division, no combat stats of its own.</summary>
        public bool Support;
        public double AddAttack, AddDefense, AddOrganization, AddSpeed, AddTrench;
        public int Era;
        public string RequiredTech;
        public bool Unlocked = true;

        public double Cost = 100;           // military production points
        public int Manpower = 1000;
        public double CostMoney;
        public Dictionary<string, double> Resources = new Dictionary<string, double>(); // one-off, at order time

        public double Attack = 10;
        public double Defense = 10;
        public double MaxStrength = 100;
        public double MaxOrganization = 60;
        /// <summary>Days to cross one plains hex.</summary>
        public double DaysPerHex = 2.0;
        /// <summary>AoE-style counters: damage multiplier vs category, e.g. { "mobile": 1.5 }.</summary>
        public Dictionary<string, double> BonusVs = new Dictionary<string, double>();
        public double UpkeepMoney = 0.1;

        [JsonIgnore] public long CostFx, CostMoneyFx, AttackFx, DefenseFx, MaxStrengthFx, MaxOrganizationFx, DaysPerHexFx, UpkeepMoneyFx;
        [JsonIgnore] public long AddAttackFx, AddDefenseFx, AddOrganizationFx, AddSpeedFx, AddTrenchFx;
        [JsonIgnore] public Dictionary<string, long> BonusVsFx = new Dictionary<string, long>();
        [JsonIgnore] public Dictionary<string, long> ResourcesFx = new Dictionary<string, long>();
    }

    public sealed class TechDef
    {
        public string Id;
        public string Category = "industry"; // industry | military | society | science
        public int Era;
        public double Cost = 100; // research points
        public List<string> Requires = new List<string>();
        public List<EffectDef> Effects = new List<EffectDef>();
        /// <summary>Position in the research screen grid.</summary>
        public int X, Y;

        [JsonIgnore] public long CostFx;
    }

    /// <summary>AoE/Civ-style age. Advancing costs money + science and requires N techs of the current era.</summary>
    public sealed class EraDef
    {
        public string Id;
        public int Index;
        public int RequiredTechsOfPreviousEra = 3;
        public double AdvanceMoney = 200;
        public double AdvanceScience = 0;
        public List<EffectDef> Effects = new List<EffectDef>();

        [JsonIgnore] public long AdvanceMoneyFx, AdvanceScienceFx;
    }

    public sealed class IdeologyDef
    {
        public string Id;
        public string Color = "#cccccc";
        /// <summary>Can declare war without a justification.</summary>
        public bool FreeWarDeclaration;
        public List<EffectDef> Effects = new List<EffectDef>();
    }

    /// <summary>HoI4-style law. One active law per Group.</summary>
    public sealed class LawDef
    {
        public string Id;
        public string Group;          // conscription | economy | trade
        public bool Default;
        public double PoliticalPowerCost = 100;
        public List<EffectDef> Effects = new List<EffectDef>();

        [JsonIgnore] public long PoliticalPowerCostFx;
    }

    public sealed class FocusDef
    {
        public string Id;
        public int Days = 70;
        public List<string> Requires = new List<string>();          // all of these
        public List<string> RequiresAny = new List<string>();       // at least one of these
        public List<string> MutuallyExclusive = new List<string>();
        public List<EffectDef> Effects = new List<EffectDef>();
        public int X, Y; // tree layout
    }

    public sealed class FocusTreeDef
    {
        public string Id;
        /// <summary>Country tags that use this tree. Empty + Generic = fallback tree.</summary>
        public List<string> Countries = new List<string>();
        public bool Generic;
        public List<FocusDef> Focuses = new List<FocusDef>();
    }

    /// <summary>
    /// National spirit: a permanent (or conditional) national trait made of modifiers. This is the FOUNDATION only:
    /// effects are plain add_modifier entries applied while the spirit is active. Content comes later.
    /// </summary>
    public sealed class SpiritDef
    {
        public string Id;
        public List<EffectDef> Effects = new List<EffectDef>();
    }

    /// <summary>
    /// Commander trait (defs/traits.json). Every field is a fraction (0.1 = +10 %, negative = a drawback) that applies to the divisions
    /// of the army the commander leads. The commander's level scales it (Rules.CommanderTraitLevelScale).
    /// </summary>
    public sealed class TraitDef
    {
        public string Id;
        public double Attack;            // added to the attack channel
        public double Defense;           // added to the defense channel
        public double OrgRecovery;       // x organization recovery per day
        public double Trench;            // x dig-in (trench) speed
        public double SupplyEfficiency;  // cuts the organization/strength lost out of supply (0.4 = 40 % less attrition)

        [JsonIgnore] public long AttackFx, DefenseFx, OrgRecoveryFx, TrenchFx, SupplyEfficiencyFx;
    }

    /// <summary>Placeholder commander names (defs/commander_names.json). The author supplies real ones later.</summary>
    public sealed class CommanderNamesDef
    {
        public List<string> Names = new List<string>();
    }

    /// <summary>Global tuning numbers (defines), like Paradox's defines file.</summary>
    public sealed class RulesDef
    {
        public double BasePoliticalPowerPerDay = 2.0;
        public double BaseSciencePerDay = 1.0;
        public double BaseConstructionPerDay = 5.0;
        public double BaseMilitaryProductionPerDay = 3.0;
        public int ResearchSlots = 3;
        public int MaxConstructionItemsInProgress = 5;
        public double FoodPerMillionPeople = 4.0;           // food eaten per day per 1M inhabitants
        public double PeoplePerFoodSurplus = 40.0;          // daily growth per point of food surplus
        public long PopulationPerWorkedTile = 20000;        // Civ5 idea: more people = more hexes worked
        public double ProductionToIndustry = 0.5;           // share of tile production that feeds construction / military industry
        public double RecruitableFraction = 0.02;           // of population per year, scaled by conscription law
        /// <summary>Length of a full playthrough the economy is balanced for (years). Used by the balance report as its default run length; no simulation rule reads it.</summary>
        public int TargetGameYears = 20;
        // ---- economy sinks and caps (Economy.cs); every share is a fraction, "per year" ones are paid out daily (/365)
        public double ManpowerPoolCapShare = 0;             // manpower pool cap, share of the population the country owns and controls (0 = no cap)
        public double ManpowerOverCapDecay = 0.01;          // per day, share of the pool above the cap (a grant, a lost region) that melts away
        public double ManpowerUpkeepPerYear = 0;            // people lost per year per division, share of its manpower cost (disease, desertion, replacements)
        public int UpkeepFreeDivisions = 6;                 // divisions above this make every division dearer (money and people) ...
        public double UpkeepPerExtraDivision = 0;           // ... by this share per extra division
        public double UpkeepExperienceFactor = 0;           // division upkeep x (1 + factor x experience / experienceMax)
        public double BuildingUpkeepPerYear = 0;            // money per year per finished building, share of its money cost ...
        public int BuildingUpkeepFreePerRegion = 4;         // ... x (1 + BuildingUpkeepPerExtra) for every building in the region beyond this many (a crowded region is dearer)
        public double BuildingUpkeepPerExtra = 0;
        public double SupplyPointUpkeepPerDay = 0;          // money per day per working supply point
        public double TreasuryFreeMonths = 0;               // a treasury above this many months of revenue leaks (0 = no leak) ...
        public double TreasuryOverflowDecay = 0;            // ... by this share of the excess per day
        public double AiMinNetIncomeShare = 0;              // the AI queues a building only if net income stays at least this share of revenue afterwards
        public int AiAnnexHubDays = 0;                      // the AI builds a supply hub on the city tile of a region it annexed within this many days (0 = off)
        public int AiPeaceUnsuppliedDays = 0;               // in peace an idle AI division without supply for this many days walks to the nearest supplied own tile (0 = off)
        public int SupplyRangeHexes = 8;
        /// <summary>Only for mod buildings with SupplyHub = true (the stock supply_hub building was replaced by supply points).</summary>
        public int SupplyHubRangeHexes = 6;
        public double OutOfSupplyOrgLossPerDay = 3.0;
        public double OutOfSupplyStrengthLossPerDay = 0.5;
        public double OrgRecoveryPerDay = 4.0;
        public double StrengthRecoveryPerDay = 1.0;
        // Soft stack limit per tile (scaled by tile size: limit x sqrt(area)). Above the soft limit every extra division costs organization
        // each day; the hard limit (also scaled) blocks entering.
        public int StackSoftLimit = 3;
        public int StackHardLimit = 6;
        public double StackOrgLossPerDay = 2.0;
        public double DeclareWarPoliticalPower = 50;
        public double BattleDamageScale = 0.08;
        public double OrgDamageMultiplier = 1.5;
        public int AiThinkIntervalDays = 7;
        // ---- AI war evaluation (WarEvaluation.cs): every condition must hold, relations only modify the power ratio
        public int AiWarMinDivisions = 4;               // ready divisions near the target border
        public double AiWarReadyFraction = 0.8;         // ready = strength and organization at least this share of the maximum, in supply
        public int AiWarBorderRadius = 4;               // "near the border" = within this many tile steps of an own tile touching the target
        public double AiWarPowerRatio = 1.5;            // own side power / target side power
        public double AiIndustryPower = 0.5;            // army-power points per 1.0 of daily construction + military production
        public double AiRelationWeight = 0.004;         // power-ratio modifier per relation point (hated target = stronger case); negative relations only help
        public double AiRelationModMax = 0.25;          // cap of that modifier (+-)
        public double AiGoalDevWeight = 40;             // goal region value per development level
        public double AiGoalCityBonus = 60;             // ... for a big city
        public double AiGoalResourceWeight = 15;        // ... per resource tile
        public double AiGoalPopWeight = 0.4;            // ... per 1000 inhabitants
        public double AiGoalMinValue = 350;             // a region counts as a war goal from this value
        public int AiGoalMaxRegions = 3;                // goals recorded with the war
        public int AiWarReserveDays = 60;               // money and manpower must cover this many days of upkeep
        public double AiWarManpowerUpkeepPerDay = 0.01; // manpower upkeep per division per day, as a share of its manpower cost (replacements)
        public int AiOtherBorderCover = 1;              // divisions that must stay near every other non-allied neighbour border
        public int AiWarCooldownDays = 365;             // between two wars declared by the same AI country
        // coalitions: allies that border an enemy join at once, the others after AllyJoinDelayDays and only if their side is losing (defenders: also because the partner was attacked)
        public int AllyJoinDelayDays = 30;
        // dynamic cap of the attacking side (members bordering the target): base, +1 per RatioStep of power ratio above RatioStart, at most Max
        public int AiWarSideBase = 3;
        public double AiWarSideRatioStart = 2.0;
        public double AiWarSideRatioStep = 0.5;
        public int AiWarSideMax = 6;
        // concentration plan (WarPlan.cs): a country that has a best war target but no ready army at that border moves divisions there in peace
        public int AiPlanGarrison = 1;                  // divisions kept at every other non-allied border while concentrating (never less than AiOtherBorderCover)
        public int AiPlanMovesPerThink = 3;             // divisions that start walking to the target border per weekly think (gradual, not a mass move)
        public int AiPlanMaxDays = 365;                 // a plan that did not end in a war after this many days is dropped ...
        public int AiPlanCooldownDays = 180;            // ... and the country plans nothing for this long
        public int AiPlanWalkSteps = 60;                // longest walk (tile steps) of a concentrating division
        // ---- war score, peace deals, capitulation (WarScore.cs, PeaceDeal.cs); all weights in score points, rates per day
        public int WarScoreOccupyDays = 30;             // an occupied enemy tile counts for the score after being held this long
        public double WarScoreTileRate = 0.05;          // points per occupied tile per day ...
        public double WarScoreDevWeight = 0.5;          // ... x (1 + this x development of its region)
        public double WarScoreCityMult = 5;             // ... x this for a region city tile
        public double WarScoreCapitalMult = 10;         // ... x this for the enemy capital city tile (instead of the city multiplier)
        public double WarScoreKill = 4;                 // points for destroying an enemy division in battle
        public double WarScoreLoss = 2;                 // points a side loses for each of its own destroyed divisions
        public double WarCostBase = 30;                 // region price in score points: base + development x PerDev + millions of people x PerMillionPop + big city + capital
        public double WarCostPerDev = 15;
        public double WarCostPerMillionPop = 20;
        public double WarCostBigCity = 60;
        public double WarCostCapital = 150;
        public double WarCostCityTileWeight = 5;        // the city tile counts this many tiles when the occupied share of a region is measured
        public double WarCostNotOccupiedMult = 2.0;     // price x this when the winner side holds nothing of the region ...
        public double WarCostOccupiedMult = 0.6;        // ... x this when it holds all of it (linear in between)
        public int WarCapitulationDays = 60;            // the capital city tile held by the enemy for this long ...
        public double WarCapitulationShare = 0.5;       // ... and more than this share of the country's tiles held by enemies at war: the country is defeated
        public int WarTruceDays = 1095;                 // after any peace the AI of those two countries does not declare war on each other for this long
        // world tension 0..100 (TensionSystem): points per cause; peace and the daily decay without war lower it
        public double TensionWarDeclared = 5, TensionRegionTransferred = 1.5, TensionCapitalCaptured = 3, TensionCapitulation = 8;
        public double TensionFoodDeficitRegion = 0.003;  // per region short of food, on the 1st of every month
        public double TensionPeace = 2.5, TensionDecayPerDay = 0.006;
        // cycles (week 2: Cycles.cs, Legacy.cs, Scars.cs). Legacy cards: one plus and one minus each (fractions unless noted)
        public int LegacyMaxCards = 3;
        public double LegacyStyleConquer = 2.5, LegacyStyleBuild = 0.01, LegacyStyleDiplomat = 1.0;   // play style = the largest of regions conquered / buildings / (peace deals + alliances) times these
        public double LegacyVeteransExperience = 50, LegacyVeteransOpinion = -20;                     // starting divisions' experience (points of experienceMax) / opinion of land neighbours
        public double LegacyTrenchesDefence = 0.10, LegacyTrenchesConstruction = -0.05;               // more defence on battlefield scars / construction speed
        public double LegacyRevancheAttack = 0.15, LegacyRevancheStability = -0.10;                   // attack against the country that took most of our regions / stability
        public double LegacyFactoriesProduction = 0.05; public int LegacyFactoriesDivisions = 1;       // production / divisions fewer at the start
        public int LegacyRoadsHubs = 1; public double LegacyRoadsIncome = -0.03;                        // ready hubs at the start / income
        public double LegacyGranariesFood = 0.10, LegacyGranariesManpower = -0.05;                     // food / recruits
        public double LegacyPeacemakerTension = -0.10, LegacyPeacemakerWarScore = -0.10;               // every tension rise while a Peacemaker lives / war score it can spend in a deal
        public double LegacyTrustedOpinion = 15, LegacyTrustedUpkeep = 0.05;                           // opinion of everybody / division money upkeep
        public int LegacyOathsYears = 10;                 // the Old Oaths alliance breaks after N years of the cycle (permanent oaths piled up and froze the world: balance_notes "Cycles")
        public double CycleWinnerOpinion = -20;           // the country with the most regions at the end of a cycle: opinion of its land neighbours at the next start
        public int CycleFrontSampleDays = 5;              // front-line and war-day counters are sampled every N days
        public int ScarMaxPerRegion = 2;
        public int ScarBattleKills = 3, ScarBattleCombatDays = 150; public double ScarBattleDefence = 0.10;
        public int ScarFrontierDays = 180, ScarFrontierHubsPerCountry = 1;
        public int WarAnnexUnrestDays = 180;            // a newly annexed region is restless this long
        public double WarAnnexOutputPenalty = 0.25;     // its money, production and science are cut by this share meanwhile
        public double WarAnnexStabilityPenalty = 0.01;  // the annexing country's stability target drops by this per restless region ...
        public double WarAnnexStabilityMax = 0.05;      // ... at most this much
        // AI peace: the winner demands its war goals up to its score, the loser accepts when exhausted or when it would otherwise lose more
        public int AiPeaceMinDays = 60;                 // no deal in the first days of a war
        public int AiExhaustionDays = 730;              // exhaustion from time: days / this
        public double AiExhaustionOccupied = 2.0;       // ... plus this x the share of the side's own tiles held by enemies
        public double AiExhaustionScore = 300;          // ... plus the score deficit / this
        public int AiDealMaxRegions = 1;                // regions an AI winner asks for in one deal (no land rush)
        public double AiAcceptExhaustion = 0.5;         // a loser accepts a deal at this exhaustion
        public double AiWhitePeaceExhaustion = 1.0;     // an AI at this exhaustion accepts / offers white peace
        public double StartingStability = 0.6;

        // ---- divisions
        public int DivisionMaxBattalions = 9;
        public int DivisionMaxSupport = 3;
        /// <summary>Division cost = sum of its parts × this (so 9 battalions cost about one old "unit").</summary>
        public double DivisionCostFactor = 0.12;

        // ---- supply points (tile supply sources)
        public double SupplyPointCostMoney = 120;
        public int SupplyPointBuildDays = 20;
        public int SupplyPointMaxPerRegion = 2;
        public int SupplyPointMaxPerCountry = 20;
        public int SupplyPointBaseRange = 4;            // standard steps
        public int SupplyPointRangePerDevelopment = 1;  // steps per development level of the tile's region
        public int SupplyPointMaxDevelopmentBonus = 5;  // cap of the development part

        // ---- development (building "development", level 0..5 per region)
        public double DevMoneyPerLevel = 0.15;
        public double DevProductionPerLevel = 0.05;
        public double DevPopGrowthPerLevel = 0.10;
        public double DevStabilityPerLevel = 0.02;      // country stability target, per average level
        public double DevTerrainPenaltyCutPerLevel = 0.15; // share of the terrain move penalty removed per level
        public int DevEasySupplyLevel = 3;              // from this level hard terrain costs no extra supply range

        // ---- links between regions
        public double RoadMoveBonusPerLevel = 0.12;
        public double RailMoveBonusPerLevel = 0.15;
        public int MaxRoadLevel = 3;
        public int MaxRailLevel = 2;
        public double RoadCostMoney = 80;
        public double RailCostMoney = 160;
        public int LinkBuildDays = 30;

        // ---- cities
        public double CityZoneDefenseBonus = 0.35;
        public double SiegeBaseDays = 4;
        public double SiegeDaysPerFort = 2;
        public double SiegeDaysPerDevelopment = 1;
        public double SiegePerDivisionPerDay = 1.0;

        // ---- fronts, fog
        public int VisionRange = 2;
        public double EstimateError = 0.3;
        public int MainOpMinWidth = 3;
        public int MainOpMinEnemyDivisions = 2;
        public double MainOpAttackBonus = 0.10;
        public int FrontRefreshDays = 5;
        public int FrontOrderDays = 3;
        // contiguous advance: an enemy tile may only be captured next to a tile of the country's connected supply network, and at most this many tiles
        // deeper than the least advanced front tile around it (so a spearhead cannot outrun its flanks)
        public int FrontMaxSalientDepth = 2;
        public int FrontFlankRadius = 3;                // "around it" = within this many tile steps
        // enclaves: a cut-off group of at most EnclaveMaxTiles tiles, fully enclosed by one enemy, flips to him after EnclaveCollapseDays; divisions inside break out
        // (a clear route of at most EnclaveRetreatSteps steps to a connected own tile) or starve and surrender after EnclaveSurrenderDays
        public int EnclaveMaxTiles = 3;
        public int EnclaveCollapseDays = 10;
        public int EnclaveSurrenderDays = 10;
        public int EnclaveRetreatSteps = 4;
        public double EnclaveOrgLossPerDay = 5.0;
        public double EnclaveStrengthLossPerDay = 2.0;
        // retreat mode (Retreat.cs): a division that cannot get home may withdraw through hostile tiles without capturing them
        public double RetreatOrgThreshold = 0.20;       // organization below this fraction of the maximum (and not at home) -> retreat
        public int RetreatCutoffDays = 5;               // days on an own tile outside the supply network (a group the enclave rule does not cover) before retreat
        public int RetreatSiegeDays = 10;               // days on a closed big-city region (not part of the siege) before retreat
        public int RetreatMaxSteps = 8;                 // the destination is at most this many tile steps away
        public int RetreatCooldownDays = 3;             // after arriving a division cannot walk into hostile land for this many days

        // ---- idle divisions on an overfull tile (FrontSystem.ShedOverfull)
        public int StackShedMaxSteps = 4;               // an idle division above the soft stack limit walks to an own supplied tile with room at most this many steps away (0 = off)
        public int StuckResetDays = 30;                 // a division blocked on its order for more than this many days in a row loses the order and is planned again (0 = off)

        // ---- combat channels
        public double TrenchPerDay = 0.004;       // defense bonus gained per day standing still (fraction)
        public double TrenchMax = 0.20;
        public double ExperiencePerBattleDay = 0.5;
        public double ExperienceMax = 100;
        public double ExperienceBonusMax = 0.15;

        // ---- commanders (generated per country at game start)
        public int CommanderBaseCount = 3;              // commanders per country ...
        public int CommanderRegionsPerExtra = 10;       // ... plus one per this many regions owned at the start
        public int CommanderMaxLevel = 5;
        /// <summary>XP needed to reach level 2, 3, 4, 5 (one entry per level step).</summary>
        public List<double> CommanderXpLevels = new List<double> { 50, 150, 350, 700 };
        /// <summary>Command limit: the most divisions an army with a general of level 1, 2, 3, 4, 5 keeps (levels 1-2 major general, 3-4 lieutenant general, 5 general). Applies to human countries; the surplus goes to the Reserve army.</summary>
        public List<int> CommanderDivisionLimit = new List<int> { 12, 12, 18, 18, 24 };
        public double CommanderXpPerBattleDay = 2.0;    // per battle day, once per commander (not per division)
        public double CommanderLevelBonus = 0.02;       // attack AND defense bonus per level, even without traits
        public double CommanderTraitLevelScale = 0.15;  // trait modifiers are multiplied by 1 + this x (level - 1)
        public int CommanderTraitLevel = 3;             // a commander of this level (or higher) with a free trait slot learns one more trait

        // ---- training (division sits on an own tile and gains experience)
        public int TrainingMinDays = 5;
        public int TrainingMaxDays = 90;
        public double TrainingExperiencePerDay = 1.0;   // x (1 + experience_gain); a battle day gives experiencePerBattleDay
        public double TrainingExperienceCap = 50;       // training alone never takes a division above this (of experienceMax)
        public double TrainingMoneyPerDay = 1.0;        // per division per day
        public int TrainingManpowerPerDay = 10;         // per division per day (upkeep of the men tied up in the drill)

        // ---- reinforcement priority (extra strength recovery paid from the manpower pool)
        public double ReinforceStrengthPerDay = 3.0;    // on top of the free natural strengthRecoveryPerDay
    }
}
