using System.Collections.Generic;
using GS.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace GS.Game
{
    /// <summary>
    /// The notebook look of the map (Docs/UI_STYLE.md section 10), pure view:
    ///  - Paper: one big quad behind everything (cream paper, faint squared grid fixed to the world, the ocean wash with pencil strokes
    ///    inside the world frame, a few strokes along the coasts; the strokes boil between 3 stepped frames at 3 fps),
    ///  - occupation hatching (cross-hatch in the occupier's colour over the owner's flat fill),
    ///  - the hand-drawn wobble of the ink lines (a smooth 2D displacement of every point, at most 0.7 screen px, so joints stay closed),
    ///  - event motion: a border that changed hands draws itself as an ink stroke (300 ms); a map-mode switch erases the fills and redraws them (240 ms).
    /// "Map animations" off (AnimClock.MapAnimations) = nothing moves, the ocean included.
    /// </summary>
    public sealed partial class TileMapView
    {
        public const float InkStrokeSeconds = 0.30f, EraseSeconds = 0.10f, RedrawSeconds = 0.14f;
        const float GridPixels = 24f;            // one grid square at the default whole-world zoom at 1920x1080
        const float WobblePixels = 0.5f;
        const float HatchPixels = 7f, HatchLinePixels = 1.2f;

        Material paperMat, fillMat, hatchMat, supplyHatchMat, inkMat, edgeMat;
        Mesh paperMesh, hatchMesh, inkMesh, supplyHatchMesh;
        Texture2D coastTex;
        Rect oceanRect;
        float gridStep = 2.4f;

        static Material MakeMat(string shader, Material fallback)
        {
            var sh = Resources.Load<Shader>("Shaders/" + shader);
            return sh != null ? new Material(sh) : new Material(fallback);
        }

        void BuildNotebook()
        {
            if (fillMat == null)
            {
                fillMat = MakeMat("NotebookFill", mat);
                hatchMat = MakeMat("NotebookHatch", mat);
                supplyHatchMat = MakeMat("NotebookHatch", mat);
                inkMat = MakeMat("NotebookInk", mat);
                paperMat = MakeMat("NotebookPaper", mat);
                edgeMat = new Material(mat);
            }
            fillMat.SetColor("_Paper", NotebookPalette.Paper);
            transform.Find("Fill").GetComponent<MeshRenderer>().sharedMaterial = fillMat;
            transform.Find("TileEdges").GetComponent<MeshRenderer>().sharedMaterial = edgeMat;
            hatchMesh = MakeLayer("OccupationHatch", 1);
            transform.Find("OccupationHatch").GetComponent<MeshRenderer>().sharedMaterial = hatchMat;
            hatchMat.SetFloat("_Cross", 1f);
            inkMesh = MakeLayer("InkStroke", 3);
            transform.Find("InkStroke").GetComponent<MeshRenderer>().sharedMaterial = inkMat;
            supplyHatchMesh = MakeLayer("SupplyHatch", 6);
            transform.Find("SupplyHatch").GetComponent<MeshRenderer>().sharedMaterial = supplyHatchMat;
            supplyHatchMat.SetFloat("_Cross", 0f);

            // the page: far larger than the world, so the paper is all you see past the map's edge
            var b = MapSpace.Bounds(sim.Graph);
            oceanRect = Rect.MinMaxRect(b.xMin - 4f, b.yMin - 4f, b.xMax + 4f, b.yMax + 4f);
            paperMesh = MakeLayer("Paper", -100);
            transform.Find("Paper").GetComponent<MeshRenderer>().sharedMaterial = paperMat;
            float m = 600f;
            paperMesh.Clear();
            paperMesh.vertices = new[] { new Vector3(b.xMin - m, b.yMin - m, 0f), new Vector3(b.xMin - m, b.yMax + m, 0f), new Vector3(b.xMax + m, b.yMax + m, 0f), new Vector3(b.xMax + m, b.yMin - m, 0f) };
            paperMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            paperMesh.RecalculateBounds();
            // grid: GridPixels at the whole-world zoom of a 1080 px tall screen (StrategyCamera.Frame: size = height * 0.55)
            float defaultSize = Mathf.Max(4f, b.height * 0.55f);
            gridStep = GridPixels * 2f * defaultSize / 1080f;
            BuildCoastTexture();
            paperMat.SetColor("_Paper", NotebookPalette.Paper);
            paperMat.SetColor("_GridColor", NotebookPalette.Grid);
            paperMat.SetFloat("_GridStep", gridStep);
            paperMat.SetColor("_Ocean", NotebookPalette.Ocean);
            paperMat.SetColor("_Stroke", NotebookPalette.OceanStroke);
            paperMat.SetColor("_Frame", new Color(0f, 0f, 0f, 0f));   // the page edge is a wobbling ink mesh (RebuildPageEdge), not this straight line
            pageEdgeMesh = MakeLayer("PageEdge", 2);
            paperMat.SetVector("_OceanRect", new Vector4(oceanRect.xMin, oceanRect.yMin, oceanRect.xMax, oceanRect.yMax));
            if (ViewCamera != null) ViewCamera.backgroundColor = NotebookPalette.Paper;
            for (int c = 0; c < chainKey.Length; c++) chainBorn[c] = -1000f;
            UpdateNotebook();
        }

        /// <summary>
        /// Distance from the coast for the ocean strokes: the land is rasterised from the tile triangles at 0.5 world units per texel,
        /// then a two-pass chamfer distance (in world units, capped at 4) goes into the red channel. Built once per map.
        /// </summary>
        void BuildCoastTexture()
        {
            const float cell = 0.5f;
            int w = Mathf.CeilToInt(oceanRect.width / cell) + 1, h = Mathf.CeilToInt(oceanRect.height / cell) + 1;
            var land = new bool[w * h];
            var v = view.vertices; var tri = view.triangles;
            for (int t = 0; t + 2 < tri.Length; t += 3)
            {
                Vector2 a = W(v, tri[t]), b2 = W(v, tri[t + 1]), c = W(v, tri[t + 2]);
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b2.x, c.x)) - oceanRect.xMin) / cell));
                int x1 = Mathf.Min(w - 1, Mathf.CeilToInt((Mathf.Max(a.x, Mathf.Max(b2.x, c.x)) - oceanRect.xMin) / cell));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, Mathf.Min(b2.y, c.y)) - oceanRect.yMin) / cell));
                int y1 = Mathf.Min(h - 1, Mathf.CeilToInt((Mathf.Max(a.y, Mathf.Max(b2.y, c.y)) - oceanRect.yMin) / cell));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        if (land[y * w + x]) continue;
                        float px = oceanRect.xMin + (x + 0.5f) * cell, py = oceanRect.yMin + (y + 0.5f) * cell;
                        float d1 = (px - b2.x) * (a.y - b2.y) - (a.x - b2.x) * (py - b2.y);
                        float d2 = (px - c.x) * (b2.y - c.y) - (b2.x - c.x) * (py - c.y);
                        float d3 = (px - a.x) * (c.y - a.y) - (c.x - a.x) * (py - a.y);
                        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
                        if (!(neg && pos)) land[y * w + x] = true;
                    }
            }
            // chamfer 3-4 distance to the nearest land texel
            const int Inf = 1 << 20;
            var d = new int[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = land[i] ? 0 : Inf;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, best = d[i];
                    if (x > 0) best = Mathf.Min(best, d[i - 1] + 3);
                    if (y > 0) { best = Mathf.Min(best, d[i - w] + 3); if (x > 0) best = Mathf.Min(best, d[i - w - 1] + 4); if (x < w - 1) best = Mathf.Min(best, d[i - w + 1] + 4); }
                    d[i] = best;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x, best = d[i];
                    if (x < w - 1) best = Mathf.Min(best, d[i + 1] + 3);
                    if (y < h - 1) { best = Mathf.Min(best, d[i + w] + 3); if (x < w - 1) best = Mathf.Min(best, d[i + w + 1] + 4); if (x > 0) best = Mathf.Min(best, d[i + w - 1] + 4); }
                    d[i] = best;
                }
            var px32 = new Color32[w * h];
            for (int i = 0; i < d.Length; i++)
            {
                float world = d[i] / 3f * cell;
                byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(world / 4f * 255f), 0, 255);
                px32[i] = new Color32(r, r, r, 255);
            }
            if (coastTex != null) Destroy(coastTex);
            coastTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            coastTex.SetPixels32(px32); coastTex.Apply();
            paperMat.SetTexture("_CoastTex", coastTex);
            // world -> uv: texel centres sit at xMin + (x + 0.5) * cell
            paperMat.SetVector("_CoastST", new Vector4(1f / (w * cell), 1f / (h * cell), (-oceanRect.xMin) / (w * cell), (-oceanRect.yMin) / (h * cell)));
        }

        /// <summary>Every frame: zoom-dependent widths of the paper and the hatching, the ocean boil frame, the ink strokes and the mode switch.</summary>
        void UpdateNotebook()
        {
            if (paperMat == null) return;
            float wpp = WorldPerPixel();
            bool anim = AnimClock.MapAnimations;
            float now = AnimClock.Now;
            paperMat.SetFloat("_Wpp", wpp);
            paperMat.SetFloat("_OceanAlpha", introOcean);
            paperMat.SetFloat("_Boil", anim && !HoldBoil ? Mathf.Floor(now * 3f) % 3f : 0f);       // stepped, at most 3 frames per second (the GAME map only); still when animations are off and during the intro
            // hatching: about HatchPixels apart at every zoom, the spacing steps in powers of two (anchored to the world, so it does not swim)
            float step = Mathf.Pow(2f, Mathf.Round(Mathf.Log(HatchPixels * wpp / 0.5f, 2f))) * 0.5f;
            foreach (var hm in new[] { hatchMat, supplyHatchMat })
            {
                hm.SetFloat("_Step", step); hm.SetFloat("_Wpp", wpp); hm.SetFloat("_Width", HatchLinePixels * wpp);
            }
            UpdateCycleLayers(step, wpp);
            inkMat.SetFloat("_Now", now); inkMat.SetFloat("_Dur", InkStrokeSeconds);
            // tile edges: only when zoomed in (flat fills at the whole-world view), like the region borders
            if (ViewCamera != null) edgeMat.color = new Color(1f, 1f, 1f, RegionBorderAlpha(Mode, ViewCamera.orthographicSize));
            UpdateModeSwitch(now);
        }

        // ------------------------------------------------------------------ the page edge (week 1 item 7c)
        Mesh pageEdgeMesh;
        const float PageEdgePixels = 2.0f;

        /// <summary>The edge of the drawn sea on the page: an ink line round the ocean frame, 2 screen px, with the same hand-drawn wobble as the borders.</summary>
        void RebuildPageEdge(float wpp)
        {
            if (pageEdgeMesh == null) return;
            var q = NewQuads(); float w = PageEdgePixels * wpp, amp = WobblePixels * wpp, h = w * 0.5f;
            var r = oceanRect; var corners = new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin), new Vector2(r.xMin, r.yMin) };
            for (int s = 0; s < 4; s++)
            {
                Vector2 a0 = corners[s], b0 = corners[s + 1]; int n = Mathf.Max(2, Mathf.CeilToInt((b0 - a0).magnitude / 0.4f));
                for (int k = 0; k < n; k++)
                {
                    Vector2 a = Wobble(Vector2.Lerp(a0, b0, k / (float)n), amp), b = Wobble(Vector2.Lerp(a0, b0, (k + 1) / (float)n), amp);
                    Vector2 d = b - a; float l = d.magnitude; if (l < 1e-5f) continue; d /= l;
                    Vector2 nn = new Vector2(-d.y, d.x) * h, e = d * h;
                    int v = q.V.Count;
                    q.V.Add(new Vector3(a.x - nn.x - e.x, a.y - nn.y - e.y, 0f)); q.V.Add(new Vector3(a.x + nn.x - e.x, a.y + nn.y - e.y, 0f));
                    q.V.Add(new Vector3(b.x + nn.x + e.x, b.y + nn.y + e.y, 0f)); q.V.Add(new Vector3(b.x - nn.x + e.x, b.y - nn.y + e.y, 0f));
                    for (int i = 0; i < 4; i++) q.C.Add(NotebookPalette.Ink);
                    q.T.Add(v); q.T.Add(v + 1); q.T.Add(v + 2); q.T.Add(v); q.T.Add(v + 2); q.T.Add(v + 3);
                }
            }
            Fill(pageEdgeMesh, q);
        }

        // ------------------------------------------------------------------ the map menu outlines
        Mesh menuMesh; object menuKey;

        /// <summary>
        /// Map menu (week 1 item 6): every menu region a dashed ink outline (1.6 px; a menu outline is its own kind of line, not a border),
        /// the hovered one a solid ink outline 1 px thicker than a country border (3.6 px). null / null clears it. Rebuilt only when the hover changes.
        /// </summary>
        public void SetMenuOutline(List<List<int>> all, List<int> hovered)
        {
            object key = all == null ? null : (object)(hovered ?? (object)all);
            if (menuMesh != null && ReferenceEquals(key, menuKey)) return;
            menuKey = key;
            if (menuMesh == null)
            {
                menuMesh = MakeLayer("MenuOutline", 7);
                menuMat = new Material(mat);   // its own copy: the outlines fade in when the menu appears
                transform.Find("MenuOutline").GetComponent<MeshRenderer>().sharedMaterial = menuMat;
            }
            var q = NewQuads(); float wpp = WorldPerPixel();
            if (all != null)
                foreach (var tiles in all)
                {
                    bool hot = ReferenceEquals(tiles, hovered);
                    var set = new HashSet<int>(tiles);
                    foreach (int t in tiles)
                    {
                        var list = chainsOfTile[t]; if (list == null) continue;
                        foreach (int c in list)
                        {
                            int a = view.chainMeta[c][0], b = view.chainMeta[c][1]; int other = a == t ? b : a;
                            if (other >= 0 && set.Contains(other)) continue;
                            if (hot) AddChain(q, c, 3.6f * wpp, CountryBorder, 0f, WobblePixels * wpp);
                            else AddChainDashed(q, c, 1.6f * wpp, CountryBorder, 7f * wpp, 5f * wpp);
                        }
                    }
                }
            Fill(menuMesh, q);
        }

        Material menuMat;
        /// <summary>Opacity of the menu outlines (0..1): they fade in with the menu (Intro polish, item 1).</summary>
        public void SetMenuOutlineAlpha(float a) { if (menuMat != null) menuMat.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a)); }

        /// <summary>A chain as dashes (dash / gap in world units; the phase restarts per chain: chains are short).</summary>
        void AddChainDashed(Quads q, int chain, float width, Color32 col, float dash, float gap)
        {
            int ps = view.chainMeta[chain][2], pc = view.chainMeta[chain][3];
            float h = width * 0.5f, phase = 0f, period = dash + gap;
            if (dash <= 1e-6f || gap <= 1e-6f) return;
            // `phase` is kept inside one dash period and snapped to the dash / gap boundary when the float rest is too small to move on
            // (with pos % period a rest of 0 never advanced: an endless loop at close zoom, seen with the ghost borders of week 2)
            for (int k = 0; k + 1 < pc; k++)
            {
                Vector2 a = W(view.chainPts, ps + k), b = W(view.chainPts, ps + k + 1);
                Vector2 d = b - a; float l = d.magnitude; if (l < 1e-5f) continue; d /= l;
                for (float s0 = 0f; s0 < l; )
                {
                    bool on = phase < dash;
                    float left = (on ? dash : period) - phase;
                    if (left <= period * 1e-4f) { phase = on ? dash : 0f; continue; }
                    float s1 = Mathf.Min(l, s0 + left);
                    if (s1 <= s0) break;
                    if (on)
                    {
                        Vector2 p0 = a + d * s0, p1 = a + d * s1; Vector2 n = new Vector2(-d.y, d.x) * h;
                        int v = q.V.Count;
                        q.V.Add(new Vector3(p0.x - n.x, p0.y - n.y, 0f)); q.V.Add(new Vector3(p0.x + n.x, p0.y + n.y, 0f));
                        q.V.Add(new Vector3(p1.x + n.x, p1.y + n.y, 0f)); q.V.Add(new Vector3(p1.x - n.x, p1.y - n.y, 0f));
                        for (int i = 0; i < 4; i++) q.C.Add(col);
                        q.T.Add(v); q.T.Add(v + 1); q.T.Add(v + 2); q.T.Add(v); q.T.Add(v + 2); q.T.Add(v + 3);
                    }
                    phase += s1 - s0; if (phase >= period) phase -= period; s0 = s1;
                }
            }
        }

        // ------------------------------------------------------------------ the intro hand-over
        float introOcean = 1f;
        /// <summary>The intro holds the ocean strokes still (no stepped boil on the globe and during the hand-over).</summary>
        public bool HoldBoil;
        static readonly string[] MapLayers = { "PageEdge", "Fill", "TileEdges", "Borders", "RegionBorders", "CountryBorders", "Cities", "Selection", "SupplyOverlay", "OccupationHatch", "InkStroke", "SupplyHatch", "OrderWarning", "GhostBorders", "ScarBattle", "ScarFrontier" };

        /// <summary>
        /// The intro reveals the page in steps (u = its unroll, 1 = normal): only the bare paper while the globe is round and opening,
        /// then the sea wash (from u 0.6), then the map layers (at u 1) under the flat, still opaque globe, which then fades out on top of them.
        /// </summary>
        public void SetIntroReveal(float u)
        {
            bool layers = u >= 0.999f;   // only under the flat, opaque sheet (Intro polish, item 1: the layers never pop in view)
            foreach (string n in MapLayers) { var t = transform.Find(n); if (t != null) { var r = t.GetComponent<MeshRenderer>(); if (r != null) r.enabled = layers; } }
            introOcean = Mathf.Clamp01((u - 0.6f) / 0.4f);
            if (paperMat != null) paperMat.SetFloat("_OceanAlpha", introOcean);
        }

        /// <summary>The ocean frame of the page (world units): the map's extent the paper, the globe and the menu work with.</summary>
        public Rect OceanRect { get { return oceanRect; } }

        /// <summary>A separate fill mesh in the political colours whatever the current map mode is (the globe bakes it; the caller destroys it).</summary>
        public Mesh BuildPoliticalFillMesh()
        {
            var s = sim.State; var cols = new Color32[fillColors.Length];
            for (int i = 0; i < s.Tiles.Length; i++)
            {
                var t = s.Tiles[i]; int who = t.Owner >= 0 ? t.Owner : t.Controller;
                Color32 c = who >= 0 ? (Color32)NotebookPalette.Of(s, who) : (Color32)NotebookPalette.Paper;
                int vs = view.tiles[i][0], vc = view.tiles[i][1];
                for (int k = 0; k < vc; k++) cols[vs + k] = c;
            }
            var m = new Mesh { name = "PoliticalFill", indexFormat = IndexFormat.UInt32 };
            m.vertices = fillMesh.vertices; m.triangles = view.triangles; m.colors32 = cols; m.RecalculateBounds();
            return m;
        }

        /// <summary>Country borders and the coast in ink at fixed world widths (no wobble: the globe texture is small), for the globe bake.</summary>
        public Mesh BuildInkMesh(float countryWidth, float coastWidth)
        {
            var s = sim.State; var q = NewQuads();
            for (int c = 0; c < view.chainMeta.Length; c++)
            {
                int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                if (a < 0 || b < 0) { AddChain(q, c, coastWidth, Coast); continue; }
                if (s.Tiles[a].Controller != s.Tiles[b].Controller) AddChain(q, c, countryWidth, CountryBorder);
            }
            var m = new Mesh { name = "Ink", indexFormat = IndexFormat.UInt32 };
            Fill(m, q);
            return m;
        }

        // ------------------------------------------------------------------ occupation hatching
        /// <summary>Cross-hatch over every occupied tile in the occupier's colour (darkened), political mode only.</summary>
        void RebuildHatch()
        {
            if (hatchMesh == null) return;
            var s = sim.State;
            var verts = new List<Vector3>(); var cols = new List<Color32>(); var tris = new List<int>();
            if (Mode == MapMode.Political)
                for (int i = 0; i < s.Tiles.Length; i++)
                {
                    var t = s.Tiles[i];
                    if (t.Controller < 0 || t.Owner < 0 || t.Controller == t.Owner) continue;
                    Color32 col = NotebookPalette.Darker(NotebookPalette.Of(s, t.Controller), 0.25f);
                    AddTilePolygon(i, col, verts, cols, tris);
                }
            hatchMesh.Clear(); hatchMesh.SetVertices(verts); hatchMesh.SetColors(cols); hatchMesh.SetTriangles(tris, 0); hatchMesh.RecalculateBounds();
            RebuildScars();
        }

        void AddTilePolygon(int tile, Color32 col, List<Vector3> verts, List<Color32> cols, List<int> tris)
        {
            int vs = view.tiles[tile][0], vc = view.tiles[tile][1], ts = view.tiles[tile][2], tc = view.tiles[tile][3];
            int baseV = verts.Count;
            for (int k = 0; k < vc; k++) { var w = W(view.vertices, vs + k); verts.Add(new Vector3(w.x, w.y, 0f)); cols.Add(col); }
            for (int k = 0; k < tc * 3; k++) tris.Add(baseV + view.triangles[ts * 3 + k] - vs);
        }

        /// <summary>Unsupplied own tiles in the Supply mode: single-diagonal hatch in dark red ink (the same hatch language as occupation).</summary>
        void RebuildSupplyHatch(bool on)
        {
            if (supplyHatchMesh == null) return;
            var s = sim.State; int me = PlayerCountry;
            var verts = new List<Vector3>(); var cols = new List<Color32>(); var tris = new List<int>();
            if (on)
                for (int i = 0; i < s.Tiles.Length; i++)
                {
                    var t = s.Tiles[i];
                    if (t.Controller != me || sim.Db.Terrains[t.Terrain].IsWater || sim.Cache.IsSupplied(me, i)) continue;
                    AddTilePolygon(i, NotebookPalette.NoSupplyInk, verts, cols, tris);
                }
            supplyHatchMesh.Clear(); supplyHatchMesh.SetVertices(verts); supplyHatchMesh.SetColors(cols); supplyHatchMesh.SetTriangles(tris, 0); supplyHatchMesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ hand-drawn wobble
        static float Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f; } }

        static float ValueNoise(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) * 2f - 1f;
        }

        /// <summary>A point of an ink line, displaced by a smooth field of its world position (same point = same offset, so the two chains meeting there agree).</summary>
        Vector2 Wobble(Vector2 p, float amp)
        {
            const float f = 0.8f;
            return new Vector2(p.x + amp * ValueNoise(p.x * f + 17.3f, p.y * f), p.y + amp * ValueNoise(p.x * f, p.y * f + 41.9f));
        }

        // ------------------------------------------------------------------ border ink strokes
        int[] chainKey = new int[0];      // controllers on both sides of each chain at the last rebuild (-1 = not a country border)
        float[] chainBorn = new float[0]; // when the chain last became / changed as a country border (AnimClock seconds; -1000 = long ago)

        /// <summary>A country-border chain whose two controllers changed since the last rebuild starts a new ink stroke (animate = a real controller change, not a zoom rebuild).</summary>
        void MarkChangedBorders(bool animate)
        {
            var s = sim.State;
            if (chainKey.Length != view.chainMeta.Length) { chainKey = new int[view.chainMeta.Length]; chainBorn = new float[view.chainMeta.Length]; for (int c = 0; c < chainKey.Length; c++) { chainKey[c] = -2; chainBorn[c] = -1000f; } animate = false; }
            float now = AnimClock.Now;
            bool on = animate && AnimClock.MapAnimations;
            for (int c = 0; c < view.chainMeta.Length; c++)
            {
                int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                int key = -1;
                if (a >= 0 && b >= 0 && s.Tiles[a].Controller != s.Tiles[b].Controller && !sim.Db.Terrains[s.Tiles[a].Terrain].IsWater && !sim.Db.Terrains[s.Tiles[b].Terrain].IsWater)
                    key = (s.Tiles[a].Controller + 1) * 4096 + (s.Tiles[b].Controller + 1);
                if (key != chainKey[c] && key >= 0 && on && chainKey[c] != -2) chainBorn[c] = now;
                chainKey[c] = key;
            }
        }

        /// <summary>True while the chain is still drawing itself (it goes to the ink-stroke mesh instead of the static border mesh).</summary>
        bool Drawing(int chain) { return AnimClock.MapAnimations && AnimClock.Now - chainBorn[chain] < InkStrokeSeconds; }

        /// <summary>Adds a chain as a strip whose uv.x runs 0..1 along it and uv.y holds its birth time (NotebookInk draws it up to its progress).</summary>
        void AddInkChain(List<Vector3> v, List<Color32> col, List<Vector2> uv, List<int> t, int chain, float width, Color32 c, float amp)
        {
            int ps = view.chainMeta[chain][2], pc = view.chainMeta[chain][3];
            if (pc < 2) return;
            var pts = new Vector2[pc]; float len = 0f;
            for (int k = 0; k < pc; k++) { pts[k] = Wobble(W(view.chainPts, ps + k), amp); if (k > 0) len += (pts[k] - pts[k - 1]).magnitude; }
            if (len < 1e-5f) return;
            float h = width * 0.5f, run = 0f;
            for (int k = 0; k + 1 < pc; k++)
            {
                Vector2 a = pts[k], b = pts[k + 1];
                Vector2 d = b - a; float l = d.magnitude; if (l < 1e-5f) continue;
                d /= l; Vector2 n = new Vector2(-d.y, d.x) * h; Vector2 e = d * (h * 0.5f);
                float u0 = run / len, u1 = (run + l) / len; run += l;
                int vi = v.Count;
                v.Add(new Vector3(a.x - n.x - e.x, a.y - n.y - e.y, 0f)); v.Add(new Vector3(a.x + n.x - e.x, a.y + n.y - e.y, 0f));
                v.Add(new Vector3(b.x + n.x + e.x, b.y + n.y + e.y, 0f)); v.Add(new Vector3(b.x - n.x + e.x, b.y - n.y + e.y, 0f));
                uv.Add(new Vector2(u0, chainBorn[chain])); uv.Add(new Vector2(u0, chainBorn[chain])); uv.Add(new Vector2(u1, chainBorn[chain])); uv.Add(new Vector2(u1, chainBorn[chain]));
                for (int i = 0; i < 4; i++) col.Add(c);
                t.Add(vi); t.Add(vi + 1); t.Add(vi + 2); t.Add(vi); t.Add(vi + 2); t.Add(vi + 3);
            }
        }

        // ------------------------------------------------------------------ map-mode switch: erase, then redraw
        float modeSwitchAt = -1f; bool modeRecolored = true;

        /// <summary>Switches the map mode. With map animations on, the fills are erased by a slanted sweep and redrawn in the new mode (240 ms); the mode itself changes at once.</summary>
        public void SwitchMode(MapMode m)
        {
            if (m == Mode) { Recolor(); return; }
            Mode = m;
            if (!AnimClock.MapAnimations || fillMat == null) { Recolor(); RebuildHatch(); RefreshGhost(); UpdateBorderZoom(); return; }
            modeSwitchAt = AnimClock.Now; modeRecolored = false;
            UpdateBorderZoom();
            UpdateModeSwitch(modeSwitchAt);
        }

        void UpdateModeSwitch(float now)
        {
            if (modeSwitchAt < 0f) { fillMat.SetFloat("_EraseMode", 0f); return; }
            float t = now - modeSwitchAt;
            if (t < EraseSeconds) { fillMat.SetFloat("_EraseMode", 1f); fillMat.SetFloat("_EraseT", AnimClock.EaseOut(t / EraseSeconds) * 1.02f); return; }
            if (!modeRecolored) { Recolor(); RebuildHatch(); RefreshGhost(); modeRecolored = true; }
            if (t < EraseSeconds + RedrawSeconds) { fillMat.SetFloat("_EraseMode", 2f); fillMat.SetFloat("_EraseT", AnimClock.EaseOut((t - EraseSeconds) / RedrawSeconds) * 1.02f); return; }
            fillMat.SetFloat("_EraseMode", 0f); modeSwitchAt = -1f;
        }
    }
}
