using System.Collections.Generic;

namespace GS.Core
{
    // ==========================================================================================
    //  CYCLES (week 2 batch, items 4-8): the running cycle's counters, the history of finished cycles,
    //  legacy cards, pending card offers and the permanent scars. Plain data, saved with the game.
    // ==========================================================================================

    /// <summary>What one country did in the running cycle (CycleRun.Countries[country index]).</summary>
    public sealed class CycleCountryStats
    {
        public int RegionsStart;
        public int WarsWon, WarsLost, WarsDrawn;
        /// <summary>Wars this country left by a signed peace (a deal or a white peace; not "a side vanished").</summary>
        public int PeaceDeals;
        public int Alliances;
        public int Buildings;
        /// <summary>Regions it gained from another country (peace deal or capitulation) / lost to another country.</summary>
        public int RegionsConquered, RegionsLost;
    }

    /// <summary>
    /// Counters of the running cycle. Reset by Cycles.Begin at every game start and every reset. The tile arrays are indexed by tile,
    /// PairWarDays by a * countries + b with a &lt; b.
    /// </summary>
    public sealed class CycleRun
    {
        public GameDate StartDate;
        public long StartTick;
        /// <summary>Owner of every region when the cycle began (region index -> country, -1): who took whose regions at the end.</summary>
        public List<int> StartOwners = new List<int>();
        public List<CycleCountryStats> Countries = new List<CycleCountryStats>();
        /// <summary>Divisions destroyed by an enemy on the tile.</summary>
        public int[] TileKills;
        /// <summary>Division-days of combat on the tile (every battle day adds attackers + defenders).</summary>
        public int[] TileCombat;
        /// <summary>Days the tile was a front line (held by one side of a war and touching land held by the other; sampled every Rules.CycleFrontSampleDays).</summary>
        public int[] TileFront;
        /// <summary>Days each pair of countries was at war (sampled like TileFront).</summary>
        public int[] PairWarDays;
        /// <summary>The largest single rise of world tension in this cycle (the "biggest event" of the summary), null = none yet.</summary>
        public TensionCause Biggest;
    }

    /// <summary>One country's line of a finished cycle (CycleRecord.Countries[country index]).</summary>
    public sealed class CycleCountryRecord
    {
        public int RegionsStart, RegionsEnd;
        public int WarsWon, WarsLost, WarsDrawn, PeaceDeals, Alliances, Buildings, RegionsConquered, RegionsLost;
        public bool Alive;
        /// <summary>Play style found from the stats: Legacy.Conqueror | Builder | Diplomat.</summary>
        public string Style;
        /// <summary>The legacy card it took (null until chosen) and the card it gave up for it (null = none).</summary>
        public string Card, Replaced;
    }

    /// <summary>A finished cycle (GameState.CycleHistory, oldest first).</summary>
    public sealed class CycleRecord
    {
        public int Number;
        public GameDate Start, End;
        public long Days;
        public List<CycleCountryRecord> Countries = new List<CycleCountryRecord>();
        public TensionCause Biggest;
        /// <summary>Scars made at the end of this cycle.</summary>
        public int NewBattleScars, NewFrontierScars;
        /// <summary>The country with the most regions at the end (ties: lowest index): "the world remembers the winner".</summary>
        public int Winner = -1;
        /// <summary>Owner of every region at the end (region index -> country): the ghost borders of the next cycle.</summary>
        public List<int> EndOwners = new List<int>();
    }

    /// <summary>A legacy card a country holds (CountryState.Legacy, at most Rules.LegacyMaxCards, oldest first).</summary>
    public sealed class LegacyCard
    {
        public string Id;
        /// <summary>The country the card points at: Revanche = the one that took most of our regions, Old Oaths = the neighbour we were at peace with longest; -1 = none.</summary>
        public int Target = -1;
        /// <summary>The cycle it was taken at the end of.</summary>
        public int Cycle;
    }

    /// <summary>Three cards offered to a country at the end of a cycle, waiting for its choice (GameState.LegacyOffers).</summary>
    public sealed class LegacyOffer
    {
        public int Country;
        public string Style;
        public List<string> Cards = new List<string>();
        /// <summary>Targets of the cards that need one (decided when the cycle ended).</summary>
        public int RevancheTarget = -1, OathPartner = -1;
    }

    /// <summary>A permanent mark on a tile left by a cycle (GameState.Scars, ascending Tile then Type). At most Rules.ScarMaxPerRegion per region.</summary>
    public sealed class ScarState
    {
        public int Tile;
        /// <summary>Scars.Battlefield | Scars.Frontier.</summary>
        public string Type;
        public int Cycle;
        /// <summary>How strong the cause was (battlefield: kills x 10 + division-days of combat; frontier: front days): picks the best tile.</summary>
        public int Weight;
    }
}
