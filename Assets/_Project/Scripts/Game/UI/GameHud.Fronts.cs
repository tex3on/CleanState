using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // "Fronts" button at the top: a SUMMARY only. Orders for fronts are given in Army -> Armies.
    // Columns come from what Core knows: strength missing of the divisions on the front (current damage, not a casualty count),
    // divisions out of supply, the (fog-limited) enemy estimate. Air and fleet support do not exist yet: shown as n/a.
    public sealed partial class GameHud
    {
        const float ColFront = 200, ColHex = 50, ColDiv = 70, ColLoss = 100, ColSup = 110, ColEnemy = 76, ColAir = 52, ColFleet = 58;

        void DrawFrontsSummary()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            var c = BeginPanel(Loc.T("ui_fronts"), 800);
            GUILayout.BeginArea(c);
            GUILayout.Label(Loc.T("ui_fronts_summary_hint"), wrap);
            GUILayout.Space(4);
            if (LBtn(Loc.T("ui_open_army_orders"), buttonC, GUILayout.Height(30))) { OpenPanel("army", "armies"); slide = 0f; }
            Tip(Loc.T("ui_tip_open_army"));
            GUILayout.Space(8);
            DrawFrontLegend();
            GUILayout.Space(8);

            GUILayout.BeginHorizontal();
            Head(Loc.T("ui_front"), ColFront, null);
            Head("hex", ColHex, Loc.T("ui_tip_col_hex"));
            Head(Loc.T("ui_divisions_short"), ColDiv, Loc.T("ui_tip_col_div"));
            Head(Loc.T("ui_losses"), ColLoss, Loc.T("ui_tip_col_losses"));
            Head(Loc.T("ui_supply_short"), ColSup, Loc.T("ui_tip_col_supply"));
            Head(Loc.T("ui_enemies"), ColEnemy, Loc.T("ui_tip_col_enemy"));
            Head(Loc.T("ui_air"), ColAir, Loc.T("ui_air_support") + ": " + Loc.T("ui_not_implemented"));
            Head(Loc.T("ui_fleet"), ColFleet, Loc.T("ui_fleet_support") + ": " + Loc.T("ui_not_implemented"));
            GUILayout.EndHorizontal();

            scrollF = GUILayout.BeginScrollView(scrollF);
            bool any = false;
            foreach (var f in s.Fronts)
            {
                if (f.Owner != me.Index) continue;
                any = true;
                var dirIds = new HashSet<int>(); foreach (var d in f.Directions) dirIds.Add(d.Id);
                int divs = 0, unsupplied = 0; long max = 0, have = 0;
                foreach (var u in s.Units)
                {
                    if (u.Owner != me.Index || !dirIds.Contains(u.Direction)) continue;
                    divs++;
                    if (!u.Supplied) unsupplied++;
                    max += Divisions.StatsOf(sim, u).MaxStrength; have += u.Strength;
                }
                int est = 0; bool exact = true;
                foreach (var d in f.Directions) { var e = FrontSystem.EnemyEstimate(sim, f, d); est += e.Total; if (!e.Exact) exact = false; }
                HashSet<int> border; sim.Cache.BorderOf.TryGetValue(f.Id, out border);

                GUILayout.BeginHorizontal();
                GUILayout.Label("<b>" + Loc.T(s.Countries[f.Enemy].Tag) + "</b>" + (sim.AtWar(f.Owner, f.Enemy) ? "" : " <color=" + UiStyle.HexGood + ">" + Loc.T("ui_peace_tag") + "</color>"), label, GUILayout.Width(ColFront));
                GUILayout.Label((border == null ? 0 : border.Count).ToString(), label, GUILayout.Width(ColHex));
                GUILayout.Label(divs == 0 ? "<color=" + UiStyle.HexMuted + ">0</color>" : divs.ToString(), label, GUILayout.Width(ColDiv));
                if (divs == 0) GUILayout.Label("<color=" + UiStyle.HexMuted + ">—</color>", label, GUILayout.Width(ColLoss));
                else
                {
                    int missing = max > 0 ? (int)((max - have) * 100 / max) : 0;
                    GUILayout.Label((missing >= 25 ? "<color=" + UiStyle.HexBad + ">" : missing >= 10 ? "<color=" + UiStyle.HexWarn + ">" : "<color=" + UiStyle.HexGood + ">") + missing + "%</color>", label, GUILayout.Width(ColLoss));
                }
                Tip(Loc.T("ui_tip_col_losses"));
                if (divs == 0) GUILayout.Label("<color=" + UiStyle.HexMuted + ">—</color>", label, GUILayout.Width(ColSup));
                else GUILayout.Label((unsupplied > 0 ? "<color=" + UiStyle.HexBad + ">" : "<color=" + UiStyle.HexGood + ">") + unsupplied + "/" + divs + "</color>", label, GUILayout.Width(ColSup));
                Tip(Loc.T("ui_tip_col_supply"));
                GUILayout.Label("~" + est + (exact ? "" : "?"), label, GUILayout.Width(ColEnemy));
                GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_na") + "</color>", label, GUILayout.Width(ColAir));
                Tip(Loc.T("ui_air_support") + ": " + Loc.T("ui_not_implemented"));
                GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_na") + "</color>", label, GUILayout.Width(ColFleet));
                Tip(Loc.T("ui_fleet_support") + ": " + Loc.T("ui_not_implemented"));
                GUILayout.EndHorizontal();
                if (f.Directions.Count == 0) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_front_no_directions") + "</color>", wrap);
            }
            if (!any) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_fronts") + "</color>", wrap);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void Head(string text, float w, string tip)
        {
            GUILayout.Label("<b>" + text + "</b>", small, GUILayout.Width(w));
            if (tip != null) Tip(tip);
        }
    }
}
