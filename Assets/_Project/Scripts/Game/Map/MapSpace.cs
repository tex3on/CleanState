using System.Collections.Generic;
using GS.Core;
using Newtonsoft.Json;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// Polygon geometry of the tile map (only used for drawing / picking, never by the simulation).
    /// Loaded from scenarios/&lt;id&gt;/view.json, or synthesised as hexagons for generated placeholder maps.
    /// Coordinates are in "standard units" (1 = distance between two neighbouring old hexes), y pointing DOWN like the map data.
    /// </summary>
    public sealed class MapViewData
    {
        public int version;
        public float[] vertices;          // x,y pairs of all tile polygons (a tile's vertices are contiguous)
        public int[][] tiles;             // per tile: [vertexStart, vertexCount, triangleStart, triangleCount]
        public int[] triangles;           // global vertex indices, 3 per triangle
        public int[][] chainMeta;         // per boundary polyline: [tileLeft, tileRight (-1 = open sea), pointStart, pointCount]
        public float[] chainPts;          // x,y pairs

        public static MapViewData FromHex(TileGraph g)
        {
            var v = new MapViewData { version = 3, tiles = new int[g.Count][] };
            var verts = new List<float>(); var tris = new List<int>(); var chains = new List<int[]>(); var pts = new List<float>();
            const float r = 0.57735027f;
            for (int i = 0; i < g.Count; i++)
            {
                float cx = g.Cx[i] / 1000f, cy = g.Cy[i] / 1000f;
                int vs = verts.Count / 2, ts = tris.Count / 3;
                for (int k = 0; k < 6; k++) { float a = Mathf.Deg2Rad * (60f * k - 30f); verts.Add(cx + r * Mathf.Cos(a)); verts.Add(cy + r * Mathf.Sin(a)); }
                for (int k = 1; k < 5; k++) { tris.Add(vs); tris.Add(vs + k); tris.Add(vs + k + 1); }
                v.tiles[i] = new[] { vs, 6, ts, 4 };
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(i, d);
                    if (nb < i) continue;                                  // each shared edge once (also skips -1)
                    float nx = g.Cx[nb] / 1000f, ny = g.Cy[nb] / 1000f;
                    float mx = (cx + nx) * 0.5f, my = (cy + ny) * 0.5f, dx = nx - cx, dy = ny - cy, l = Mathf.Sqrt(dx * dx + dy * dy);
                    if (l < 1e-4f) continue;
                    float px = -dy / l * r * 0.5f, py = dx / l * r * 0.5f;
                    chains.Add(new[] { i, nb, pts.Count / 2, 2 });
                    pts.Add(mx + px); pts.Add(my + py); pts.Add(mx - px); pts.Add(my - py);
                }
            }
            v.vertices = verts.ToArray(); v.triangles = tris.ToArray(); v.chainMeta = chains.ToArray(); v.chainPts = pts.ToArray();
            return v;
        }

        public static MapViewData Load(string path)
        {
            return System.IO.File.Exists(path) ? JsonConvert.DeserializeObject<MapViewData>(System.IO.File.ReadAllText(path)) : null;
        }
    }

    /// <summary>World-space helpers: tile centres, map bounds and exact point-in-tile picking.</summary>
    public static class MapSpace
    {
        /// <summary>1 standard unit in world units (keeps the old hex-sized camera / UI feel: hex spacing was sqrt(3)).</summary>
        public const float Scale = 1.7320508f;
        const float Bucket = 1.5f;

        static float[] tx, ty;               // world-space triangle corners (3 per triangle)
        static int[] triTile;
        static Dictionary<long, List<int>> buckets;

        public static Vector2 ToWorld(float ux, float uy) { return new Vector2(ux * Scale, -uy * Scale); }

        public static Vector2 Center(TileGraph g, int tile) { return ToWorld(g.Cx[tile] / 1000f, g.Cy[tile] / 1000f); }

        public static Rect Bounds(TileGraph g)
        {
            var a = ToWorld(g.MinX / 1000f, g.MinY / 1000f); var b = ToWorld(g.MaxX / 1000f, g.MaxY / 1000f);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x) - 3f, Mathf.Min(a.y, b.y) - 3f, Mathf.Max(a.x, b.x) + 3f, Mathf.Max(a.y, b.y) + 3f);
        }

        static long Key(int bx, int by) { return ((long)bx << 32) ^ (uint)by; }

        public static void BuildPicker(MapViewData v)
        {
            int n = v.triangles.Length / 3;
            tx = new float[n * 3]; ty = new float[n * 3]; triTile = new int[n];
            for (int t = 0; t < v.tiles.Length; t++)
                for (int k = 0; k < v.tiles[t][3]; k++) triTile[v.tiles[t][2] + k] = t;
            buckets = new Dictionary<long, List<int>>();
            for (int i = 0; i < n; i++)
            {
                float minx = float.MaxValue, maxx = float.MinValue, miny = float.MaxValue, maxy = float.MinValue;
                for (int c = 0; c < 3; c++)
                {
                    int vi = v.triangles[i * 3 + c];
                    var w = ToWorld(v.vertices[vi * 2], v.vertices[vi * 2 + 1]);
                    tx[i * 3 + c] = w.x; ty[i * 3 + c] = w.y;
                    if (w.x < minx) minx = w.x; if (w.x > maxx) maxx = w.x; if (w.y < miny) miny = w.y; if (w.y > maxy) maxy = w.y;
                }
                int x0 = Mathf.FloorToInt(minx / Bucket), x1 = Mathf.FloorToInt(maxx / Bucket), y0 = Mathf.FloorToInt(miny / Bucket), y1 = Mathf.FloorToInt(maxy / Bucket);
                for (int bx = x0; bx <= x1; bx++)
                    for (int by = y0; by <= y1; by++)
                    {
                        List<int> l; long k = Key(bx, by);
                        if (!buckets.TryGetValue(k, out l)) { l = new List<int>(); buckets[k] = l; }
                        l.Add(i);
                    }
            }
        }

        /// <summary>World point -> tile index (exact, inside the polygon), or -1 over open sea.</summary>
        public static int TileAt(TileGraph g, Vector2 p)
        {
            if (buckets == null) return -1;
            List<int> l;
            if (!buckets.TryGetValue(Key(Mathf.FloorToInt(p.x / Bucket), Mathf.FloorToInt(p.y / Bucket)), out l)) return -1;
            foreach (int i in l)
            {
                float ax = tx[i * 3], ay = ty[i * 3], bx = tx[i * 3 + 1], by = ty[i * 3 + 1], cx = tx[i * 3 + 2], cy = ty[i * 3 + 2];
                float d1 = (p.x - bx) * (ay - by) - (ax - bx) * (p.y - by);
                float d2 = (p.x - cx) * (by - cy) - (bx - cx) * (p.y - cy);
                float d3 = (p.x - ax) * (cy - ay) - (cx - ax) * (p.y - ay);
                bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
                if (!(neg && pos)) return triTile[i];
            }
            return -1;
        }
    }
}
