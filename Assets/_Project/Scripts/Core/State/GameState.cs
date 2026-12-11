using System.Collections.Generic;
using Newtonsoft.Json;

namespace GS.Core
{
    // ==========================================================================================
    //  STATE = everything that changes during a game. Serialized as-is into save files.
    //  Rules: plain public fields, no references between objects (use indexes / ids),
    //  fixed-point longs (Fx) instead of floats. Derived lookups live in SimCache, not here.
    // ==========================================================================================

    /// <summary>Names of the game modes (GameState.GameMode).</summary>
    public static class GameModes { public const string Sandbox = "sandbox", Cycles = "cycles"; }

    public sealed class GameState
    {
        /// <summary>Save format version. Bumped when the saved state changes in a way old saves cannot represent (2 = commanders, training, reinforcement; 3 = enclave timers and cut-off divisions; 4 = standing fronts and the auto-cover flag; 5 = retreat mode; 6 = AI war evaluation: war goals, pending allies, declare cooldown; 7 = AI concentration plan; 8 = war score, peace deals, truces, annexation unrest; 9 = days a division has waited on an order without progress). SaveSystem rejects other versions with a clear error.</summary>
        public const int CurrentVersion = 14;   // 14: cycles (CycleNumber, Cycle, CycleHistory, Scars, GhostOwners, CycleOver, LegacyOffers, CountryState.Legacy); 13: world tension (Tension, TensionLog, TensionCalm); 12: UnitState.UnsuppliedDays (AI peace rule); 11: ArmyGroup.Reserve (general command limit)
        public int Version = CurrentVersion;
        public string ScenarioId;
        public GameDate Date;
        public long Tick;
        public DeterministicRandom Rng = new DeterministicRandom();

        /// <summary>Game mode chosen on the map menu: GameModes.Sandbox or GameModes.Cycles (the Great Coming of week 2). Saved; a save without it is a sandbox game.</summary>
        public string GameMode = GameModes.Sandbox;

        /// <summary>World tension 0..100 (Fx, 100 = 100000), TensionSystem. No gameplay effect yet (the thresholds only log).</summary>
        public long Tension;
        /// <summary>The last causes of a change, newest last (at most TensionSystem.LogSize): the "why it changed" tooltip.</summary>
        public List<TensionCause> TensionLog = new List<TensionCause>();
        /// <summary>Decay applied since the last 1st of a month (Fx): logged then as one "a month without war" cause.</summary>
        public long TensionCalm;

        // ---- cycles (week 2 batch, items 4-8; see Core/Sim/Cycles.cs). Counters are kept in every mode; the Great Coming only in Cycles mode.
        /// <summary>1 for the first world; +1 at every reset.</summary>
        public int CycleNumber = 1;
        /// <summary>Counters of the running cycle (what the summary shows, where scars appear).</summary>
        public CycleRun Cycle = new CycleRun();
        /// <summary>Finished cycles, oldest first.</summary>
        public List<CycleRecord> CycleHistory = new List<CycleRecord>();
        /// <summary>Permanent scars of every finished cycle (ascending Tile, then Type).</summary>
        public List<ScarState> Scars = new List<ScarState>();
        /// <summary>Owner of every region at the end of the last cycle (the faint ghost borders), empty in cycle 1.</summary>
        public List<int> GhostOwners = new List<int>();
        /// <summary>The Great Coming happened: the clock stands still until every LegacyOffer is answered and the world is rebuilt (Cycles.Rebuild).</summary>
        public bool CycleOver;
        /// <summary>Card offers still waiting for a choice (the human's; the AI chooses at once).</summary>
        public List<LegacyOffer> LegacyOffers = new List<LegacyOffer>();

