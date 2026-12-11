using System;
using System.Collections.Generic;

namespace GS.Core
{
    public enum SimEventType
    {
        TileControllerChanged, RegionOwnerChanged, UnitCreated, UnitDestroyed, UnitMoved,
        BattleStarted, BattleEnded, TechResearched, FocusCompleted, BuildingCompleted,
        WarDeclared, PeaceMade, EraAdvanced, CountryDefeated, Message,
        SupplyPointBuilt, SupplyPointDestroyed,
        SupplyPointCaptured,   // a finished hub changed hands with its tile: Country = the new holder, Other = tile, Text = "captured:<old holder>" (enemy took it) | "returned:<old holder>" (back with the tile's owner) | "annexed:<old holder>" (with its region)
        CommanderLevelUp   // Country = owner, Other = commander id, Text = new level
    }

    public struct SimEvent
    {
        public SimEventType Type;
        public int Country;   // main country involved, -1 = none
        public int Other;     // second country / tile / unit id, depends on Type
        public string Text;   // def id or short message
        public SimEvent(SimEventType type, int country, int other, string text) { Type = type; Country = country; Other = other; Text = text; }
    }

    /// <summary>A simulation step. Systems run in a fixed order every tick (= one in-game day).</summary>
    public interface ISimSystem
    {
        void Tick(Simulation sim);
    }

    /// <summary>
    /// The whole game rules engine. No UnityEngine here: it can run headless (tests, dedicated server, AI training).
    /// Flow per tick: apply queued commands -> run systems in order -> advance date -> publish events.
    /// </summary>
    public sealed class Simulation
    {
        public readonly Database Db;
        public readonly GameState State;
        public readonly TileGraph Graph;
        public readonly SimCache Cache;
        public readonly Pathfinder Paths;
        public readonly List<SimEvent> Events = new List<SimEvent>();     // events produced by the last tick
        readonly List<ICommand> pending = new List<ICommand>();
        readonly List<ISimSystem> systems = new List<ISimSystem>();
        public readonly List<string> CommandErrors = new List<string>();
        /// <summary>Money and manpower flows of the last tick per country, and their sum over the game (transient, see EconomyFlow).</summary>
        public readonly EconomyFlow[] Flow, FlowTotal;

        public Simulation(Database db, GameState state)
        {
            Db = db; State = state;
            Flow = new EconomyFlow[state.Countries.Count]; FlowTotal = new EconomyFlow[state.Countries.Count];
            for (int i = 0; i < Flow.Length; i++) { Flow[i] = new EconomyFlow(); FlowTotal[i] = new EconomyFlow(); }
            if (state.Graph == null) state.Graph = MapGraph.FromHex(state.MapWidth, state.MapHeight);
            Graph = new TileGraph(state.Graph);
            Cache = new SimCache(this);
            Cache.Rebuild();
            Paths = new Pathfinder(this);

            // ORDER MATTERS: economy first (income), then spending, then the war, then AI decisions for tomorrow.
            systems.Add(new EconomySystem());
            systems.Add(new PopulationSystem());
            systems.Add(new ConstructionSystem());
            systems.Add(new SupplyPointSystem());
            systems.Add(new RecruitmentSystem());
            systems.Add(new ResearchSystem());
            systems.Add(new FocusSystem());
            systems.Add(new LinkSystem());
            systems.Add(new SupplySystem());
            systems.Add(new TrainingSystem());        // after supply: needs today's Supplied flag; before movement: a training division stays put
            systems.Add(new ReinforcementSystem());
            systems.Add(new MovementSystem());
            systems.Add(new CombatSystem());
            systems.Add(new SiegeSystem());
            systems.Add(new EnclaveSystem());         // after combat and siege: tiles have changed hands for today
            systems.Add(new RetreatSystem());         // after the enclave rule (it decides small cut-off groups first), before the front system and the AI (they skip retreating divisions)
            systems.Add(new WarScoreSystem());        // occupied tiles earn score for the occupier every day; kills and losses are booked when they happen (LoseUnit)
            systems.Add(new DiplomacySystem());
            systems.Add(new FrontSystem());
            systems.Add(new AISystem());
            systems.Add(new CycleSystem());           // cycle counters (front days, days at war per pair); reads only
            systems.Add(new TensionSystem());         // LAST: reads every event of the day (TensionSeen..Events.Count)
        }

