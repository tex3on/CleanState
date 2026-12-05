using System.Collections.Generic;
using GS.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace GS.Game
{
    public enum MapMode { Political, Terrain, Regions, Supply, Resources }

    /// <summary>
    /// Draws the tile map (Age-of-History-style irregular provinces):
    ///  - Fill: one mesh, one flat colour per tile polygon (recoloured per map mode),
    ///  - TileEdges: thin static lines between tiles of one region,
    ///  - Borders: coast, region borders and country borders. Classified LIVE from the current controllers, so conquests redraw correctly,
    ///  - Cities / Selection meshes.
    /// Polygons come from view.json (or are synthesised as hexagons for generated placeholder maps).
    /// </summary>
    public sealed partial class TileMapView : MonoBehaviour
    {
        Simulation sim;
        MapViewData view;
        public MapViewData View { get { return view; } }
        Mesh fillMesh, edgeMesh, borderMesh, regionBorderMesh, countryBorderMesh, cityMesh, selectMesh, supplyMesh;
        Material regionMat;                  // its own material: the region borders fade with the zoom through the material colour
        public Camera ViewCamera;            // set by GameRoot: the zoom decides the width of the country border and the fade of the region borders
        Color32[] fillColors;
        Material mat;
        List<int>[] chainsOfTile;
        public MapMode Mode = MapMode.Political;
        public int PlayerCountry = -1;

        static readonly Color Sea = new Color32(170, 205, 232, 255);
        static readonly Color SeaDeep = new Color32(150, 190, 222, 255);
        static readonly Color32 CountryBorder = new Color32(0, 0, 0, 255);          // a strict black line at every zoom (batch item 8)
        static readonly Color32 RegionBorder = new Color32(205, 205, 205, 255);     // light grey; its alpha comes from the zoom (RegionBorderAlpha)
        static readonly Color32 TileEdge = new Color32(255, 255, 255, 70);
        static readonly Color32 Coast = new Color32(105, 150, 190, 255);

        public void Build(Simulation simulation, MapViewData data)
        {
            sim = simulation;
            view = data ?? MapViewData.FromHex(sim.Graph);
            MapSpace.BuildPicker(view);
            if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
            fillMesh = MakeLayer("Fill", 0);
            edgeMesh = MakeLayer("TileEdges", 1);
            borderMesh = MakeLayer("Borders", 2);                    // coast
            regionBorderMesh = MakeLayer("RegionBorders", 2);        // light grey, fades in when zoomed in (Mode Regions: always)
            if (regionMat == null) regionMat = new Material(mat);
            regionBorderMesh.name = "RegionBorders";
            transform.Find("RegionBorders").GetComponent<MeshRenderer>().sharedMaterial = regionMat;
            countryBorderMesh = MakeLayer("CountryBorders", 3);      // black, constant on-screen width
            cityMesh = MakeLayer("Cities", 4);
            selectMesh = MakeLayer("Selection", 5);
            supplyMesh = MakeLayer("SupplyOverlay", 6);
            supplyOn = false; supplyTick = -1;
            chainsOfTile = new List<int>[sim.Graph.Count];
            for (int c = 0; c < view.chainMeta.Length; c++)
            {
                for (int side = 0; side < 2; side++)
                {
                    int t = view.chainMeta[c][side]; if (t < 0) continue;
                    if (chainsOfTile[t] == null) chainsOfTile[t] = new List<int>();
                    chainsOfTile[t].Add(c);
                }
            }
            BuildFill();
            BuildTileEdges();
            Recolor();
            RebuildBorders();
            RebuildCities();
        }

        Mesh MakeLayer(string name, int order)
        {
            var t = transform.Find(name);
            GameObject go = t != null ? t.gameObject : new GameObject(name);
            go.transform.SetParent(transform, false);
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.sortingOrder = order;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mf.sharedMesh = mesh;
            return mesh;
        }

        Vector2 W(float[] a, int i) { return MapSpace.ToWorld(a[i * 2], a[i * 2 + 1]); }

        void BuildFill()
        {
            int nv = view.vertices.Length / 2;
            var verts = new Vector3[nv];
            for (int i = 0; i < nv; i++) { var w = W(view.vertices, i); verts[i] = new Vector3(w.x, w.y, 0f); }
            fillMesh.Clear();
            fillMesh.vertices = verts;
            fillMesh.triangles = view.triangles;
            fillColors = new Color32[nv];
            fillMesh.RecalculateBounds();
        }

        public void Recolor()
        {
            var s = sim.State;
            for (int i = 0; i < s.Tiles.Length; i++)
            {
                Color32 col = TileColor(i);
                int vs = view.tiles[i][0], vc = view.tiles[i][1];
                for (int k = 0; k < vc; k++) fillColors[vs + k] = col;
            }
            fillMesh.colors32 = fillColors;
        }

        Color32 TileColor(int i)
        {
            var s = sim.State; var db = sim.Db;
            var tile = s.Tiles[i];
            var terrain = db.Terrains[tile.Terrain];
            if (terrain.IsWater) return ((i * 7919) & 7) == 0 ? (Color32)SeaDeep : (Color32)Sea;
            Color tcol = Hex(terrain.Color);
            Color soft = Color.Lerp(tcol, Color.white, 0.45f);
            switch (Mode)
            {
                case MapMode.Terrain: return tcol;
                case MapMode.Regions:
                    {
                        if (tile.Region < 0) return soft;
                        uint h = (uint)tile.Region * 2654435761u;
                        var rc = new Color(((h >> 0) & 255) / 255f, ((h >> 8) & 255) / 255f, ((h >> 16) & 255) / 255f);
                        return Color.Lerp(rc, Color.white, 0.35f);
                    }
                case MapMode.Supply:
                    {
                        if (PlayerCountry < 0) return soft;
                        if (sim.Cache.IsSupplied(PlayerCountry, i)) return Color.Lerp(soft, new Color(0.3f, 0.75f, 0.35f), 0.6f);
                        if (tile.Controller == PlayerCountry) return Color.Lerp(soft, new Color(0.85f, 0.3f, 0.25f), 0.6f);
                        return Color.Lerp(soft, Color.gray, 0.5f);
                    }
                case MapMode.Resources:
                    {
                        if (tile.Resource < 0) return Color.Lerp(soft, Color.gray, 0.4f);
                        return Hex(db.Resources[tile.Resource].Color);
                    }
                default:
                    {
                        int ctrl = tile.Controller;
                        if (ctrl < 0) return Color.Lerp(soft, Color.white, 0.4f);
                        Color cc = Hex(s.Countries[ctrl].Color);
                        Color fill = Color.Lerp(soft, cc, 0.62f);
                        // occupied tiles: the owner's colour shows through on every second tile (cheap "stripes")
                        if (tile.Owner != ctrl && tile.Owner >= 0 && (i & 1) == 0) fill = Color.Lerp(soft, Hex(s.Countries[tile.Owner].Color), 0.62f);
                        return fill;
                    }
            }
        }

        // ------------------------------------------------------------------------------------------ lines
        struct Quads { public List<Vector3> V; public List<Color32> C; public List<int> T; }
        static Quads NewQuads() { return new Quads { V = new List<Vector3>(), C = new List<Color32>(), T = new List<int>() }; }

        void AddChain(Quads q, int chain, float width, Color32 col, float z = 0f)
        {
            int ps = view.chainMeta[chain][2], pc = view.chainMeta[chain][3];
            float h = width * 0.5f;
            for (int k = 0; k + 1 < pc; k++)
            {
                Vector2 a = W(view.chainPts, ps + k), b = W(view.chainPts, ps + k + 1);
                Vector2 d = b - a; float l = d.magnitude; if (l < 1e-5f) continue;
                d /= l; Vector2 n = new Vector2(-d.y, d.x) * h; Vector2 e = d * (h * 0.5f);      // tiny extension closes the joints
                int v = q.V.Count;
                q.V.Add(new Vector3(a.x - n.x - e.x, a.y - n.y - e.y, z)); q.V.Add(new Vector3(a.x + n.x - e.x, a.y + n.y - e.y, z));
                q.V.Add(new Vector3(b.x + n.x + e.x, b.y + n.y + e.y, z)); q.V.Add(new Vector3(b.x - n.x + e.x, b.y - n.y + e.y, z));
                for (int i = 0; i < 4; i++) q.C.Add(col);
                q.T.Add(v); q.T.Add(v + 1); q.T.Add(v + 2); q.T.Add(v); q.T.Add(v + 2); q.T.Add(v + 3);
            }
        }

        static void Fill(Mesh m, Quads q)
        {
            m.Clear();
            m.SetVertices(q.V); m.SetColors(q.C); m.SetTriangles(q.T, 0);
            m.RecalculateBounds();
        }

        /// <summary>Thin lines between neighbouring tiles of the same region (static: tile membership never changes).</summary>
        void BuildTileEdges()
        {
            var s = sim.State; var q = NewQuads();
            for (int c = 0; c < view.chainMeta.Length; c++)
            {
                int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                if (a < 0 || b < 0) continue;
                if (s.Tiles[a].Region == s.Tiles[b].Region && s.Tiles[a].Region >= 0) AddChain(q, c, 0.035f, TileEdge);
            }
            Fill(edgeMesh, q);
        }

        /// <summary>World units per screen pixel at the current zoom (the camera is orthographic); a fixed guess without a camera.</summary>
        float WorldPerPixel() { return ViewCamera != null && Screen.height > 0 ? 2f * ViewCamera.orthographicSize / Screen.height : 0.06f; }

        float countryWpp = -1f;   // the pixel size the country border mesh was built for

        public void RebuildBorders()
        {
            var s = sim.State; var qCoast = NewQuads(); var qRegion = NewQuads(); var qCountry = NewQuads();
            countryWpp = WorldPerPixel();
            float countryW = CountryBorderPixels * countryWpp, regionW = Mathf.Max(0.075f, RegionBorderPixels * countryWpp);   // wide enough on the screen at every zoom
            for (int c = 0; c < view.chainMeta.Length; c++)
            {
                int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                if (a < 0 || b < 0) { AddChain(qCoast, c, 0.12f, Coast); continue; }
                var ta = s.Tiles[a]; var tb = s.Tiles[b];
                bool wa = sim.Db.Terrains[ta.Terrain].IsWater, wb = sim.Db.Terrains[tb.Terrain].IsWater;
                if (wa && wb) continue;
                if (wa != wb) { AddChain(qCoast, c, 0.12f, Coast); continue; }
                if (ta.Controller != tb.Controller) AddChain(qCountry, c, countryW, CountryBorder);
                else if (ta.Region != tb.Region) AddChain(qRegion, c, regionW, RegionBorder);
            }
            Fill(borderMesh, qCoast); Fill(regionBorderMesh, qRegion); Fill(countryBorderMesh, qCountry);
            UpdateBorderZoom();
        }

        const float CountryBorderPixels = 2.6f;          // the country border is this wide on the screen at every zoom
        const float RegionBorderPixels = 1.5f;           // region borders: at least this wide on the screen (thinner lines vanish when zoomed out)
        const float RegionFadeFar = 48f, RegionFadeNear = 26f;   // camera size: region borders are invisible beyond Far and fully there inside Near (Regions mode: always)

        /// <summary>Alpha of the region borders: always 1 in the Regions mode, else fading in between the two zoom thresholds.</summary>
        public static float RegionBorderAlpha(MapMode mode, float cameraSize)
        {
            if (mode == MapMode.Regions) return 1f;
            return Mathf.Clamp01((RegionFadeFar - cameraSize) / (RegionFadeFar - RegionFadeNear));
        }

        /// <summary>Called every frame: the region borders fade with the zoom (a material colour, no rebuild); the borders are rebuilt when the zoom changed enough to make their on-screen width visibly different.</summary>
        public void UpdateBorderZoom()
        {
            if (regionMat == null || ViewCamera == null) return;
            regionMat.color = new Color(1f, 1f, 1f, RegionBorderAlpha(Mode, ViewCamera.orthographicSize));
            float wpp = WorldPerPixel();
            if (countryWpp > 0f && (wpp > countryWpp * 1.18f || wpp < countryWpp / 1.18f) && view != null) { countryWpp = wpp; RebuildBorders(); }
        }

        // ------------------------------------------------------------------------------------------ cities / selection
        public void RebuildCities()
        {
            var g = sim.Graph; var s = sim.State;
            var q = NewQuads();
            var capitals = new HashSet<int>();
            foreach (var c in s.Countries) if (c.Alive && c.CapitalRegion >= 0) capitals.Add(c.CapitalRegion);
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                var r = s.Regions[ri];
                if (r.CityTile < 0 || r.Owner < 0) continue;
                bool cap = capitals.Contains(ri);
                var c = MapSpace.Center(g, r.CityTile);
                AddDiamond(c, cap ? 0.42f : 0.26f, new Color32(40, 40, 48, 255), q);
                AddDiamond(c, cap ? 0.30f : 0.17f, cap ? new Color32(255, 214, 90, 255) : new Color32(255, 255, 255, 255), q);
            }
            // supply points: small squares (grey while under construction, owner colour when working); shifted off the diamond when the point stands on a city tile
            foreach (var sp in s.SupplyPoints)
            {
                var c = MapSpace.Center(g, sp.Tile);
                int reg = s.Tiles[sp.Tile].Region;
                if (reg >= 0 && s.Regions[reg].CityTile == sp.Tile) c += new Vector2(0.34f, -0.34f);
                Color32 fillCol = sp.DaysLeft > 0 ? new Color32(190, 190, 190, 255) : (Color32)Hex(s.Countries[sp.Owner].Color);
                if (sp.DaysLeft == 0 && SupplyPointSystem.Occupied(sim, sp))
                {
                    // a captured hub: a TRIANGLE (a flag planted on foreign land; a square is an own hub, a diamond a city) in the colour of the holder,
                    // with the colour of the land's owner as a dot in the middle
                    int landOwner = s.Tiles[sp.Tile].Owner;
                    AddTriangle(c, 0.40f, new Color32(30, 30, 38, 255), q);
                    AddTriangle(c, 0.33f, new Color32(255, 255, 255, 255), q);
                    AddTriangle(c, 0.26f, fillCol, q);
                    if (landOwner >= 0) AddSquare(c + new Vector2(0f, -0.04f), 0.07f, (Color32)Hex(s.Countries[landOwner].Color), q);
                    continue;
                }
                AddSquare(c, 0.20f, new Color32(30, 30, 38, 255), q);
                AddSquare(c, 0.15f, new Color32(255, 255, 255, 255), q);
                AddSquare(c, 0.10f, fillCol, q);
            }
            Fill(cityMesh, q);
        }

        static void AddSquare(Vector2 c, float r, Color32 col, Quads q)
        {
            int v = q.V.Count;
            q.V.Add(c + new Vector2(-r, r)); q.V.Add(c + new Vector2(r, r)); q.V.Add(c + new Vector2(r, -r)); q.V.Add(c + new Vector2(-r, -r));
            for (int k = 0; k < 4; k++) q.C.Add(col);
            q.T.Add(v); q.T.Add(v + 1); q.T.Add(v + 2); q.T.Add(v); q.T.Add(v + 2); q.T.Add(v + 3);
        }

        static void AddTriangle(Vector2 c, float r, Color32 col, Quads q)
        {
            int v = q.V.Count;
            q.V.Add(c + new Vector2(0, r)); q.V.Add(c + new Vector2(r * 0.9f, -r * 0.7f)); q.V.Add(c + new Vector2(-r * 0.9f, -r * 0.7f));
            for (int k = 0; k < 3; k++) q.C.Add(col);
            q.T.Add(v); q.T.Add(v + 2); q.T.Add(v + 1);   // clockwise like the quads above
        }

        static void AddDiamond(Vector2 c, float r, Color32 col, Quads q)
        {
            int v = q.V.Count;
            q.V.Add(c + new Vector2(0, r)); q.V.Add(c + new Vector2(r, 0)); q.V.Add(c + new Vector2(0, -r)); q.V.Add(c + new Vector2(-r, 0));
            for (int k = 0; k < 4; k++) q.C.Add(col);
            q.T.Add(v); q.T.Add(v + 1); q.T.Add(v + 2); q.T.Add(v); q.T.Add(v + 2); q.T.Add(v + 3);
        }

        /// <summary>White outline around a region and a yellow outline around the selected tile (-1 = none).</summary>
        public void ShowSelection(int region, int tile)
        {
            var s = sim.State; var q = NewQuads();
            if (region >= 0)
                foreach (int t in s.Regions[region].Tiles)
                {
                    var list = chainsOfTile[t]; if (list == null) continue;
                    foreach (int c in list)
                    {
                        int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                        int other = a == t ? b : a;
                        if (other < 0 || s.Tiles[other].Region != region) AddChain(q, c, 0.16f, new Color32(255, 255, 255, 235));
                    }
                }
            if (tile >= 0 && chainsOfTile[tile] != null)
                foreach (int c in chainsOfTile[tile]) AddChain(q, c, 0.10f, new Color32(255, 225, 110, 255));
            Fill(selectMesh, q);
        }

        public static Color Hex(string hex)
        {
            Color c;
            return ColorUtility.TryParseHtmlString(hex, out c) ? c : Color.magenta;
        }
    }
}