        public int MapWidth, MapHeight;
        /// <summary>Static map geometry (tile centroids, areas, adjacency). Saved with the game; the Simulation builds its TileGraph from it.</summary>
        public MapGraph Graph;
        public TileState[] Tiles;
        public List<RegionState> Regions = new List<RegionState>();
        public List<CountryState> Countries = new List<CountryState>();
        public List<UnitState> Units = new List<UnitState>();
        public List<WarState> Wars = new List<WarState>();
        public List<BattleState> Battles = new List<BattleState>();
        /// <summary>Land links between adjacent regions (roads, rails). Built from the map at start.</summary>
        public List<RegionLink> Links = new List<RegionLink>();
        /// <summary>Ocean zones (naval regions). Stub for the naval/air layer: graph only, no gameplay yet.</summary>
        public List<SeaZoneState> SeaZones = new List<SeaZoneState>();
        public List<FrontState> Fronts = new List<FrontState>();
        public int NextFrontId = 1, NextDirectionId = 1;
        /// <summary>Tile supply points (built by command). Order = ascending Id. Derived lookups (tile -> point) live in SimCache.</summary>
        public List<SupplyPointState> SupplyPoints = new List<SupplyPointState>();
        public int NextSupplyPointId = 1;
        /// <summary>Cut-off groups waiting to collapse (see EnclaveSystem). Sparse, ascending by Tile; tiles that stop qualifying are dropped the same day.</summary>
        public List<EnclaveTimer> EnclaveTimers = new List<EnclaveTimer>();
        /// <summary>Key "a|b" with a &lt; b (country indexes) -> relation -100..100.</summary>
        public Dictionary<string, int> Relations = new Dictionary<string, int>();
        public List<List<int>> Alliances = new List<List<int>>();
        /// <summary>Key "a|b" (PairKey) -> tick until which the two countries do not start a war against each other on the AI's decision (set by every peace, see Simulation.SetTruce). Lookups only, never iterated for decisions.</summary>
        public Dictionary<string, long> Truces = new Dictionary<string, long>();
        public int NextUnitId = 1, NextWarId = 1, NextBattleId = 1;
        public int PlayerCountry = -1;

        public static string PairKey(int a, int b) { return a < b ? a + "|" + b : b + "|" + a; }
    }

    public struct TileState
    {
        public int Terrain;     // index into Database.Terrains
        public int Region;      // index into GameState.Regions, -1 = none
        public int Resource;    // index into Database.Resources, -1 = none
        public int Owner;       // country index (= region owner), -1 = none
        public int Controller;  // country index that currently holds it (occupation), -1 = none
        public int ControlSince; // tick at which Controller last changed (set by Simulation.SetController): war score counts an occupation from WarScoreOccupyDays on
    }

    public sealed class RegionState
    {
        public string Id;
        public int Owner = -1;
        public int CityTile = -1;
        /// <summary>Big city: city zone + oblast. See RegionSetup.BigCity.</summary>
        public bool BigCity;
        /// <summary>City zone tiles = city hex + its ring inside the region (only for big cities).</summary>
        public List<int> CityZone = new List<int>();
        /// <summary>Siege of the city hex: progress in days (Fx) and the besieger.</summary>
        public long SiegeProgress;
        public int SiegeBy = -1;
        public long Population;
        /// <summary>Days left of the unrest of a newly annexed region (peace deal or capitulation): a small output and stability penalty, see Rules.WarAnnex*.</summary>
        public int UnrestDays;
        public Dictionary<string, int> Buildings = new Dictionary<string, int>();
        public List<int> Tiles = new List<int>();

        // Cached daily output, recomputed by EconomySystem (saved for UI convenience).
        public long FoodFx, ProductionFx, MoneyFx, ScienceFx;
        [JsonIgnore] public int Controller = -1; // derived from city tile, refreshed by SimCache

        public int BuildingCount(string id) { int n; return Buildings.TryGetValue(id, out n) ? n : 0; }
        /// <summary>Development level 0..5 (= number of "development" buildings).</summary>
        public int Development { get { int n; return Buildings.TryGetValue("development", out n) ? (n > 5 ? 5 : n) : 0; } }
    }

    /// <summary>A tile that belongs to a small cut-off group of its controller; Days = consecutive days it has qualified.</summary>
    public sealed class EnclaveTimer { public int Tile; public int Days; }