        /// <summary>Events already read by TensionSystem (transient; 0 after Events.Clear). Commands run between ticks are read at once in ExecuteNow.</summary>
        public int TensionSeen;

        /// <summary>How many divisions a tile holds without penalty (bigger tiles hold more: limit x sqrt(area)).</summary>
        public int StackSoft(int tile) { int v = (int)(((long)Db.Rules.StackSoftLimit * Graph.Frontage(tile) + 500) / 1000); return v < 1 ? 1 : v; }
        /// <summary>Hard cap: nobody can walk in beyond it.</summary>
        public int StackHard(int tile) { int v = (int)(((long)Db.Rules.StackHardLimit * Graph.Frontage(tile) + 500) / 1000); int s = StackSoft(tile) + 1; return v < s ? s : v; }

        public void Enqueue(ICommand cmd) { pending.Add(cmd); }

        /// <summary>Runs a command right now (used by UI for instant feedback while paused). Returns error text or null.</summary>
        public string ExecuteNow(ICommand cmd)
        {
            Cache.InvalidateNetwork();
            string err = cmd.Validate(this);
            if (err == null) { cmd.Execute(this); Cache.InvalidateNetwork(); TensionSystem.Consume(this); Cycles.CheckGreatComing(this); }
            return err;
        }

        public void Tick()
        {
            Events.Clear(); TensionSeen = 0;
            CommandErrors.Clear();
            Cache.InvalidateNetwork();
            for (int i = 0; i < pending.Count; i++)
            {
                var cmd = pending[i];
                string err = cmd.Validate(this);
                if (err == null) { cmd.Execute(this); Cache.InvalidateNetwork(); }
                else CommandErrors.Add(cmd.GetType().Name + ": " + err);
            }
            pending.Clear();
            if (State.CycleOver) return;   // the Great Coming: nothing moves until the world is rebuilt (commands still run: the legacy choice)

            for (int i = 0; i < systems.Count; i++) systems[i].Tick(this);

            State.Date = State.Date.NextDay();
            State.Tick++;
        }

        public void Emit(SimEventType type, int country, int other, string text) { Events.Add(new SimEvent(type, country, other, text)); }

        /// <summary>
        /// Human-readable trace of rare decisions (war declarations). NOT in GameState, not saved, never read by the rules;
        /// only the newest 1000 lines are kept. Lines start with the date so they are deterministic for a given seed.
        /// </summary>
        public readonly List<string> DebugLog = new List<string>();
        public void Debug(string line)
        {
            DebugLog.Add(State.Date + " d" + State.Tick + " " + line);
            if (DebugLog.Count > 1000) DebugLog.RemoveAt(0);
        }

        // ---------- shared helpers used by systems and commands ----------

        public CountryState Country(int index) { return index >= 0 && index < State.Countries.Count ? State.Countries[index] : null; }

        public bool AtWar(int a, int b)
        {
            if (a < 0 || b < 0 || a == b) return false;
            foreach (var w in State.Wars)
                if ((w.Attackers.Contains(a) && w.Defenders.Contains(b)) || (w.Attackers.Contains(b) && w.Defenders.Contains(a))) return true;
            return false;
        }

        public bool IsAtAnyWar(int a)
        {
            foreach (var w in State.Wars) if (w.Attackers.Contains(a) || w.Defenders.Contains(a)) return true;
            return false;
        }

