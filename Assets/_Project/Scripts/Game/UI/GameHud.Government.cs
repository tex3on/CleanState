using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Government panel (flag / side button): overview (ideology, stability, spirits, development, decisions), national focus (political tasks), laws.
    public sealed partial class GameHud
    {
        void DrawGovernment()
        {
            var c = BeginPanel(Loc.T("ui_government"), 660);
            GUILayout.BeginArea(c);
            tabGov = Tabs(tabGov, new[] { Loc.T("ui_overview"), Loc.T("ui_national_focus"), Loc.T("ui_laws") },
                               new[] { Loc.T("ui_tip_tab_overview"), Loc.T("ui_tip_tab_focus"), Loc.T("ui_tip_tab_laws") }, null);
            GUILayout.Space(8);
            switch (tabGov)
            {
                case 0: GovOverview(); break;
                case 1: GovFocus(); break;
                default: GovLaws(); break;
            }
            GUILayout.EndArea();
        }

        void GovOverview()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.BeginHorizontal();
            var fr = GUILayoutUtility.GetRect(64, 42, GUILayout.Width(64), GUILayout.Height(42));
            DrawFlag(fr, me, false);
            GUILayout.BeginVertical();
            GUILayout.Label("<b>" + Loc.T(me.Tag) + "</b>", label);
            GUILayout.Label(Loc.T("ui_ideology") + ": " + Loc.T(me.Ideology), wrap);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            int trend = StabilityTrend();
            string arrow = trend > 0 ? "<color=" + UiStyle.HexGood + ">▲</color>" : (trend < 0 ? "<color=" + UiStyle.HexBad + ">▼</color>" : "<color=" + UiStyle.HexMuted + ">►</color>");
            Section(Loc.T("ui_stability"));
            GUILayout.Label((me.Stability / 10) + "% " + arrow + " " + Loc.T(trend > 0 ? "ui_trend_up" : (trend < 0 ? "ui_trend_down" : "ui_trend_flat")), label);
            Bar(me.Stability / 1000f);
            GUILayout.Label(Loc.T("ui_pp") + ": " + Fx.Format(me.PoliticalPower, 0) + Rate(me.PoliticalPowerRate) + " " + Loc.T("ui_per_day"), label);

            int regions = 0, devSum = 0;
            foreach (var r in s.Regions) if (r.Owner == me.Index) { regions++; devSum += r.Development; }
            Section(Loc.T("ui_development"));
            GUILayout.Label(string.Format(Loc.T("ui_dev_summary"), regions == 0 ? "0" : (devSum / (float)regions).ToString("0.0"), regions), label);
            if (regions > 0) Bar(devSum / (5f * regions));

            Section(Loc.T("ui_spirits"));
            if (me.Spirits.Count == 0) GUILayout.Label(Loc.T("ui_no_spirits"), wrap);
            foreach (var id in me.Spirits)
            {
                SpiritDef sp;
                GUILayout.Label("<b>" + Loc.T(id) + "</b>", label);
                if (sim.Db.SpiritById.TryGetValue(id, out sp)) GUILayout.Label(EffectsText(sp.Effects).Replace("\n", "   "), wrap);
            }

            Section(Loc.T("ui_decisions"));
            GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_decisions_na") + "</color>", wrap);
            Tip(Loc.T("ui_not_implemented"));
            GUILayout.EndScrollView();
        }

        void GovFocus()
        {
            var sim = Root.Sim; var me = Root.Player;
            var tree = sim.Db.FocusTreeFor(me.Tag, me.FocusTree);
            GUILayout.Label(Loc.T("ui_focus_hint"), wrap);
            if (me.CurrentFocus != null)
            {
                GUILayout.Label("▶ <b>" + Loc.T(me.CurrentFocus) + "</b> — " + me.FocusDaysLeft + " " + Loc.T("ui_days"), label);
                FocusDef cur;
                if (sim.Db.FocusById.TryGetValue(me.CurrentFocus, out cur) && cur.Days > 0) Bar(1f - me.FocusDaysLeft / (float)cur.Days);
            }
            else GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_current_focus") + "</color>", wrap);
            GUILayout.Space(4);
            scroll = GUILayout.BeginScrollView(scroll);
            if (tree != null)
                foreach (var f in tree.Focuses)
                {
                    bool done = me.CompletedFocuses.Contains(f.Id);
                    bool can = FocusSystem.CanTake(sim, me, f);
                    GUI.enabled = can;
                    string mark = done ? "✔ " : (can ? "○ " : "· ");
                    if (LBtn(mark + Loc.T(f.Id) + "  <color=" + UiStyle.HexMuted + ">" + f.Days + " " + Loc.T("ui_days") + "</color>", button)) Root.Issue(new StartFocusCommand { CountryIndex = me.Index, Focus = f.Id });
                    string fx = EffectsText(f.Effects);
                    Tip(fx.Length > 0 ? fx : Loc.T(done ? "ui_done" : "ui_focus"));
                    GUI.enabled = true;
                }
            GUILayout.EndScrollView();
        }

        void GovLaws()
        {
            var sim = Root.Sim; var me = Root.Player;
            scroll = GUILayout.BeginScrollView(scroll);
            string group = null;
            foreach (var l in sim.Db.Laws)
            {
                if (l.Group != group) { group = l.Group; Section(Loc.T(group)); }
                string cur; me.Laws.TryGetValue(l.Group, out cur);
                bool active = cur == l.Id;
                var cmd = new SetLawCommand { CountryIndex = me.Index, Law = l.Id };
                string err = active ? null : cmd.Validate(sim);
                GUI.enabled = !active;
                if (LBtn((active ? "● " : "○ ") + Loc.T(l.Id) + "  <color=" + UiStyle.HexMuted + ">" + l.PoliticalPowerCost + " " + Loc.T("ui_pp") + "</color>", button)) Root.Issue(cmd);
                var tip = new StringBuilder(EffectsText(l.Effects));
                if (err != null) { if (tip.Length > 0) tip.Append("\n"); tip.Append("<color=" + UiStyle.HexBad + ">").Append(Loc.T("err_" + err)).Append("</color>"); }
                Tip(tip.ToString());
                GUI.enabled = true;
            }
            GUILayout.EndScrollView();
        }
    }
}
