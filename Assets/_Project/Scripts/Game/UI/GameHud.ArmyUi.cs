using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Army UI like a modern grand strategy game (batch items 10-12):
    //  * on the map: every army has a counter with its division count; the SELECTED army gets a ring and corner marks on its divisions and one plaque above the group
    //    (name, divisions, general chip, organization bar). A click on a counter selects the army.
    //  * a strip of the player's armies (counter, general portrait placeholder, division count, organization bar): click selects, double click focuses the camera.
    //  * the army window (opens when an army is picked from a counter or the strip; Esc or X closes it): Front, Train and reinforce, Plans and orders, General, Divisions.
    // Every button calls a public method the autotest also calls (SelectArmyUi, ToggleArmyWindow, ArmySectionToggle ...).
    public sealed partial class GameHud
    {
        bool armyWindowOpen;
        readonly HashSet<string> armySecClosed = new HashSet<string> { "train", "plans", "general", "divs" };   // collapsed at first: only what the player needs next
        Vector2 armyWinScroll;
        int armedDisband;                    // unit id waiting for the second click of its Disband button
        int lastCardGroup; float lastCardTime;
        Rect armyPanelRect, armyWindowRect, armyStripRect;   // what the map counters and the plaque must not cover (set while drawing, used right after)
        bool Blocked(Rect r) { return (armyPanelRect.width > 0 && r.Overlaps(armyPanelRect)) || (armyWindowRect.width > 0 && r.Overlaps(armyWindowRect)) || (armyStripRect.width > 0 && r.Overlaps(armyStripRect)); }

        public bool ArmyWindowOpen { get { return armyWindowOpen; } }
        public void ToggleArmyWindow() { armyWindowOpen = !armyWindowOpen; }
        public void CloseArmyWindow() { armyWindowOpen = false; }
        public void ArmySectionToggle(string key) { if (!armySecClosed.Remove(key)) armySecClosed.Add(key); }
        public bool ArmySectionOpen(string key) { return !armySecClosed.Contains(key); }

        string ArmyName(ArmyGroup g) { return g == null ? "?" : (g.Reserve ? Loc.T("ui_reserve_army") : g.Name); }

        /// <summary>Selects every division of an army (counter / strip / autotest) and opens its window; `focus` also moves the camera there.</summary>
        public bool SelectArmyUi(int group, bool focus)
        {
            var units = ArmyUnits(group);
            if (units.Count == 0) return false;
            Root.Units.Selected.Clear();
            foreach (var u in units) Root.Units.Selected.Add(u.Id);
            Root.Units.Sync();
            armyWindowOpen = true; generalList = false; naming = false;
            if (focus) Root.Cam.FocusOn(ArmyCentre(units));
            return true;
        }

        Vector2 ArmyCentre(List<UnitState> units)
        {
            Vector2 sum = Vector2.zero; foreach (var u in units) sum += MapSpace.Center(Root.Sim.Graph, u.Tile);
            return units.Count > 0 ? sum / units.Count : Vector2.zero;
        }

        /// <summary>A click on an army card or counter: select; a second click within 0.35 s on the same army also focuses the camera.</summary>
        public void ArmyCardClick(int group)
        {
            bool dbl = group == lastCardGroup && Time.unscaledTime - lastCardTime < 0.35f;
            lastCardGroup = group; lastCardTime = Time.unscaledTime;
            SelectArmyUi(group, dbl);
        }

        /// <summary>Average strength and organization of an army (0..1).</summary>
        void ArmyAverages(List<UnitState> units, out float str, out float org)
        {
            long ms = 0, hs = 0, mo = 0, ho = 0;
            foreach (var u in units) { var st = Divisions.StatsOf(Root.Sim, u); ms += st.MaxStrength; hs += u.Strength; mo += st.MaxOrganization; ho += u.Organization; }
            str = ms > 0 ? hs / (float)ms : 0f; org = mo > 0 ? ho / (float)mo : 0f;
        }

        List<ArmyGroup> PlayerArmies()
        {
            var list = new List<ArmyGroup>();
            foreach (var g in Root.Player.Groups) if (ArmyUnits(g.Id).Count > 0) list.Add(g);
            return list;
        }

        // ------------------------------------------------------------------ on the map: counters, selection ring, plaque
        void DrawArmyMap(float W, float H)
        {
            if (Root.Player == null) return;
            var sim = Root.Sim; int sel = CurrentArmyGroup();
            var armies = PlayerArmies();
            var slots = new Dictionary<int, int>();   // counters of armies that stand on the same tile are stacked upwards
            foreach (var g in armies)
            {
                var units = ArmyUnits(g.Id);
                float topY = float.MinValue; Vector2 centre = ArmyCentre(units);
                foreach (var u in units) { var c = MapSpace.Center(sim.Graph, u.Tile); if (c.y > topY) topY = c.y; }
                var top = WorldToHud(new Vector3(centre.x, topY + 0.55f, 0f));
                int key = units[0].Tile, slot; slots.TryGetValue(key, out slot); slots[key] = slot + 1;
                if (top.x < -60 || top.x > W + 60 || top.y < TopH - 10 || top.y > H + 60) continue;
                if (g.Id == sel) DrawSelectedRing(units);
                else
                {
                    var r = new Rect(top.x - 20, top.y - 22 - slot * 22f, 40, 20);
                    if (Blocked(r)) continue;
                    uiRects.Add(r);
                    UiStyle.Shadow(r, 10f); UiStyle.Round(r, UiStyle.Panel, 10f);
                    UiStyle.Ring(r, UiStyle.LineStrong, 10f);
                    Icons.Draw(new Rect(r.x + 4, r.y + 3, 14, 14), "division");
                    var st = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, wordWrap = false, fontSize = 13, padding = new RectOffset(0, 0, 0, 0) }; st.font = mono.font; st.normal.textColor = UiStyle.Paper;
                    GUI.Label(new Rect(r.x + 21, r.y, 19, r.height), units.Count.ToString(), st);
                    if (Btn(r, GUIContent.none, flat)) ArmyCardClick(g.Id);
                    TipRoot(r, ArmyName(g) + " · " + units.Count + " " + Loc.T("ui_divisions_short"));
                }
            }
            // the plaque of the selected army, above its group
            if (sel != 0)
            {
                var g = DeleteGroupCommand.FindGroup(Root.Player, sel); var units = ArmyUnits(sel);
                if (g != null && units.Count > 0)
                {
                    float topY = float.MinValue; Vector2 centre = ArmyCentre(units);
                    foreach (var u in units) { var c = MapSpace.Center(sim.Graph, u.Tile); if (c.y > topY) topY = c.y; }
                    var top = WorldToHud(new Vector3(centre.x, topY + 0.55f, 0f));
                    var r = new Rect(top.x - 100, top.y - 62, 200, 54);
                    r.x = Mathf.Clamp(r.x, 6f, W - 206f); r.y = Mathf.Clamp(r.y, TopH + 4f, H - 80f);
                    if (!Blocked(r)) DrawPlaque(r, g, units);   // under the window or the panel the name is in their title anyway
                }
            }
        }

        /// <summary>A ring and corner marks around every division of the selected army: the selection reads by shape, not by the yellow frame alone.</summary>
        void DrawSelectedRing(List<UnitState> units)
        {
            if (Root.Cam.Cam.orthographicSize >= 45f) return;   // tokens are hidden when zoomed far out
            foreach (var u in units)
            {
                Vector2 c = Root.Units.TokenWorld(u.Id);
                var p = WorldToHud(new Vector3(c.x, c.y, 0f)); var q = WorldToHud(new Vector3(c.x + 1f, c.y, 0f));
                if (Blocked(new Rect(p.x - 4, p.y - 4, 8, 8))) continue;
                float ppu = Mathf.Max(8f, Mathf.Abs(q.x - p.x));
                var r = new Rect(p.x - 0.52f * ppu, p.y - 0.36f * ppu, 1.04f * ppu, 0.72f * ppu);
                var glow = new Color(UiStyle.Paper.r, UiStyle.Paper.g, UiStyle.Paper.b, 0.16f);
                UiStyle.Round(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), glow, 6f);
                UiStyle.Ring(r, UiStyle.Paper, 4f, 2f);
                float k = Mathf.Max(5f, ppu * 0.18f);   // corner marks stick out of the ring
                var cp = UiStyle.Paper;
                Fill(new Rect(r.x - 3, r.y - 3, k, 2), cp); Fill(new Rect(r.x - 3, r.y - 3, 2, k), cp);
                Fill(new Rect(r.xMax - k + 3, r.y - 3, k, 2), cp); Fill(new Rect(r.xMax + 1, r.y - 3, 2, k), cp);
                Fill(new Rect(r.x - 3, r.yMax + 1, k, 2), cp); Fill(new Rect(r.x - 3, r.yMax - k + 3, 2, k), cp);
                Fill(new Rect(r.xMax - k + 3, r.yMax + 1, k, 2), cp); Fill(new Rect(r.xMax + 1, r.yMax - k + 3, 2, k), cp);
            }
        }

        void DrawPlaque(Rect r, ArmyGroup g, List<UnitState> units)
        {
            uiRects.Add(r);
            UiStyle.Shadow(r, 8f); UiStyle.Round(r, UiStyle.Panel, 8f); UiStyle.Ring(r, UiStyle.Paper, 8f);
            var cm = Commanders.OfArmy(Root.Player, g.Id);
            float str, org; ArmyAverages(units, out str, out org);
            var nameSt = new GUIStyle(label) { fontSize = 15, fontStyle = FontStyle.Bold, wordWrap = false, padding = new RectOffset(0, 0, 0, 0) };
            GUI.Label(new Rect(r.x + 10, r.y + 4, r.width - 78, 20), UiStyle.Ellipsize(ArmyName(g), nameSt, r.width - 78), nameSt);
            var cnt = new GUIStyle(small) { alignment = TextAnchor.MiddleRight, wordWrap = false, fontSize = 13, padding = new RectOffset(0, 0, 0, 0) }; cnt.font = mono.font; cnt.normal.textColor = UiStyle.Paper;
            Icons.Draw(new Rect(r.xMax - 64, r.y + 6, 16, 16), "division");
            GUI.Label(new Rect(r.xMax - 46, r.y + 4, 38, 20), units.Count.ToString(), cnt);
            // general chip: a small plate with the portrait icon and the level (an empty one says "no general")
            var chip = new Rect(r.x + 10, r.y + 28, 70, 20);
            UiStyle.Round(chip, UiStyle.Raised, 6f); UiStyle.Ring(chip, UiStyle.Line, 6f);
            Icons.Draw(new Rect(chip.x + 3, chip.y + 2, 16, 16), "general");
            var chipSt = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, wordWrap = false, fontSize = 13, padding = new RectOffset(0, 0, 0, 0) }; chipSt.font = mono.font; chipSt.normal.textColor = cm != null ? UiStyle.Paper : Muted;
            GUI.Label(new Rect(chip.x + 22, chip.y, chip.width - 24, chip.height), cm != null ? "L" + cm.Level + "·" + Commanders.DivisionLimit(Root.Sim, cm) : "—", chipSt);
            TipRoot(chip, cm != null ? CommanderTip(cm) : Loc.T("ui_tip_no_general"));
            // organization bar (a number beside it: the fill never carries the text)
            UiStyle.DrawBar(new Rect(r.x + 88, r.y + 33, r.width - 88 - 50, 10), org, org < 0.3f ? UiStyle.Danger : UiStyle.Paper);
            var pct = new GUIStyle(chipSt) { alignment = TextAnchor.MiddleRight }; pct.normal.textColor = UiStyle.Paper;
            GUI.Label(new Rect(r.xMax - 46, r.y + 28, 38, 20), Mathf.RoundToInt(org * 100) + "%", pct);
            TipRoot(new Rect(r.x + 88, r.y + 28, r.width - 88, 20), Loc.T("ui_organization") + " " + Mathf.RoundToInt(org * 100) + "% · " + Loc.T("ui_strength") + " " + Mathf.RoundToInt(str * 100) + "%");
        }

        // ------------------------------------------------------------------ the strip of armies
        void DrawArmyStrip(float W, float H)
        {
            armyStripRect = new Rect(0, 0, 0, 0);
            if (Root.Player == null || panel != Panel.None || picking || dealWar != 0) return;
            var armies = PlayerArmies();
            if (armies.Count == 0) return;
            const float cw = 176f, ch = 48f, gap = 6f;
            float x0 = PanelX + 8f, x1 = W - RightW - 24f;
            int fit = Mathf.Max(1, (int)((x1 - x0 + gap) / (cw + gap)));
            int show = Mathf.Min(fit, armies.Count);
            int sel = CurrentArmyGroup();
            var back = Area(new Rect(x0 - 6, TopH + 6, show * (cw + gap) - gap + 12 + (armies.Count > show ? 40 : 0), ch + 12));
            tipBounds = back; armyStripRect = back;
            for (int i = 0; i < show; i++)
            {
                var g = armies[i]; var units = ArmyUnits(g.Id); var cm = Commanders.OfArmy(Root.Player, g.Id);
                var r = new Rect(x0 + i * (cw + gap), TopH + 12, cw, ch);
                bool on = g.Id == sel;
                UiStyle.Round(r, on ? new Color(UiStyle.Paper.r, UiStyle.Paper.g, UiStyle.Paper.b, 0.14f) : UiStyle.Raised, 8f);
                UiStyle.Ring(r, on ? UiStyle.Paper : (UiStyle.IsHover(r) ? UiStyle.Muted : UiStyle.Line), 8f);
                if (on) Fill(new Rect(r.x + 12, r.yMax - 3, r.width - 24, 2), UiStyle.Paper);   // the selected card is underlined too
                var pr = new Rect(r.x + 6, r.y + 6, 30, 30);
                UiStyle.Round(pr, UiStyle.Ink, 6f);
                Icons.Draw(new Rect(pr.x + 3, pr.y + 3, 24, 24), "general", cm != null ? 1f : 0.35f);
                if (cm != null)
                {
                    var bs = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, wordWrap = false, fontSize = 13, padding = new RectOffset(0, 0, 0, 0) }; bs.font = mono.font; bs.normal.textColor = UiStyle.Ink;
                    var bd = new Rect(pr.xMax - 18, pr.yMax - 12, 20, 13); UiStyle.Round(bd, UiStyle.Paper, 5f); GUI.Label(bd, cm.Level.ToString(), bs);
                }
                var ns = new GUIStyle(label) { fontSize = 14, fontStyle = FontStyle.Bold, wordWrap = false, padding = new RectOffset(0, 0, 0, 0) };
                GUI.Label(new Rect(r.x + 42, r.y + 3, r.width - 48, 18), UiStyle.Ellipsize(ArmyName(g), ns, r.width - 48), ns);
                float str, org; ArmyAverages(units, out str, out org);
                var ms = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, wordWrap = false, fontSize = 13, padding = new RectOffset(0, 0, 0, 0) }; ms.font = mono.font; ms.normal.textColor = Muted;
                Icons.Draw(new Rect(r.x + 42, r.y + 23, 14, 14), "division");
                GUI.Label(new Rect(r.x + 58, r.y + 21, 34, 18), units.Count.ToString(), ms);
                UiStyle.DrawBar(new Rect(r.x + 90, r.y + 26, r.width - 90 - 8, 8), org, org < 0.3f ? UiStyle.Danger : UiStyle.Paper);
                if (Btn(r, GUIContent.none, flat)) ArmyCardClick(g.Id);
                TipRoot(r, "<b>" + ArmyName(g) + "</b>\n" + Loc.T("ui_divisions_count") + ": " + units.Count + " · " + Loc.T("ui_organization") + " " + Mathf.RoundToInt(org * 100) + "%\n" + (cm != null ? cm.Name + " · " + Loc.T("ui_level") + " " + cm.Level : Loc.T("ui_no_commander")) + "\n" + Loc.T("ui_tip_army_card"));
            }
            if (armies.Count > show)
            {
                var more = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, wordWrap = false, fontSize = 14 }; more.font = mono.font; more.normal.textColor = Muted;
                GUI.Label(new Rect(x0 + show * (cw + gap), TopH + 12, 40, ch), "+" + (armies.Count - show), more);
            }
        }

        // ------------------------------------------------------------------ the army window
        bool SecHeader(ref float y, float w, string key, string title, string icon, bool draw)
        {
            bool open = !armySecClosed.Contains(key);
            var r = new Rect(0, y, w, 28);
            if (draw) { if (Btn(r, (open ? "▼ " : "► ") + title, sectionHead, icon)) ArmySectionToggle(key); }
            y += 32;
            return open;
        }

        static Rect Abs(Rect r, Vector2 origin) { return new Rect(r.x + origin.x, r.y + origin.y, r.width, r.height); }

        /// <summary>Lays the window content out (draw = false only measures) and returns its height. Positions are relative to the group the content is drawn in; `origin` = where that group is on the canvas (tooltips).</summary>
        float ArmyWindowContent(float w, int group, bool draw, Vector2 origin)
        {
            var sim = Root.Sim; var me = Root.Player; var rules = sim.Db.Rules;
            var g = DeleteGroupCommand.FindGroup(me, group); var units = ArmyUnits(group); var cm = Commanders.OfArmy(me, group);
            float y = 0f;
            // ---- Front
            if (SecHeader(ref y, w, "front", Loc.T("ui_aw_front"), "fronts", draw))
            {
                var dirs = ArmyDirections(group); var warDirs = ArmyDirections(group, true);
                bool attack = warDirs.Count > 0; foreach (var d in warDirs) if (d.Mode != 1) attack = false;
                float bw = (w - 8 - 16) / 3f;
                var create = new Rect(0, y, bw + 20, 30); var hold = new Rect(create.xMax + 8, y, bw - 14, 30); var att = new Rect(hold.xMax + 8, y, w - (hold.xMax + 8), 30);
                if (draw)
                {
                    if (Btn(create, Loc.T("ui_create_front") + " (F)", picking ? buttonOnC : buttonC, "fronts")) StartFrontPick();
                    TipRoot(Abs(create, origin), Loc.T("ui_tip_create_front"));
                    GUI.enabled = dirs.Count > 0;
                    if (Btn(hold, Loc.T("ui_hold"), dirs.Count > 0 && !attack ? buttonOnC : buttonC, "hold")) SetArmyMode(false);
                    GUI.enabled = warDirs.Count > 0;
                    if (Btn(att, Loc.T("ui_attack"), attack ? buttonOnC : buttonC, "attack")) SetArmyMode(true);
                    GUI.enabled = true;
                    TipRoot(Abs(hold, origin), dirs.Count > 0 ? Loc.T("ui_tip_hold") : Loc.T("ui_tip_need_front"));
                    TipRoot(Abs(att, origin), dirs.Count == 0 ? Loc.T("ui_tip_need_front") : (warDirs.Count == 0 ? Loc.T("ui_tip_attack_peace") : Loc.T("ui_tip_attack")));
                }
                y += 36;
                var ids = new List<int>(); foreach (var u in units) ids.Add(u.Id);
                var retreat = new RetreatCommand { CountryIndex = me.Index, UnitIds = ids };
                string retreatErr = ids.Count == 0 ? "no_units" : retreat.Validate(sim);
                var ret = new Rect(0, y, (w - 8) / 2f, 28); var cover = new Rect(ret.xMax + 8, y, w - ret.xMax - 8, 28);
                if (draw)
                {
                    GUI.enabled = retreatErr == null;
                    if (Btn(ret, Loc.T("ui_retreat"), buttonC, "retreat")) Root.Issue(retreat);
                    GUI.enabled = true;
                    TipRoot(Abs(ret, origin), retreatErr == null || retreatErr == "retreat_not_needed" || retreatErr == "no_units"
                        ? string.Format(Loc.T("ui_tip_retreat"), (int)System.Math.Round(rules.RetreatOrgThreshold * 100), rules.RetreatCutoffDays, rules.RetreatSiegeDays, rules.RetreatCooldownDays) + (retreatErr != null ? "\n" + Loc.T("err_" + retreatErr) : "")
                        : Loc.T("err_" + retreatErr));
                    if (Btn(cover, Loc.T("ui_auto_cover") + ": " + Loc.T(me.AutoCover ? "ui_on" : "ui_off"), me.AutoCover ? buttonOnC : buttonC)) ToggleAutoCover();
                    TipRoot(Abs(cover, origin), Loc.T("ui_tip_auto_cover"));
                }
                y += 34;
                string frontLine = ArmyFrontLine(group);
                if (draw) { var fr = new Rect(0, y, w, 22); GUI.Label(fr, UiStyle.Ellipsize(frontLine, small, w), small); TipRoot(Abs(fr, origin), frontLine); }
                y += 24;
                var worst = WorstSupplyDirection(group);
                if (worst != null)
                {
                    var fix = FixFor(worst.Tiles); int sup = StretchSupply.SuppliedCount(sim, me.Index, worst.Tiles);
                    string supLine = SupplyCoverText(sup, worst.Tiles.Count) + (sup == 0 ? ": " + Loc.T("ui_pick_no_supply") : "");
                    var sr = new Rect(0, y, w - 244, 26); var fb = new Rect(w - 238, y - 2, 238, 28);
                    if (draw)
                    {
                        GUI.Label(sr, UiStyle.Ellipsize(supLine, small, sr.width), small); TipRoot(Abs(sr, origin), supLine + "\n\n" + string.Format(Loc.T("ui_tip_line_supply"), sup, worst.Tiles.Count));
                        if (Btn(fb, FixButtonText(fix), buttonC)) BuildSupplyForArmy();
                        TipRoot(Abs(fb, origin), Loc.T("ui_fix_supply") + "\n\n" + FixTip(fix));
                    }
                    y += 30;
                }
                y += 4;
            }
            // ---- Train and reinforce
            if (SecHeader(ref y, w, "train", Loc.T("ui_aw_train"), "training", draw))
            {
                int trainingN = 0, longest = 0, belowFull = 0, reinfOn = 0; long menPerDay = 0; long perDay = Fx.FromDouble(rules.ReinforceStrengthPerDay);
                foreach (var u in units)
                {
                    if (u.TrainingDays > 0) { trainingN++; if (u.TrainingDays > longest) longest = u.TrainingDays; }
                    var st = Divisions.StatsOf(sim, u); if (u.Reinforce) reinfOn++;
                    if (u.Strength < st.MaxStrength && st.MaxStrength > 0) { belowFull++; long add = System.Math.Min(perDay, st.MaxStrength - u.Strength); menPerDay += st.Manpower * add / st.MaxStrength; }
                }
                float bw = (w - 16) / 3f;
                var train = new Rect(0, y, bw + 10, 30); var days = new Rect(train.xMax + 8, y, bw / 2 - 6, 30); var rein = new Rect(days.xMax + 8, y, w - days.xMax - 8, 30);
                bool allOn = units.Count > 0 && reinfOn == units.Count;
                if (draw)
                {
                    GUI.enabled = units.Count > 0;
                    if (Btn(train, trainingN > 0 ? Loc.T("ui_stop_training") : string.Format(Loc.T("ui_train_days"), trainDays), trainingN > 0 ? buttonOnC : buttonC, "training")) TrainArmy();
                    GUI.enabled = true;
                    TipRoot(Abs(train, origin), string.Format(Loc.T("ui_tip_train"), rules.TrainingMoneyPerDay, rules.TrainingManpowerPerDay, rules.TrainingExperienceCap));
                    if (Btn(days, trainDays + " " + Loc.T("ui_days"), buttonC)) trainDays = trainDays >= 60 ? 10 : (trainDays >= 30 ? 60 : 30);
                    TipRoot(Abs(days, origin), Loc.T("ui_tip_train_days"));
                    GUI.enabled = units.Count > 0;
                    if (Btn(rein, Loc.T("ui_reinforce") + ": " + Loc.T(allOn ? "ui_on" : "ui_off"), allOn ? buttonOnC : buttonC, "reinforce")) ToggleReinforce();
                    GUI.enabled = true;
                    TipRoot(Abs(rein, origin), Loc.T("ui_tip_reinforce"));
                }
                y += 36;
                long avgXp = 0; foreach (var u in units) avgXp += u.Experience; if (units.Count > 0) avgXp /= units.Count;
                string trainLine = trainingN > 0
                    ? string.Format(Loc.T("ui_training_progress"), trainingN, units.Count, longest, Fx.Format(trainingN * Fx.FromDouble(rules.TrainingMoneyPerDay), 0), trainingN * rules.TrainingManpowerPerDay)
                    : string.Format(Loc.T("ui_training_cost"), Fx.Format(units.Count * Fx.FromDouble(rules.TrainingMoneyPerDay), 0), units.Count * rules.TrainingManpowerPerDay, Fx.Format(avgXp, 0), rules.TrainingExperienceCap);
                string reinLine = string.Format(Loc.T("ui_reinforce_status"), reinfOn, units.Count, belowFull, menPerDay);
                if (draw)
                {
                    var tr = new Rect(0, y, w, 20); var rr = new Rect(0, y + 20, w, 20);
                    GUI.Label(tr, UiStyle.Ellipsize(trainLine, small, w), small); GUI.Label(rr, UiStyle.Ellipsize(reinLine, small, w), small);
                    TipRoot(Abs(tr, origin), trainLine); TipRoot(Abs(rr, origin), reinLine);
                }
                y += 46;
            }
            // ---- Plans and orders
            if (SecHeader(ref y, w, "plans", Loc.T("ui_aw_plans"), "attack", draw))
            {
                var dirs = ArmyDirections(group); int idx = 0;
                if (dirs.Count == 0) { if (draw) GUI.Label(new Rect(0, y, w, 22), "<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_aw_no_plans") + "</color>", small); y += 26; }
                foreach (var d in dirs)
                {
                    FrontState f = null; foreach (var ff in sim.State.Fronts) if (ff.Directions.Contains(d)) f = ff;
                    int divs = 0; foreach (var u in units) if (u.Direction == d.Id) divs++;
                    bool war = f != null && sim.AtWar(f.Owner, f.Enemy);
                    string line = (f != null ? Loc.T(sim.State.Countries[f.Enemy].Tag) : "?") + " · " + d.Tiles.Count + " " + Loc.T("ui_tiles") + " · " + divs + " " + Loc.T("ui_divisions_short") + " · " + Loc.T(d.Mode == 1 ? "ui_attack" : "ui_hold");
                    var lr = new Rect(0, y, w - 150, 26); var hb = new Rect(w - 144, y, 68, 26); var ab = new Rect(w - 72, y, 72, 26); int di = idx++;
                    if (draw)
                    {
                        GUI.Label(lr, UiStyle.Ellipsize(line, small, lr.width), small); TipRoot(Abs(lr, origin), line);
                        if (Btn(hb, Loc.T("ui_hold"), d.Mode == 0 ? buttonOnC : buttonC)) SetDirectionMode(di, false);
                        GUI.enabled = war;
                        if (Btn(ab, Loc.T("ui_attack"), d.Mode == 1 ? buttonOnC : buttonC)) SetDirectionMode(di, true);
                        GUI.enabled = true;
                        TipRoot(Abs(ab, origin), war ? Loc.T("ui_tip_attack") : Loc.T("ui_tip_attack_peace"));
                    }
                    y += 30;
                }
                int manual = 0, walking = 0; foreach (var u in units) { if (u.Pinned && u.Direction == 0 && u.Path.Count > 0) manual++; if (u.Path.Count > 0) walking++; }
                if (draw) GUI.Label(new Rect(0, y, w, 22), "<color=" + UiStyle.HexMuted + ">" + string.Format(Loc.T("ui_aw_orders"), manual, walking, units.Count) + "</color>", small);
                y += 28;
            }
            // ---- General
            if (SecHeader(ref y, w, "general", Loc.T("ui_aw_general"), "general", draw))
            {
                // three stacked lines beside the portrait (name, command limit, traits); each line is as tall as its style needs, so the trait
                // line never runs into the limit line above it (week 2, item 3: it did with the fixed 22 / 18 px steps, at both resolutions, EN and RU)
                float tw = w - 66;
                string line1 = cm == null ? "<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_commander") + "</color>" : "<b>" + cm.Name + "</b> · " + Loc.T(cm.Level >= 5 ? "ui_rank_general" : (cm.Level >= 3 ? "ui_rank_lieutenant" : "ui_rank_major")) + " · " + Loc.T("ui_level") + " " + cm.Level;
                int lim = cm != null ? Commanders.DivisionLimit(sim, cm) : 0;
                string line2 = cm == null ? Loc.T("ui_aw_no_limit") : Loc.T("ui_command_limit") + ": <b>" + units.Count + " / " + lim + "</b>";
                var tb = new StringBuilder(); if (cm != null) foreach (var t in cm.Traits) { if (tb.Length > 0) tb.Append(", "); tb.Append(Loc.T(t)); }
                string line3 = cm == null ? "" : (tb.Length > 0 ? tb.ToString() : Loc.T("ui_no_traits"));
                float h1 = Mathf.Max(20f, label.CalcHeight(new GUIContent(line1), tw)), h2 = Mathf.Max(18f, small.CalcHeight(new GUIContent(line2), tw)), h3 = line3.Length > 0 ? Mathf.Max(18f, small.CalcHeight(new GUIContent(line3), tw)) : 0f;
                float y2 = y + h1 + 1f, y3 = y2 + h2 + 1f;
                if (draw)
                {
                    var pr = new Rect(0, y, 56, 56); DrawPortrait(pr, cm); TipRoot(Abs(pr, origin), cm != null ? CommanderTip(cm) : Loc.T("ui_tip_no_general"));
                    GUI.Label(new Rect(66, y, tw, h1), line1, label);
                    GUI.Label(new Rect(66, y2, tw, h2), line2, small);
                    if (h3 > 0f) GUI.Label(new Rect(66, y3, tw, h3), line3, small);
                }
                y += Mathf.Max(62f, y3 + h3 - y + 6f);
                var free = new List<CommanderState>(); foreach (var m in me.Commanders) if (m.AssignedArmy == 0) free.Add(m);
                var assign = new Rect(0, y, (w - 8) / 2f, 28); var remove = new Rect(assign.xMax + 8, y, w - assign.xMax - 8, 28);
                if (draw)
                {
                    if (Btn(assign, Loc.T(cm == null ? "ui_assign_general" : "ui_change_general") + (generalList ? " ▲" : " ▼"), generalList ? buttonOnC : buttonC, "general")) generalList = !generalList;
                    TipRoot(Abs(assign, origin), Loc.T("ui_tip_assign_general"));
                    GUI.enabled = cm != null;
                    if (Btn(remove, Loc.T("ui_unassign_commander"), buttonC)) AssignGeneral(0);
                    GUI.enabled = true;
                    TipRoot(Abs(remove, origin), Loc.T("ui_tip_remove_general"));
                }
                y += 34;
                if (generalList)
                {
                    if (free.Count == 0 && draw) GUI.Label(new Rect(0, y, w, 22), "<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_free_commanders") + "</color>", small);
                    if (free.Count == 0) y += 26;
                    foreach (var m in free)
                    {
                        var rr = new Rect(0, y, w, 30);
                        if (draw) { if (Btn(rr, CommanderText(m), button)) AssignGeneral(m.Id); TipRoot(Abs(rr, origin), CommanderTip(m)); }
                        y += 33;
                    }
                }
                y += 2;
            }
            // ---- Divisions
            if (SecHeader(ref y, w, "divs", Loc.T("ui_aw_divisions") + " (" + units.Count + ")", "division", draw))
            {
                var sorted = new List<UnitState>(units); sorted.Sort((a, b) => a.Id.CompareTo(b.Id));
                foreach (var u in sorted)
                {
                    var st = Divisions.StatsOf(sim, u);
                    string tname = ""; foreach (var t in me.Templates) if (t.Id == u.TemplateId) tname = t.Name;
                    float sf = st.MaxStrength > 0 ? u.Strength / (float)st.MaxStrength : 0f, of = st.MaxOrganization > 0 ? u.Organization / (float)st.MaxOrganization : 0f;
                    var rr = new Rect(0, y, w, 26); var db = new Rect(w - 96, y, 96, 26);
                    if (draw)
                    {
                        GUI.Label(new Rect(0, y, w - 310, 26), UiStyle.Ellipsize("#" + u.Id + " " + tname, small, w - 310), small);
                        var ms = new GUIStyle(small) { wordWrap = false, fontSize = 13 }; ms.font = mono.font; ms.normal.textColor = UiStyle.Paper;
                        GUI.Label(new Rect(w - 300, y, 200, 26), Loc.T("ui_str_short") + " " + Mathf.RoundToInt(sf * 100) + "%  " + Loc.T("ui_org_short") + " " + Mathf.RoundToInt(of * 100) + "%" + (u.Supplied ? "" : "  <color=" + UiStyle.HexWarn + ">!</color>"), ms);
                        string err = new DisbandUnitsCommand { CountryIndex = me.Index, UnitIds = new List<int> { u.Id } }.Validate(sim);
                        GUI.enabled = err == null;
                        bool armed = armedDisband == u.Id;
                        if (Btn(db, armed ? Loc.T("ui_aw_sure") : Loc.T("ui_disband"), armed ? buttonOnC : buttonC, "disband")) { if (armed) { armedDisband = 0; Root.Issue(new DisbandUnitsCommand { CountryIndex = me.Index, UnitIds = new List<int> { u.Id } }); } else armedDisband = u.Id; }
                        GUI.enabled = true;
                        TipRoot(Abs(db, origin), Loc.T("ui_tip_disband") + (err != null ? "\n" + Loc.T("err_" + err) : ""));
                        TipRoot(Abs(rr, origin), (u.Supplied ? "" : Loc.T("ui_aw_unsupplied") + "\n") + tname);
                    }
                    y += 28;
                }
                var all = new Rect(0, y, w, 28);
                string allErr = units.Count == 0 ? "no_units" : new DisbandUnitsCommand { CountryIndex = me.Index, UnitIds = units.ConvertAll(x => x.Id) }.Validate(sim);
                if (draw)
                {
                    GUI.enabled = allErr == null;
                    if (Btn(all, Loc.T("ui_disband") + " · " + ArmyName(g), disbandGroup == group ? buttonOnC : buttonC, "disband")) { disbandGroup = disbandGroup == group ? 0 : group; if (disbandGroup != 0) panel = Panel.None; }
                    GUI.enabled = true;
                    TipRoot(Abs(all, origin), Loc.T("ui_tip_disband") + (allErr != null ? "\n" + Loc.T("err_" + allErr) : ""));
                }
                y += 34;
            }
            return y;
        }

        /// <summary>The window above the army panel: same width, as tall as its content needs (at most what the screen leaves), a mouse wheel scrolls it, X or Esc closes it.</summary>
        void DrawArmyWindow(float W, float H, Rect panelRect, int group)
        {
            if (!armyWindowOpen) return;
            var g = DeleteGroupCommand.FindGroup(Root.Player, group);
            if (g == null) { armyWindowOpen = false; return; }
            float titleH = 34f, pad = 10f, w = panelRect.width;
            float measured = ArmyWindowContent(w - pad * 2 - 12, group, false, Vector2.zero);
            float maxH = Mathf.Max(160f, panelRect.y - TopH - 64f);
            float h = Mathf.Min(measured + titleH + pad * 2, maxH);
            var r = new Rect(panelRect.x, panelRect.y - 8 - h, w, h);
            Area(r); tipBounds = r; armyWindowRect = r;
            GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 70, 26), "<b>" + ArmyName(g) + "</b> · " + Loc.T("ui_army_window"), h2);
            var close = new Rect(r.xMax - 36, r.y + 6, 28, 26);
            if (Btn(close, "×", buttonC)) armyWindowOpen = false;
            TipRoot(close, Loc.T("ui_aw_close"));
            var view = new Rect(r.x + pad, r.y + titleH, r.width - pad * 2, r.height - titleH - pad);
            float maxScroll = Mathf.Max(0f, measured - view.height);
            var ev = Event.current;
            if (ev.type == EventType.ScrollWheel && view.Contains(ev.mousePosition)) { armyWinScroll.y = Mathf.Clamp(armyWinScroll.y + ev.delta.y * 24f, 0f, maxScroll); ev.Use(); }
            armyWinScroll.y = Mathf.Clamp(armyWinScroll.y, 0f, maxScroll);
            GUI.BeginGroup(view);
            GUI.BeginGroup(new Rect(0, -armyWinScroll.y, view.width, measured + 4));
            ArmyWindowContent(view.width - (maxScroll > 0 ? 12 : 0), group, true, new Vector2(view.x, view.y - armyWinScroll.y));
            GUI.EndGroup();
            GUI.EndGroup();
            if (maxScroll > 0f)
            {
                var track = new Rect(view.xMax - 8, view.y, 6, view.height);
                UiStyle.Round(track, UiStyle.Ink, 3f);
                float th = Mathf.Max(24f, track.height * view.height / measured);
                UiStyle.Round(new Rect(track.x, track.y + (track.height - th) * (armyWinScroll.y / maxScroll), 6, th), UiStyle.LineStrong, 3f);
            }
        }
    }
}