    /// <summary>A supply source on one tile. Works only when finished (DaysLeft == 0) and the tile is controlled by Owner.</summary>
    public sealed class SupplyPointState
    {
        public int Id;
        public int Tile;
        public int Owner;       // country index
        public int DaysLeft;    // construction days remaining, 0 = finished
    }

    /// <summary>Road/rail between two adjacent regions (A &lt; B). Road 0..3, Rail 0..2. Upgrades take days.</summary>
    public sealed class RegionLink
    {
        public int A, B;
        public int Road, Rail;
        public int Upgrading;   // 0 none, 1 road, 2 rail
        public int DaysLeft;
    }

    public sealed class SeaZoneState
    {
        public int Id;
        public List<int> Tiles = new List<int>();
        public List<int> Neighbors = new List<int>();     // adjacent sea zones
        public List<int> CoastRegions = new List<int>();  // land regions touching this zone (future ports / naval invasion)
    }

    /// <summary>A division design: up to 9 battalions + up to 3 support companies (unit def ids). Stats are computed, never stored.</summary>
    public sealed class DivisionTemplate
    {
        public int Id;
        public string Name;                 // "tpl_xxx" = localization key, anything else = custom text
        public List<string> Battalions = new List<string>();
        public List<string> Support = new List<string>();
        public bool Auto;                   // created by the game / AI
    }

    public sealed class ArmyGroup { public int Id; public string Name; public bool Reserve; /* the auto-created army that takes the divisions over the command limit of a general (no front) */ }

    /// <summary>
    /// A general. Leads one army group: its divisions get the commander's level bonus and trait modifiers (see Commanders).
    /// Names are placeholders from defs/commander_names.json until the author supplies real ones.
    /// </summary>
    public sealed class CommanderState
    {
        public int Id;                  // unique within the owner
        public int Owner;               // country index
        public string Name;
        public int Level = 1;           // 1..Rules.CommanderMaxLevel
        public long Xp;                 // Fx, total earned
        public List<string> Traits = new List<string>();   // trait ids (defs/traits.json)
        public int AssignedArmy;        // ArmyGroup.Id of the owner, 0 = free
    }

    /// <summary>
    /// A front = the war border between Owner and Enemy. Created automatically when a war has a border,
    /// removed when it disappears. Directions are what the player draws on it.
    /// </summary>
    public sealed class FrontState
    {
        public int Id;
        public int Owner, Enemy;
        public int Group;                   // army group responsible for the front, 0 = all free divisions
        /// <summary>Created by the player in peace against a neighbour (CreateStandingFrontCommand): survives peace, becomes the war front when war starts. In peace only Hold is allowed.</summary>
        public bool Standing;
        public List<DirectionState> Directions = new List<DirectionState>();
    }

    /// <summary>A border segment (own hexes) + target enemy region. Mode 0 = hold, 1 = attack. At most one Main per front.</summary>
    public sealed class DirectionState
    {
        public int Id;
        public string Name;
        public List<int> Tiles = new List<int>();   // own border hexes of the segment
        public int TargetRegion = -1;
        public bool Main;
        public int Mode;
        public int Group;   // army group this direction was made for (CreateFrontOnStretchCommand); 0 = the front's army (FrontState.Group) or any free division
    }

    public sealed class CountryState
    {
        public int Index;
        public string Tag;
        public string Color;
        public string Ideology;
        public bool IsAI = true;
        /// <summary>Auto-cover borders: idle divisions fill the directions of the country's fronts in Hold stance, directions are made automatically. Default on (AI); the Game layer switches it off for the human player.</summary>
        public bool AutoCover = true;
        public bool Alive = true;
        public bool Minor;
        public bool CannotDeclareWar;
        /// <summary>Tick of the last war this country declared (-1 = never). The AI waits Rules.AiWarCooldownDays between its own offensive wars.</summary>
        public long LastWarDeclaredTick = -1;
        /// <summary>AI concentration plan (WarPlan): the country it is massing divisions against (-1 = no plan), the tick the plan started, and the tick before which it plans nothing (after an expired plan).</summary>
        public int WarPlanTarget = -1;
        public long WarPlanSinceTick, WarPlanBlockedUntil;
        public int CapitalRegion = -1;
        public int Era;