        public int Relation(int a, int b) { int v; return State.Relations.TryGetValue(GameState.PairKey(a, b), out v) ? v : 0; }
        public void AddRelation(int a, int b, int delta)
        {
            string k = GameState.PairKey(a, b);
            int v = Relation(a, b) + delta;
            State.Relations[k] = v < -100 ? -100 : (v > 100 ? 100 : v);
        }

        /// <summary>True while the AI of `a` and `b` may not start a war against each other (set by every peace).</summary>
        public bool Truce(int a, int b) { long until; return State.Truces.TryGetValue(GameState.PairKey(a, b), out until) && State.Tick < until; }
        public void SetTruce(int a, int b)
        {
            long days = Db.Rules.WarTruceDays; if (days <= 0 || a == b) return;
            State.Truces[GameState.PairKey(a, b)] = State.Tick + days;
        }

        public bool Allied(int a, int b)
        {
            foreach (var al in State.Alliances) if (al.Contains(a) && al.Contains(b)) return true;
            return false;
        }

        /// <summary>Tile can be entered by units of `country` (own/allied/enemy-at-war land, passable).</summary>
        public bool CanEnter(int country, int tile)
        {
            var t = State.Tiles[tile];
            var terrain = Db.Terrains[t.Terrain];
            if (!terrain.Passable || terrain.IsWater) return false;
            int ctrl = t.Controller;
            return ctrl < 0 || ctrl == country || Allied(country, ctrl) || AtWar(country, ctrl);
        }

        /// <summary>
        /// Fills the supply map when it is not known yet (a new game before its first day, a game just loaded). The map is derived data (the first tick would compute it): nothing in
        /// GameState changes, so a paused game can show supply (hints, the border pick) without running a day.
        /// </summary>
        public void EnsureSupplyMap() { if (!Cache.SupplyReady) SupplySystem.ComputeMap(this); }

        public void SetController(int tile, int country)
        {
            if (State.Tiles[tile].Controller == country) return;
            State.Tiles[tile].Controller = country;
            State.Tiles[tile].ControlSince = (int)State.Tick;
            Cache.InvalidateNetwork();
            Cache.FrontsDirty = true;   // war borders moved
            Emit(SimEventType.TileControllerChanged, country, tile, null);
            int region = State.Tiles[tile].Region;
            if (region >= 0 && State.Regions[region].CityTile == tile) State.Regions[region].Controller = country;
            // a finished supply point works for whoever controls its tile (with the occupation debuff of SupplyPointSystem while the tile is not theirs);
            // one that is still being built does not survive the loss of its tile
            var sp = Cache.SupplyPointAt(tile);
            if (sp != null && sp.Owner != country)
            {
                if (sp.DaysLeft > 0 || country < 0) RemoveSupplyPoint(sp, "captured");
                else TransferSupplyPoint(sp, country, State.Tiles[tile].Owner == country ? "returned" : "captured");
            }
        }

        /// <summary>A finished hub passes to another country (capture, liberation, annexation). The state is only sp.Owner: the occupation debuff is derived from tile owner against hub holder.</summary>
        public void TransferSupplyPoint(SupplyPointState sp, int to, string how)
        {
            int from = sp.Owner;
            sp.Owner = to;
            Cache.InvalidateNetwork();
            Emit(SimEventType.SupplyPointCaptured, to, sp.Tile, how + ":" + from);
        }

        /// <summary>Deletes a supply point (own removal, capture of the tile, defeat of the owner). `reason` goes into the event text.</summary>
        public void RemoveSupplyPoint(SupplyPointState sp, string reason)
        {
            Cache.RemoveSupplyPoint(sp);
            Cache.InvalidateNetwork();
            State.SupplyPoints.Remove(sp);
            Emit(SimEventType.SupplyPointDestroyed, sp.Owner, sp.Tile, reason);
        }

