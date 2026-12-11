using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // World tension meter (week 1 batch, item 3): a slim plate hanging under the right end of the top bar, above the region panel.
    // Caption, a bar with the thresholds 25 / 50 / 75 / 100 marked, the number; tooltip "Why it changed" with the last causes (newest first).
    // The only motion: when a threshold is crossed its mark draws a short ink tick (0.4 s, ease-out).
    public sealed partial class GameHud
    {
        public const float TensionH = 30f, TensionGap = 6f;
        /// <summary>Height the tension plate takes from the right column (the region panel starts below it).</summary>
        public const float TensionBlock = TensionH + TensionGap;

        int tensionLevelSeen = -1; float tensionTickAt = -10f; int tensionTickMark;
        Simulation tensionSim;

        void DrawTension(float W)
        {
            var s = Root.Sim.State;
            var r = Area(new Rect(W - RightW - 8f, TopH + TensionGap, RightW, TensionH));
            long v = s.Tension;
            int level = TensionSystem.Level(v);
            if (tensionSim != Root.Sim) { tensionSim = Root.Sim; tensionLevelSeen = level; }
            if (level != tensionLevelSeen)
            {
                tensionTickMark = level > tensionLevelSeen ? level : tensionLevelSeen;   // the mark that was crossed
                tensionTickAt = AnimClock.Now; tensionLevelSeen = level;
            }
            string cap = UiStyle.Caps(Loc.T("ui_tension"));
            float capW = chipCap.CalcSize(new GUIContent(cap)).x;
            GUI.Label(new Rect(r.x + 12f, r.y + 7f, capW + 4f, 16f), cap, chipCap);
            var numSt = new GUIStyle(chipVal) { alignment = TextAnchor.MiddleRight };
            GUI.Label(new Rect(r.xMax - 52f, r.y, 42f, r.height), "<b>" + Fx.Format(v, 0) + "</b>", numSt);
            var bar = new Rect(r.x + 12f + capW + 12f, r.y + r.height * 0.5f - 5f, r.xMax - 60f - (r.x + 12f + capW + 12f), 10f);
            if (Event.current.type == EventType.Repaint)
            {
                UiStyle.Round(bar, UiStyle.Ink, 5f);
                UiStyle.Ring(bar, UiStyle.Line, 5f);
                float frac = Mathf.Clamp01(v / (float)TensionSystem.Max);
                if (frac > 0f) UiStyle.Round(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * frac), bar.height), UiStyle.Paper, 5f);
                foreach (int t in TensionSystem.Thresholds)
                {
                    float x = bar.x + bar.width * t / 100f - (t == 100 ? 1.5f : 0.75f);
                    float h = bar.height + 8f, wdt = 1.5f; Color col = UiStyle.Muted;
                    float age = AnimClock.Now - tensionTickAt;
                    if (t == tensionTickMark && age >= 0f && age < 0.4f)
                    {
                        float k = AnimClock.EaseOut(age / 0.4f);              // the mark is redrawn as a longer, heavier ink stroke that settles back
                        h += 10f * (1f - k); wdt = 1.5f + 1.5f * (1f - k); col = UiStyle.Paper;
                    }
                    UiStyle.Fill(new Rect(x, bar.center.y - h * 0.5f, wdt, h), col);
                }
            }
            TipRoot(r, TensionTip(s));
        }

        string TensionTip(GameState s)
        {
            var sb = new StringBuilder();
            sb.Append("<b>").Append(Loc.T("ui_tension")).Append(": ").Append(Fx.Format(s.Tension, 1)).Append(" / 100</b>");
            if (s.GameMode == GameModes.Cycles) sb.Append("   ").Append(string.Format(Loc.T("ui_cycle_label"), s.CycleNumber));
            sb.Append("\n").Append(Loc.T(s.GameMode == GameModes.Cycles ? "ui_tension_thresholds_cycles" : "ui_tension_thresholds")).Append("\n\n<b>").Append(Loc.T("ui_tension_why")).Append("</b>");
            if (s.TensionLog.Count == 0) sb.Append("\n").Append(Loc.T("ui_tension_none"));
            for (int i = s.TensionLog.Count - 1; i >= 0; i--)
            {
                var c = s.TensionLog[i];
                string amt = (c.Amount >= 0 ? "<color=" + UiStyle.HexBad + ">+" : "<color=" + UiStyle.HexGood + ">") + Fx.Format(c.Amount, 1) + "</color>";
                sb.Append("\n").Append(c.Date).Append("  ").Append(amt).Append("  ").Append(CauseText(s, c));
            }
            return sb.ToString();
        }

        static string CountryName(GameState s, int i) { return i >= 0 && i < s.Countries.Count ? Loc.T(s.Countries[i].Tag) : "?"; }

        static string CauseText(GameState s, TensionCause c)
        {
            switch (c.Key)
            {
                case "tension_cause_region": return string.Format(Loc.T(c.Key), CountryName(s, c.A), c.B >= 0 && c.B < s.Regions.Count ? s.Regions[c.B].Id : "?");
                case "tension_cause_food": return string.Format(Loc.T(c.Key), c.A);
                case "tension_cause_calm": return Loc.T(c.Key);
                default: return string.Format(Loc.T(c.Key), CountryName(s, c.A), CountryName(s, c.B));
            }
        }
    }
}
