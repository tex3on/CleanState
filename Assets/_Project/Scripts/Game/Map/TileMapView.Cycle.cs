using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// What the map shows of the cycles (week 2 batch, items 4, 7, 8), pure view:
    ///  - the Great Coming: a sheet of blank squared paper (the paper material without the sea) sweeps over the whole map, everything included,
    ///    along a slanted front (SetCover); the next cycle turns that page away with an ink page edge on its front (the page turn);
    ///  - ghost borders: where the country borders ran at the end of the last cycle (GameState.GhostOwners), very faint grey pencil, Political mode,
    ///    the setting "Last cycle's borders" (AnimClock.GhostBorders) hides them;
    ///  - scars (GameState.Scars): faint pencil hatching, information only (UI_STYLE section 10): battlefield "\", old frontier horizontal, Political mode.
    /// </summary>
    public sealed partial class TileMapView
    {
        static readonly Color32 GhostLine = new Color32(96, 96, 96, 140);      // pencil, dashed (a region border is solid and lighter): 55 %, over the region borders
        static readonly Color32 ScarPencil = new Color32(80, 80, 80, 185);      // the scar hatch: grey pencil, 73 % (the hatch lines are thin and sparse, so it still reads as faint)
        const float GhostPixels = 1.8f, CoverEdgePixels = 2f;

        Mesh ghostMesh, scarBattleMesh, scarFrontMesh, coverMesh, coverEdgeMesh;
        Material scarBattleMat, scarFrontMat, coverMat;

        void BuildCycleLayers()
        {
            ghostMesh = MakeLayer("GhostBorders", 3);         // over the region borders (2): a ghost line always lies on a region border
            scarBattleMesh = MakeLayer("ScarBattle", 1);
            scarFrontMesh = MakeLayer("ScarFrontier", 1);
            coverMesh = MakeLayer("CycleCover", 60);          // above every map layer (fronts 8-9, units 9-10), under the globe (1000)
            coverEdgeMesh = MakeLayer("CycleCoverEdge", 61);
            if (scarBattleMat == null)
            {
                scarBattleMat = MakeMat("NotebookHatch", mat); scarBattleMat.SetFloat("_Cross", 0f); scarBattleMat.SetVector("_Dir", new Vector4(1f, -1f, 0f, 0f));
                scarFrontMat = MakeMat("NotebookHatch", mat); scarFrontMat.SetFloat("_Cross", 0f); scarFrontMat.SetVector("_Dir", new Vector4(0f, 1.41421f, 0f, 0f));
            }
            transform.Find("ScarBattle").GetComponent<MeshRenderer>().sharedMaterial = scarBattleMat;
            transform.Find("ScarFrontier").GetComponent<MeshRenderer>().sharedMaterial = scarFrontMat;
            if (coverMat == null) coverMat = new Material(paperMat);
            coverMat.SetColor("_Paper", NotebookPalette.Paper); coverMat.SetColor("_GridColor", NotebookPalette.Grid); coverMat.SetFloat("_GridStep", gridStep);
            coverMat.SetColor("_Frame", new Color(0f, 0f, 0f, 0f));
            coverMat.SetFloat("_OceanAlpha", 0f);                 // blank paper and the grid: the world is gone, the page stays
            coverMat.renderQueue = 3500;
            transform.Find("CycleCover").GetComponent<MeshRenderer>().sharedMaterial = coverMat;
            SetCover(0f, 0f, false);
        }

        /// <summary>The hatch spacing follows the zoom like the occupation hatch, a little wider (the scars are faint marks, not a fill).</summary>
        void UpdateCycleLayers(float step, float wpp)
        {
            foreach (var hm in new[] { scarBattleMat, scarFrontMat })
            {
                if (hm == null) continue;
                hm.SetFloat("_Step", step * 1.5f); hm.SetFloat("_Wpp", wpp); hm.SetFloat("_Width", 1.1f * wpp);
            }
            if (coverMat != null) { coverMat.SetFloat("_Wpp", wpp); coverMat.SetFloat("_GridStep", gridStep); }
        }

        /// <summary>The faint lines of last cycle's borders (Political mode, setting on); rebuilt with the borders (zoom).</summary>
        void RebuildGhost(float wpp)
        {
            if (ghostMesh == null) return;
            var q = NewQuads(); var s = sim.State;
            if (Mode == MapMode.Political && AnimClock.GhostBorders && s.GhostOwners != null && s.GhostOwners.Count == s.Regions.Count)
            {
                float w = GhostPixels * wpp, wob = WobblePixels * wpp;
                for (int c = 0; c < view.chainMeta.Length; c++)
                {
                    int a = view.chainMeta[c][0], b = view.chainMeta[c][1];
                    if (a < 0 || b < 0) continue;
                    int ra = s.Tiles[a].Region, rb = s.Tiles[b].Region;
                    if (ra < 0 || rb < 0 || ra == rb) continue;
                    int ga = s.GhostOwners[ra], gb = s.GhostOwners[rb];
                    if (ga < 0 || gb < 0 || ga == gb) continue;
                    if (s.Tiles[a].Controller != s.Tiles[b].Controller) continue;   // a country border runs there now: the ink says it already
                    AddChainDashed(q, c, w, GhostLine, 7f * wpp, 5f * wpp);   // dashed: a ghost, never mistaken for a region border
                }
            }
            Fill(ghostMesh, q);
        }

        /// <summary>Rebuilds the ghost borders now (map mode switch, the setting toggled).</summary>
        public void RefreshGhost() { RebuildGhost(countryWpp > 0f ? countryWpp : WorldPerPixel()); }

        /// <summary>Scar hatching over the scarred tiles (Political mode only).</summary>
        void RebuildScars()
        {
            if (scarBattleMesh == null) return;
            var s = sim.State;
            var vb = new List<Vector3>(); var cb = new List<Color32>(); var tb = new List<int>();
            var vf = new List<Vector3>(); var cf = new List<Color32>(); var tf = new List<int>();
            if (Mode == MapMode.Political)
                foreach (var sc in s.Scars)
                {
                    if (sc.Tile < 0 || sc.Tile >= s.Tiles.Length) continue;
                    if (sc.Type == Scars.Battlefield) AddTilePolygon(sc.Tile, ScarPencil, vb, cb, tb);
                    else AddTilePolygon(sc.Tile, ScarPencil, vf, cf, tf);
                }
            scarBattleMesh.Clear(); scarBattleMesh.SetVertices(vb); scarBattleMesh.SetColors(cb); scarBattleMesh.SetTriangles(tb, 0); scarBattleMesh.RecalculateBounds();
            scarFrontMesh.Clear(); scarFrontMesh.SetVertices(vf); scarFrontMesh.SetColors(cf); scarFrontMesh.SetTriangles(tf, 0); scarFrontMesh.RecalculateBounds();
        }

        /// <summary>Scars on a tile (for the one-line tooltip), empty when none.</summary>
        public List<ScarState> ScarsAt(int tile)
        {
            var list = new List<ScarState>();
            foreach (var sc in sim.State.Scars) if (sc.Tile == tile) list.Add(sc);
            return list;
        }

        /// <summary>
        /// The blank sheet over the map: it covers the part of the page between `from` and `to` (0 = left edge of the page, 1 = right edge),
        /// with a front slanted like the mode-switch erase. edge = an ink page edge on the `from` side (the page turn).
        /// from = to = 0: nothing covered.
        /// </summary>
        public void SetCover(float from, float to, bool edge)
        {
            if (coverMesh == null) return;
            coverMesh.Clear(); coverEdgeMesh.Clear();
            if (to <= from + 0.0001f) return;
            var r = oceanRect; float pad = 700f;   // the sheet reaches far past the page: nothing of the world shows at any zoom
            float slant = r.height * 0.35f;
            // a point of the front at height y: x = left + share * (width + slant) - slant * (y - bottom) / height
            float span = r.width + slant;
            float X(float share, float y) { return r.xMin + share * span - slant * (y - r.yMin) / r.height; }
            float yb = r.yMin - pad, yt = r.yMax + pad;
            float x0b = from <= 0f ? r.xMin - pad : X(from, r.yMin), x0t = from <= 0f ? r.xMin - pad : X(from, r.yMax);
            float x1b = to >= 1f ? r.xMax + pad : X(to, r.yMin), x1t = to >= 1f ? r.xMax + pad : X(to, r.yMax);
            // extend the slanted front beyond the page vertically with the same slope
            float k = slant / r.height;
            Vector3 P(float xAtBottom, float y) { return new Vector3(xAtBottom - k * (y - r.yMin), y, -0.5f); }
            var v = new List<Vector3>
            {
                from <= 0f ? new Vector3(x0b, yb, -0.5f) : P(x0b, yb), from <= 0f ? new Vector3(x0t, yt, -0.5f) : P(x0b, yt),
                to >= 1f ? new Vector3(x1t, yt, -0.5f) : P(x1b, yt), to >= 1f ? new Vector3(x1b, yb, -0.5f) : P(x1b, yb)
            };
            coverMesh.SetVertices(v); coverMesh.SetTriangles(new List<int> { 0, 1, 2, 0, 2, 3 }, 0); coverMesh.RecalculateBounds();
            if (edge && from > 0f)
            {
                float wpp = WorldPerPixel(), h = CoverEdgePixels * wpp * 0.5f;
                Vector3 a = P(x0b, yb), b = P(x0b, yt); float dx = b.x - a.x, dy = b.y - a.y, dl = Mathf.Sqrt(dx * dx + dy * dy); var n = new Vector3(-dy / dl * h, dx / dl * h, 0f);
                var ev = new List<Vector3> { a - n, b - n, b + n, a + n };
                var ink = (Color32)NotebookPalette.Ink; var ec = new List<Color32> { ink, ink, ink, ink };
                coverEdgeMesh.SetVertices(ev); coverEdgeMesh.SetColors(ec); coverEdgeMesh.SetTriangles(new List<int> { 0, 1, 2, 0, 2, 3 }, 0); coverEdgeMesh.RecalculateBounds();
            }
        }
    }
}
