using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Army panel: "Divisions & Templates" (the division designer), "Doctrines" (disabled: planned), "Armies" (army groups, commanders,
    // training/reinforcement of the selected divisions, and the orders for fronts: directions, hold/attack, main operation).
    public sealed partial class GameHud
    {
        // division designer draft + armies tab state
        int draftId; string draftName = ""; readonly List<string> draftBat = new List<string>(); readonly List<string> draftSup = new List<string>();
        int dirWidth = 6; string newGroupName = "";
        int pickCommanderGroup = -1;
        int trainDays = 30;

        void DrawArmy()
        {
            var c = BeginPanel(Loc.T("ui_army"), 900);
            GUILayout.BeginArea(c);
            if (tabArmy == 1) tabArmy = 0;   // the Doctrines tab is disabled
            tabArmy = Tabs(tabArmy, new[] { Loc.T("ui_tab_divisions"), Loc.T("ui_doctrines"), Loc.T("ui_armies") },
                                    new[] { Loc.T("ui_tip_tab_divisions"), Loc.T("ui_planned"), Loc.T("ui_tip_tab_armies") }, new[] { true, false, true });
            GUILayout.Space(8);
            if (tabArmy == 0) ArmyDivisions(); else ArmyArmies();
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ division designer
        void LoadDraft(DivisionTemplate t)
        {
            draftId = t == null ? 0 : t.Id;
            draftName = t == null ? Loc.T("ui_new_template") : TemplateName(t);
            draftBat.Clear(); draftSup.Clear();
            if (t != null) { draftBat.AddRange(t.Battalions); draftSup.AddRange(t.Support); }
        }

        /// <summary>Rows of buttons (perRow per row); returns the index that was clicked or -1.</summary>
        int Grid(List<string> items, int perRow, float w)
        {
            int clicked = -1;
            for (int i = 0; i < items.Count; i += perRow)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + perRow && j < items.Count; j++)
                {
                    if (LBtn(Loc.T(items[j]), buttonC, GUILayout.Width(w))) clicked = j;
                    Tip(Loc.T("ui_click_remove"));
                }
                GUILayout.EndHorizontal();
            }
            return clicked;
        }

        // ------------------------------------------------------------------ the template editor: 1 pick, 2 add parts, live preview, save
        bool DraftDiffers(DivisionTemplate saved)
        {
            if (saved == null) return draftBat.Count > 0 || draftSup.Count > 0;
            return TemplateName(saved) != draftName || string.Join(",", saved.Battalions.ToArray()) != string.Join(",", draftBat.ToArray()) || string.Join(",", saved.Support.ToArray()) != string.Join(",", draftSup.ToArray());
        }

        /// <summary>One line of the live preview: label (with a tooltip), value, and the change against the saved template.</summary>
        void StatRow(string labelKey, string tipKey, string value, long delta, bool lowerIsBetter = false)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T(labelKey), small, GUILayout.Width(118));
            Tip(Loc.T(tipKey));
            string d = "";
            if (delta >= 50 || delta <= -50)
            {
                bool good = (delta > 0) != lowerIsBetter;
                d = "  <color=" + (good ? UiStyle.HexGood : UiStyle.HexBad) + ">(" + (delta > 0 ? "+" : "") + Fx.Format(delta, 1) + ")</color>";
            }
            GUILayout.Label("<b>" + value + "</b>" + d, wrap, GUILayout.Width(116));
            GUILayout.EndHorizontal();
        }

        string PartTip(UnitDef u)
        {
            var sb = new StringBuilder("<b>" + Loc.T(u.Id) + "</b>\n" + Loc.T("cat_" + u.Category));
            string catTip = Loc.T("ui_cat_tip_" + u.Category);
            if (catTip != "ui_cat_tip_" + u.Category) sb.Append(": ").Append(catTip);
            if (u.Support) sb.Append("\n").Append(SupportText(u));
            else
            {
                sb.Append("\n").Append(Loc.T("ui_atk")).Append(" ").Append(u.Attack).Append(" · ").Append(Loc.T("ui_def")).Append(" ").Append(u.Defense)
                  .Append(" · ").Append(Loc.T("ui_organization")).Append(" ").Append(u.MaxOrganization);
                foreach (var kv in u.BonusVs) sb.Append("\n").Append(string.Format(Loc.T("ui_strong_against"), Loc.T("cat_" + kv.Key), kv.Value));
            }
            sb.Append("\n").Append(Loc.T("ui_stat_manpower")).Append(": ").Append(u.Manpower);
            return sb.ToString();
        }

        void ArmyDivisions()
        {
            var sim = Root.Sim; var me = Root.Player; var rules = sim.Db.Rules;
            if (draftId == 0 && draftName.Length == 0 && me.Templates.Count > 0) LoadDraft(me.Templates[0]);   // never open the editor empty
            var saved = draftId != 0 ? Divisions.Find(me, draftId) : null;
            var draft = new DivisionTemplate { Id = draftId, Name = draftName, Battalions = new List<string>(draftBat), Support = new List<string>(draftSup) };
            var st = Divisions.Compute(sim.Db, draft);
            DivisionStats sst = saved != null ? Divisions.Compute(sim.Db, saved) : null;
            GUILayout.BeginHorizontal();

            // left: step 1, my templates
            GUILayout.BeginVertical(GUILayout.Width(240));
            GUILayout.Label("1. " + Loc.T("ui_step_pick"), h2);
            GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_step_pick_hint") + "</color>", wrap);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(118));
            foreach (var t in me.Templates)
            {
                int used = 0; foreach (var u in sim.State.Units) if (u.Owner == me.Index && u.TemplateId == t.Id) used++;
                if (LBtn((draftId == t.Id ? "▶ " : "") + TemplateName(t) + "  <color=" + UiStyle.HexMuted + ">×" + used + "</color>", draftId == t.Id ? buttonOn : button)) LoadDraft(t);
                Tip(Loc.T("ui_tip_template_row"));
            }
            GUILayout.EndScrollView();
            if (LBtn("+ " + Loc.T("ui_new_template"), button)) LoadDraft(null);
            Tip(Loc.T("ui_tip_new_template"));
            if (LBtn(Loc.T("ui_add_defaults"), button)) { Divisions.EnsureDefaults(sim, me); sim.Cache.InvalidateStats(); }
            Tip(Loc.T("ui_tip_defaults"));
            Section(Loc.T("ui_preview"));
            if (st.Valid)
            {
                StatRow("ui_atk_full", "ui_tip_stat_attack", Fx.Format(st.Attack, 1), sst != null ? st.Attack - sst.Attack : 0);
                StatRow("ui_def_full", "ui_tip_stat_defense", Fx.Format(st.Defense, 1), sst != null ? st.Defense - sst.Defense : 0);
                StatRow("ui_organization", "ui_tip_stat_org", Fx.Format(st.MaxOrganization, 0), sst != null ? st.MaxOrganization - sst.MaxOrganization : 0);
                StatRow("ui_strength", "ui_tip_stat_hp", Fx.Format(st.MaxStrength, 0), sst != null ? st.MaxStrength - sst.MaxStrength : 0);
                StatRow("ui_stat_speed", "ui_tip_stat_speed", Fx.Format(st.DaysPerHex, 1) + " " + Loc.T("ui_days_short"), sst != null ? st.DaysPerHex - sst.DaysPerHex : 0, true);
                StatRow("ui_stat_type", "ui_tip_stat_type", Loc.T("cat_" + st.Category), 0);
                StatRow("ui_stat_manpower", "ui_tip_stat_manpower", st.Manpower.ToString(), sst != null ? (st.Manpower - sst.Manpower) * Fx.One : 0, true);
                StatRow("ui_stat_production", "ui_tip_stat_production", Fx.Format(st.CostProduction, 0), sst != null ? st.CostProduction - sst.CostProduction : 0, true);
                StatRow("ui_stat_money", "ui_tip_stat_money", "$" + Fx.Format(st.CostMoney, 0), sst != null ? st.CostMoney - sst.CostMoney : 0, true);
                foreach (var kv in st.Resources) StatRow("ui_stat_resource", "ui_tip_stat_resource", Loc.T(kv.Key) + " " + Fx.Format(kv.Value, 1), 0);
            }
            else GUILayout.Label("<color=" + UiStyle.HexBad + ">" + Loc.T("err_tpl_no_battalions") + "</color>", wrap);
            GUILayout.EndVertical();

            GUILayout.Space(10);

            // right: the draft
            GUILayout.BeginVertical();
            scrollB = GUILayout.BeginScrollView(scrollB);
            GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_designer_hint") + "</color>", wrap);
            GUILayout.Label(Loc.T("ui_template_name"), small);
            GUI.SetNextControlName(TextFieldName);
            draftName = UiStyle.LayoutTextField(draftName, 40, field);

            GUILayout.Label("2. " + Loc.T("ui_battalions") + " " + draftBat.Count + "/" + rules.DivisionMaxBattalions + "  <color=" + UiStyle.HexMuted + ">(" + Loc.T("ui_click_remove") + ")</color>", h2);
            if (draftBat.Count == 0) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_parts_yet") + "</color>", wrap);
            int rm = Grid(draftBat, 3, 184); if (rm >= 0) draftBat.RemoveAt(rm);
            GUILayout.Label("3. " + Loc.T("ui_support") + " " + draftSup.Count + "/" + rules.DivisionMaxSupport + "  <color=" + UiStyle.HexMuted + ">(" + Loc.T("ui_optional") + ")</color>", h2);
            rm = Grid(draftSup, 3, 184); if (rm >= 0) draftSup.RemoveAt(rm);

            GUILayout.Label(Loc.T("ui_add_battalion") + "  <color=" + UiStyle.HexMuted + ">(" + Loc.T("ui_hover_for_details") + ")</color>", h2);
            foreach (var u in sim.Db.Units)
            {
                if (u.Support || !RecruitCommand.UnitAvailable(sim, me, u)) continue;
                GUI.enabled = draftBat.Count < rules.DivisionMaxBattalions;
                if (LBtn("+ " + Loc.T(u.Id) + "  <color=" + UiStyle.HexMuted + ">" + Loc.T("cat_" + u.Category) + " · " + Loc.T("ui_atk") + " " + u.Attack + " / " + Loc.T("ui_def") + " " + u.Defense + "</color>", button)) draftBat.Add(u.Id);
                Tip(GUI.enabled ? PartTip(u) : Loc.T("ui_part_limit"));
                GUI.enabled = true;
            }
            GUILayout.Label(Loc.T("ui_add_support"), h2);
            foreach (var u in sim.Db.Units)
            {
                if (!u.Support || !RecruitCommand.UnitAvailable(sim, me, u)) continue;
                GUI.enabled = draftSup.Count < rules.DivisionMaxSupport;
                if (LBtn("+ " + Loc.T(u.Id) + "  <color=" + UiStyle.HexMuted + ">" + SupportText(u) + "</color>", buttonWrap)) draftSup.Add(u.Id);
                Tip(GUI.enabled ? PartTip(u) : Loc.T("ui_part_limit"));
                GUI.enabled = true;
            }
            GUILayout.EndScrollView();

            // footer: save / delete and one line saying where you stand
            var save = new SaveTemplateCommand { CountryIndex = me.Index, TemplateId = draftId, Name = draftName, Battalions = new List<string>(draftBat), Support = new List<string>(draftSup) };
            string saveErr = save.Validate(sim);
            bool differs = DraftDiffers(saved);
            string status = saveErr != null ? "<color=" + UiStyle.HexBad + ">" + Loc.T("err_" + saveErr) + "</color>" : (differs ? "<color=" + UiStyle.HexWarn + ">" + Loc.T("ui_unsaved") + "</color>" : "<color=" + UiStyle.HexGood + ">" + Loc.T("ui_saved_state") + "</color>");
            GUILayout.Label(status, wrap);
            GUILayout.BeginHorizontal();
            GUI.enabled = saveErr == null && differs;
            if (LBtn(Loc.T("ui_save_template"), buttonC, GUILayout.Height(30))) { if (Root.Issue(save) && draftId == 0) LoadDraft(me.Templates[me.Templates.Count - 1]); }
            Tip(Loc.T("ui_tip_save_template"));
            GUI.enabled = true;
            if (draftId != 0)
            {
                var del = new DeleteTemplateCommand { CountryIndex = me.Index, TemplateId = draftId };
                string delErr = del.Validate(sim);
                GUI.enabled = delErr == null;
                if (LBtn(Loc.T("ui_delete"), buttonC, GUILayout.Height(30))) { if (Root.Issue(del)) LoadDraft(null); }
                Tip(delErr == null ? Loc.T("ui_tip_delete_template") : Loc.T("err_" + delErr));
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        static string SupportText(UnitDef u)
        {
            var sb = new StringBuilder();
            if (u.AddAttack != 0) sb.Append(Loc.T("ui_atk")).Append(" +").Append((int)(u.AddAttack * 100)).Append("%  ");
            if (u.AddDefense != 0) sb.Append(Loc.T("ui_def")).Append(" +").Append((int)(u.AddDefense * 100)).Append("%  ");
            if (u.AddOrganization != 0) sb.Append("org +").Append((int)(u.AddOrganization * 100)).Append("%  ");
            if (u.AddSpeed != 0) sb.Append(Loc.T("ui_speed")).Append(" +").Append((int)(u.AddSpeed * 100)).Append("%  ");
            if (u.AddTrench != 0) sb.Append(Loc.T("ui_trench")).Append(" +").Append((int)(u.AddTrench * 100)).Append("%");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ armies: groups, commanders, selected divisions, front orders
        string TraitLine(string id)
        {
            TraitDef t;
            if (!Root.Sim.Db.TraitById.TryGetValue(id, out t)) return Loc.T(id);
            var sb = new StringBuilder("<b>" + Loc.T(id) + "</b>");
            if (t.Attack != 0) sb.Append("\n").Append(Pct(t.Attack)).Append(" ").Append(Loc.T("ui_trait_attack"));
            if (t.Defense != 0) sb.Append("\n").Append(Pct(t.Defense)).Append(" ").Append(Loc.T("ui_trait_defense"));
            if (t.OrgRecovery != 0) sb.Append("\n").Append(Pct(t.OrgRecovery)).Append(" ").Append(Loc.T("ui_trait_org"));
            if (t.Trench != 0) sb.Append("\n").Append(Pct(t.Trench)).Append(" ").Append(Loc.T("ui_trait_trench"));
            if (t.SupplyEfficiency != 0) sb.Append("\n").Append(Pct(t.SupplyEfficiency)).Append(" ").Append(Loc.T("ui_trait_supply"));
            return sb.ToString();
        }

        string CommanderText(CommanderState m)
        {
            var traits = new StringBuilder();
            foreach (var t in m.Traits) { if (traits.Length > 0) traits.Append(", "); traits.Append(Loc.T(t)); }
            return "<b>" + m.Name + "</b> · " + Loc.T("ui_level") + " " + m.Level + (traits.Length > 0 ? " · " + traits : "");
        }

        string CommanderTip(CommanderState m)
        {
            var sb = new StringBuilder();
            int limit = Commanders.DivisionLimit(Root.Sim, m);
            sb.Append("<b>").Append(Loc.T(m.Level >= 5 ? "ui_rank_general" : (m.Level >= 3 ? "ui_rank_lieutenant" : "ui_rank_major"))).Append("</b> · ").Append(Loc.T("ui_command_limit")).Append(": ").Append(limit).Append("\n");
            sb.Append(Loc.T("ui_xp")).Append(": ").Append(Fx.Format(m.Xp, 0));
            foreach (var t in m.Traits) sb.Append("\n\n").Append(TraitLine(t));
            sb.Append("\n\n<color=" + UiStyle.HexMuted + ">").Append(string.Format(Loc.T("ui_tip_general_limit"), limit)).Append("</color>");
            return sb.ToString();
        }

        void ArmyArmies()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            GUILayout.Label(Loc.T("ui_fronts_hint"), wrap);
            GUILayout.BeginHorizontal();
            if (LBtn(Loc.T("ui_auto_cover") + ": " + Loc.T(me.AutoCover ? "ui_on" : "ui_off"), me.AutoCover ? buttonOnC : buttonC, GUILayout.Width(330))) ToggleAutoCover();
            Tip(Loc.T("ui_tip_auto_cover"));
            GUILayout.EndHorizontal();
            scrollF = GUILayout.BeginScrollView(scrollF);

            // army groups + their commanders
            Section(Loc.T("ui_groups"));
            if (me.Groups.Count == 0) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_groups") + "</color>", wrap);
            foreach (var g in me.Groups)
            {
                int n = 0; foreach (var u in s.Units) if (u.Owner == me.Index && u.Group == g.Id) n++;
                var cm = Commanders.OfArmy(me, g.Id);
                GUILayout.BeginHorizontal();
                GUILayout.Label("<b>" + g.Name + "</b>  <color=" + UiStyle.HexMuted + ">×" + n + "</color>", label, GUILayout.Width(236));
                if (LBtn(Loc.T("ui_select"), buttonC, GUILayout.Width(88))) SelectArmy(g.Id);
                Tip(Loc.T("ui_tip_select_army"));
                if (LBtn(Loc.T("ui_selected_in"), buttonC, GUILayout.Width(210))) Root.Issue(new AssignGroupCommand { CountryIndex = me.Index, GroupId = g.Id, UnitIds = new List<int>(Root.Units.Selected) });
                Tip(Loc.T("ui_tip_selected_in"));
                if (LBtn("X", buttonC, GUILayout.Width(36))) { Root.Issue(new DeleteGroupCommand { CountryIndex = me.Index, GroupId = g.Id }); GUILayout.EndHorizontal(); break; }
                Tip(Loc.T("ui_tip_delete_group"));
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T("ui_commander") + ": " + (cm == null ? "<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_commander") + "</color>" : CommanderText(cm)), label, GUILayout.Width(530));
                if (cm != null) Tip(CommanderTip(cm));
                if (cm != null && LBtn("general", Loc.T("ui_change_commander"), buttonC, GUILayout.Width(190))) pickCommanderGroup = pickCommanderGroup == g.Id ? -1 : g.Id;
                if (cm != null && LBtn(Loc.T("ui_unassign_commander"), buttonC, GUILayout.Width(110))) Root.Issue(new UnassignCommanderCommand { CountryIndex = me.Index, Commander = cm.Id });
                GUILayout.EndHorizontal();

                if (pickCommanderGroup == g.Id || cm == null)   // a group without a commander shows the free ones at once: Army > Armies > click = 3 clicks
                {
                    bool anyFree = false;
                    foreach (var m in me.Commanders)
                    {
                        if (m.AssignedArmy != 0 || (cm != null && m.Id == cm.Id)) continue;
                        anyFree = true;
                        if (LBtn(CommanderText(m), button)) { Root.Issue(new AssignCommanderCommand { CountryIndex = me.Index, Commander = m.Id, Army = g.Id }); pickCommanderGroup = -1; }
                        Tip(CommanderTip(m));
                    }
                    if (!anyFree) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_free_commanders") + "</color>", wrap);
                }
                GUILayout.Space(4);
            }
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName(TextFieldName);
            newGroupName = UiStyle.LayoutTextField(newGroupName, 30, field, GUILayout.Width(260));
            if (newGroupName.Length == 0) { var tr = GUILayoutUtility.GetLastRect(); GUI.Label(new Rect(tr.x + 10, tr.y + 3, tr.width - 14, tr.height - 4), Loc.T("ui_group_name_hint"), small); }
            if (LBtn("+ " + Loc.T("ui_new_group"), buttonC, GUILayout.Width(180)) && newGroupName.Length > 0)
            {
                // the divisions selected on the map move into the new group at once (form an army from a selection)
                if (Root.Issue(new CreateGroupCommand { CountryIndex = me.Index, Name = newGroupName }) && Root.Units.Selected.Count > 0 && me.Groups.Count > 0)
                    Root.Issue(new AssignGroupCommand { CountryIndex = me.Index, GroupId = me.Groups[me.Groups.Count - 1].Id, UnitIds = new List<int>(Root.Units.Selected) });
                newGroupName = "";
            }
            Tip(Loc.T("ui_tip_new_group"));
            if (LBtn(Loc.T("ui_release_selected"), buttonC)) Root.Issue(new ReleaseUnitsCommand { CountryIndex = me.Index, UnitIds = new List<int>(Root.Units.Selected) });
            Tip(Loc.T("ui_tip_release"));
            GUILayout.EndHorizontal();

            // selected divisions: training and reinforcement priority
            var sel = new List<int>(Root.Units.Selected);
            Section(string.Format(Loc.T("ui_selected_divisions"), sel.Count));
            if (sel.Count == 0) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_select_divisions_hint") + "</color>", wrap);
            GUILayout.BeginHorizontal();
            var train = new TrainDivisionsCommand { CountryIndex = me.Index, UnitIds = sel, Days = trainDays };
            string trainErr = sel.Count == 0 ? "no_units" : train.Validate(sim);
            GUI.enabled = trainErr == null;
            if (LBtn("training", string.Format(Loc.T("ui_train_days"), trainDays), buttonC, GUILayout.Width(190))) Root.Issue(train);
            Tip(trainErr == null ? string.Format(Loc.T("ui_tip_train"), sim.Db.Rules.TrainingMoneyPerDay, sim.Db.Rules.TrainingManpowerPerDay, sim.Db.Rules.TrainingExperienceCap) : Loc.T("err_" + trainErr));
            GUI.enabled = sel.Count > 0;
            if (LBtn("training", Loc.T("ui_cancel_training"), buttonC, GUILayout.Width(190))) Root.Issue(new CancelTrainingCommand { CountryIndex = me.Index, UnitIds = sel });
            bool allOn = sel.Count > 0;
            foreach (int id in sel) { UnitState u; if (sim.Cache.UnitById.TryGetValue(id, out u) && !u.Reinforce) { allOn = false; break; } }
            if (LBtn("reinforce", Loc.T("ui_reinforce_priority") + ": " + Loc.T(allOn ? "ui_on" : "ui_off"), allOn ? buttonOnC : buttonC, GUILayout.Width(250))) Root.Issue(new ReinforceCommand { CountryIndex = me.Index, UnitIds = sel, On = !allOn });
            Tip(Loc.T("ui_tip_reinforce"));
            // retreat mode: enabled only while at least one selected division meets a retreat condition and has a way home (the tooltip names the reason otherwise)
            var retreat = new RetreatCommand { CountryIndex = me.Index, UnitIds = sel };
            string retreatErr = sel.Count == 0 ? "no_units" : retreat.Validate(sim);
            GUI.enabled = retreatErr == null;
            if (LBtn("retreat", Loc.T("ui_retreat"), buttonC, GUILayout.Width(130))) Root.Issue(retreat);
            var rr = sim.Db.Rules;
            Tip(retreatErr == null || retreatErr == "retreat_not_needed" || retreatErr == "no_units"
                ? string.Format(Loc.T("ui_tip_retreat"), (int)System.Math.Round(rr.RetreatOrgThreshold * 100), rr.RetreatCutoffDays, rr.RetreatSiegeDays, rr.RetreatCooldownDays) + (retreatErr != null ? "\n" + Loc.T("err_" + retreatErr) : "")
                : Loc.T("err_" + retreatErr));
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            // commanders roster
            Section(Loc.T("ui_commanders") + "  <color=" + UiStyle.HexMuted + ">" + me.Commanders.Count + "</color>");
            foreach (var m in me.Commanders)
            {
                var grp = m.AssignedArmy != 0 ? DeleteGroupCommand.FindGroup(me, m.AssignedArmy) : null;
                GUILayout.Label(CommanderText(m) + "  <color=" + UiStyle.HexMuted + ">" + (grp != null ? "→ " + grp.Name : "(" + Loc.T("ui_free") + ")") + "</color>", label);
                Tip(CommanderTip(m));
            }

            // orders for the fronts live here (the Fronts button at the top is only a summary)
            Section(Loc.T("ui_front_orders"));
            var noFront = new List<int>();
            foreach (int nc in FrontCandidates()) if (FrontSystem.FindFront(sim, me.Index, nc) == null) noFront.Add(nc);
            if (noFront.Count > 0)
            {
                GUILayout.Label(Loc.T("ui_standing_front") + ":", small);
                GUILayout.BeginHorizontal();
                int shown = 0;
                foreach (int nc in noFront)
                {
                    if (shown++ == 4) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); shown = 1; }
                    if (LBtn("+ " + Loc.T(s.Countries[nc].Tag), buttonC, GUILayout.Width(170))) CreateStandingFront(nc);
                    Tip(Loc.T("ui_tip_create_front"));
                }
                GUILayout.EndHorizontal();
            }
            bool any = false;
            foreach (var f in s.Fronts)
            {
                if (f.Owner != me.Index) continue;
                any = true;
                FrontControls(f);
            }
            if (!any) GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_no_fronts") + "</color>", wrap);
            GUILayout.EndScrollView();
        }

        void FrontControls(FrontState f)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            HashSet<int> border; sim.Cache.BorderOf.TryGetValue(f.Id, out border);
            bool atWar = sim.AtWar(f.Owner, f.Enemy);
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>" + Loc.T("ui_front") + ": " + Loc.T(s.Countries[f.Enemy].Tag) + "</b>  <color=" + UiStyle.HexMuted + ">" + (border == null ? 0 : border.Count) + " hex</color>  " + (atWar ? "<color=" + UiStyle.HexBad + ">" + Loc.T("ui_war_tag") + "</color>" : "<color=" + UiStyle.HexGood + ">" + Loc.T("ui_peace_tag") + "</color>"), label, GUILayout.Width(430));
            if (f.Standing && LBtn(Loc.T("ui_remove_standing"), buttonC, GUILayout.Width(220))) { Root.Issue(new RemoveStandingFrontCommand { CountryIndex = me.Index, Neighbour = f.Enemy }); GUILayout.EndHorizontal(); return; }
            if (f.Standing) Tip(Loc.T("ui_tip_remove_standing"));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            var grp = DeleteGroupCommand.FindGroup(me, f.Group);
            if (LBtn(Loc.T("ui_group") + ": " + (grp == null ? "—" : grp.Name), button, GUILayout.Width(300)))
            {
                int next = 0;
                if (me.Groups.Count > 0) { int idx = me.Groups.FindIndex(g => g.Id == f.Group); next = idx + 1 < me.Groups.Count ? me.Groups[idx + 1].Id : 0; if (idx < 0) next = me.Groups[0].Id; }
                Root.Issue(new SetFrontGroupCommand { CountryIndex = me.Index, Front = f.Id, GroupId = next });
            }
            Tip(Loc.T("ui_tip_front_group"));
            if (LBtn(Loc.T("ui_auto_directions"), buttonC, GUILayout.Width(220))) Root.Issue(new AutoDirectionsCommand { CountryIndex = me.Index, Front = f.Id });
            GUILayout.EndHorizontal();

            // new direction at the selected hex
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("ui_width") + " " + dirWidth, small, GUILayout.Width(90));
            if (LBtn("−", buttonC, GUILayout.Width(34)) && dirWidth > 1) dirWidth--;
            if (LBtn("+", buttonC, GUILayout.Width(34)) && dirWidth < 20) dirWidth++;
            GUI.enabled = Root.SelectedTile >= 0 && border != null && border.Count > 0;
            if (LBtn(Loc.T("ui_new_direction_here"), buttonC)) NewDirectionAtSelection(f, border);
            Tip(Loc.T("ui_tip_new_direction"));
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            foreach (var d in f.Directions)
            {
                int divs = 0; foreach (var u in s.Units) if (u.Owner == me.Index && u.Direction == d.Id) divs++;
                var est = FrontSystem.EnemyEstimate(sim, f, d);
                string enemies = est.Total + (est.Exact ? "" : "?");
                string tgt = d.TargetRegion >= 0 ? s.Regions[d.TargetRegion].Id : "—";
                GUILayout.Label((d.Main ? "<color=" + UiStyle.HexWarn + ">★ </color>" : "") + (string.IsNullOrEmpty(d.Name) ? Loc.T("ui_direction") + " #" + d.Id : d.Name) + "   " + Loc.T("ui_width") + " " + FrontSystem.Width(sim, d) + "   → " + tgt
                    + "   " + Loc.T("ui_enemies") + " ~" + enemies + "   " + Loc.T("ui_divisions_short") + " " + divs, label);
                GUILayout.BeginHorizontal();
                GUI.enabled = atWar || d.Mode == 1;   // in peace only Hold
                if (LBtn(d.Mode == 1 ? Loc.T("ui_attack") : Loc.T("ui_hold"), d.Mode == 1 ? buttonOnC : buttonC, GUILayout.Width(120))) Root.Issue(new SetDirectionModeCommand { CountryIndex = me.Index, Direction = d.Id, Mode = d.Mode == 1 ? 0 : 1 });
                GUI.enabled = true;
                Tip(atWar ? Loc.T("ui_tip_mode") : Loc.T("ui_tip_attack_peace"));
                var mainCmd = new SetMainOperationCommand { CountryIndex = me.Index, Direction = d.Id, Main = !d.Main };
                string mainErr = mainCmd.Validate(sim);
                GUI.enabled = mainErr == null;
                if (LBtn(d.Main ? Loc.T("ui_unset_main") : "★ " + Loc.T("ui_main_op"), buttonC, GUILayout.Width(170))) Root.Issue(mainCmd);
                Tip(mainErr == null ? Loc.T("ui_tip_main_op") : Loc.T("err_" + mainErr));
                GUI.enabled = true;
                if (LBtn(Loc.T("ui_pin_selected"), buttonC, GUILayout.Width(200))) Root.Issue(new AssignToDirectionCommand { CountryIndex = me.Index, Direction = d.Id, UnitIds = new List<int>(Root.Units.Selected) });
                Tip(Loc.T("ui_tip_pin"));
                if (LBtn("X", buttonC, GUILayout.Width(36))) Root.Issue(new RemoveDirectionCommand { CountryIndex = me.Index, Direction = d.Id });
                Tip(Loc.T("ui_tip_remove_direction"));
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(10);
        }

        /// <summary>Takes the border hexes nearest to the selected hex (BFS along the border) as a new direction; the target is the selected enemy region or the most common one next to the segment.</summary>
        void NewDirectionAtSelection(FrontState f, HashSet<int> border)
        {
            var sim = Root.Sim;
            int start = -1, best = int.MaxValue;
            foreach (int t in border) { int d = sim.Graph.Distance(t, Root.SelectedTile); if (d < best || (d == best && t < start)) { best = d; start = t; } }
            if (start < 0) return;
            var tiles = new List<int> { start };
            for (int i = 0; i < tiles.Count && tiles.Count < dirWidth; i++)
                for (int d = 0; d < TileGraph.MaxDegree && tiles.Count < dirWidth; d++)
                {
                    int nb = sim.Graph.Neighbor(tiles[i], d);
                    if (nb >= 0 && border.Contains(nb) && !tiles.Contains(nb)) tiles.Add(nb);
                }
            int target = Root.SelectedRegion >= 0 && sim.State.Regions[Root.SelectedRegion].Controller == f.Enemy ? Root.SelectedRegion : FrontSystem.MostCommonEnemyRegion(sim, f, tiles);
            Root.Issue(new CreateDirectionCommand { CountryIndex = f.Owner, Front = f.Id, Tiles = tiles, TargetRegion = target, Mode = 0 });
        }
    }
}
