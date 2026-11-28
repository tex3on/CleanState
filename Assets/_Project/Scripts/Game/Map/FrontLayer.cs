using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// Draws the player's directions on the map: a line along the own border hexes of each direction
    /// and an arrow from its middle towards the target region. Blue = hold, red = attack, gold + thicker = main operation.
    /// Pure view: reads state, never writes it. Redraws 4x per second (directions change at most daily).
    /// </summary>
    public sealed class FrontLayer : MonoBehaviour
    {
        Simulation sim;
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        int used;
        float next;
        static Material mat;

        public void Init(Simulation simulation) { sim = simulation; next = 0; Hide(); }

        void Hide() { for (int i = 0; i < lines.Count; i++) lines[i].gameObject.SetActive(false); used = 0; }

        LineRenderer Get()
        {
            if (used == lines.Count)
            {
                if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
                var go = new GameObject("FrontLine");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.material = mat; lr.sortingOrder = 8; lr.numCapVertices = 2; lr.numCornerVertices = 2; lr.useWorldSpace = true;
                lines.Add(lr);
            }
            var l = lines[used++];
            l.gameObject.SetActive(true);
            return l;
        }

        static Vector3 P(Simulation sim, int tile) { var c = MapSpace.Center(sim.Graph, tile); return new Vector3(c.x, c.y, -0.15f); }

        void Update()
        {
            if (sim == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.25f;
            Hide();
            var s = sim.State;
            if (s.PlayerCountry < 0) return;
            foreach (var f in s.Fronts)
            {
                if (f.Owner != s.PlayerCountry) continue;
                foreach (var d in f.Directions)
                {
                    if (d.Tiles.Count == 0) continue;
                    Color col = d.Main ? new Color(1f, 0.8f, 0.2f, 0.95f) : (d.Mode == 1 ? new Color(0.9f, 0.2f, 0.18f, 0.9f) : new Color(0.25f, 0.5f, 0.95f, 0.9f));
                    float w = d.Main ? 0.22f : 0.14f;

                    var seg = Get();
                    seg.startColor = seg.endColor = col; seg.widthMultiplier = w;
                    seg.positionCount = d.Tiles.Count;
                    for (int i = 0; i < d.Tiles.Count; i++) seg.SetPosition(i, P(sim, d.Tiles[i]));

                    if (d.TargetRegion >= 0 && d.TargetRegion < s.Regions.Count)
                    {
                        int ct = s.Regions[d.TargetRegion].CityTile;
                        if (ct < 0) continue;
                        Vector3 from = P(sim, d.Tiles[d.Tiles.Count / 2]), to = P(sim, ct);
                        Vector3 dir = (to - from); float len = dir.magnitude; if (len < 0.01f) continue;
                        dir /= len;
                        Vector3 tip = from + dir * Mathf.Min(len, 4f);
                        Vector3 side = new Vector3(-dir.y, dir.x, 0f) * 0.45f;
                        var arrow = Get();
                        arrow.startColor = arrow.endColor = col; arrow.widthMultiplier = w;
                        arrow.positionCount = 5;
                        arrow.SetPosition(0, from); arrow.SetPosition(1, tip);
                        arrow.SetPosition(2, tip - dir * 0.6f + side); arrow.SetPosition(3, tip); arrow.SetPosition(4, tip - dir * 0.6f - side);
                    }
                }
            }
        }
    }
}
