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
        public static readonly Color Hold = new Color(0.20f, 0.48f, 1f, 1f), Attack = new Color(0.95f, 0.18f, 0.14f, 1f);
        static readonly Color Casing = new Color(0f, 0f, 0f, 0.55f);
        /// <summary>The dashed band on tiles that have no supply. Never colour alone: it is dashed, wider than a front line, and the tags / tooltips say "N of M supplied".</summary>
        public static readonly Color NoSupply = new Color(1f, 0.45f, 0.16f, 1f);
        const float FullPx = 3.5f, MainPx = 5f, FaintPx = 1.6f, CasingPx = 2f, DashPx = 16f, GapPx = 10f, ArrowLenPx = 46f, ArrowHeadPx = 20f;

        Simulation sim; MapViewData view; GameRoot root;
        Dictionary<int, List<int>> chainsOfTile;
        Mesh mesh; MeshRenderer mr; MeshFilter mf;
        readonly List<Vector3> V = new List<Vector3>(); readonly List<Color32> C = new List<Color32>(); readonly List<int> T = new List<int>();
        float next, lastOrtho;
        static Material mat;

        // ------------------------------------------------------------------ draw-in of a new front line (UI_STYLE section 10: 400 ms, ease-out)
        public const float DrawInSeconds = 0.40f;
        readonly Dictionary<int, float> dirBorn = new Dictionary<int, float>();   // direction id -> when it first appeared (AnimClock); -1000 = before this map was shown
        bool primed; bool drawingIn;

        /// <summary>How much of a direction's line is drawn (0..1): new lines grow along their length, then stay whole.</summary>
        float DrawnFraction(int dirId)
        {
            float born;
            if (!dirBorn.TryGetValue(dirId, out born)) { born = primed && AnimClock.MapAnimations ? AnimClock.Now : -1000f; dirBorn[dirId] = born; }
            float t = (AnimClock.Now - born) / DrawInSeconds;
            if (t < 1f) drawingIn = true;
            return AnimClock.EaseOut(t);
        }

        /// <summary>The first part of a polyline, `frac` of its length.</summary>
        static List<Vector2> Head(List<Vector2> p, float frac)
        {
            if (frac >= 1f || p.Count < 2) return p;
            float total = 0f; for (int i = 0; i + 1 < p.Count; i++) total += (p[i + 1] - p[i]).magnitude;
            float want = total * Mathf.Max(0f, frac), acc = 0f;
            var o = new List<Vector2> { p[0] };
            for (int i = 0; i + 1 < p.Count; i++)
            {
                float sl = (p[i + 1] - p[i]).magnitude;
                if (acc + sl >= want) { o.Add(Vector2.Lerp(p[i], p[i + 1], sl > 0f ? (want - acc) / sl : 0f)); return o; }
                o.Add(p[i + 1]); acc += sl;
            }
            return o;
        }

        public void Init(Simulation simulation, MapViewData data, GameRoot r)
        {
            sim = simulation; view = data; root = r; next = 0;
            dirBorn.Clear(); primed = false;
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
            if (glowMesh == null)
            {
                var g = new GameObject("BorderGlow"); g.transform.SetParent(transform, false);
                glowMesh = new Mesh { name = "BorderGlow", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                g.AddComponent<MeshFilter>().sharedMesh = glowMesh;
                var gr = g.AddComponent<MeshRenderer>(); gr.sharedMaterial = mat; gr.sortingOrder = 9;
            }
            glowMesh.Clear(); preview = null; flash = null; glowDirty = false;
        }

        // ------------------------------------------------------------------ geometry helpers
        static Vector2 W(float[] a, int i) { return MapSpace.ToWorld(a[i * 2], a[i * 2 + 1]); }
        static long Key(Vector2 p) { return ((long)Mathf.RoundToInt(p.x * 400f) << 32) ^ (uint)Mathf.RoundToInt(p.y * 400f); }

        /// <summary>Own border tiles of a direction + enemy-held neighbours -> boundary chains between them, stitched into continuous polylines.</summary>
        List<List<Vector2>> Stitch(IEnumerable<int> tiles, int enemy, out Vector2 enemySide)
        {
            var own = new HashSet<int>(tiles);
            var segs = new List<List<Vector2>>();
            var used = new HashSet<int>();
            Vector2 sum = Vector2.zero; int n = 0;
            foreach (int t in own)
            {
                List<int> cl; if (!chainsOfTile.TryGetValue(t, out cl)) continue;
                foreach (int c in cl)
                {
                    int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                    int other = a == t ? b : a;
                    if (other < 0 || own.Contains(other) || sim.State.Tiles[other].Controller != enemy) continue;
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

        /// <summary>A dash drawn as a parallelogram whose ends lean 45 degrees (a hatch stroke laid along the line); grow = extra length at both ends (casing).</summary>
        void Slanted(List<Vector2> p, float width, float grow, Color32 col, float z)
        {
            if (p.Count < 2) return;
            Vector2 a = p[0], b = p[p.Count - 1], d = b - a; float l = d.magnitude; if (l < 1e-5f) return;
            d /= l; a -= d * grow; b += d * grow;
            Vector2 n = new Vector2(-d.y, d.x) * (width * 0.5f), lean = d * (width * 0.5f);
            int v = V.Count;
            V.Add(new Vector3(a.x - n.x - lean.x, a.y - n.y - lean.y, z)); V.Add(new Vector3(a.x + n.x + lean.x, a.y + n.y + lean.y, z));
            V.Add(new Vector3(b.x + n.x + lean.x, b.y + n.y + lean.y, z)); V.Add(new Vector3(b.x - n.x - lean.x, b.y - n.y - lean.y, z));
            for (int i = 0; i < 4; i++) C.Add(col);
            T.Add(v); T.Add(v + 1); T.Add(v + 2); T.Add(v); T.Add(v + 2); T.Add(v + 3);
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


        // ------------------------------------------------------------------ border bands (picking a border, auto-cover flash)
        /// <summary>One stretch of a border to light up: the own tiles and the neighbour whose land they touch.</summary>
        public sealed class Band { public int Enemy; public List<int> Tiles = new List<int>(); }

        /// <summary>What the HUD needs to put a label and a tooltip on a front line.</summary>
        public sealed class LineTag
        {
            public int Direction, Front;
            public Vector2 Mid;                                 // world position of the middle of the longest piece
            public Vector2 OwnDir;                              // unit vector from the line towards OWN land (the tag stands there, so it never hides the line or the arrow)
            public bool Full, Attack, Peace;
            public List<List<Vector2>> Lines = new List<List<Vector2>>();   // smoothed pieces, world space (for the mouse hit test)
        }
        public readonly List<LineTag> Tags = new List<LineTag>();

        static readonly Color Cream = new Color(0.945f, 0.925f, 0.847f, 1f);   // UiStyle.Paper (Game.Map cannot see the HUD style; the value is the same token)
        Mesh glowMesh; Band preview; List<Band> flash; float flashUntil, flashStart; bool glowDirty; float lastGlowOrtho;

        /// <summary>The stretch under the mouse while a border is being picked (null = nothing lit).</summary>
        public void SetPreview(int enemy, IList<int> tiles)
        {
            if (tiles == null || tiles.Count == 0) { if (preview != null) { preview = null; glowDirty = true; } return; }
            if (preview != null && preview.Enemy == enemy && preview.Tiles.Count == tiles.Count)
            {
                bool same = true; for (int i = 0; i < tiles.Count; i++) if (preview.Tiles[i] != tiles[i]) { same = false; break; }
                if (same) return;
            }
            preview = new Band { Enemy = enemy }; preview.Tiles.AddRange(tiles); glowDirty = true;
        }

        /// <summary>Lights the given stretches for a moment (auto-cover on: shows what is covered).</summary>
        public void Flash(List<Band> bands, float seconds)
        {
            flash = bands; flashStart = Time.unscaledTime; flashUntil = flashStart + seconds; glowDirty = true;
        }

        public bool Flashing { get { return flash != null && Time.unscaledTime < flashUntil; } }

        void UpdateGlow(float ortho)
        {
            if (glowMesh == null) return;
            bool flashing = Flashing;
            if (!flashing && flash != null) { flash = null; glowDirty = true; }
            bool any = preview != null || flashing;
            if (!any && !glowDirty) return;
            if (!glowDirty && !flashing && Mathf.Abs(ortho - lastGlowOrtho) < lastGlowOrtho * 0.02f) return;
            glowDirty = false; lastGlowOrtho = ortho;
            V.Clear(); C.Clear(); T.Clear();
            float px = ortho * 2f / Mathf.Max(1, Screen.height);
            float fade = 1f;
            if (flashing) { float left = flashUntil - Time.unscaledTime; fade = Mathf.Clamp01(left / 0.5f); }   // the last half second fades out
            if (flashing) foreach (var b in flash) AddBand(b, px, 0.8f * fade);
            if (preview != null) AddBand(preview, px, 1f);
            glowMesh.Clear();
            if (V.Count == 0) return;
            glowMesh.SetVertices(V); glowMesh.SetColors(C); glowMesh.SetTriangles(T, 0);
            glowMesh.RecalculateBounds();
        }

        /// <summary>
        /// A thick band along the real tile boundary: soft outer glow in three steps, a dark casing, a bright cream core. Never colour alone: the band is also far wider than any other line.
        /// The part of the stretch that has supply gets the normal band; the tiles without supply get a dashed orange band instead (and only the faint outer glow, so the whole stretch stays visible).
        /// </summary>
        void AddBand(Band b, float px, float strength)
        {
            List<int> bad = null, good = b.Tiles;
            if (sim.State.PlayerCountry >= 0 && StretchSupply.Known(sim))
            {
                bad = StretchSupply.UnsuppliedTiles(sim, sim.State.PlayerCountry, b.Tiles);
                if (bad.Count > 0) { good = new List<int>(); foreach (int t in b.Tiles) if (!bad.Contains(t)) good.Add(t); }
                else bad = null;
            }
            Vector2 side;
            foreach (var raw in Stitch(good, b.Enemy, out side))
            {
                if (raw.Count < 2) continue;
                var line = Thin(Smooth(raw, 2), px * 3f);
                float[] widths = { 40f, 30f, 21f }; float[] alphas = { 0.10f, 0.15f, 0.24f };
                for (int i = 0; i < widths.Length; i++) Strip(line, widths[i] * px, new Color(Cream.r, Cream.g, Cream.b, alphas[i] * strength), -0.2f);
                Strip(line, 13f * px, new Color(0f, 0f, 0f, 0.55f * strength), -0.21f);
                Strip(line, 8f * px, new Color(Cream.r, Cream.g, Cream.b, strength), -0.22f);
            }
            if (bad == null) return;
            foreach (var raw in Stitch(bad, b.Enemy, out side))
            {
                if (raw.Count < 2) continue;
                var line = Thin(Smooth(raw, 2), px * 3f);
                float[] widths = { 40f, 30f }; float[] alphas = { 0.05f, 0.08f };
                for (int i = 0; i < widths.Length; i++) Strip(line, widths[i] * px, new Color(NoSupply.r, NoSupply.g, NoSupply.b, alphas[i] * strength), -0.2f);
            }
            AddNoSupply(bad, b.Enemy, px, strength, 9f);
        }

        /// <summary>Dashed band (dark casing + orange) along the border of these tiles: "no supply here".</summary>
        void AddNoSupply(IList<int> tiles, int enemy, float px, float strength, float widthPx)
        {
            if (tiles.Count == 0) return;
            Vector2 side;
            foreach (var raw in Stitch(tiles, enemy, out side))
            {
                if (raw.Count < 2) continue;
                var line = Thin(Smooth(raw, 2), px * 3f);
                // notebook style (UI_STYLE section 10): the dashes are slanted like hatch strokes, same colour and casing as before
                foreach (var piece in Dash(line, 13f * px, 8f * px))
                {
                    Slanted(piece, (widthPx + 5f) * px, 2.5f * px, new Color(0f, 0f, 0f, 0.7f * strength), -0.215f);
                    Slanted(piece, widthPx * px, 0f, new Color(NoSupply.r, NoSupply.g, NoSupply.b, strength), -0.225f);
                }
            }
        }
        // ------------------------------------------------------------------ selection
        HashSet<int> SelectedDirections()
        {
            var set = new HashSet<int>();
            if (root == null || root.Hud == null || root.Units == null) return set;
            int g = root.Hud.CurrentArmyGroup();
            if (g == 0) return set;
            foreach (var u in sim.State.Units) if (u.Owner == sim.State.PlayerCountry && u.Group == g && u.Direction != 0) set.Add(u.Direction);
            foreach (var f in sim.State.Fronts)   // a stretch just given to the army has no division on it yet
                if (f.Owner == sim.State.PlayerCountry) foreach (var d in f.Directions) if ((d.Group != 0 ? d.Group : f.Group) == g) set.Add(d.Id);
            return set;
        }

        void Update()
        {
            if (sim == null || view == null || mesh == null) return;
            var cam = Camera.main; float ortho = cam != null ? cam.orthographicSize : 30f;
            UpdateGlow(ortho);
            if (!drawingIn && Time.unscaledTime < next && Mathf.Abs(ortho - lastOrtho) < lastOrtho * 0.03f) return;   // a line that is drawing itself rebuilds every frame
            next = Time.unscaledTime + 0.25f; lastOrtho = ortho;
            Rebuild(ortho * 2f / Mathf.Max(1, Screen.height));
        }

        /// <summary>Unit normal of the line at a distance along it, pointing away from the enemy side.</summary>
        static Vector2 OwnSide(List<Vector2> p, float dist, Vector2 enemySide)
        {
            float acc = 0f; Vector2 t = new Vector2(1f, 0f);
            for (int i = 0; i + 1 < p.Count; i++)
            {
                float sl = (p[i + 1] - p[i]).magnitude;
                if (sl > 0f) t = (p[i + 1] - p[i]) / sl;
                if (acc + sl >= dist) break;
                acc += sl;
            }
            Vector2 n = new Vector2(-t.y, t.x), mid = PointAlong(p, dist);
            return n.x * (enemySide.x - mid.x) + n.y * (enemySide.y - mid.y) > 0f ? new Vector2(-n.x, -n.y) : n;
        }

        static Vector2 PointAlong(List<Vector2> p, float dist)
        {
            float acc = 0f;
            for (int i = 0; i + 1 < p.Count; i++)
            {
                float sl = (p[i + 1] - p[i]).magnitude;
                if (acc + sl >= dist) return Vector2.Lerp(p[i], p[i + 1], sl > 0f ? (dist - acc) / sl : 0f);
                acc += sl;
            }
            return p[p.Count - 1];
        }

        void Rebuild(float px)   // px = world units per screen pixel
        {
            V.Clear(); C.Clear(); T.Clear(); Tags.Clear();
            var s = sim.State;
            drawingIn = false;
            if (s.PlayerCountry >= 0)
            {
                bool all = root != null && root.Hud != null && root.Hud.FrontsPanelOpen;
                bool supplyKnown = StretchSupply.Known(sim);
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
                        var lines = Stitch(d.Tiles, f.Enemy, out enemySide);
                        float drawn = DrawnFraction(d.Id);
                        float w = (full ? (d.Main ? MainPx : FullPx) : FaintPx) * px;
                        Color32 col = full ? (Color32)c : (Color32)new Color(c.r, c.g, c.b, 0.55f);
                        Vector2 arrowFrom = Vector2.zero, arrowDir = Vector2.zero; float best = 0f;
                        var tag = new LineTag { Direction = d.Id, Front = f.Id, Full = full, Attack = attack, Peace = !war }; float tagLen = 0f;
                        foreach (var raw in lines)
                        {
                            if (raw.Count < 2) continue;
                            var whole = Thin(Smooth(raw, 2), px * 3f);
                            var line = Head(whole, drawn);
                            if (line.Count < 2) continue;
                            if (full)
                            {
                                foreach (var piece in dashed ? Dash(line, DashPx * px, GapPx * px) : new List<List<Vector2>> { line })
                                    Strip(piece, w + CasingPx * 2f * px, Casing, -0.15f);
                            }
                            foreach (var piece in dashed ? Dash(line, (full ? DashPx : DashPx * 0.7f) * px, (full ? GapPx : GapPx * 1.2f) * px) : new List<List<Vector2>> { line })
                                Strip(piece, w, col, full ? -0.16f : -0.15f);

                            // arrow anchor: the middle of the longest piece, pointing to the enemy side
                            float len = 0f; for (int i = 0; i + 1 < line.Count; i++) len += (line[i + 1] - line[i]).magnitude;
                            tag.Lines.Add(line);
                            if (len > tagLen) { tagLen = len; tag.Mid = PointAlong(line, len * 0.5f); tag.OwnDir = OwnSide(line, len * 0.5f, enemySide); }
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
                        if (supplyKnown && drawn >= 1f)   // the tiles of this direction without supply: a dashed band over the line (thin on faint lines); after the line has drawn itself
                        {
                            var bad = StretchSupply.UnsuppliedTiles(sim, f.Owner, d.Tiles);
                            if (bad.Count > 0) AddNoSupply(bad, f.Enemy, px, full ? 1f : 0.7f, full ? 8f : 5f);
                        }
                        if (best > 0f) Arrow(arrowFrom, arrowDir, px, c);   // exactly one arrow per direction
                        if (tag.Lines.Count > 0) Tags.Add(tag);
                    }
                }
            }
            primed = true;
            mesh.Clear();
            if (V.Count == 0) return;
            mesh.SetVertices(V); mesh.SetColors(C); mesh.SetTriangles(T, 0);
            mesh.RecalculateBounds();
        }
    }
}
