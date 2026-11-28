using System.Collections.Generic;

namespace GS.Core
{
    // ==========================================================================================
    //  SCENARIO = a start setup of the world: countries, regions, start date, diplomacy.
    //  Lives in StreamingAssets/Data/scenarios/<id>/scenario.json (+ optional map.json).
    //  This is where your lore goes later: country names/colors/ideologies, region names, history.
    // ==========================================================================================

    public sealed class ScenarioDef
    {
        public string Id;
        public int StartYear = 1936, StartMonth = 1, StartDay = 1;
        public ulong Seed = 12345;
        /// <summary>"map.json" to load a hand-made/imported map, or "procedural" for the placeholder generator.</summary>
        public string Map = "procedural";
        public MapGenSettings Generator = new MapGenSettings();
        public List<CountrySetup> Countries = new List<CountrySetup>();
        /// <summary>Regions with names/owners. With a procedural map they are generated and this list may be empty.</summary>
        public List<RegionSetup> Regions = new List<RegionSetup>();
        public List<WarSetup> Wars = new List<WarSetup>();
        public List<List<string>> Alliances = new List<List<string>>();
        /// <summary>Starting relation values, e.g. { "C01|C02": -40 }.</summary>
        public Dictionary<string, int> Relations = new Dictionary<string, int>();
    }

    public sealed class CountrySetup
    {
        public string Tag;                 // 3 chars, stable id used everywhere (saves, mods, focus trees)
        public string Color = "#888888";
        public string Ideology = "neutral";
        public bool Playable = true;
        public bool Minor;                 // city-state style minor nation (Civ5)
        public int StartEra;
        public double StartMoney = 100;
        public double StartPoliticalPower = 50;
        public List<string> StartTechs = new List<string>();
        public string FocusTree;           // null = generic
        public Dictionary<string, string> Laws = new Dictionary<string, string>(); // group -> law id
        public string CapitalRegion;       // region id; procedural maps pick one automatically
        /// <summary>Total population. When > 0 it is spread over the country's regions (capital weighs 2x).</summary>
        public long Population;
        public int StartingUnits = 2;
        /// <summary>0..1, -1 = rules default.</summary>
        public double StartStability = -1;
        /// <summary>Treaty restriction from the lore (e.g. TNR may not attack other states).</summary>
        public bool CannotDeclareWar;
        /// <summary>Extra buildings in the capital region at start.</summary>
        public Dictionary<string, int> CapitalBuildings = new Dictionary<string, int>();
        /// <summary>National spirits active at the start (ids from spirits.json).</summary>
        public List<string> Spirits = new List<string>();
    }

    public sealed class RegionSetup
    {
        public string Id;
        public string Owner;               // country tag, null = unclaimed
        public int CityCol = -1, CityRow = -1;   // legacy hex maps
        public int CityTile = -1;                // tile maps: tile index of the city
        public long Population = 500000;
        /// <summary>Big city: gets a city zone (city hex + ring) with siege and defender bonus; the rest of the region (oblast) cannot be taken while the city is held.</summary>
        public bool BigCity;
        public Dictionary<string, int> Buildings = new Dictionary<string, int>();
    }

    public sealed class WarSetup
    {
        public List<string> Attackers = new List<string>();
        public List<string> Defenders = new List<string>();
    }

    public sealed class MapGenSettings
    {
        public int Width = 120;
        public int Height = 80;
        public double LandRatio = 0.55;
        public int RegionSize = 30;        // target hexes per region
        public double NoiseScale = 0.06;
    }

    /// <summary>
    /// map.json: the terrain/region layout of every hex. Produced by the Map Importer (from your PNG maps)
    /// or by hand. Arrays are row-major (index = row * Width + col), odd-r offset layout.
    /// </summary>
    public sealed class MapData
    {
        public int Width, Height;
        public List<string> TerrainPalette = new List<string>();
        public int[] Terrain;      // index into TerrainPalette
        public int[] Region;       // index into ScenarioDef.Regions, -1 = none (water/wasteland)
        public List<string> ResourcePalette = new List<string>();
        public int[] Resource;     // index into ResourcePalette, -1 = none
        public int[] SeaZone;      // legacy hex maps: sea zone index per ocean hex, -1 = land / pond

        // ---- map v2 (irregular tiles). When Cx is present the map is a tile graph; Width/Height/SeaZone are unused.
        public int Version, TileCount;
        public string TileMode;                          // "varied" | "uniform" (informational)
        public int[] Cx, Cy, Area;                       // centroid / area per tile, 1000 = standard unit / standard tile
        public int[] AdjStart, AdjTo, AdjEdge;           // CSR neighbours + shared border length
        public List<SeaZoneData> SeaZones;               // sea zones as a pure graph
    }

    public sealed class SeaZoneData
    {
        public List<int> Neighbors = new List<int>();
        public List<int> CoastTiles = new List<int>();
    }
}
