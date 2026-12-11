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

        /// <summary>Treasury tooltip: the balance, then the treasury leak in plain words with the numbers of today (Economy.TreasuryAllowance, rules treasuryFreeMonths / treasuryOverflowDecay).</summary>
        string MoneyTip(CountryState me)
        {
            var rules = Root.Sim.Db.Rules;
            string head = string.Format(Loc.T("ui_tip_money"), Fx.Format(me.Money, 0), Fx.Format(me.MoneyRate, 1));
            if (rules.TreasuryOverflowDecay <= 0 || rules.TreasuryFreeMonths <= 0) return head;
            var flow = Root.Sim.Flow[me.Index];
            long allowance = Economy.TreasuryAllowance(rules, flow.Revenue), excess = me.Money - allowance;
            string months = rules.TreasuryFreeMonths.ToString("0.#"), pct = (rules.TreasuryOverflowDecay * 100.0).ToString("0.#");
            string leak = excess > 0
                ? string.Format(Loc.T("ui_tip_money_leak"), months, Fx.Format(allowance, 0), pct, Fx.Format(excess, 0), Fx.Format(Fx.Mul(excess, Fx.FromDouble(rules.TreasuryOverflowDecay)), 1))
                : string.Format(Loc.T("ui_tip_money_noleak"), months, Fx.Format(allowance, 0), pct);
            return head + "\n" + leak;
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

        const float ChipTextX = 36f, ChipPadR = 6f;   // text starts after the 24 px icon

        float Chip(float x, float w, string icon, string caption, string value, string tip)
        {
            var r = new Rect(x, 6, w, 44);
            UiStyle.DrawChip(r, UiStyle.IsHover(r));
            Icons.Draw(new Rect(r.x + 7, r.y + 10, 24, 24), icon);   // 24 px icon at the left of every chip, text starts after it
            GUI.Label(new Rect(r.x + ChipTextX, r.y + 4, w - ChipTextX - ChipPadR + 2f, 15), UiStyle.Caps(caption), chipCap);
            GUI.Label(new Rect(r.x + ChipTextX, r.y + 17, w - ChipTextX - ChipPadR + 2f, 26), value, chipVal);
            TipRoot(r, tip);
            return x + w + 6f;
        }

        static string Rate(long fx) { return fx >= 0 ? " <size=13><color=" + UiStyle.HexGood + ">+" + Fx.Format(fx, 1) + "</color></size>" : " <size=13><color=" + UiStyle.HexBad + ">" + Fx.Format(fx, 1) + "</color></size>"; }

        void DrawTopBar(float W)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            Area(new Rect(-12, -12, W + 24, TopH + 12));   // runs past the screen edge: only the lower corners show their rounding

            // flag: click = Government panel
            var flag = new Rect(8, 2, 60, 52);
            DrawFlag(flag, me, true);
            if (Btn(flag, GUIContent.none, flat)) Toggle(Panel.Government);
            TipRoot(flag, string.Format(Loc.T("ui_tip_flag"), Loc.T(me.Tag)));

            // hotbar: only values that exist in Core; it takes what the right cluster (Fronts, clock, date, pause, speeds) leaves
            float frontsW = Mathf.Max(96f, buttonC.CalcSize(new GUIContent(Loc.T("ui_fronts"))).x + UiStyle.IconBox + 26f);
            float rightW2 = 8f + 5f * 36f + 4f + 48f + 120f + ClockSize + 6f + frontsW + 8f;
            float avail = W - 78f - rightW2 - 12f;
            float[] base_ = { 146, 166, 128, 164, 126, 114, 132 };   // preferred widths; a chip is never narrower than its caption or its value need (the Russian captions are longer)
            string[] caps = { Loc.T("ui_money"), Loc.T("ui_pp"), Loc.T("ui_stability"), Loc.T("ui_manpower"), Loc.T("ui_production_short"), Loc.T("ui_food"), Loc.T("ui_science") };
            int trend = StabilityTrend();
            string arrow = trend > 0 ? " <color=" + UiStyle.HexGood + ">▲</color>" : (trend < 0 ? " <color=" + UiStyle.HexBad + ">▼</color>" : " <color=" + UiStyle.HexMuted + ">►</color>");
            string trendWord = Loc.T(trend > 0 ? "ui_trend_up" : (trend < 0 ? "ui_trend_down" : "ui_trend_flat"));
            string[] icons = { "money", "political_power", "stability", "manpower", "production", "food", "science" };
            string[] vals = {
                "<b>" + Compact(me.Money / Fx.One) + "</b>" + Rate(me.MoneyRate),
                "<b>" + Fx.Format(me.PoliticalPower, 0) + "</b>" + Rate(me.PoliticalPowerRate),
                "<b>" + (me.Stability / 10) + "%</b>" + arrow,
                "<b>" + Compact(me.Manpower) + "</b>" + (me.ManpowerRate >= 0 ? " <size=13><color=" + UiStyle.HexGood + ">+" + Compact(me.ManpowerRate) + "</color></size>" : " <size=13><color=" + UiStyle.HexBad + ">" + Compact(me.ManpowerRate) + "</color></size>"),
                "<b>" + Fx.Format(me.MilitaryProductionRate, 1) + "</b>",
                "<b>" + (me.FoodBalance >= 0 ? "<color=" + UiStyle.HexGood + ">+" : "<color=" + UiStyle.HexBad + ">") + Fx.Format(me.FoodBalance, 1) + "</color></b>",
                "<b>" + Fx.Format(me.ScienceRate, 1) + "</b>" };
            string[] tipsC = {
                MoneyTip(me),
                string.Format(Loc.T("ui_tip_pp"), Fx.Format(me.PoliticalPower, 0), Fx.Format(me.PoliticalPowerRate, 1)),
                string.Format(Loc.T("ui_tip_stability"), me.Stability / 10, trendWord),
                string.Format(Loc.T("ui_tip_manpower"), me.Manpower.ToString("N0"), me.ManpowerRate.ToString("N0")),
                string.Format(Loc.T("ui_tip_production"), Fx.Format(me.MilitaryProductionRate, 1), Fx.Format(me.ConstructionRate, 1)),
                FoodTip(me),
                Loc.T("ui_tip_science") };
            var widths = ChipWidths(base_, caps, vals, avail);
            float x = 78f;
            for (int ci = 0; ci < vals.Length; ci++) x = Chip(x, widths[ci], icons[ci], caps[ci], vals[ci], tipsC[ci]);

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
            if (Btn(pause, "", Root.Speed == 0 ? buttonOnC : buttonC)) Root.TogglePause();
            Icons.Draw(new Rect(pause.x + 10, pause.y + 6, 20, 20), "speed_pause");   // only pause is an icon; speeds 1-5 stay numerals
            TipRoot(pause, Loc.T("ui_tip_pause"));
            var date = new Rect(rx - 112, 6, 112, 44); rx -= 116;
            var dateStyle = new GUIStyle(chipVal) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(date, s.Date.ToString(), dateStyle);
            string clockTip = ClockTip();
            TipRoot(date, clockTip);
            var clk = new Rect(rx - ClockSize, 28f - ClockSize * 0.5f, ClockSize, ClockSize); rx -= ClockSize + 10f;
            DrawClock(clk, Root.DayProgress);
            TipRoot(clk, clockTip);
            var fr = new Rect(rx - frontsW, 12, frontsW, 32);
            if (Btn(fr, Loc.T("ui_fronts"), panel == Panel.Fronts ? buttonOnC : buttonC, "fronts")) Toggle(Panel.Fronts);
            TipRoot(fr, Loc.T("ui_tip_fronts"));
            DrawStartHintBadge(fr);
        }

        // ------------------------------------------------------------------ the analog clock (week 1 batch, item 2)
        public const float ClockSize = 30f;

        /// <summary>Date, speed and "Paused" (the clock and the date share it).</summary>
        string ClockTip()
        {
            string date = "<b>" + Root.Sim.State.Date + "</b>";
            if (Root.Speed == 0) return date + "\n" + Loc.T("ui_paused_clock");
            return date + "\n" + string.Format(Loc.T("ui_tip_clock_speed"), Root.Speed, GameRoot.SecondsPerDayAt(Root.Speed).ToString("0.###"));
        }

        /// <summary>
        /// Ink-style analog clock: Paper face, Ink ring, four Ink ticks, an hour hand (2 turns per game day) and a minute hand (24 turns per day),
        /// both from the progress of the current day, so they move smoothly, stand still while paused and turn faster at a higher speed.
        /// </summary>
        void DrawClock(Rect r, float day)
        {
            if (Event.current.type != EventType.Repaint) return;
            float rad = r.width * 0.5f; var c = new Vector2(r.x + rad, r.y + rad);
            UiStyle.Round(r, UiStyle.Paper, rad);
            UiStyle.Ring(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), UiStyle.Ink, rad, 1.6f);
            for (int k = 0; k < 4; k++) ClockHand(c, k * 90f, rad - 5f, rad - 2.5f, 1.4f, UiStyle.Ink);       // 12, 3, 6, 9
            ClockHand(c, day * 720f, -1.5f, rad * 0.52f, 2.4f, UiStyle.Ink);                      // hour hand: 2 turns per day
            // minute hand: 24 turns per day. At speeds 4-5 it would turn faster than the frame rate (24 turns in 0.144 / 0.072 s) and look random,
            // so it fades out there (about 200 ms) and only the hour hand is left; it fades back in at speeds 1-3 (and while paused)
            float target = Root.Speed >= MinuteHandHideSpeed ? 0f : 1f;
            minuteAlpha = Mathf.MoveTowards(minuteAlpha, target, Time.unscaledDeltaTime / MinuteHandFade);
            if (minuteAlpha > 0.004f) ClockHand(c, day * 8640f, -2f, rad * 0.80f, 1.5f, new Color(UiStyle.Ink.r, UiStyle.Ink.g, UiStyle.Ink.b, UiStyle.Ink.a * minuteAlpha));
            UiStyle.Round(new Rect(c.x - 2f, c.y - 2f, 4f, 4f), UiStyle.Ink, 2f);
        }

        /// <summary>One straight ink stroke from `from` to `to` (distances from the centre) at `deg` clockwise from 12 o'clock.</summary>
        public const int MinuteHandHideSpeed = 4;     // speeds at and above this hide the minute hand
        const float MinuteHandFade = 0.2f;            // seconds for a full fade out / in
        float minuteAlpha = 1f;
        /// <summary>Opacity of the minute hand now (0 = hidden at speed 4-5); the autotest reads it.</summary>
        public float MinuteHandAlpha { get { return minuteAlpha; } }

        static void ClockHand(Vector2 c, float deg, float from, float to, float width, Color col)
        {
            // rotate in canvas space, then the canvas scale (GUIUtility.RotateAroundPivot takes the pivot in screen space and misplaces it on a scaled canvas)
            var m = GUI.matrix;
            GUI.matrix = m * Matrix4x4.TRS(new Vector3(c.x, c.y, 0f), Quaternion.Euler(0f, 0f, deg % 360f), Vector3.one) * Matrix4x4.TRS(new Vector3(-c.x, -c.y, 0f), Quaternion.identity, Vector3.one);
            UiStyle.Fill(new Rect(c.x - width * 0.5f, c.y - to, width, to - from), col);
            GUI.matrix = m;
        }

        /// <summary>
        /// Chip widths: every chip gets at least what its caption and its value need; the rest of the room goes out in proportion to
        /// the preferred widths. Only when even the needs do not fit are all chips scaled down together.
        /// </summary>
        float[] ChipWidths(float[] pref, string[] caps, string[] vals, float avail)
        {
            int n = pref.Length; var need = new float[n]; var want = new float[n]; float sumNeed = 0f, sumWant = 0f;
            for (int i = 0; i < n; i++)
            {
                float text = Mathf.Max(chipCap.CalcSize(new GUIContent(UiStyle.Caps(caps[i]))).x, chipVal.CalcSize(new GUIContent(vals[i])).x);
                need[i] = text + ChipTextX + ChipPadR + 4f;
                want[i] = Mathf.Max(pref[i], need[i]);
                sumNeed += need[i]; sumWant += want[i] + 6f;
            }
            sumNeed += 6f * n;
            var w = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (sumWant <= avail) w[i] = want[i];
                else if (sumNeed <= avail) w[i] = need[i] + (avail - sumNeed) * (want[i] - need[i]) / Mathf.Max(1f, sumWant - sumNeed);
                else w[i] = need[i] * avail / sumNeed;
            }
            return w;
        }

        void DrawSideButtons()
        {
            string[] names = { "ui_government", "ui_research", "ui_diplomacy", "ui_economy", "ui_army" };
            string[] tipKeys = { "ui_tip_government", "ui_tip_research", "ui_tip_diplomacy", "ui_tip_economy", "ui_tip_army" };
            Panel[] panels = { Panel.Government, Panel.Research, Panel.Diplomacy, Panel.Economy, Panel.Army };
            string[] icons = { "government", "research", "diplomacy", "construction_economy", "army" };
            for (int i = 0; i < names.Length; i++)
            {
                var r = new Rect(SideX, TopH + 8 + i * 46, SideW, 40);
                uiRects.Add(r);
                bool on = panel == panels[i];
                UiStyle.Round(r, UiStyle.Panel, 20f);   // opaque underlay: map symbols must not shine through the button
                var style = on ? buttonSideOn : buttonSide;
                if (Btn(r, Loc.T(names[i]), style, icons[i])) Toggle(panels[i]);
                // the arrow shows that the button slides a panel out (and which one is open)
                var arrow = new GUIStyle(small) { alignment = TextAnchor.MiddleRight, wordWrap = false };
                arrow.normal.textColor = on ? UiStyle.Paper : Muted;
                GUI.Label(new Rect(r.x, r.y, r.width - 10, r.height), on ? "◄" : "►", arrow);
                TipRoot(r, Loc.T(tipKeys[i]));
            }
        }
    }
}