        /// <summary>Creates a division of the owner's template on a tile.</summary>
        public UnitState SpawnUnit(int owner, int templateId, int tile)
        {
            var stats = Cache.Stats(owner, templateId, null);
            var u = new UnitState
            {
                Id = State.NextUnitId++, Def = stats.DefId, Owner = owner, Tile = tile, TemplateId = templateId,
                Strength = stats.MaxStrength, Organization = stats.MaxOrganization
            };
            State.Units.Add(u);
            Cache.AddUnit(u);
            Emit(SimEventType.UnitCreated, owner, u.Id, u.Def);
            return u;
        }

        /// <summary>Spirit = named bundle of modifiers. Adding twice does nothing.</summary>
        public void AddSpirit(CountryState c, string id)
        {
            SpiritDef sp;
            if (c.Spirits.Contains(id) || !Db.SpiritById.TryGetValue(id, out sp)) return;
            c.Spirits.Add(id);
            ApplyEffects(c, sp.Effects);
        }

        public void RemoveSpirit(CountryState c, string id)
        {
            SpiritDef sp;
            if (!c.Spirits.Remove(id) || !Db.SpiritById.TryGetValue(id, out sp)) return;
            foreach (var e in sp.Effects) Effects.Revert(c, e);
        }

        /// <summary>A division is lost in the war (destroyed in battle, starved, surrendered, encircled): removes it and books the war score (WarScore.OnLoss). `killer` = the country that destroyed it, -1 = no enemy (attrition).</summary>
        public void LoseUnit(UnitState u, int killer)
        {
            WarScore.OnLoss(this, u.Owner, killer);
            if (killer >= 0) Cycles.OnKill(this, u.Tile);
            DestroyUnit(u);
        }

        /// <summary>Removes a division without any war consequence (disbanding after a defeat, or on order in peace). The event text is the reason ("disbanded") or the division's def.</summary>
        public void DestroyUnit(UnitState u, string reason = null)
        {
            Cache.RemoveUnit(u);
            State.Units.Remove(u);
            Emit(SimEventType.UnitDestroyed, u.Owner, u.Id, reason ?? u.Def);
        }

        public void ApplyEffects(CountryState c, List<EffectDef> effects)
        {
            if (effects == null) return;
            foreach (var e in effects) Effects.Apply(this, c, e);
        }
    }

    /// <summary>Derived lookups rebuilt from GameState (after load or big changes). Not saved.</summary>
    public sealed class SimCache
    {
        readonly Simulation sim;
        public readonly Dictionary<int, List<UnitState>> UnitsByTile = new Dictionary<int, List<UnitState>>();
        public readonly Dictionary<int, UnitState> UnitById = new Dictionary<int, UnitState>();
        public readonly Dictionary<string, int> CountryByTag = new Dictionary<string, int>();
        public bool[] SuppliedFor; // [country * tiles + tile], filled by SupplySystem
        public bool SupplyReady;   // false after a start or load until the first SupplySystem tick has filled SuppliedFor (derived data, never saved): before that "not supplied" means "not known"
        readonly Dictionary<int, SupplyPointState> supplyPointByTile = new Dictionary<int, SupplyPointState>();
        static readonly List<UnitState> Empty = new List<UnitState>();

        // derived from state, rebuilt on load: region links, division stats, front segments
        readonly Dictionary<long, int> linkIndex = new Dictionary<long, int>();
        readonly Dictionary<long, DivisionStats> statsCache = new Dictionary<long, DivisionStats>();
        public readonly Dictionary<int, List<List<int>>> Segments = new Dictionary<int, List<List<int>>>();
        public readonly Dictionary<int, HashSet<int>> BorderOf = new Dictionary<int, HashSet<int>>();
        public bool FrontsDirty = true;
        /// <summary>Tiles with a battlefield scar (Scars.IsBattlefield), rebuilt when State.Scars changed (ScarVersion = its count then, -1 = rebuild).</summary>
        public readonly HashSet<int> BattleScarTiles = new HashSet<int>();
        public int ScarVersion = -1;

