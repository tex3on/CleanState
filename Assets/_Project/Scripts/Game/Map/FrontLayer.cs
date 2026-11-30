using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// Draws the player's front directions as ONE continuous polyline per border piece, built from the real tile-boundary chains
    /// (the same polylines the map draws as borders) between an own border tile of the direction and an enemy-held neighbour,
    /// stitched end to end and smoothed. Never connects tile centres.
    /// Visual language (colour = stance, never colour alone): Hold = solid blue; Attack = solid red + ONE arrow towards the enemy;
    /// standing (peace) front = dashed blue. Constant width in screen pixels.
    /// Declutter: full lines only for the selected army's directions or while the Fronts panel is open; otherwise a thin faint line.
    /// Pure view: reads state, never writes it.
    /// </summary>
    public sealed class FrontLayer : MonoBehaviour
    {
        static readonly Color Hold = new Color(0.20f, 0.48f, 1f, 1f), Attack = new Color(0.95f, 0.18f, 0.14f, 1f), Casing = new Color(0f, 0f, 0f, 0.55f);
        const float FullPx = 3.5f, MainPx = 5f, FaintPx = 1.6f, CasingPx = 2f, DashPx = 16f, GapPx = 10f, ArrowLenPx = 46f, ArrowHeadPx = 20f;

        Simulation sim; MapViewData view; GameRoot root;
        Dictionary<int, List<int>> chainsOfTile;
        Mesh mesh; MeshRenderer mr; MeshFilter mf;
        readonly List<Vector3> V = new List<Vector3>(); readonly List<Color32> C = new List<Color32>(); readonly List<int> T = new List<int>();
        float next, lastOrtho;
        static Material mat;

        public void Init(Simulation simulation, MapViewData data, GameRoot r)
        {
            sim = simulation; view = data; root = r; next = 0;
            chainsOfTile = new Dictionary<int, List<int>>();
            if (view != null)
                for (int c = 0; c < view.chainMeta.Length; c++)
                    for (int side = 0; side < 2; side++)
                    {
                        int t = view.chainMeta[c][side]; if (t < 0) continue;
                        List<int> l; if (!chainsOfTile.TryGetValue(t, out l)) chainsOfTile[t] = l = new List<int>();
                        l.Add(c);
                    }
            if (mesh == null)
            {
                mesh = new Mesh { name = "FrontLines", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mf = gameObject.AddComponent<MeshFilter>(); mr = gameObject.AddComponent<MeshRenderer>();
                if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
                mr.sharedMaterial = mat; mr.sortingOrder = 8; mf.sharedMesh = mesh;
            }
            mesh.Clear();
        }

        // ------------------------------------------------------------------ geometry helpers
        static Vector2 W(float[] a, int i) { return MapSpace.ToWorld(a[i * 2], a[i * 2 + 1]); }
        static long Key(Vector2 p) { return ((long)Mathf.RoundToInt(p.x * 400f) << 32) ^ (uint)Mathf.RoundToInt(p.y * 400f); }

        /// <summary>Own border tiles of a direction + enemy-held neighbours -> boundary chains between them, stitched into continuous polylines.</summary>
        List<List<Vector2>> Stitch(FrontState f, DirectionState d, out Vector2 enemySide)
        {
            var own = new HashSet<int>(d.Tiles);
            var segs = new List<List<Vector2>>();
            var used = new HashSet<int>();
            Vector2 sum = Vector2.zero; int n = 0;
            foreach (int t in d.Tiles)
            {
                List<int> cl; if (!chainsOfTile.TryGetValue(t, out cl)) continue;
                foreach (int c in cl)
                {
                    int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                    int other = a == t ? b : a;
                    if (other < 0 || own.Contains(other) || sim.State.Tiles[other].Controller != f.Enemy) continue;
                    if (!used.Add(c)) continue;
                    int ps = view.chainMeta[c][2], pc = view.chainMeta[c][3];
                    var pts = new List<Vector2>(pc);
                    for (int k = 0; k < pc; k++) pts.Add(W(view.chainPts, ps + k));
                    segs.Add(pts);
                    sum += MapSpace.Center(sim.Graph, other); n++;
                }
            }
            enemySide = n > 0 ? sum / n : Vector2.zero;

            // join segments that share an endpoint (greedy walk both ways from each unused segment)
            var ends = new Dictionary<long, List<int>>();
            for (int i = 0; i < segs.Count; i++)
            {
                AddEnd(ends, Key(segs[i][0]), i); AddEnd(ends, Key(segs[i][segs[i].Count - 1]), i);
            }
            var taken = new bool[segs.Count];
            var result = new List<List<Vector2>>();
            for (int i = 0; i < segs.Count; i++)
            {
                if (taken[i]) continue;
                taken[i] = true;
                var line = new List<Vector2>(segs[i]);
                for (int pass = 0; pass < 2; pass++)
                {
                    while (true)
                    {
                        long k = Key(line[line.Count - 1]); int found = -1;
                        List<int> cand;
                        if (ends.TryGetValue(k, out cand)) foreach (int j in cand) if (!taken[j]) { found = j; break; }
                        if (found < 0) break;
                        taken[found] = true;
                        var s = segs[found];
                        if (Key(s[0]) == k) for (int q = 1; q < s.Count; q++) line.Add(s[q]);
                        else for (int q = s.Count - 2; q >= 0; q--) line.Add(s[q]);
                    }
                    line.Reverse();
                }
                result.Add(line);
            }
            return result;
        }

        static void AddEnd(Dictionary<long, List<int>> m, long k, int i) { List<int> l; if (!m.TryGetValue(k, out l)) m[k] = l = new List<int>(2); l.Add(i); }

        /// <summary>Chaikin corner cutting, endpoints kept.</summary>
        static List<Vector2> Smooth(List<Vector2> p, int rounds)
        {
            for (int r = 0; r < rounds && p.Count > 2; r++)
            {
                var o = new List<Vector2>(p.Count * 2) { p[0] };
                for (int i = 0; i + 1 < p.Count; i++)
                {
                    var a = p[i]; var b = p[i + 1];
                    if (i > 0) o.Add(Vector2.Lerp(a, b, 0.25f));
                    if (i + 1 < p.Count - 1) o.Add(Vector2.Lerp(a, b, 0.75f));
                }
                o.Add(p[p.Count - 1]); p = o;
            }
            return p;
        }

        /// <summary>Drop points closer than minDist (keeps the chain light after smoothing).</summary>
        static List<Vector2> Thin(List<Vector2> p, float minDist)
        {
            var o = new List<Vector2> { p[0] };
            for (int i = 1; i < p.Count - 1; i++) if ((p[i] - o[o.Count - 1]).sqrMagnitude >= minDist * minDist) o.Add(p[i]);
            o.Add(p[p.Count - 1]); return o;
        }

        static List<List<Vector2>> Dash(List<Vector2> p, float dash, float gap)
        {
            var res = new List<List<Vector2>>();
            List<Vector2> cur = new List<Vector2> { p[0] };
            bool on = true; float left = dash;
            for (int i = 0; i + 1 < p.Count; i++)
            {
                Vector2 a = p[i], b = p[i + 1]; float len = (b - a).magnitude, pos = 0f;
                while (len - pos > left)
                {
                    pos += left; var m = Vector2.Lerp(a, b, pos / len);
                    if (on) { cur.Add(m); res.Add(cur); cur = null; } else cur = new List<Vector2> { m };
                    on = !on; left = on ? dash : gap;
                }
                left -= len - pos;
                if (on) cur.Add(b);
            }
            if (on && cur != null && cur.Count > 1) res.Add(cur);
            return res;
        }

        /// <summary>Strip with mitred joints (no overlap, so translucent colours stay even).</summary>
        void Strip(List<Vector2> p, float width, Color32 col, float z)
        {
            if (p.Count < 2) return;
            float h = width * 0.5f; int v0 = V.Count;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 d0 = i > 0 ? (p[i] - p[i - 1]).normalized : (p[i + 1] - p[i]).normalized;
                Vector2 d1 = i < p.Count - 1 ? (p[i + 1] - p[i]).normalized : d0;
                Vector2 n0 = new Vector2(-d0.y, d0.x), n1 = new Vector2(-d1.y, d1.x);
                Vector2 m = n0 + n1; float ml = m.magnitude;
                m = ml < 1e-4f ? n1 : m / ml;
                float k = Mathf.Min(1f / Mathf.Max(0.5f, m.x * n1.x + m.y * n1.y), 2f);
                Vector2 o = m * (h * k);
                if (i == 0) o = n1 * h; else if (i == p.Count - 1) o = n0 * h;
                V.Add(new Vector3(p[i].x + o.x, p[i].y + o.y, z)); V.Add(new Vector3(p[i].x - o.x, p[i].y - o.y, z)); C.Add(col); C.Add(col);
            }
            for (int i = 0; i + 1 < p.Count; i++)
            {
                int a = v0 + i * 2; T.Add(a); T.Add(a + 1); T.Add(a + 2); T.Add(a + 1); T.Add(a + 3); T.Add(a + 2);
            }
        }

        void Tri(Vector2 a, Vector2 b, Vector2 c, Color32 col, float z)
        {
            int v = V.Count; V.Add(new Vector3(a.x, a.y, z)); V.Add(new Vector3(b.x, b.y, z)); V.Add(new Vector3(c.x, c.y, z));
            C.Add(col); C.Add(col); C.Add(col);
            // winding must face the camera whichever way the points were given
            if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) > 0) { T.Add(v); T.Add(v + 1); T.Add(v + 2); } else { T.Add(v); T.Add(v + 2); T.Add(v + 1); }
        }

        /// <summary>One arrow from the line towards the enemy: shaft + triangular head, with a dark casing underneath.</summary>
        void Arrow(Vector2 from, Vector2 dir, float px, Color32 col)
        {
            float len = ArrowLenPx * px, head = ArrowHeadPx * px, wid = FullPx * 1.5f * px;
            Vector2 side = new Vector2(-dir.y, dir.x), tip = from + dir * len, baseC = tip - dir * head;
            float cp = CasingPx * px;
            // casing
            Strip(new List<Vector2> { from, baseC + dir * (cp * 0.5f) }, wid + cp * 2f, Casing, -0.16f);
            Tri(tip + dir * (cp * 1.4f), baseC - dir * cp + side * (head * 0.62f + cp * 1.2f), baseC - dir * cp - side * (head * 0.62f + cp * 1.2f), Casing, -0.16f);
            // fill
            Strip(new List<Vector2> { from, baseC + dir * (wid * 0.5f) }, wid, col, -0.17f);
            Tri(tip, baseC + side * (head * 0.62f), baseC - side * (head * 0.62f), col, -0.17f);
        }

        // ------------------------------------------------------------------ selection
        HashSet<int> SelectedDirections()
        {
            var set = new HashSet<int>();
            if (root == null || root.Hud == null || root.Units == null) return set;
            int g = root.Hud.CurrentArmyGroup();
            if (g == 0) return set;
            foreach (var u in sim.State.Units) if (u.Owner == sim.State.PlayerCountry && u.Group == g && u.Direction != 0) set.Add(u.Direction);
            return set;
        }

        void Update()
        {
            if (sim == null || view == null || mesh == null) return;
            var cam = Camera.main; float ortho = cam != null ? cam.orthographicSize : 30f;
            if (Time.unscaledTime < next && Mathf.Abs(ortho - lastOrtho) < lastOrtho * 0.03f) return;
            next = Time.unscaledTime + 0.25f; lastOrtho = ortho;
            Rebuild(ortho * 2f / Mathf.Max(1, Screen.height));
        }

        void Rebuild(float px)   // px = world units per screen pixel
        {
            V.Clear(); C.Clear(); T.Clear();
            var s = sim.State;
            if (s.PlayerCountry >= 0)
            {
                bool all = root != null && root.Hud != null && root.Hud.FrontsPanelOpen;
                var sel = SelectedDirections();
                foreach (var f in s.Fronts)
                {
                    if (f.Owner != s.PlayerCountry) continue;
                    bool war = sim.AtWar(f.Owner, f.Enemy);
                    foreach (var d in f.Directions)
                    {
                        if (d.Tiles.Count == 0) continue;
                        bool full = all || sel.Contains(d.Id);
                        bool attack = d.Mode == 1 && war;
                        bool dashed = !war;                                  // standing front in peace
                        Color c = attack ? Attack : Hold;
                        Vector2 enemySide;
                        var lines = Stitch(f, d, out enemySide);
                        float w = (full ? (d.Main ? MainPx : FullPx) : FaintPx) * px;
                        Color32 col = full ? (Color32)c : (Color32)new Color(c.r, c.g, c.b, 0.55f);
                        Vector2 arrowFrom = Vector2.zero, arrowDir = Vector2.zero; float best = 0f;
                        foreach (var raw in lines)
                        {
                            if (raw.Count < 2) continue;
                            var line = Thin(Smooth(raw, 2), px * 3f);
                            if (full)
                            {
                                foreach (var piece in dashed ? Dash(line, DashPx * px, GapPx * px) : new List<List<Vector2>> { line })
                                    Strip(piece, w + CasingPx * 2f * px, Casing, -0.15f);
                            }
                            foreach (var piece in dashed ? Dash(line, (full ? DashPx : DashPx * 0.7f) * px, (full ? GapPx : GapPx * 1.2f) * px) : new List<List<Vector2>> { line })
                                Strip(piece, w, col, full ? -0.16f : -0.15f);

                            // arrow anchor: the middle of the longest piece, pointing to the enemy side
                            float len = 0f; for (int i = 0; i + 1 < line.Count; i++) len += (line[i + 1] - line[i]).magnitude;
                            if (full && attack && len > best)
                            {
                                best = len; float half = len * 0.5f, acc = 0f;
                                for (int i = 0; i + 1 < line.Count; i++)
                                {
                                    float sl = (line[i + 1] - line[i]).magnitude;
                                    if (acc + sl >= half)
                                    {
                                        Vector2 t = (line[i + 1] - line[i]).normalized;
                                        arrowFrom = Vector2.Lerp(line[i], line[i + 1], sl > 0f ? (half - acc) / sl : 0f);
                                        Vector2 nrm = new Vector2(-t.y, t.x);
                                        arrowDir = nrm.x * (enemySide.x - arrowFrom.x) + nrm.y * (enemySide.y - arrowFrom.y) >= 0f ? nrm : nrm * -1f;
                                        break;
                                    }
                                    acc += sl;
                                }
                            }
                        }
                        if (best > 0f) Arrow(arrowFrom, arrowDir, px, c);   // exactly one arrow per direction
                    }
                }
            }
            mesh.Clear();
            if (V.Count == 0) return;
            mesh.SetVertices(V); mesh.SetColors(C); mesh.SetTriangles(T, 0);
            mesh.RecalculateBounds();
        }
    }
}
