using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // HUD parts that sit on the map: tooltips for divisions (experience, trenches, supply with numbers), supply point labels and the legend of the supply overlay.
    public sealed partial class GameHud
    {
        Vector2 MouseScreen()
        {
            Vector2 v = MouseV();
            return new Vector2(v.x * scale, Screen.height - v.y * scale);   // back to screen pixels, origin bottom-left
        }

        Vector2 WorldToHud(Vector3 world)
        {
            Vector3 p = Root.Cam.Cam.WorldToScreenPoint(world);
            return new Vector2(p.x / scale, (Screen.height - p.y) / scale);
        }

        /// <summary>Tooltip with numbers for the divisions on the tile under the mouse (nothing relies on the pips and bars alone).</summary>
        void RegisterMapHover()
        {
            if (Event.current.type != EventType.Repaint || Root.Cam.Cam.orthographicSize >= 45f) return;
            Vector2 m = MouseV();
            if (OverUi(m)) return;
            var sim = Root.Sim; var s = sim.State;
            int tile = MapSpace.TileAt(sim.Graph, Root.Cam.Cam.ScreenToWorldPoint(MouseScreen()));
            if (tile < 0) return;
            var list = sim.Cache.UnitsAt(tile);
            if (list.Count == 0) { ScarTip(tile, m); return; }
            // divisions with identical numbers are listed once ("x2"); at most 4 different entries
            var texts = new System.Collections.Generic.List<string>(); var counts = new System.Collections.Generic.List<int>();
            foreach (var u in list)
            {
                string t = UnitTipText(u); int at = texts.IndexOf(t);
                if (at >= 0) counts[at]++; else { texts.Add(t); counts.Add(1); }
            }
            var sb = new StringBuilder();
            for (int i = 0; i < texts.Count; i++)
            {
                if (i == 4) { sb.Append("\n\n").Append(string.Format(Loc.T("ui_and_more"), texts.Count - 4)); break; }
                if (i > 0) sb.Append("\n\n");
                if (counts[i] > 1) sb.Append("<b>x").Append(counts[i]).Append("</b>  ");
                sb.Append(texts[i]);
            }
            tips.Add(new TipEntry { R = new Rect(m.x - 1, m.y - 1, 2, 2), Text = sb.ToString(), Bounds = new Rect(0, 0, 100000, 100000) });
        }

        /// <summary>One line per scar on the hovered tile (Political mode, where the scars are drawn).</summary>
        void ScarTip(int tile, Vector2 m)
        {
            if (Root.Map.Mode != MapMode.Political || Root.Sim.State.Scars.Count == 0) return;
            var scars = Root.Map.ScarsAt(tile); if (scars.Count == 0) return;
            var r = Root.Sim.Db.Rules; var sb = new StringBuilder();
            foreach (var sc in scars)
            {
                if (sb.Length > 0) sb.Append("\n");
                sb.Append(sc.Type == Scars.Battlefield ? string.Format(Loc.T("scar_battlefield"), sc.Cycle, (int)System.Math.Round(r.ScarBattleDefence * 100)) : string.Format(Loc.T("scar_frontier"), sc.Cycle));
            }
            tips.Add(new TipEntry { R = new Rect(m.x - 1, m.y - 1, 2, 2), Text = sb.ToString(), Bounds = new Rect(0, 0, 100000, 100000) });
        }

        string UnitTipText(UnitState u)
        {
            var sim = Root.Sim; var s = sim.State; var rules = sim.Db.Rules;
            var st = Divisions.StatsOf(sim, u);
            var tpl = Divisions.Find(s.Countries[u.Owner], u.TemplateId);
            int xl = UnitLayer.ExperienceLevel(sim, u), tl = UnitLayer.TrenchLevel(sim, u);
            var sb = new StringBuilder();
            sb.Append("<b>").Append(tpl != null ? TemplateName(tpl) : Loc.T(u.Def)).Append("</b> (").Append(Loc.T(s.Countries[u.Owner].Tag)).Append(")");
            sb.Append("\n").Append(Loc.T("ui_strength")).Append(": ").Append(Fx.Format(u.Strength, 0)).Append(" / ").Append(Fx.Format(st.MaxStrength, 0));
            sb.Append("   ").Append(Loc.T("ui_organization")).Append(": ").Append(Fx.Format(u.Organization, 0)).Append(" / ").Append(Fx.Format(st.MaxOrganization, 0));
            sb.Append("\n").Append(Loc.T("ui_experience")).Append(": ").Append(Fx.Format(u.Experience, 0)).Append(" / ").Append(rules.ExperienceMax).Append("  (").Append(Loc.T("ui_level")).Append(" ").Append(xl).Append("/").Append(UnitLayer.MaxPips).Append(")");
            sb.Append("\n").Append(Loc.T("ui_trench")).Append(": ").Append(u.Trench / 10).Append("%  (").Append(Loc.T("ui_level")).Append(" ").Append(tl).Append("/3)");
            sb.Append("\n").Append(Loc.T("ui_supply")).Append(": ").Append(u.Supplied ? Loc.T("ui_supplied") : "<color=" + UiStyle.HexBad + ">" + Loc.T("ui_out_of_supply") + "</color>");
            var cm = Commanders.LeaderOf(sim, u);
            if (cm != null) sb.Append("\n").Append(Loc.T("ui_general")).Append(": ").Append(cm.Name).Append(" (").Append(Loc.T("ui_level")).Append(" ").Append(cm.Level).Append(")");
            if (u.TrainingDays > 0) sb.Append("\n").Append(Loc.T("ui_training")).Append(": ").Append(u.TrainingDays).Append(" ").Append(Loc.T("ui_days"));
            if (u.Reinforce) sb.Append("\n").Append(Loc.T("ui_reinforce_priority")).Append(": ").Append(Loc.T("ui_on"));
            if (u.Retreating) sb.Append("\n<color=" + UiStyle.HexWarn + ">").Append(Loc.T("ui_retreating")).Append("</color>");
            return sb.ToString();
        }

        /// <summary>Supply overlay: range labels on the supply points and a legend (only while the Supply map mode is on).</summary>
        void DrawSupplyHud(float W, float H)
        {
            if (Root.Map.Mode != MapMode.Supply) return;
            if (Root.Cam.Cam.orthographicSize < 40f)
            {
                var st = new GUIStyle(small) { fontSize = 13, alignment = TextAnchor.MiddleCenter, wordWrap = false, fontStyle = FontStyle.Bold };
                st.normal.textColor = new Color(0.08f, 0.1f, 0.08f);
                foreach (var src in Root.Map.DrawnSources)
                {
                    Vector2 p = WorldToHud(new Vector3(MapSpace.Center(Root.Sim.Graph, src.Tile).x, MapSpace.Center(Root.Sim.Graph, src.Tile).y, 0f));
                    if (p.x < 0 || p.x > W || p.y < TopH || p.y > H) continue;
                    var r = new Rect(p.x + 8, p.y - 30, 32, 20);
                    Fill(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), new Color(0.1f, 0.12f, 0.1f, 0.9f));
                    Fill(r, src.Capital ? new Color(1f, 0.92f, 0.47f) : new Color(0.82f, 1f, 0.75f));
                    GUI.Label(r, src.Range.ToString(), st);
                    TipRoot(r, string.Format(Loc.T(src.Capital ? "ui_tip_capital_range" : "ui_tip_point_range"), src.Range));
                }
            }
            DrawSupplyLegend();
        }

        /// <summary>Legend under the side buttons (left of any open panel): a drawn sample for each symbol, so it can be matched by shape, not by colour.</summary>
        void DrawSupplyLegend()
        {
            const float rowH = 44f;
            var r = Area(new Rect(SideX, TopH + 8 + 5 * 46 + 8, SideW, 38 + 5 * rowH));
            tipBounds = r;
            GUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, 24), "<b>" + Loc.T("ui_supply_overlay") + " (V)</b>", label);
            var txt = new GUIStyle(small) { fontSize = 13, wordWrap = true };
            string[] keys = { "ui_legend_range", "ui_legend_hatch", "ui_legend_warning", "ui_legend_route", "ui_legend_captured" };
            for (int i = 0; i < 5; i++)
            {
                float y = r.y + 34 + i * rowH;
                var sample = new Rect(r.x + 10, y + 4, 34, 28);
                Fill(sample, NotebookPalette.SupplyOk);
                if (i == 0) { Fill(new Rect(sample.x + 2, sample.y + 12, 30, 5), new Color(0.08f, 0.12f, 0.08f)); Fill(new Rect(sample.x + 2, sample.y + 13, 30, 3), new Color(1f, 0.92f, 0.47f)); }
                else if (i == 1) { Fill(sample, NotebookPalette.SupplyBad); var st = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = false }; st.normal.textColor = new Color(0.58f, 0.1f, 0.08f); GUI.Label(sample, "///", st); }
                else if (i == 2) { Fill(new Rect(sample.x + 7, sample.y + 2, 20, 24), new Color(0.12f, 0.08f, 0.04f)); Fill(new Rect(sample.x + 9, sample.y + 4, 16, 20), new Color(1f, 0.75f, 0.16f)); var st = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = false }; st.normal.textColor = new Color(0.12f, 0.08f, 0.04f); GUI.Label(new Rect(sample.x + 7, sample.y + 2, 20, 24), "!", st); }
                else if (i == 3) for (int k = 0; k < 3; k++) Fill(new Rect(sample.x + 2 + k * 11, sample.y + 12, 7, 4), new Color(0.24f, 0.75f, 0.31f));
                else { var st = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontSize = 26, wordWrap = false }; st.normal.textColor = new Color(0.12f, 0.1f, 0.14f); GUI.Label(sample, "▲", st); }   // a triangle = a captured hub (an own hub is a square, a city a diamond)
                GUI.Label(new Rect(r.x + 52, y, r.width - 60, rowH), Loc.T(keys[i]), txt);
            }
        }
    }
}