        // supply network of every country, see Advance (derived, rebuilt lazily when NetVersion moved; never saved)
        public int NetVersion = 1;
        int[] netBuilt; short[] netPen, netFront; bool[] warMatrix; int warBuilt;
        readonly List<int> scratchQueue = new List<int>(), scratchDepth = new List<int>(); int[] scratchMark; int scratchStamp;
        public List<int> ScratchQueue { get { return scratchQueue; } }
        public List<int> ScratchDepth { get { return scratchDepth; } }

        public SimCache(Simulation sim) { this.sim = sim; }

        /// <summary>Anything that can change a supply network (a controller, a supply point, a war, an alliance) calls this; Tick and every command call it too.</summary>
        public void InvalidateNetwork() { NetVersion++; }

        void EnsureNet(int country)
        {
            int n = sim.State.Tiles.Length, nc = sim.State.Countries.Count;
            if (netBuilt == null || netBuilt.Length != nc || netPen.Length != nc * n) { netBuilt = new int[nc]; netPen = new short[nc * n]; netFront = new short[nc * n]; }
            if (netBuilt[country] == NetVersion) return;
            netBuilt[country] = NetVersion;
            Advance.BuildNetwork(sim, country, netPen, netFront);
        }

        /// <summary>Depth of the tile in the country's supply network (0 = own land, 1 = first captured tile ...), -1 when the tile is not connected to a supply source.</summary>
        public int NetPen(int country, int tile) { EnsureNet(country); return netPen[country * sim.State.Tiles.Length + tile]; }
        /// <summary>Depth of a network tile that touches a capturable enemy tile (a front tile), else -1.</summary>
        public int FrontPen(int country, int tile) { EnsureNet(country); return netFront[country * sim.State.Tiles.Length + tile]; }
        public bool InNetwork(int country, int tile) { return NetPen(country, tile) >= 0; }

        /// <summary>At war, as a lookup table that is rebuilt only when NetVersion moved (cheap inside the network and advance code).</summary>
        public bool AtWarFast(int a, int b)
        {
            int nc = sim.State.Countries.Count;
            if (a < 0 || b < 0 || a == b || a >= nc || b >= nc) return false;
            if (warMatrix == null || warMatrix.Length != nc * nc || warBuilt != NetVersion)
            {
                warMatrix = new bool[nc * nc]; warBuilt = NetVersion;
                foreach (var w in sim.State.Wars) foreach (int x in w.Attackers) foreach (int y in w.Defenders) { warMatrix[x * nc + y] = true; warMatrix[y * nc + x] = true; }
            }
            return warMatrix[a * nc + b];
        }

        public int BeginScratch()
        {
            if (scratchMark == null || scratchMark.Length != sim.State.Tiles.Length) { scratchMark = new int[sim.State.Tiles.Length]; scratchStamp = 0; }
            return ++scratchStamp;
        }
        /// <summary>True the first time a tile is marked with this stamp.</summary>
        public bool Mark(int tile, int stamp) { if (scratchMark[tile] == stamp) return false; scratchMark[tile] = stamp; return true; }

        public void Rebuild()
        {
            var s = sim.State;
            UnitsByTile.Clear(); UnitById.Clear(); CountryByTag.Clear();
            foreach (var c in s.Countries) CountryByTag[c.Tag] = c.Index;
            foreach (var u in s.Units) AddUnit(u);
            foreach (var r in s.Regions) r.Controller = r.CityTile >= 0 ? s.Tiles[r.CityTile].Controller : r.Owner;
            SuppliedFor = new bool[s.Countries.Count * s.Tiles.Length]; SupplyReady = false;
            RebuildLinks();
            supplyPointByTile.Clear();
            foreach (var sp in s.SupplyPoints) supplyPointByTile[sp.Tile] = sp;
            InvalidateStats();
            FrontsDirty = true;
            NetVersion++;
        }

