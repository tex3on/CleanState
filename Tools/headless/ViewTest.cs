// Picking / polygon sanity for the tile map (needs UnityStub: Game layer types are compiled against stubs).
using System; using System.IO; using GS.Core; using GS.Game;
class ViewTest
{
    static int fails;
    static void Check(bool ok, string msg) { if (!ok) fails++; Console.WriteLine((ok ? "  ok   " : "  FAIL ") + msg); }
    static int Main()
    {
        string root = Environment.GetEnvironmentVariable("GS_DATA");
        var db = DataLoader.LoadDatabase(root, new System.Collections.Generic.List<string>());
        MapData map; var sc = DataLoader.LoadScenario(root, "zemlya", out map);
        var state = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, state, sc);
        var g = sim.Graph;
        var view = MapViewData.Load(Path.Combine(root, "scenarios/zemlya/view.json"));
        Check(view != null && view.tiles.Length == g.Count, "view.json has a polygon entry for every tile (" + g.Count + ")");
        MapSpace.BuildPicker(view);
        int hit = 0, near = 0;
        for (int t = 0; t < g.Count; t++)
        {
            int p = MapSpace.TileAt(g, MapSpace.Center(g, t));
            if (p == t) hit++; else if (p >= 0 && g.IsAdjacent(p, t)) near++;
        }
        Check(hit >= g.Count * 0.97, "centroid picks its own tile: " + hit + "/" + g.Count + " (rest in a neighbour: " + near + ")");
        // random points on a polygon edge midpoint-ish: every chain's middle point must belong to one of its two tiles
        int bad = 0, n = 0;
        foreach (var c in view.chainMeta)
        {
            if (c[3] < 2) continue; n++;
            int i = c[2] + c[3] / 2; float ux = view.chainPts[i * 2], uy = view.chainPts[i * 2 + 1];
            // step slightly towards the left tile: take the chain point and test both sides by nudging along the normal
            var w = MapSpace.ToWorld(ux, uy);
            bool ok = false;
            foreach (var d in new[] { new UnityEngine.Vector2(0.03f, 0), new UnityEngine.Vector2(-0.03f, 0), new UnityEngine.Vector2(0, 0.03f), new UnityEngine.Vector2(0, -0.03f) })
            { int p = MapSpace.TileAt(g, w + d); if (p == c[0] || p == c[1]) { ok = true; break; } }
            if (!ok) bad++;
        }
        Check(bad <= n / 100, "points on borders resolve to one of the two bordering tiles (" + bad + " bad of " + n + ")");
        Check(MapSpace.TileAt(g, new UnityEngine.Vector2(-500, 500)) == -1, "far outside = no tile");
        // hex placeholder path
        var hexView = MapViewData.FromHex(new TileGraph(MapGraph.FromHex(10, 8)));
        Check(hexView.tiles.Length == 80 && hexView.triangles.Length == 80 * 12, "synthesised hexagons for placeholder maps");
        Console.WriteLine(fails == 0 ? "VIEW OK" : "VIEW FAILED"); return fails;
    }
}
