using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Top-left flag, hotbar, top-right date/pause/speed + Fronts button, and the five side buttons.
    public sealed partial class GameHud
    {
        // stability trend: the HUD remembers the last days itself (Core only stores the current value)
        Simulation trendSim; long lastTick = -1;
        readonly List<long> stabHist = new List<long>();

        void TrackTrend()
        {
            var me = Root.Player;
            if (me == null) return;
            if (trendSim != Root.Sim) { trendSim = Root.Sim; stabHist.Clear(); lastTick = -1; }
            long tick = Root.Sim.State.Tick;
            if (tick == lastTick) return;
            lastTick = tick;
            stabHist.Add(me.Stability);
            if (stabHist.Count > 10) stabHist.RemoveAt(0);
        }

        /// <summary>1 rising, -1 falling, 0 steady (change of at least 0.3 points over the last days).</summary>
        int StabilityTrend()
        {
            if (stabHist.Count < 2) return 0;
            long d = stabHist[stabHist.Count - 1] - stabHist[0];
            return d >= 3 ? 1 : (d <= -3 ? -1 : 0);
        }

        /// <summary>Plain-words food tooltip: the rule, then what the CURRENT balance does per day (same formula as PopulationSystem, Economy.Food).</summary>
        string FoodTip(CountryState me)
        {
            var rules = Root.Sim.Db.Rules;
            var f = Economy.Food(Root.Sim, me.Index);
            string rule = string.Format(Loc.T("ui_tip_food"), rules.PeoplePerFoodSurplus.ToString("0.#"));
            double yearPct = f.Population > 0 ? f.PopChange * 365.0 * 100.0 / f.Population : 0;
            string now = f.ShortRegions == 0
                ? string.Format(Loc.T("ui_tip_food_ok"), f.PopChange.ToString("N0"))
                : string.Format(Loc.T("ui_tip_food_short"), Fx.Format(f.Deficit, 1), f.ShortRegions, f.Regions, f.Surplus > 0 ? string.Format(Loc.T("ui_tip_food_spare"), Fx.Format(f.Surplus, 1)) : "", (f.PopChange >= 0 ? "+" : "") + f.PopChange.ToString("N0"), (yearPct >= 0 ? "+" : "") + yearPct.ToString("0.00"));
            return rule + "\n" + now;
        }

        float Chip(float x, float w, string caption, string value, string tip)
        {
            var r = new Rect(x, 6, w, 44);
            UiStyle.DrawChip(r, UiStyle.IsHover(r));
            GUI.Label(new Rect(r.x + 8, r.y + 4, w - 10, 15), UiStyle.Caps(caption), chipCap);
            GUI.Label(new Rect(r.x + 8, r.y + 17, w - 10, 26), value, chipVal);
            TipRoot(r, tip);
            return x + w + 6f;
        }

        static string Rate(long fx) { return fx >= 0 ? " <size=13><color=" + UiStyle.HexGood + ">+" + Fx.Format(fx, 1) + "</color></size>" : " <size=13><color=" + UiStyle.HexBad + ">" + Fx.Format(fx, 1) + "</color></size>"; }

        void DrawTopBar(float W)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            Area(new Rect(-12, -12, W + 24, TopH + 12));   // runs past the screen edge: only the lower corners show their rounding

            // flag: click = Government panel
            var flag = new Rect(8, 4, 76, 48);
            DrawFlag(flag, me, true);
            if (Btn(flag, GUIContent.none, flat)) Toggle(Panel.Government);
            TipRoot(flag, string.Format(Loc.T("ui_tip_flag"), Loc.T(me.Tag)));

            // hotbar: only values that exist in Core
            const float RightW2 = 440f;
            float avail = W - 96f - RightW2 - 12f;
            float[] base_ = { 150, 150, 126, 150, 118, 112, 118 };
            float sum = 0; foreach (float b in base_) sum += b + 6f;
            float k = Mathf.Min(1f, avail / sum);
            float x = 96f;
            int trend = StabilityTrend();
            string arrow = trend > 0 ? " <color=" + UiStyle.HexGood + ">▲</color>" : (trend < 0 ? " <color=" + UiStyle.HexBad + ">▼</color>" : " <color=" + UiStyle.HexMuted + ">►</color>");
            string trendWord = Loc.T(trend > 0 ? "ui_trend_up" : (trend < 0 ? "ui_trend_down" : "ui_trend_flat"));

            x = Chip(x, base_[0] * k, Loc.T("ui_money"), "<b>" + Compact(me.Money / Fx.One) + "</b>" + Rate(me.MoneyRate),
                     string.Format(Loc.T("ui_tip_money"), Fx.Format(me.Money, 0), Fx.Format(me.MoneyRate, 1)));
            x = Chip(x, base_[1] * k, Loc.T("ui_pp"), "<b>" + Fx.Format(me.PoliticalPower, 0) + "</b>" + Rate(me.PoliticalPowerRate),
                     string.Format(Loc.T("ui_tip_pp"), Fx.Format(me.PoliticalPower, 0), Fx.Format(me.PoliticalPowerRate, 1)));
            x = Chip(x, base_[2] * k, Loc.T("ui_stability"), "<b>" + (me.Stability / 10) + "%</b>" + arrow,
                     string.Format(Loc.T("ui_tip_stability"), me.Stability / 10, trendWord));
            x = Chip(x, base_[3] * k, Loc.T("ui_manpower"), "<b>" + Compact(me.Manpower) + "</b>" + (me.ManpowerRate >= 0 ? " <size=13><color=" + UiStyle.HexGood + ">+" + Compact(me.ManpowerRate) + "</color></size>" : " <size=13><color=" + UiStyle.HexBad + ">" + Compact(me.ManpowerRate) + "</color></size>"),
                     string.Format(Loc.T("ui_tip_manpower"), me.Manpower.ToString("N0"), me.ManpowerRate.ToString("N0")));
            x = Chip(x, base_[4] * k, Loc.T("ui_production_short"), "<b>" + Fx.Format(me.MilitaryProductionRate, 1) + "</b>",
                     string.Format(Loc.T("ui_tip_production"), Fx.Format(me.MilitaryProductionRate, 1), Fx.Format(me.ConstructionRate, 1)));
            x = Chip(x, base_[5] * k, Loc.T("ui_food"), "<b>" + (me.FoodBalance >= 0 ? "<color=" + UiStyle.HexGood + ">+" : "<color=" + UiStyle.HexBad + ">") + Fx.Format(me.FoodBalance, 1) + "</color></b>",
                     FoodTip(me));
            Chip(x, base_[6] * k, Loc.T("ui_science"), "<b>" + Fx.Format(me.ScienceRate, 1) + "</b>", Loc.T("ui_tip_science"));

            // top-right: Fronts, date, pause, speed 1-5
            float rx = W - 8f;
            for (int n = 5; n >= 1; n--)
            {
                var br = new Rect(rx - 32, 12, 32, 32); rx -= 36;
                if (Btn(br, n.ToString(), Root.Speed == n ? buttonOnC : buttonC)) Root.Speed = n;
                TipRoot(br, string.Format(Loc.T("ui_tip_speed"), n));
            }
            rx -= 4;
            var pause = new Rect(rx - 40, 12, 40, 32); rx -= 48;
            if (Btn(pause, "II", Root.Speed == 0 ? buttonOnC : buttonC)) Root.TogglePause();
            TipRoot(pause, Loc.T("ui_tip_pause"));
            var date = new Rect(rx - 112, 6, 112, 44); rx -= 120;
            var dateStyle = new GUIStyle(chipVal) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(date, s.Date.ToString(), dateStyle);
            TipRoot(date, Root.Speed == 0 ? "<b>" + Loc.T("ui_paused") + "</b>" : Loc.T("ui_date_tip"));
            var fr = new Rect(rx - 92, 12, 92, 32);
            if (Btn(fr, Loc.T("ui_fronts"), panel == Panel.Fronts ? buttonOnC : buttonC)) Toggle(Panel.Fronts);
            TipRoot(fr, Loc.T("ui_tip_fronts"));
        }

        void DrawSideButtons()
        {
            string[] names = { "ui_government", "ui_research", "ui_diplomacy", "ui_economy", "ui_army" };
            string[] tipKeys = { "ui_tip_government", "ui_tip_research", "ui_tip_diplomacy", "ui_tip_economy", "ui_tip_army" };
            Panel[] panels = { Panel.Government, Panel.Research, Panel.Diplomacy, Panel.Economy, Panel.Army };
            for (int i = 0; i < names.Length; i++)
            {
                var r = new Rect(SideX, TopH + 8 + i * 46, SideW, 40);
                uiRects.Add(r);
                bool on = panel == panels[i];
                UiStyle.Round(r, UiStyle.Panel, 20f);   // opaque underlay: map symbols must not shine through the button
                var style = on ? buttonSideOn : buttonSide;
                if (Btn(r, Loc.T(names[i]), style)) Toggle(panels[i]);
                // the arrow shows that the button slides a panel out (and which one is open)
                var arrow = new GUIStyle(small) { alignment = TextAnchor.MiddleRight, wordWrap = false };
                arrow.normal.textColor = on ? UiStyle.Paper : Muted;
                GUI.Label(new Rect(r.x, r.y, r.width - 10, r.height), on ? "◄" : "►", arrow);
                TipRoot(r, Loc.T(tipKeys[i]));
            }
        }
    }
}