        HashSet<int> coastTiles;
        /// <summary>True for a land tile that touches the sea (a sea zone lists its coast tiles); derived from the map, built on first use.</summary>
        public bool IsCoast(int tile)
        {
            if (coastTiles == null) { coastTiles = new HashSet<int>(); foreach (var z in sim.State.SeaZones) foreach (int t in z.Tiles) coastTiles.Add(t); }
            return coastTiles.Contains(tile);
        }

        /// <summary>Supply point standing on a tile (finished or under construction), or null.</summary>
        public SupplyPointState SupplyPointAt(int tile) { SupplyPointState sp; return supplyPointByTile.TryGetValue(tile, out sp) ? sp : null; }
        public void AddSupplyPoint(SupplyPointState sp) { supplyPointByTile[sp.Tile] = sp; }
        public void RemoveSupplyPoint(SupplyPointState sp) { supplyPointByTile.Remove(sp.Tile); }

        public void RebuildLinks()
        {
            linkIndex.Clear();
            for (int i = 0; i < sim.State.Links.Count; i++) { var l = sim.State.Links[i]; linkIndex[LinkKey(l.A, l.B)] = i; }
        }

        static long LinkKey(int a, int b) { return a < b ? (long)a * 100000 + b : (long)b * 100000 + a; }

        public RegionLink LinkOf(int regionA, int regionB)
        {
            int i;
            return linkIndex.TryGetValue(LinkKey(regionA, regionB), out i) ? sim.State.Links[i] : null;
        }

        /// <summary>Call after a template changed (edit/delete) so division stats are recomputed.</summary>
        public void InvalidateStats() { statsCache.Clear(); }

        /// <summary>Stats of (owner, template). If the template no longer exists, falls back to 9 battalions of fallbackDef.</summary>
        public DivisionStats Stats(int owner, int templateId, string fallbackDef)
        {
            long key = (long)owner * 1000000 + templateId;
            DivisionStats st;
            if (statsCache.TryGetValue(key, out st)) return st;
            DivisionTemplate t = owner >= 0 && owner < sim.State.Countries.Count ? Divisions.Find(sim.State.Countries[owner], templateId) : null;
            if (t == null)
            {
                t = new DivisionTemplate { Id = templateId, Name = "legacy" };
                if (fallbackDef != null) for (int i = 0; i < sim.Db.Rules.DivisionMaxBattalions; i++) t.Battalions.Add(fallbackDef);
            }
            st = Divisions.Compute(sim.Db, t);
            statsCache[key] = st;
            return st;
        }

        public List<UnitState> UnitsAt(int tile) { List<UnitState> l; return UnitsByTile.TryGetValue(tile, out l) ? l : Empty; }

        public void AddUnit(UnitState u)
        {
            UnitById[u.Id] = u;
            List<UnitState> l;
            if (!UnitsByTile.TryGetValue(u.Tile, out l)) { l = new List<UnitState>(); UnitsByTile[u.Tile] = l; }
            // keep each tile's list in ascending unit Id: the same order as after a load (Rebuild walks State.Units), otherwise
            // anything that takes "the first unit on the tile" would differ between a continuous game and a loaded one
            int at = l.Count;
            while (at > 0 && l[at - 1].Id > u.Id) at--;
            l.Insert(at, u);
        }

        public void RemoveUnit(UnitState u)
        {
            UnitById.Remove(u.Id);
            List<UnitState> l;
            if (UnitsByTile.TryGetValue(u.Tile, out l)) l.Remove(u);
        }

        public void MoveUnit(UnitState u, int toTile)
        {
            RemoveUnit(u);
            u.Tile = toTile;
            AddUnit(u);
        }

        public bool IsSupplied(int country, int tile)
        {
            int idx = country * sim.State.Tiles.Length + tile;
            return SuppliedFor != null && idx >= 0 && idx < SuppliedFor.Length && SuppliedFor[idx];
        }
    }
}
