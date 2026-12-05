using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// Supply overlay (map mode "Supply", hotkey V). Drawn on top of the tinted map so nothing relies on colour alone:
    ///  - a thin outline around the range of every working supply point and of the capital,
    ///  - diagonal hatching on own tiles that are out of supply,
    ///  - a warning triangle with "!" on every own division that is out of supply,
    ///  - a dashed line from the first selected division to the source that feeds it (green) or to the nearest source (red, when it is cut off),
    ///    and for a cut-off division a second triangle where supply ends.
    /// The ranges are recomputed here with the same rule as SupplySystem (own or allied land, SupplyStepCost per step) for DRAWING only.
    /// Pure view: nothing here is written back to the game state.
    /// </summary>
    public sealed partial class TileMapView
    {
        /// <summary>Sources drawn by the last overlay rebuild (the HUD labels them with their range).</summary>
        public readonly List<SupplySource> DrawnSources = new List<SupplySource>();
        bool supplyOn; long supplyTick = -1; int supplyFocusId = -1, supplyFocusTile = -1;

        /// <summary>One supply source as drawn: its tile, range in steps and the tiles it reaches.</summary>
        public struct SupplySource { public int Tile, Range; public bool Capital; public HashSet<int> Reach; }

        /// <summary>Sources of the player (capital + finished supply points on tiles it controls), with the tiles each one reaches.</summary>
        public List<SupplySource> SupplySourcesOfPlayer()
        {
            var list = new List<SupplySource>();
            var s = sim.State; int me = PlayerCountry;
            if (me < 0) return list;
            var c = s.Countries[me];
            if (c.CapitalRegion >= 0)
            {
                var cap = s.Regions[c.CapitalRegion];
                if (cap.CityTile >= 0 && cap.Controller == me)
                {
                    int range = sim.Db.Rules.SupplyRangeHexes + (int)(c.Mod(Modifiers.SupplyRange) / Fx.One);
                    list.Add(new SupplySource { Tile = cap.CityTile, Range = range, Capital = true, Reach = Reach(me, cap.CityTile, range) });
                }
            }
            foreach (var sp in s.SupplyPoints)
            {
                if (sp.Owner != me || sp.DaysLeft > 0 || s.Tiles[sp.Tile].Controller != me) continue;
                int range = SupplyPointSystem.EffectiveRange(sim, sp);
                list.Add(new SupplySource { Tile = sp.Tile, Range = range, Reach = Reach(me, sp.Tile, range) });
            }
            return list;
        }

        HashSet<int> Reach(int country, int start, int rangeSteps)
        {
            var g = sim.Graph; var s = sim.State;
            var dist = new Dictionary<int, int>(); var queue = new Queue<int>();
            dist[start] = rangeSteps * 1000; queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue(); int rem = dist[cur];
                if (rem <= 0) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(cur, d);
                    if (nb < 0 || sim.Db.Terrains[s.Tiles[nb].Terrain].IsWater) continue;
                    int ctrl = s.Tiles[nb].Controller;
                    if (ctrl != country && !(ctrl >= 0 && sim.Allied(country, ctrl))) continue;
                    int nr = rem - Logistics.SupplyStepCost(sim, cur, nb) * g.StepDistance(cur, d);
                    if (nr < 0) continue;
                    int old;
                    if (dist.TryGetValue(nb, out old) && old >= nr) continue;
                    dist[nb] = nr; queue.Enqueue(nb);
                }
            }
            return new HashSet<int>(dist.Keys);
        }

        /// <summary>Call every frame while playing; rebuilds only when the day, the mode or the first selected division changed.</summary>
        public void RefreshSupplyOverlay(long tick, UnitState focus)
        {
            if (supplyMesh == null || sim == null) return;
            bool on = Mode == MapMode.Supply && PlayerCountry >= 0;
            int fid = focus == null ? -1 : focus.Id, ftile = focus == null ? -1 : focus.Tile;
            if (on == supplyOn && (!on || (tick == supplyTick && fid == supplyFocusId && ftile == supplyFocusTile))) return;
            supplyOn = on; supplyTick = tick; supplyFocusId = fid; supplyFocusTile = ftile;
            DrawnSources.Clear();
            var q = NewQuads();
            if (on) BuildSupplyOverlay(q, focus);
            Fill(supplyMesh, q);
        }

        void BuildSupplyOverlay(Quads q, UnitState focus)
        {
            var s = sim.State; var g = sim.Graph; int me = PlayerCountry;
            var sources = SupplySourcesOfPlayer();
            DrawnSources.AddRange(sources);

            // 1. range outline of each source (thin, light, with a dark underlay so it reads on every colour)
            foreach (var src in sources)
                foreach (int t in src.Reach)
                {
                    var list = chainsOfTile[t]; if (list == null) continue;
                    foreach (int c in list)
                    {
                        int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                        int other = a == t ? b : a;
                        if (other < 0 || sim.Db.Terrains[s.Tiles[other].Terrain].IsWater || src.Reach.Contains(other)) continue;
                        AddChain(q, c, 0.15f, new Color32(20, 30, 20, 200), 0f);
                        AddChain(q, c, 0.08f, src.Capital ? new Color32(255, 235, 120, 255) : new Color32(210, 255, 190, 255), 0f);
                    }
                }
            // supply point halo: a square frame around the point marker
            foreach (var src in sources)
            {
                if (src.Capital) continue;
                var c = MapSpace.Center(g, src.Tile);
                var r = s.Regions[s.Tiles[src.Tile].Region >= 0 ? s.Tiles[src.Tile].Region : 0];
                if (r.CityTile == src.Tile) c += new Vector2(0.34f, -0.34f);
                float h = 0.30f;
                AddBar(q, c + new Vector2(-h, h), c + new Vector2(h, h), 0.05f, new Color32(255, 235, 120, 255));
                AddBar(q, c + new Vector2(h, h), c + new Vector2(h, -h), 0.05f, new Color32(255, 235, 120, 255));
                AddBar(q, c + new Vector2(h, -h), c + new Vector2(-h, -h), 0.05f, new Color32(255, 235, 120, 255));
                AddBar(q, c + new Vector2(-h, -h), c + new Vector2(-h, h), 0.05f, new Color32(255, 235, 120, 255));
            }

            // 2. hatching on own tiles that are out of supply (three short diagonal bars: a pattern, not just a tint)
            for (int i = 0; i < s.Tiles.Length; i++)
            {
                var t = s.Tiles[i];
                if (t.Controller != me || sim.Db.Terrains[t.Terrain].IsWater || sim.Cache.IsSupplied(me, i)) continue;
                var c = MapSpace.Center(g, i);
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 o = new Vector2(k * 0.26f, 0f);
                    AddBar(q, c + o + new Vector2(-0.18f, -0.18f), c + o + new Vector2(0.18f, 0.18f), 0.055f, new Color32(150, 30, 25, 230));
                }
            }

            // 3. warning triangle on every own division that is out of supply
            var warned = new HashSet<int>();
            foreach (var u in s.Units)
                if (u.Owner == me && !u.Supplied && warned.Add(u.Tile)) AddWarning(q, MapSpace.Center(g, u.Tile) + new Vector2(-0.52f, 0.30f));

            // 4. supply line of the first selected division
            if (focus != null && focus.Owner == me && sources.Count > 0)
            {
                bool fed = sim.Cache.IsSupplied(me, focus.Tile);
                int best = -1, bestD = int.MaxValue;
                for (int i = 0; i < sources.Count; i++)
                {
                    if (fed && !sources[i].Reach.Contains(focus.Tile)) continue;
                    int d = g.Distance(sources[i].Tile, focus.Tile);
                    if (d < bestD) { bestD = d; best = i; }
                }
                if (best >= 0)
                {
                    Vector2 a = MapSpace.Center(g, focus.Tile), b = MapSpace.Center(g, sources[best].Tile);
                    AddDashed(q, a, b, 0.07f, fed ? new Color32(60, 190, 80, 255) : new Color32(230, 60, 50, 255));
                    if (!fed)
                    {
                        // where supply ends: the supplied tile nearest to the division
                        int end = -1, endD = int.MaxValue;
                        for (int i = 0; i < s.Tiles.Length; i++)
                        {
                            if (!sim.Cache.IsSupplied(me, i)) continue;
                            int d = g.Distance(i, focus.Tile);
                            if (d < endD || (d == endD && i < end)) { endD = d; end = i; }
                        }
                        if (end >= 0) AddWarning(q, MapSpace.Center(g, end));
                    }
                }
            }
        }

        // ------------------------------------------------------------------ order warning: "no supply there"
        Mesh orderWarnMesh; float orderWarnUntil;
        public IReadOnlyList<int> OrderWarnTiles = new List<int>();   // tiles marked now (the autotest asserts on them)

        /// <summary>
        /// Marks the destination tiles of a manual order that have no supply: an amber outline around each tile plus the warning triangle, for `seconds` of real time.
        /// Works in every map mode (not only the Supply mode) and while the clock is paused. Pure view, nothing is written to the game state.
        /// </summary>
        public void ShowOrderWarning(IList<int> tiles, float seconds = 8f)
        {
            if (sim == null || tiles == null || tiles.Count == 0) return;
            if (orderWarnMesh == null) orderWarnMesh = MakeLayer("OrderWarning", 6);
            var q = NewQuads(); var g = sim.Graph;
            foreach (int t in tiles)
            {
                var list = chainsOfTile[t];
                if (list != null) foreach (int c in list) { AddChain(q, c, 0.20f, new Color32(30, 20, 10, 255), 0f); AddChain(q, c, 0.12f, new Color32(255, 190, 40, 255), 0f); }
                AddWarning(q, MapSpace.Center(g, t));
            }
            Fill(orderWarnMesh, q);
            OrderWarnTiles = new List<int>(tiles);
            orderWarnUntil = Time.unscaledTime + seconds;
        }

        void Update()
        {
            if (orderWarnMesh == null || orderWarnUntil <= 0f || Time.unscaledTime <= orderWarnUntil) return;
            Fill(orderWarnMesh, NewQuads()); orderWarnUntil = 0f; OrderWarnTiles = new List<int>();
        }

        static void AddBar(Quads q, Vector2 a, Vector2 b, float width, Color32 col)
        {
            Vector2 d = b - a; float l = d.magnitude; if (l < 1e-5f) return;
            d /= l; Vector2 n = new Vector2(-d.y, d.x) * (width * 0.5f);
            int v = q.V.Count;
            q.V.Add(new Vector3(a.x - n.x, a.y - n.y, 0f)); q.V.Add(new Vector3(a.x + n.x, a.y + n.y, 0f));
            q.V.Add(new Vector3(b.x + n.x, b.y + n.y, 0f)); q.V.Add(new Vector3(b.x - n.x, b.y - n.y, 0f));
            for (int i = 0; i < 4; i++) q.C.Add(col);
            q.T.Add(v); q.T.Add(v + 1); q.T.Add(v + 2); q.T.Add(v); q.T.Add(v + 2); q.T.Add(v + 3);
        }

        static void AddDashed(Quads q, Vector2 a, Vector2 b, float width, Color32 col)
        {
            Vector2 d = b - a; float l = d.magnitude; if (l < 0.05f) return;
            d /= l;
            const float dash = 0.32f, gap = 0.2f;
            for (float p = 0; p < l; p += dash + gap) AddBar(q, a + d * p, a + d * Mathf.Min(l, p + dash), width, col);
        }

        static void AddTriangle(Quads q, Vector2 c, float r, Color32 col)
        {
            int v = q.V.Count;
            q.V.Add(new Vector3(c.x, c.y + r, 0f)); q.V.Add(new Vector3(c.x + r * 0.87f, c.y - r * 0.5f, 0f)); q.V.Add(new Vector3(c.x - r * 0.87f, c.y - r * 0.5f, 0f));
            for (int i = 0; i < 3; i++) q.C.Add(col);
            q.T.Add(v); q.T.Add(v + 1); q.T.Add(v + 2);
        }

        /// <summary>Warning marker: dark-edged amber triangle with an exclamation mark.</summary>
        static void AddWarning(Quads q, Vector2 c)
        {
            AddTriangle(q, c, 0.40f, new Color32(30, 20, 10, 255));
            AddTriangle(q, c, 0.32f, new Color32(255, 190, 40, 255));
            AddBar(q, c + new Vector2(0f, 0.13f), c + new Vector2(0f, -0.04f), 0.07f, new Color32(30, 20, 10, 255));
            AddBar(q, c + new Vector2(0f, -0.12f), c + new Vector2(0f, -0.15f), 0.08f, new Color32(30, 20, 10, 255));
        }
    }
}