        // Stockpiles (Fx)
        public long Money, PoliticalPower, Science, Stability;
        public long Manpower; // plain people count
        // Daily rates (Fx), recomputed every day, shown in the top bar
        public long MoneyRate, PoliticalPowerRate, ScienceRate, ConstructionRate, MilitaryProductionRate, FoodBalance;
        public long ManpowerRate;
        public Dictionary<string, long> ResourceIncome = new Dictionary<string, long>(); // per day (Fx)
        public Dictionary<string, long> ResourceStock = new Dictionary<string, long>();  // stockpile (Fx)

        public HashSet<string> Techs = new HashSet<string>();
        public List<ResearchSlot> Research = new List<ResearchSlot>();
        public int ResearchSlots = 3;

        public string FocusTree;
        public HashSet<string> CompletedFocuses = new HashSet<string>();
        public string CurrentFocus;
        public int FocusDaysLeft;

        public Dictionary<string, string> Laws = new Dictionary<string, string>();
        /// <summary>Additive modifiers, Fx. Keys listed in Modifiers.Known.</summary>
        public Dictionary<string, long> Modifiers = new Dictionary<string, long>();
        public HashSet<string> UnlockedUnits = new HashSet<string>();
        public HashSet<string> UnlockedBuildings = new HashSet<string>();

        public List<ConstructionItem> Construction = new List<ConstructionItem>();
        public List<RecruitItem> Recruitment = new List<RecruitItem>();

        public List<DivisionTemplate> Templates = new List<DivisionTemplate>();
        public int NextTemplateId = 1;
        public List<ArmyGroup> Groups = new List<ArmyGroup>();
        public int NextGroupId = 1;
        /// <summary>Generals of this country (generated at game start, ascending Id). A commander leads one army group (AssignedArmy).</summary>
        public List<CommanderState> Commanders = new List<CommanderState>();
        public int NextCommanderId = 1;
        /// <summary>Active national spirits (ids from spirits.json). Their modifiers live in Modifiers.</summary>
        public List<string> Spirits = new List<string>();
        /// <summary>Legacy cards of this country (Core/Sim/Legacy.cs), oldest first, at most Rules.LegacyMaxCards; carried over every reset.</summary>
        public List<LegacyCard> Legacy = new List<LegacyCard>();

        public long Mod(string key) { long v; return Modifiers.TryGetValue(key, out v) ? v : 0; }
        public void AddMod(string key, long v) { Modifiers[key] = Mod(key) + v; }
    }

    public sealed class ResearchSlot { public string Tech; public long Progress; }
    public sealed class ConstructionItem { public string Building; public int Region; public long Progress; public long Cost; }
    public sealed class RecruitItem { public int Template; public int Region; public long Progress; }

    public sealed class UnitState
    {
        public int Id;
        public string Def;
        public int Owner;
        public int Tile;
        public long Strength, Organization; // Fx
        public List<int> Path = new List<int>(); // tiles still to walk, Path[0] = next
        public long MoveProgress; // Fx days accumulated toward the next hex
        public int BattleId; // 0 = none
        public bool Supplied = true;
        public long Experience;       // 0..Rules.ExperienceMax (Fx)
        public int TemplateId;        // index into owner's Templates (by Id)
        public int Group;             // army group id, 0 = none
        public int Direction;         // direction id the auto-distribution put it on, 0 = none
        public bool Pinned;           // manual orders: auto-distribution leaves it alone
        public long Trench;           // 0..Rules.TrenchMax (Fx fraction), grows while standing still
        public int TrainingDays;      // days of training left, 0 = not training (a training division cannot move)
        public bool Reinforce;        // priority: extra strength recovery paid from the manpower pool
        public bool Retreating;       // retreat mode (Retreat.cs): walking home through hostile tiles without capturing them, cannot attack
        public int RetreatCooldown;   // days after a retreat during which the division cannot walk into hostile land (anti-exploit)
        public int StillDays;         // days in a row with an order but no progress toward the next tile (blocked); at Rules.StuckResetDays the order is dropped so it is planned again
        public int StrandedDays;      // days in a row on an own tile outside the supply network that no enclave timer covers (war only)
        public int ClosedRegionDays;  // days in a row on a tile of a big-city region closed by the enemy city holder (war only)
        public int UnsuppliedDays;    // days in a row without supply (not supplied and no supplied neighbour tile), any time; the AI sends an idle division home after Rules.AiPeaceUnsuppliedDays in peace
        public int CutOffDays;        // days this division has stood on enemy-held ground cut off from its supply network after an enclave collapsed, 0 = not cut off
    }

