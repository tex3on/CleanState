using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Bottom-centre army control (HoI4-like, our own layout): "Form army" for a box selection, and the army panel for the selected army.
    // The panel shows only: name, general, number of divisions, average strength and organization, and the five commands.
    // No composition and no supply detail here (those live in Army > Divisions & Templates and in the supply overlay).
    // Every button calls a public method below; the autotest drives the same methods.
    public sealed partial class GameHud
    {
        const float ArmyBarH = 246f, SupplyRowH = 34f;

        /// <summary>Height of the army panel: one more row (supply of the front + the one-click button) while a front of the army has tiles without supply.</summary>
        float ArmyBarHeight(int group) { return ArmyBarH + (WorstSupplyDirection(group) != null ? SupplyRowH : 0f); }
        bool naming, generalList;
        int disbandGroup;   // army whose disband is waiting for the confirm click (0 = none)
        string armyName = "";
        Vector2 scrollGeneral;

        // ------------------------------------------------------------------ queries
        List<UnitState> ArmyUnits(int group)
        {
            var list = new List<UnitState>();
            if (group == 0) return list;
            int me = Root.Sim.State.PlayerCountry;
            foreach (var u in Root.Sim.State.Units) if (u.Owner == me && u.Group == group) list.Add(u);
            return list;
        }

        /// <summary>The army group of the selected divisions: all selected divisions must belong to the same group; 0 = none.</summary>
        public int CurrentArmyGroup()
        {
            if (Root == null || Root.Sim == null || Root.Player == null || Root.Units.Selected.Count == 0) return 0;
            int g = -1;
            foreach (int id in Root.Units.Selected)
            {
                UnitState u;
                if (!Root.Sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != Root.Player.Index) continue;
                if (g == -1) g = u.Group; else if (g != u.Group) return 0;
            }
            return g == -1 ? 0 : g;
        }

        /// <summary>"Form army" is offered when divisions are selected and they are not exactly one existing army.</summary>
        bool CanFormArmy(int currentGroup)
        {
            int own = 0;
            foreach (int id in Root.Units.Selected) { UnitState u; if (Root.Sim.Cache.UnitById.TryGetValue(id, out u) && u.Owner == Root.Player.Index) own++; }
            if (own == 0) return false;
            return currentGroup == 0 || ArmyUnits(currentGroup).Count != own;
        }

        string NextArmyName()
        {
            var me = Root.Player; int n = me.Groups.Count + 1;
            while (true)
            {
                string cand = string.Format(Loc.T("ui_army_default_name"), n);
                bool used = false; foreach (var g in me.Groups) if (g.Name == cand) used = true;
                if (!used) return cand;
                n++;
            }
        }

        // ------------------------------------------------------------------ actions (buttons and autotest)
        public bool FormArmy(string name)
        {
            var me = Root.Player;
            var ids = new List<int>();
            foreach (int id in Root.Units.Selected) { UnitState u; if (Root.Sim.Cache.UnitById.TryGetValue(id, out u) && u.Owner == me.Index) ids.Add(id); }
            if (ids.Count == 0) return false;
            if (string.IsNullOrEmpty(name)) name = NextArmyName();
            if (name.Length > 40) name = name.Substring(0, 40);
            if (!Root.Issue(new CreateGroupCommand { CountryIndex = me.Index, Name = name })) return false;
            int group = me.Groups[me.Groups.Count - 1].Id;
            bool ok = Root.Issue(new AssignGroupCommand { CountryIndex = me.Index, GroupId = group, UnitIds = ids });
            naming = false;
            Root.Units.Sync();
            Toast(string.Format(Loc.T("ui_army_formed"), name, ids.Count));
            return ok;
        }

        /// <summary>Selects every division of an army group and shows the camera on the first one.</summary>
        public void SelectArmy(int group)
        {
            var units = ArmyUnits(group);
            Root.Units.Selected.Clear();
            foreach (var u in units) Root.Units.Selected.Add(u.Id);
            Root.Units.Sync();
            if (units.Count > 0) Root.Cam.FocusOn(MapSpace.Center(Root.Sim.Graph, units[0].Tile));
        }

        public bool AssignGeneral(int commanderId)
        {
            var me = Root.Player; int group = CurrentArmyGroup();
            if (group == 0) return false;
            var old = Commanders.OfArmy(me, group);
            if (old != null && old.Id == commanderId) return true;
            if (old != null && !Root.Issue(new UnassignCommanderCommand { CountryIndex = me.Index, Commander = old.Id })) return false;
            if (commanderId == 0) { generalList = false; return true; }   // "remove general"
            if (!Root.Issue(new AssignCommanderCommand { CountryIndex = me.Index, Commander = commanderId, Army = group }))
            {
                if (old != null) Root.Issue(new AssignCommanderCommand { CountryIndex = me.Index, Commander = old.Id, Army = group });   // put the old one back
                return false;
            }
            generalList = false;
            return true;
        }

        public void SetGeneralList(bool open) { generalList = open; if (open) naming = false; }

        public void BeginNaming() { naming = true; generalList = false; armyName = NextArmyName(); }

        /// <summary>A standing front against a neighbour (kept in peace). An already existing front counts as success when quiet.</summary>
        public bool CreateStandingFront(int country, bool quiet = false)
        {
            var me = Root.Player;
            if (FrontSystem.FindFront(Root.Sim, me.Index, country) != null) return quiet;
            bool ok = Root.Issue(new CreateStandingFrontCommand { CountryIndex = me.Index, Neighbour = country });
            if (ok) Toast(string.Format(Loc.T("ui_standing_created"), Loc.T(Root.Sim.State.Countries[country].Tag)));
            return ok;
        }

        /// <summary>Directions of the fronts that are given to this army (warOnly: only fronts we are at war on; in peace Attack is not possible).</summary>
        List<DirectionState> ArmyDirections(int group, bool warOnly = false)
        {
            var list = new List<DirectionState>();
            foreach (var f in Root.Sim.State.Fronts)
                if (f.Owner == Root.Player.Index && (!warOnly || Root.Sim.AtWar(f.Owner, f.Enemy))) foreach (var d in f.Directions) if ((d.Group != 0 ? d.Group : f.Group) == group) list.Add(d);   // a stretch made for the army, or a front given to it as a whole
            return list;
        }

        /// <summary>Autotest helper: set the stance of ONE direction (by index in the army's direction list) so a front can show Hold and Attack side by side.</summary>
        public bool SetDirectionMode(int index, bool attack)
        {
            var dirs = ArmyDirections(CurrentArmyGroup());
            if (index < 0 || index >= dirs.Count) return false;
            return dirs[index].Mode == (attack ? 1 : 0) || Root.Issue(new SetDirectionModeCommand { CountryIndex = Root.Player.Index, Direction = dirs[index].Id, Mode = attack ? 1 : 0 });
        }

        public bool SetArmyMode(bool attack)
        {
            var me = Root.Player; bool ok = false;
            foreach (var d in ArmyDirections(CurrentArmyGroup(), attack))   // Attack only where there is a war
                if (d.Mode != (attack ? 1 : 0)) ok |= Root.Issue(new SetDirectionModeCommand { CountryIndex = me.Index, Direction = d.Id, Mode = attack ? 1 : 0 });
                else ok = true;
            return ok;
        }

        /// <summary>"Front: LAT border, 14 tiles, 4 divisions" for every neighbour the army holds a stretch against, joined by " · "; or the hint to create one.</summary>
        string ArmyFrontLine(int group)
        {
            var s = Root.Sim.State; var parts = new List<string>();
            var enemies = new List<int>(); var tiles = new Dictionary<int, int>(); var divs = new Dictionary<int, int>();
            var ids = new Dictionary<int, int>();   // direction id -> enemy
            foreach (var f in s.Fronts)
            {
                if (f.Owner != Root.Player.Index) continue;
                foreach (var d in f.Directions)
                {
                    if ((d.Group != 0 ? d.Group : f.Group) != group) continue;
                    if (!tiles.ContainsKey(f.Enemy)) { enemies.Add(f.Enemy); tiles[f.Enemy] = 0; divs[f.Enemy] = 0; }
                    tiles[f.Enemy] += d.Tiles.Count; ids[d.Id] = f.Enemy;
                }
            }
            if (enemies.Count == 0) return "<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_army_no_front") + "</color>";
            foreach (var u in s.Units) { int e; if (u.Owner == Root.Player.Index && u.Group == group && u.Direction != 0 && ids.TryGetValue(u.Direction, out e)) divs[e]++; }
            enemies.Sort();
            foreach (int e in enemies) parts.Add(string.Format(Loc.T("ui_army_front_line"), Loc.T(s.Countries[e].Tag), tiles[e], divs[e]));
            return string.Join(" · ", parts.ToArray());
        }

        bool Training(UnitState u) { return u.TrainingDays > 0; }

        /// <summary>Train all divisions of the army that can train now (own territory, not in battle); if some already train, stop them instead.</summary>
        public bool TrainArmy()
        {
            var sim = Root.Sim; var me = Root.Player; var rules = sim.Db.Rules;
            var units = ArmyUnits(CurrentArmyGroup());
            if (units.Count == 0) return false;
            var training = new List<int>();
            foreach (var u in units) if (Training(u)) training.Add(u.Id);
            if (training.Count > 0) return Root.Issue(new CancelTrainingCommand { CountryIndex = me.Index, UnitIds = training });
            long cap = Fx.FromDouble(rules.TrainingExperienceCap);
            var eligible = new List<int>();
            foreach (var u in units)
            {
                var t = sim.State.Tiles[u.Tile];
                if (u.BattleId == 0 && !CombatSystem.IsDefending(sim, u) && t.Owner == me.Index && t.Controller == me.Index && u.Experience < cap) eligible.Add(u.Id);
            }
            if (eligible.Count == 0)
            {
                var all = new List<int>(); foreach (var u in units) all.Add(u.Id);
                return Root.Issue(new TrainDivisionsCommand { CountryIndex = me.Index, UnitIds = all, Days = trainDays });   // reports the real reason
            }
            return Root.Issue(new TrainDivisionsCommand { CountryIndex = me.Index, UnitIds = eligible, Days = trainDays });
        }

        public bool ToggleReinforce()
        {
            var units = ArmyUnits(CurrentArmyGroup());
            if (units.Count == 0) return false;
            bool allOn = true; var ids = new List<int>();
            foreach (var u in units) { ids.Add(u.Id); if (!u.Reinforce) allOn = false; }
            return Root.Issue(new ReinforceCommand { CountryIndex = Root.Player.Index, UnitIds = ids, On = !allOn });
        }

        // ------------------------------------------------------------------ drawing
        void DrawArmyBar(float W, float H)
        {
            var me = Root.Player;
            int group = CurrentArmyGroup();
            bool showPanel = group != 0 && DeleteGroupCommand.FindGroup(me, group) != null;
            float x0 = SideX + LogW + 12, x1 = W - mapModesNow - 8 - 12;
            float w = Mathf.Clamp(x1 - x0, 548f, 660f), x = x0 + Mathf.Max(0f, (x1 - x0 - w) / 2f);
            float barH = showPanel ? ArmyBarHeight(group) : ArmyBarH;
            float y = H - barH - 8;

            if (showPanel) DrawArmyPanel(new Rect(x, y, w, barH), group);
            else { generalList = false; disbandGroup = 0; }
            if (showPanel && disbandGroup != 0 && disbandGroup != group) disbandGroup = 0;
            if (CanFormArmy(group) && !generalList)
            {
                float by = (showPanel ? y : H) - 8 - 40;
                DrawFormArmy(new Rect(x + w / 2 - 120, by, 240, 40), x, w);
            }
            else naming = false;
            if (generalList && showPanel) DrawGeneralList(new Rect(x, y - 8, w, 0), group);
            DrawBorderPickBanner(W);
        }

        void DrawFormArmy(Rect btn, float x, float w)
        {
            uiRects.Add(btn);
            UiStyle.Shadow(btn, 20f); UiStyle.Round(btn, UiStyle.Panel, 20f);   // opaque underlay: a floating button needs its own ground or cream text on the light map is unreadable
            int n = Root.Units.Selected.Count;
            if (Btn(btn, string.Format(Loc.T("ui_form_army"), n), buttonOnC)) { if (naming) naming = false; else BeginNaming(); }
            TipRoot(btn, Loc.T("ui_tip_form_army"));
            if (!naming) return;
            var pop = Area(new Rect(btn.center.x - 240, btn.y - 104, 480, 96));
            tipBounds = pop;
            GUI.Label(new Rect(pop.x + 14, pop.y + 8, pop.width - 28, 22), Loc.T("ui_army_name"), small);
            GUI.SetNextControlName(TextFieldName);
            armyName = UiStyle.TextField(new Rect(pop.x + 14, pop.y + 32, pop.width - 28, 28), armyName, 40, field);
            var ok = new Rect(pop.x + 14, pop.y + 64, 150, 26); var cancel = new Rect(pop.x + 172, pop.y + 64, 110, 26);
            bool enter = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
            if (Btn(ok, Loc.T("ui_create"), buttonOnC) || enter) FormArmy(armyName);
            if (Btn(cancel, Loc.T("ui_cancel"), buttonC)) naming = false;
        }

        void DrawArmyPanel(Rect r, int group)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player; var rules = sim.Db.Rules;
            var g = DeleteGroupCommand.FindGroup(me, group);
            var units = ArmyUnits(group);
            var cm = Commanders.OfArmy(me, group);
            Area(r); tipBounds = r;

            // header: portrait placeholder, name, general line
            var portrait = new Rect(r.x + 12, r.y + 10, 58, 58);
            DrawPortrait(portrait, cm);
            TipRoot(portrait, cm != null ? CommanderTip(cm) : Loc.T("ui_tip_no_general"));
            var nameSt = new GUIStyle(label) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = false };
            GUI.Label(new Rect(r.x + 82, r.y + 6, r.width - 300, 30), g != null ? g.Name : "?", nameSt);   // the badge on the left is the army portrait (general icon)
            string general = cm == null ? "<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_commander") + "</color>" : "<b>" + cm.Name + "</b> · " + Loc.T("ui_level") + " " + cm.Level;
            GUI.Label(new Rect(r.x + 82, r.y + 33, r.width - 300, 22), Loc.T("ui_general") + ": " + general, small);
            var traits = new StringBuilder();
            if (cm != null) foreach (var t in cm.Traits) { if (traits.Length > 0) traits.Append(", "); traits.Append(Loc.T(t)); }
            GUI.Label(new Rect(r.x + 82, r.y + 52, r.width - 300, 22), cm == null ? "" : (traits.Length > 0 ? traits.ToString() : Loc.T("ui_no_traits")), small);

            // right: number of divisions + average strength / organization bars
            long maxS = 0, haveS = 0, maxO = 0, haveO = 0;
            foreach (var u in units) { var st = Divisions.StatsOf(sim, u); maxS += st.MaxStrength; haveS += u.Strength; maxO += st.MaxOrganization; haveO += u.Organization; }
            float strF = maxS > 0 ? haveS / (float)maxS : 0f, orgF = maxO > 0 ? haveO / (float)maxO : 0f;
            float bx = r.xMax - 214;
            Icons.Draw(new Rect(bx, r.y + 7, 20, 20), "division");
            GUI.Label(new Rect(bx + 24, r.y + 6, 180, 22), Loc.T("ui_divisions_count") + ": <b>" + units.Count + "</b>", label);
            DrawBar(new Rect(bx, r.y + 32, 204, 16), Loc.T("ui_strength"), strF, Loc.T("ui_tip_army_strength"));
            DrawBar(new Rect(bx, r.y + 52, 204, 16), Loc.T("ui_organization"), orgF, Loc.T("ui_tip_army_org"));

            // buttons
            float bw = (r.width - 24 - 16) / 3f, by = r.y + 80;
            var dirs = ArmyDirections(group);
            // 1. create front
            float unit = (r.width - 24f - 20f) / 3.3f;   // Create front 1.0, Hold 0.65, Attack 0.65, general 1.0
            var front = new Rect(r.x + 12, by, unit, 30);
            if (Btn(front, Loc.T("ui_create_front") + " (F)", picking ? buttonOnC : buttonC, "fronts")) StartFrontPick();   // a second click leaves the mode
            TipRoot(front, Loc.T("ui_tip_create_front"));
            // 2. hold / attack
            var warDirs = ArmyDirections(group, true);
            bool attack = warDirs.Count > 0; foreach (var d in warDirs) if (d.Mode != 1) attack = false;
            var hold = new Rect(front.xMax + 8, by, unit * 0.65f, 30); var att = new Rect(hold.xMax + 4, by, unit * 0.65f, 30);
            GUI.enabled = dirs.Count > 0;
            if (Btn(hold, Loc.T("ui_hold"), dirs.Count > 0 && !attack ? buttonOnC : buttonC, "hold")) SetArmyMode(false);
            GUI.enabled = warDirs.Count > 0;   // in peace Attack is off (the tooltip says why)
            if (Btn(att, Loc.T("ui_attack"), attack ? buttonOnC : buttonC, "attack")) SetArmyMode(true);
            GUI.enabled = true;
            TipRoot(hold, dirs.Count > 0 ? Loc.T("ui_tip_hold") : Loc.T("ui_tip_need_front"));
            TipRoot(att, dirs.Count == 0 ? Loc.T("ui_tip_need_front") : (warDirs.Count == 0 ? Loc.T("ui_tip_attack_peace") : Loc.T("ui_tip_attack")));
            // 3. assign general
            var gen = new Rect(att.xMax + 8, by, r.xMax - 12 - (att.xMax + 8), 30);
            if (Btn(gen, Loc.T(cm == null ? "ui_assign_general" : "ui_change_general") + " ▲", generalList ? buttonOnC : buttonC, "general")) SetGeneralList(!generalList);
            TipRoot(gen, Loc.T("ui_tip_assign_general"));

            // 4. train (+ length) and 5. reinforce
            int trainingN = 0, longest = 0, belowFull = 0, reinfOn = 0; long menPerDay = 0;
            long perDay = Fx.FromDouble(rules.ReinforceStrengthPerDay);
            foreach (var u in units)
            {
                if (u.TrainingDays > 0) { trainingN++; if (u.TrainingDays > longest) longest = u.TrainingDays; }
                var st = Divisions.StatsOf(sim, u);
                if (u.Reinforce) reinfOn++;
                if (u.Strength < st.MaxStrength && st.MaxStrength > 0) { belowFull++; long add = System.Math.Min(perDay, st.MaxStrength - u.Strength); menPerDay += st.Manpower * add / st.MaxStrength; }
            }
            float by2 = by + 36;
            var train = new Rect(r.x + 12, by2, bw, 30);
            GUI.enabled = units.Count > 0;
            if (Btn(train, trainingN > 0 ? Loc.T("ui_stop_training") : string.Format(Loc.T("ui_train_days"), trainDays), trainingN > 0 ? buttonOnC : buttonC, "training")) TrainArmy();
            GUI.enabled = true;
            TipRoot(train, string.Format(Loc.T("ui_tip_train"), rules.TrainingMoneyPerDay, rules.TrainingManpowerPerDay, rules.TrainingExperienceCap));
            var days = new Rect(train.xMax + 8, by2, bw / 2 - 2, 30);
            if (Btn(days, trainDays + " " + Loc.T("ui_days"), buttonC)) trainDays = trainDays >= 60 ? 10 : (trainDays >= 30 ? 60 : 30);
            TipRoot(days, Loc.T("ui_tip_train_days"));
            var rein = new Rect(days.xMax + 12, by2, r.xMax - 12 - days.xMax - 12, 30);
            bool allOn = units.Count > 0 && reinfOn == units.Count;
            GUI.enabled = units.Count > 0;
            if (Btn(rein, Loc.T("ui_reinforce") + ": " + Loc.T(allOn ? "ui_on" : "ui_off"), allOn ? buttonOnC : buttonC, "reinforce")) ToggleReinforce();
            GUI.enabled = true;
            TipRoot(rein, Loc.T("ui_tip_reinforce"));

            // row 3: retreat, disband (confirm step), auto-cover borders (country policy)
            float row3 = by2 + 72, w3 = (r.width - 24 - 16) / 3f;
            var ids = new List<int>(); foreach (var u in units) ids.Add(u.Id);
            var retreat = new RetreatCommand { CountryIndex = me.Index, UnitIds = ids };
            string retreatErr = ids.Count == 0 ? "no_units" : retreat.Validate(sim);
            var retRect = new Rect(r.x + 12, row3, w3 - 20, 28);
            GUI.enabled = retreatErr == null;
            if (Btn(retRect, Loc.T("ui_retreat"), buttonC, "retreat")) Root.Issue(retreat);
            GUI.enabled = true;
            TipRoot(retRect, retreatErr == null || retreatErr == "retreat_not_needed" || retreatErr == "no_units"
                ? string.Format(Loc.T("ui_tip_retreat"), (int)System.Math.Round(rules.RetreatOrgThreshold * 100), rules.RetreatCutoffDays, rules.RetreatSiegeDays, rules.RetreatCooldownDays) + (retreatErr != null ? "\n" + Loc.T("err_" + retreatErr) : "")
                : Loc.T("err_" + retreatErr));
            var disb = new Rect(retRect.xMax + 8, row3, w3 - 20, 28);
            string disbandErr = ids.Count == 0 ? "no_units" : new DisbandUnitsCommand { CountryIndex = me.Index, UnitIds = ids }.Validate(sim);
            GUI.enabled = disbandErr == null;
            if (Btn(disb, Loc.T("ui_disband"), disbandGroup == group ? buttonOnC : buttonC, "disband")) { disbandGroup = disbandGroup == group ? 0 : group; if (disbandGroup != 0) panel = Panel.None; }   // first click: ask (the slide-out panel closes so the question stands on bare map)
            GUI.enabled = true;
            TipRoot(disb, Loc.T("ui_tip_disband") + (disbandErr != null ? "\n" + Loc.T("err_" + disbandErr) : ""));
            var cover = new Rect(disb.xMax + 8, row3, r.xMax - 12 - disb.xMax - 8, 28);
            if (Btn(cover, Loc.T("ui_auto_cover") + ": " + Loc.T(me.AutoCover ? "ui_on" : "ui_off"), me.AutoCover ? buttonOnC : buttonC)) ToggleAutoCover();
            TipRoot(cover, Loc.T("ui_tip_auto_cover"));

            // what the army holds: "Front: LAT border, 14 tiles, 4 divisions" (one entry per neighbour)
            var frontRect = new Rect(r.x + 12, cover.yMax + 6, r.width - 24, 22);
            string frontLine = ArmyFrontLine(group);
            GUI.Label(frontRect, UiStyle.Ellipsize(frontLine, small, frontRect.width), small);
            TipRoot(frontRect, frontLine);
            var worst = WorstSupplyDirection(group);   // a direction of this army with tiles that have no supply: its coverage and the one-click fix get a row of their own
            if (worst != null)
            {
                var fix = FixFor(worst.Tiles);
                int sup = StretchSupply.SuppliedCount(sim, me.Index, worst.Tiles);
                var supRect = new Rect(r.x + 12, frontRect.yMax + 6, r.width - 24 - 244, 24);
                string supLine = SupplyCoverText(sup, worst.Tiles.Count) + (sup == 0 ? ": " + Loc.T("ui_pick_no_supply") : "");
                GUI.Label(supRect, UiStyle.Ellipsize(supLine, small, supRect.width), small);
                TipRoot(supRect, supLine + "\n\n" + string.Format(Loc.T("ui_tip_line_supply"), sup, worst.Tiles.Count));
                var fixBtn = new Rect(r.xMax - 12 - 236, frontRect.yMax + 4, 236, 28);
                if (Btn(fixBtn, FixButtonText(fix), buttonC)) BuildSupplyForArmy();   // a click that cannot work says why in a toast
                TipRoot(fixBtn, Loc.T("ui_fix_supply") + "\n\n" + FixTip(fix));
            }

            // progress and cost lines
            long avgXp = 0; foreach (var u in units) avgXp += u.Experience; if (units.Count > 0) avgXp /= units.Count;
            string trainLine = trainingN > 0
                ? string.Format(Loc.T("ui_training_progress"), trainingN, units.Count, longest, Fx.Format(trainingN * Fx.FromDouble(rules.TrainingMoneyPerDay), 0), trainingN * rules.TrainingManpowerPerDay)
                : string.Format(Loc.T("ui_training_cost"), Fx.Format(units.Count * Fx.FromDouble(rules.TrainingMoneyPerDay), 0), units.Count * rules.TrainingManpowerPerDay, Fx.Format(avgXp, 0), rules.TrainingExperienceCap);
            string reinLine = string.Format(Loc.T("ui_reinforce_status"), reinfOn, units.Count, belowFull, menPerDay);
            // one line each, cut with an ellipsis; the full text is the tooltip (secondary info lives in tooltips)
            var trainRect = new Rect(r.x + 12, by2 + 33, r.width - 24, 20); var reinRect = new Rect(r.x + 12, by2 + 51, r.width - 24, 20);
            GUI.Label(trainRect, UiStyle.Ellipsize(trainLine, small, trainRect.width), small);
            GUI.Label(reinRect, UiStyle.Ellipsize(reinLine, small, reinRect.width), small);
            TipRoot(trainRect, trainLine); TipRoot(reinRect, reinLine);

            if (disbandGroup == group) DrawDisbandConfirm(r, disb, g != null ? g.Name : "?", ids);
        }

        /// <summary>First click of Disband (button and autotest): asks for the confirmation. False when the army cannot be disbanded now (at war, in battle, empty).</summary>
        public bool AskDisband()
        {
            int group = CurrentArmyGroup(); var ids = new List<int>();
            foreach (var u in ArmyUnits(group)) ids.Add(u.Id);
            if (group == 0 || ids.Count == 0 || new DisbandUnitsCommand { CountryIndex = Root.Player.Index, UnitIds = ids }.Validate(Root.Sim) != null) return false;
            disbandGroup = group; return true;
        }

        /// <summary>Second click: DisbandUnitsCommand for the army that was asked about.</summary>
        public bool ConfirmDisband()
        {
            int group = disbandGroup; disbandGroup = 0;
            var ids = new List<int>();
            foreach (var u in ArmyUnits(group)) ids.Add(u.Id);
            if (group == 0 || ids.Count == 0 || !Root.Issue(new DisbandUnitsCommand { CountryIndex = Root.Player.Index, UnitIds = ids })) return false;
            Root.Units.Selected.Clear(); Root.Units.Sync();
            return true;
        }

        public void SetLogPinned(bool pinned) { logPinned = pinned; }

        /// <summary>The confirm step of Disband: a small panel above the army panel; Disband really sends DisbandUnitsCommand, Cancel (or Esc, or another selection) drops it.</summary>
        void DrawDisbandConfirm(Rect panelRect, Rect disbandBtn, string armyName, List<int> ids)
        {
            var pop = Area(new Rect(Mathf.Min(disbandBtn.x, panelRect.xMax - 420f), panelRect.y - 96f, 420f, 88f));
            tipBounds = pop;
            GUI.Label(new Rect(pop.x + 14, pop.y + 8, pop.width - 28, 44), string.Format(Loc.T("ui_disband_confirm"), armyName, ids.Count), label);
            var yes = new Rect(pop.x + 14, pop.y + 54, 150, 26); var no = new Rect(pop.x + 172, pop.y + 54, 110, 26);
            if (Btn(yes, Loc.T("ui_disband"), buttonOnC, "disband")) ConfirmDisband();
            if (Btn(no, Loc.T("ui_cancel"), buttonC)) disbandGroup = 0;
        }

        void DrawBar(Rect r, string caption, float fraction, string tip)
        {
            float barW = r.width - 82 - 44;   // caption, bar, percent: the number sits beside the bar so it never has to be read over the fill
            UiStyle.DrawBar(new Rect(r.x + 82, r.y + 4, barW, r.height - 8), fraction, fraction < 0.3f ? UiStyle.Danger : UiStyle.Paper);
            var st = new GUIStyle(small) { fontSize = 13, wordWrap = false, padding = new RectOffset(0, 0, 0, 0), alignment = TextAnchor.MiddleLeft };
            GUI.Label(new Rect(r.x, r.y, 80, r.height), caption, st);
            var vs = new GUIStyle(st) { alignment = TextAnchor.MiddleRight }; vs.font = mono.font; vs.normal.textColor = UiStyle.Paper;
            GUI.Label(new Rect(r.xMax - 42, r.y, 42, r.height), Mathf.RoundToInt(fraction * 100) + "%", vs);
            TipRoot(r, tip);
        }

        /// <summary>Portrait placeholder: a head-and-shoulders pictogram with the level; an empty slot shows a plus.</summary>
        void DrawPortrait(Rect r, CommanderState cm)
        {
            UiStyle.Round(r, UiStyle.LineStrong, UiStyle.RadiusSmall);
            var inner = new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2);
            UiStyle.Round(inner, UiStyle.Ink, UiStyle.RadiusSmall - 1f);
            var st = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            if (cm == null)
            {
                st.fontSize = 30; st.normal.textColor = Muted;
                GUI.Label(inner, "+", st);
                return;
            }
            Icons.Draw(new Rect(inner.x + 6, inner.y + 3, inner.width - 12, inner.height - 12), "general");   // the general icon (peaked cap); the level badge stays
            var badge = new Rect(inner.xMax - 30, inner.yMax - 17, 30, 17);
            UiStyle.Round(badge, UiStyle.Paper, 8f);
            st.fontSize = 13; st.font = mono.font; st.normal.textColor = UiStyle.Ink;
            GUI.Label(badge, "L" + cm.Level, st);
        }

        string ModsText(CommanderState m)
        {
            var mods = Commanders.ModsOf(Root.Sim, m);
            var sb = new StringBuilder();
            AddModText(sb, mods.Attack, "ui_trait_attack"); AddModText(sb, mods.Defense, "ui_trait_defense");
            AddModText(sb, mods.OrgRecovery, "ui_trait_org"); AddModText(sb, mods.Trench, "ui_trait_trench"); AddModText(sb, mods.SupplyEfficiency, "ui_trait_supply");
            return sb.ToString();
        }

        static void AddModText(StringBuilder sb, long fx, string key)
        {
            if (fx == 0) return;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(Pct(fx / 1000.0)).Append(' ').Append(Loc.T(key));
        }

        /// <summary>Dropdown above the panel: free commanders with level, traits and what they give visible BEFORE choosing.</summary>
        void DrawGeneralList(Rect anchor, int group)
        {
            var me = Root.Player;
            var free = new List<CommanderState>();
            foreach (var m in me.Commanders) if (m.AssignedArmy == 0) free.Add(m);
            var cur = Commanders.OfArmy(me, group);
            int rows = free.Count + (cur != null ? 1 : 0); if (rows == 0) rows = 1;
            float rowH = 46f, listH = Mathf.Min(rows, 6) * (rowH + 3) + 44;
            var r = Area(new Rect(anchor.x, anchor.y - listH, anchor.width, listH));
            tipBounds = r;
            GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 24), Loc.T("ui_free_generals"), h2);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 36, r.width - 20, r.height - 42));
            scrollGeneral = GUILayout.BeginScrollView(scrollGeneral);
            if (cur != null)
            {
                if (LBtn(Loc.T("ui_unassign_commander") + ": " + cur.Name, buttonWrap, GUILayout.Height(rowH))) AssignGeneral(0);
                Tip(Loc.T("ui_tip_remove_general"));
            }
            foreach (var m in free)
            {
                string mods = ModsText(m);
                if (LBtn(CommanderText(m) + "\n<size=13><color=" + UiStyle.HexMuted + ">" + (mods.Length > 0 ? mods : Loc.T("ui_no_bonus")) + "</color></size>", buttonWrap, GUILayout.Height(rowH))) AssignGeneral(m.Id);
                Tip(CommanderTip(m));
            }
            if (free.Count == 0 && cur == null) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_free_commanders") + "</color>", wrap);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ the selection rectangle
        void DrawDragRect()
        {
            if (!Root.Dragging) return;
            Vector2 a = Root.DragFrom, b = Root.DragTo;
            float x0 = Mathf.Min(a.x, b.x) / scale, x1 = Mathf.Max(a.x, b.x) / scale;
            float y0 = (Screen.height - Mathf.Max(a.y, b.y)) / scale, y1 = (Screen.height - Mathf.Min(a.y, b.y)) / scale;
            var r = new Rect(x0, y0, x1 - x0, y1 - y0);
            Fill(r, new Color(UiStyle.Paper.r, UiStyle.Paper.g, UiStyle.Paper.b, 0.14f));   // neutral cream: yellow would read as a country colour on the map
            var edge = new Color(UiStyle.Paper.r, UiStyle.Paper.g, UiStyle.Paper.b, 0.95f);
            Fill(new Rect(r.x, r.y, r.width, 2), edge); Fill(new Rect(r.x, r.yMax - 2, r.width, 2), edge);
            Fill(new Rect(r.x, r.y, 2, r.height), edge); Fill(new Rect(r.xMax - 2, r.y, 2, r.height), edge);
        }
    }
}
