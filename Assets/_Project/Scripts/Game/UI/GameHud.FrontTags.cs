using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Front lines made readable: a small tag in the middle of every front line (stance word, number of divisions, the army when it is selected),
    // a tooltip on the line that explains the stance, and the legend in the Fronts panel. The word is the placeholder for a stance icon.
    // Never colour alone: HOLD / ATTACK / PEACE are words, and the line itself says it too (solid, solid with an arrow, dashed).
    public sealed partial class GameHud
    {
        GUIStyle tagStyle;
        readonly List<Rect> tagRects = new List<Rect>();

        /// <summary>Distance in canvas units from a point to a segment.</summary>
        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a; float l2 = ab.sqrMagnitude;
            float t = l2 > 0f ? Mathf.Clamp01(((p.x - a.x) * ab.x + (p.y - a.y) * ab.y) / l2) : 0f;
            return (p - (a + ab * t)).magnitude;
        }

        /// <summary>Screen rectangles (canvas units) of every division token and every army counter: a front tag must not cover them.</summary>
        List<Rect> FrontTagObstacles(float W, float H)
        {
            var list = new List<Rect>(); var sim = Root.Sim;
            if (Root.Cam.Cam.orthographicSize < 45f)   // tokens are hidden further out (GameRoot)
                foreach (var u in sim.State.Units)
                {
                    Vector2 c = Root.Units.TokenWorld(u.Id);
                    Vector2 a = WorldToHud(new Vector3(c.x - 0.45f, c.y + 0.52f, 0f)), b = WorldToHud(new Vector3(c.x + 0.72f, c.y - 0.42f, 0f));
                    var r = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - 3f, Mathf.Min(a.y, b.y) - 3f, Mathf.Max(a.x, b.x) + 3f, Mathf.Max(a.y, b.y) + 3f);
                    if (r.xMax < 0f || r.x > W || r.yMax < 0f || r.y > H) continue;
                    list.Add(r);
                }
            if (Root.Player != null)   // the army counters (DrawArmyMap draws them after the tags: the same place, the same stacking)
            {
                var slots = new Dictionary<int, int>();
                foreach (var g in PlayerArmies())
                {
                    var units = ArmyUnits(g.Id); if (units.Count == 0) continue;
                    float topY = float.MinValue; Vector2 centre = ArmyCentre(units);
                    foreach (var u in units) { var c = MapSpace.Center(sim.Graph, u.Tile); if (c.y > topY) topY = c.y; }
                    var top = WorldToHud(new Vector3(centre.x, topY + 0.55f, 0f));
                    int key = units[0].Tile, slot; slots.TryGetValue(key, out slot); slots[key] = slot + 1;
                    list.Add(g.Id == CurrentArmyGroup() ? new Rect(top.x - 100, top.y - 62, 200, 54) : new Rect(top.x - 20, top.y - 22 - slot * 22f, 40, 20));
                }
            }
            return list;
        }

        static readonly float[] TagFractions = { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f, 0.1f, 0.9f };

        /// <summary>
        /// Where a front tag stands: on our side of the line, first at its middle, then further along it (35 / 65 %, 20 / 80 %, 10 / 90 %),
        /// 24 or 46 units off the line; the first spot that covers no division counter, army counter or earlier tag wins
        /// (else the one that covers the least). `fallback` = the old spot (the middle of the longest piece).
        /// </summary>
        Rect PlaceFrontTag(FrontLayer.LineTag tg, float w, List<Rect> obstacles, float W, float H, Vector2 fallback)
        {
            List<Vector2> line = null; float best = 0f;
            foreach (var l in tg.Lines) { float len = 0f; for (int i = 0; i + 1 < l.Count; i++) len += (l[i + 1] - l[i]).magnitude; if (len > best) { best = len; line = l; } }
            Rect bestR = new Rect(fallback.x - w / 2f, fallback.y - 11f, w, 22f); float bestScore = float.MaxValue;
            if (line == null || line.Count < 2) return bestR;
            foreach (float f in TagFractions)
                foreach (float off in new[] { 24f, 46f })
                {
                    float want = best * f, acc = 0f; Vector2 pt = line[0], tan = line[1] - line[0];
                    for (int i = 0; i + 1 < line.Count; i++)
                    {
                        float sl = (line[i + 1] - line[i]).magnitude;
                        if (acc + sl >= want) { pt = Vector2.Lerp(line[i], line[i + 1], sl > 0f ? (want - acc) / sl : 0f); tan = line[i + 1] - line[i]; break; }
                        acc += sl;
                    }
                    Vector2 n = new Vector2(-tan.y, tan.x); if (n.x * tg.OwnDir.x + n.y * tg.OwnDir.y < 0f) n = new Vector2(-n.x, -n.y);
                    Vector2 a = WorldToHud(new Vector3(pt.x, pt.y, 0f)), b = WorldToHud(new Vector3(pt.x + n.x * 0.5f, pt.y + n.y * 0.5f, 0f)) - a;
                    if (b.sqrMagnitude > 0.0001f) a += b.normalized * off;
                    var r = new Rect(a.x - w / 2f, a.y - 11f, w, 22f);
                    if (a.x < 20 || a.x > W - 20 || a.y < TopH + 14 || a.y > H - 14) continue;
                    float score = 0f;
                    foreach (var o in obstacles) score += Overlap(r, o);
                    foreach (var o in tagRects) score += 2f * Overlap(r, o);
                    score += f == 0.5f ? 0f : 0.01f;   // ties: the middle
                    if (score < bestScore) { bestScore = score; bestR = r; }
                    if (score <= 0f) return r;
                }
            return bestR;
        }

        static float Overlap(Rect a, Rect b)
        {
            float ox = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.x, b.x), oy = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.y, b.y);
            return ox > 0f && oy > 0f ? ox * oy : 0f;
        }

        void DrawFrontTags(float W, float H)
        {
            if (Event.current.type != EventType.Repaint || picking || Root.FrontView == null || Root.Player == null) return;
            if (Root.Cam.Cam.orthographicSize >= 45f) return;   // zoomed far out the lines are an outline only
            var tags = Root.FrontView.Tags;
            if (tags.Count == 0) return;
            var sim = Root.Sim; var s = sim.State; int me = Root.Player.Index;
            if (tagStyle == null) { tagStyle = new GUIStyle(small) { fontSize = 13, wordWrap = false, alignment = TextAnchor.MiddleCenter, richText = true }; tagStyle.font = mono.font; }

            var divs = new Dictionary<int, int>();
            foreach (var u in s.Units) if (u.Owner == me && u.Direction != 0) { int n; divs.TryGetValue(u.Direction, out n); divs[u.Direction] = n + 1; }
            int selArmy = CurrentArmyGroup();
            Vector2 m = MouseV(); bool mouseFree = !OverUi(m);

            // the line under the mouse (8 canvas units tolerance), or the tag under the mouse
            int hovered = -1; float bestD = 8f;
            var screenMid = new Vector2[tags.Count];
            for (int i = 0; i < tags.Count; i++)
            {
                var tg = tags[i];
                Vector2 mid = WorldToHud(new Vector3(tg.Mid.x, tg.Mid.y, 0f));
                Vector2 own = WorldToHud(new Vector3(tg.Mid.x + tg.OwnDir.x * 0.5f, tg.Mid.y + tg.OwnDir.y * 0.5f, 0f)) - mid;
                if (own.sqrMagnitude > 0.0001f) mid += own.normalized * 24f;   // the tag stands on our side of the line, off the arrow
                screenMid[i] = mid;
                if (!mouseFree) continue;
                foreach (var line in tg.Lines)
                {
                    Vector2 prev = WorldToHud(new Vector3(line[0].x, line[0].y, 0f));
                    for (int k = 1; k < line.Count; k++)
                    {
                        Vector2 cur = WorldToHud(new Vector3(line[k].x, line[k].y, 0f));
                        float d = DistToSegment(m, prev, cur);
                        if (d < bestD) { bestD = d; hovered = i; }
                        prev = cur;
                    }
                }
            }

            // order: the selected army first, then other full lines, then the hovered faint one
            var order = new List<int>();
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < tags.Count; i++)
                {
                    bool isSel = selArmy != 0 && EffectiveGroup(tags[i]) == selArmy;
                    if (pass == 0 && isSel) order.Add(i);
                    else if (pass == 1 && !isSel && tags[i].Full) order.Add(i);
                    else if (pass == 2 && !isSel && !tags[i].Full && i == hovered) order.Add(i);
                }

            tagRects.Clear();
            int tipFor = -1;
            List<Rect> obstacles = null;
            foreach (int i in order)
            {
                var tg = tags[i]; Vector2 p = screenMid[i];
                if (p.x < 20 || p.x > W - 20 || p.y < TopH + 14 || p.y > H - 14) continue;
                FrontState f = FrontSystem.FrontById(sim, tg.Front);
                int n; divs.TryGetValue(tg.Direction, out n);
                string stance = tg.Peace ? Loc.T("ui_tag_peace") : (tg.Attack ? Loc.T("ui_tag_attack") : Loc.T("ui_tag_hold"));
                string tint = tg.Attack ? UiStyle.HexBad : (tg.Peace ? UiStyle.HexGood : null);
                var sb = new StringBuilder();
                sb.Append(tint != null ? "<color=" + tint + "><b>" + stance + "</b></color>" : "<b>" + stance + "</b>");
                sb.Append(" · ").Append(string.Format(Loc.T("ui_tag_div"), n));
                var tagDir = f != null ? f.Directions.Find(d => d.Id == tg.Direction) : null;
                if (tagDir != null && StretchSupply.Known(sim))   // "3 of 21 supplied" (words, not only colour); none at all: NO SUPPLY
                {
                    int sup = StretchSupply.SuppliedCount(sim, me, tagDir.Tiles), tot = tagDir.Tiles.Count;
                    sb.Append(" · ");
                    if (sup == 0) sb.Append("<color=" + UiStyle.HexBad + "><b>" + Loc.T("ui_tag_nosupply") + "</b></color>");
                    else if (sup < tot) sb.Append("<color=" + UiStyle.HexWarn + ">" + string.Format(Loc.T("ui_tag_supply"), sup, tot) + "</color>");
                    else sb.Append(string.Format(Loc.T("ui_tag_supply"), sup, tot));
                }
                bool selected = selArmy != 0 && EffectiveGroup(tg) == selArmy;
                var g = selected ? DeleteGroupCommand.FindGroup(Root.Player, selArmy) : null;
                if (g != null) sb.Append(" · ").Append(g.Name);
                var content = new GUIContent(sb.ToString());
                float w = Mathf.Min(440f, tagStyle.CalcSize(content).x + 16f + 24f);   // +24: the stance icon on the dark tag plate
                if (obstacles == null) obstacles = FrontTagObstacles(W, H);
                var r = PlaceFrontTag(tg, w, obstacles, W, H, p);   // never on a division counter: along the line, on our side
                bool clash = false; foreach (var o in tagRects) if (o.x < r.xMax + 4 && r.x - 4 < o.xMax && o.y < r.yMax + 2 && r.y - 2 < o.yMax) { clash = true; break; }
                if (clash && i != hovered) continue;
                tagRects.Add(r);
                bool over = mouseFree && r.Contains(m);
                UiStyle.DrawChip(r, over || i == hovered);   // the dark rounded plate: an icon on the map never sits on a bare country colour
                Icons.Draw(new Rect(r.x + 5, r.y + 2, 18, 18), tg.Peace ? "peace" : (tg.Attack ? "attack" : "hold"));
                GUI.Label(new Rect(r.x + 24, r.y, r.width - 24, r.height), content, tagStyle);
                if (over) tipFor = i;
            }
            if (hovered >= 0) tipFor = hovered;
            if (tipFor < 0) return;
            {
                var tg = tags[tipFor]; var f = FrontSystem.FrontById(sim, tg.Front);
                if (f == null) return;
                int n; divs.TryGetValue(tg.Direction, out n);
                var dir = f.Directions.Find(d => d.Id == tg.Direction);
                var sb = new StringBuilder();
                sb.Append(Loc.T(tg.Peace ? "ui_tip_line_peace" : (tg.Attack ? "ui_tip_line_attack" : "ui_tip_line_hold")));
                sb.Append("\n\n").Append(string.Format(Loc.T("ui_tip_line_info"), Loc.T(s.Countries[f.Enemy].Tag), dir != null ? dir.Tiles.Count : 0, n));
                if (dir != null && StretchSupply.Known(sim))
                {
                    int sup = StretchSupply.SuppliedCount(sim, me, dir.Tiles);
                    sb.Append("\n").Append(sup < dir.Tiles.Count ? "<color=" + UiStyle.HexWarn + ">" : "").Append(string.Format(Loc.T("ui_tip_line_supply"), sup, dir.Tiles.Count)).Append(sup < dir.Tiles.Count ? "</color>" : "");
                }
                int grp = EffectiveGroup(tg); var army = grp != 0 ? DeleteGroupCommand.FindGroup(Root.Player, grp) : null;
                sb.Append("\n").Append(army != null ? string.Format(Loc.T("ui_tip_line_army"), army.Name) : Loc.T("ui_tip_line_noarmy"));
                tips.Add(new TipEntry { R = new Rect(m.x - 1, m.y - 1, 2, 2), Text = sb.ToString(), Bounds = new Rect(0, 0, 100000, 100000) });
            }
        }

        /// <summary>The army a front line belongs to: the direction's own army, else the army the whole front was given to; 0 = nobody in particular.</summary>
        int EffectiveGroup(FrontLayer.LineTag tg)
        {
            var f = FrontSystem.FrontById(Root.Sim, tg.Front);
            if (f == null) return 0;
            var d = f.Directions.Find(x => x.Id == tg.Direction);
            return d != null && d.Group != 0 ? d.Group : f.Group;
        }

        // ------------------------------------------------------------------ legend (Fronts panel)
        /// <summary>Three drawn samples (solid, solid with an arrow, dashed) with their meaning, and one line about the tags. Called inside the panel's GUILayout area.</summary>
        void DrawFrontLegend()
        {
            GUILayout.Label("<b>" + Loc.T("ui_legend_fronts") + "</b>", label);
            string[] keys = { "ui_legend_line_hold", "ui_legend_line_attack", "ui_legend_line_peace" };
            for (int i = 0; i < 3; i++)
            {
                var r = GUILayoutUtility.GetRect(10f, 24f, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    float cy = r.y + r.height / 2f;
                    var col = i == 1 ? FrontLayer.Attack : FrontLayer.Hold;
                    if (i == 2) for (float x = 0; x < 62f; x += 16f) Fill(new Rect(r.x + 4 + x, cy - 2, 10, 4), col);        // dashed: peace
                    else Fill(new Rect(r.x + 4, cy - 2, i == 1 ? 50f : 62f, 4), col);                                       // solid
                    if (i == 1) for (int k = 0; k < 6; k++) Fill(new Rect(r.x + 54 + k * 2, cy - 6 + k, 2, 12 - k * 2), col);   // arrow head (stepped triangle)
                }
                GUI.Label(new Rect(r.x + 78, r.y, r.width - 78, r.height), Loc.T(keys[i]), small);
            }
            GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_legend_tag") + "</color>", wrap);
        }
    }
}