    public sealed class WarState
    {
        public int Id;
        public List<int> Attackers = new List<int>();
        public List<int> Defenders = new List<int>();
        public GameDate Started;
        public long StartTick;
        /// <summary>Who declared the war and who was attacked (-1 = scenario war). Attackers[0]/Defenders[0] can change after a separate peace, these do not.</summary>
        public int Declarer = -1, Target = -1;
        /// <summary>Region indexes of the target (and its allies) the declarer wanted: the war goal recorded by the AI war evaluation. Empty for a human war.</summary>
        public List<int> Goals = new List<int>();
        /// <summary>Allies that did not join at once (they do not border any enemy). They join after Rules.AllyJoinDelayDays if their side is losing or, for the defenders, because their partner was attacked (see WarCoalitions).</summary>
        public List<int> PendingAttackers = new List<int>(), PendingDefenders = new List<int>();
        /// <summary>War score (Fx) of each side: occupied enemy tiles (weighted), destroyed enemy divisions; own losses subtract. Never below 0. See WarScore.cs.</summary>
        public long AttackerScore, DefenderScore;
    }

    public sealed class BattleState
    {
        public int Id;
        public int Tile;          // the defended hex
        public int AttackerOwner, DefenderOwner;
        public List<int> Attackers = new List<int>(); // unit ids
        public int Days;
    }

    /// <summary>Known modifier keys. Values are fractions in Fx: 100 = +10 %.</summary>
    public static class Modifiers
    {
        public const string ProductionFactor = "production_factor";
        public const string ConstructionSpeed = "construction_speed";
        public const string MilitaryProductionFactor = "military_production_factor";
        public const string ResearchSpeed = "research_speed";
        public const string PoliticalPowerGain = "political_power_gain";
        public const string MoneyFactor = "money_factor";
        public const string RecruitableFactor = "recruitable_factor";
        public const string AttackFactor = "attack_factor";
        public const string DefenseFactor = "defense_factor";
        public const string StabilityDaily = "stability_daily";
        public const string PopulationGrowth = "population_growth";
        public const string SupplyRange = "supply_range";
        public const string MovementSpeed = "movement_speed";
        public const string OrganizationFactor = "organization_factor";
        public const string HomeDefense = "home_defense";
        public const string TrenchFactor = "trench_factor";
        public const string ExperienceGain = "experience_gain";
        public const string SiegeSpeed = "siege_speed";
        public const string StabilityTarget = "stability_target";       // added to the level stability drifts to (Legacy: Revanche)
        public const string FoodFactor = "food_factor";                 // x region food output (Legacy: Granaries)
        public const string ManpowerGain = "manpower_gain";             // x daily recruits from the population (Legacy: Granaries)
        public const string UnitUpkeepFactor = "unit_upkeep_factor";    // x money upkeep of the divisions (Legacy: Trusted Name)

        public static readonly HashSet<string> Known = new HashSet<string>
        {
            ProductionFactor, ConstructionSpeed, MilitaryProductionFactor, ResearchSpeed, PoliticalPowerGain,
            MoneyFactor, RecruitableFactor, AttackFactor, DefenseFactor, StabilityDaily, PopulationGrowth, SupplyRange,
            MovementSpeed, OrganizationFactor, HomeDefense, TrenchFactor, ExperienceGain, SiegeSpeed, StabilityTarget, FoodFactor, ManpowerGain, UnitUpkeepFactor
        };
    }
}
