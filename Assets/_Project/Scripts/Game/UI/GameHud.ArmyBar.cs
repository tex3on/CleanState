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
        const float ArmyBarH = 246f;
        bool naming, generalList, frontList;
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

        /// <summary>"Create front": opens the list of neighbouring countries (and enemies); picking one starts the border pick on the map.</summary>
        public void StartFrontPick()
        {
            generalList = false; naming = false;
            if (FrontCandidates().Count == 0) { Toast(Loc.T("ui_no_war_front")); return; }
            frontList = !frontList;
        }

        /// <summary>Neighbouring countries (shared border) plus every country we already have a front against, by country index.</summary>
        public List<int> FrontCandidates()
        {
            var sim = Root.Sim; var s = sim.State; int me = Root.Player.Index;
            var set = new SortedSet<int>(DiplomacySystem.Neighbors(sim, me));
            foreach (var f in s.Fronts) if (f.Owner == me) set.Add(f.Enemy);
            var list = new List<int>(); foreach (int c in set) if (s.Countries[c].Alive) list.Add(c);
            return list;
        }

        /// <summary>Makes sure a front against the country exists (a standing front in peace) and starts the border pick for it.</summary>
        public bool PickFrontCountry(int country)
        {
            if (!CreateStandingFront(country, true)) return false;
            frontList = false;
            Root.PickTile = tile => CreateFrontAt(tile, country);
            return true;
        }

        /// <summary>A standing front against a neighbour (kept in peace). An already existing front counts as success when quiet.</summary>
        public bool CreateStandingFront(int country, bool quiet = false)
        {
            var me = Root.Player;
            if (FrontSystem.FindFront(Root.Sim, me.Index, country) != null) return quiet;
            bool ok = Root.Issue(new CreateStandingFrontCommand { CountryIndex = me.Index, Neighbour = country });
            if (ok) Toast(string.Format(Loc.T("ui_standing_created"), Loc.T(Root.Sim.State.Countries[country].Tag)));
            return ok;
        }

        public bool ToggleAutoCover() { return Root.Issue(new SetAutoCoverCommand { CountryIndex = Root.Player.Index, On = !Root.Player.AutoCover }); }

        /// <summary>Makes a direction on the border section nearest to `tile` (within 3 tiles) and gives that front to the selected army. Starts on Hold.</summary>
        public bool CreateFrontAt(int tile, int onlyEnemy = -1)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            int group = CurrentArmyGroup();
            if (group == 0 || tile < 0) { Toast(Loc.T("ui_pick_border_err")); return false; }
            FrontSystem.EnsureFresh(sim);
            FrontState bf = null; int bt = -1, bd = int.MaxValue;
            foreach (var f in s.Fronts)
            {
                if (f.Owner != me.Index || (onlyEnemy >= 0 && f.Enemy != onlyEnemy)) continue;
                HashSet<int> border; if (!sim.Cache.BorderOf.TryGetValue(f.Id, out border)) continue;
                foreach (int t in border) { int d = sim.Graph.Distance(t, tile); if (d < bd || (d == bd && t < bt)) { bd = d; bt = t; bf = f; } }
            }
            if (bf == null || bd > 3) { Toast(Loc.T("ui_pick_border_err")); return false; }
            var bset = sim.Cache.BorderOf[bf.Id];
            var tiles = new List<int> { bt };
            for (int i = 0; i < tiles.Count && tiles.Count < dirWidth; i++)
                for (int d = 0; d < TileGraph.MaxDegree && tiles.Count < dirWidth; d++)
                {
                    int nb = sim.Graph.Neighbor(tiles[i], d);
                    if (nb >= 0 && bset.Contains(nb) && !tiles.Contains(nb)) tiles.Add(nb);
                }
            int clickedRegion = s.Tiles[tile].Region;
            int target = clickedRegion >= 0 && s.Regions[clickedRegion].Controller == bf.Enemy ? clickedRegion : FrontSystem.MostCommonEnemyRegion(sim, bf, tiles);
            var g = DeleteGroupCommand.FindGroup(me, group);
            if (!Root.Issue(new CreateDirectionCommand { CountryIndex = me.Index, Front = bf.Id, Tiles = tiles, TargetRegion = target, Name = g != null ? g.Name : "", Mode = 0 })) return false;
            bool ok = Root.Issue(new SetFrontGroupCommand { CountryIndex = me.Index, Front = bf.Id, GroupId = group });
            if (ok) Toast(string.Format(Loc.T("ui_front_created"), g != null ? g.Name : "", Loc.T(s.Countries[bf.Enemy].Tag)));
            return ok;
        }

        /// <summary>Directions of the fronts that are given to this army (warOnly: only fronts we are at war on; in peace Attack is not possible).</summary>
        List<DirectionState> ArmyDirections(int group, bool warOnly = false)
        {
            var list = new List<DirectionState>();
            foreach (var f in Root.Sim.State.Fronts)
                if (f.Owner == Root.Player.Index && f.Group == group && (!warOnly || Root.Sim.AtWar(f.Owner, f.Enemy))) list.AddRange(f.Directions);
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
            float x0 = SideX + 430 + 12, x1 = W - 560 - 12;
            float w = Mathf.Clamp(x1 - x0, 560f, 660f), x = x0 + Mathf.Max(0f, (x1 - x0 - w) / 2f);
            float y = H - ArmyBarH - 8;

            if (showPanel) DrawArmyPanel(new Rect(x, y, w, ArmyBarH), group);
            else { generalList = false; }
            if (CanFormArmy(group) && !generalList)
            {
                float by = (showPanel ? y : H) - 8 - 40;
                DrawFormArmy(new Rect(x + w / 2 - 120, by, 240, 40), x, w);
            }
            else naming = false;
            if (generalList && showPanel) DrawGeneralList(new Rect(x, y - 8, w, 0), group);
            if (!showPanel) frontList = false;
            if (frontList && showPanel) DrawFrontCountryList(new Rect(x, y - 8, w, 0));
            if (Root.PickTile != null)
            {
                var r = Area(new Rect(Screen.width / scale / 2 - 270, TopH + 10, 540, 38));
                GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 24), Loc.T("ui_pick_border_banner"), small);
            }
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
            GUI.Label(new Rect(r.x + 82, r.y + 8, r.width - 300, 26), g != null ? g.Name : "?", nameSt);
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
            GUI.Label(new Rect(bx, r.y + 6, 204, 22), Loc.T("ui_divisions_count") + ": <b>" + units.Count + "</b>", label);
            DrawBar(new Rect(bx, r.y + 32, 204, 16), Loc.T("ui_strength"), strF, Loc.T("ui_tip_army_strength"));
            DrawBar(new Rect(bx, r.y + 52, 204, 16), Loc.T("ui_organization"), orgF, Loc.T("ui_tip_army_org"));

            // buttons
            float bw = (r.width - 24 - 16) / 3f, by = r.y + 80;
            var dirs = ArmyDirections(group);
            // 1. create front
            var front = new Rect(r.x + 12, by, bw, 30);
            bool picking = Root.PickTile != null;
            if (Btn(front, Loc.T("ui_create_front"), picking ? buttonOnC : buttonC)) { if (picking) Root.PickTile = null; else StartFrontPick(); }
            TipRoot(front, Loc.T("ui_tip_create_front"));
            // 2. hold / attack
            var warDirs = ArmyDirections(group, true);
            bool attack = warDirs.Count > 0; foreach (var d in warDirs) if (d.Mode != 1) attack = false;
            var hold = new Rect(front.xMax + 8, by, bw / 2 - 2, 30); var att = new Rect(hold.xMax + 4, by, bw / 2 - 2, 30);
            GUI.enabled = dirs.Count > 0;
            if (Btn(hold, Loc.T("ui_hold"), dirs.Count > 0 && !attack ? buttonOnC : buttonC)) SetArmyMode(false);
            GUI.enabled = warDirs.Count > 0;   // in peace Attack is off (the tooltip says why)
            if (Btn(att, Loc.T("ui_attack"), attack ? buttonOnC : buttonC)) SetArmyMode(true);
            GUI.enabled = true;
            TipRoot(hold, dirs.Count > 0 ? Loc.T("ui_tip_hold") : Loc.T("ui_tip_need_front"));
            TipRoot(att, dirs.Count == 0 ? Loc.T("ui_tip_need_front") : (warDirs.Count == 0 ? Loc.T("ui_tip_attack_peace") : Loc.T("ui_tip_attack")));
            // 3. assign general
            var gen = new Rect(att.xMax + 8, by, bw, 30);
            if (Btn(gen, Loc.T(cm == null ? "ui_assign_general" : "ui_change_general") + " ▲", generalList ? buttonOnC : buttonC)) SetGeneralList(!generalList);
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
            if (Btn(train, trainingN > 0 ? Loc.T("ui_stop_training") : string.Format(Loc.T("ui_train_days"), trainDays), trainingN > 0 ? buttonOnC : buttonC)) TrainArmy();
            GUI.enabled = true;
            TipRoot(train, string.Format(Loc.T("ui_tip_train"), rules.TrainingMoneyPerDay, rules.TrainingManpowerPerDay, rules.TrainingExperienceCap));
            var days = new Rect(train.xMax + 8, by2, bw / 2 - 2, 30);
            if (Btn(days, trainDays + " " + Loc.T("ui_days"), buttonC)) trainDays = trainDays >= 60 ? 10 : (trainDays >= 30 ? 60 : 30);
            TipRoot(days, Loc.T("ui_tip_train_days"));
            var rein = new Rect(days.xMax + 12, by2, r.xMax - 12 - days.xMax - 12, 30);
            bool allOn = units.Count > 0 && reinfOn == units.Count;
            GUI.enabled = units.Count > 0;
            if (Btn(rein, Loc.T("ui_reinforce") + ": " + Loc.T(allOn ? "ui_on" : "ui_off"), allOn ? buttonOnC : buttonC)) ToggleReinforce();
            GUI.enabled = true;
            TipRoot(rein, Loc.T("ui_tip_reinforce"));

            // auto-cover borders (country policy)
            var cover = new Rect(r.x + 12, by2 + 72, r.width - 24, 28);
            if (Btn(cover, Loc.T("ui_auto_cover") + ": " + Loc.T(me.AutoCover ? "ui_on" : "ui_off"), me.AutoCover ? buttonOnC : buttonC)) ToggleAutoCover();
            TipRoot(cover, Loc.T("ui_tip_auto_cover"));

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
            var body = UiStyle.Muted;
            Fill(new Rect(inner.center.x - 9, inner.y + 7, 18, 18), body);                                  // head
            Fill(new Rect(inner.x + 8, inner.y + 28, inner.width - 16, inner.height - 28), body);          // shoulders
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

        /// <summary>Popup above the army panel: neighbouring countries to make a front against (a standing front when there is no war).</summary>
        void DrawFrontCountryList(Rect anchor)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            var list = FrontCandidates();
            float rowH = 30f, listH = Mathf.Min(list.Count, 6) * (rowH + 7) + 50;
            var r = Area(new Rect(anchor.x, anchor.y - listH, anchor.width, listH));
            tipBounds = r;
            GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 24), Loc.T("ui_pick_front_country"), h2);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 36, r.width - 20, r.height - 42));
            scrollGeneral = GUILayout.BeginScrollView(scrollGeneral);
            foreach (int c in list)
            {
                bool war = sim.AtWar(me.Index, c); var ex = FrontSystem.FindFront(sim, me.Index, c);
                string tag = war ? "<color=" + UiStyle.HexBad + ">" + Loc.T("ui_war_tag") + "</color>" : "<color=" + UiStyle.HexGood + ">" + Loc.T("ui_peace_tag") + "</color>";
                if (LBtn("<b>" + Loc.T(s.Countries[c].Tag) + "</b>   " + tag + (ex != null ? "   <color=" + UiStyle.HexMuted + ">" + Loc.T("ui_front") + " *</color>" : ""), buttonWrap, GUILayout.Height(rowH))) PickFrontCountry(c);
            }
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
