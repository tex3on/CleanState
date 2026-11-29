using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Research (honest placeholder + the temporary prototype list), Diplomacy, Construction & Economy.
    public sealed partial class GameHud
    {
        // ------------------------------------------------------------------ research
        void DrawResearch()
        {
            var sim = Root.Sim; var me = Root.Player;
            var c = BeginPanel(Loc.T("ui_research"), 660);
            GUILayout.BeginArea(c);
            GUILayout.Label("<b>" + Loc.T("ui_research_placeholder") + "</b>", label);
            GUILayout.Label(string.Format(Loc.T("ui_science_now"), Fx.Format(me.ScienceRate, 1)), wrap);

            // The prototype list keeps the existing research working until the real tree exists; it is labelled as temporary.
            Section(Loc.T("ui_research_proto"));
            foreach (var slot in me.Research)
            {
                if (slot.Tech == null) { GUILayout.Label("— " + Loc.T("ui_free_slot"), wrap); continue; }
                var t = sim.Db.TechById[slot.Tech];
                long cost = t.Era > me.Era ? t.CostFx * 2 : t.CostFx;
                GUILayout.Label("▶ " + Loc.T(t.Id) + "  " + (slot.Progress * 100 / System.Math.Max(1, cost)) + "%", label);
                Bar(slot.Progress / (float)System.Math.Max(1, cost));
            }
            var adv = new AdvanceEraCommand { CountryIndex = me.Index };
            string advErr = adv.Validate(sim);
            if (me.Era + 1 < sim.Db.Eras.Count)
            {
                GUI.enabled = advErr == null;
                if (GUILayout.Button(Loc.T("ui_advance_era") + " → " + Loc.T(sim.Db.Eras[me.Era + 1].Id) + "  ($" + sim.Db.Eras[me.Era + 1].AdvanceMoney + ")", buttonWrap)) Root.Issue(adv);
                if (advErr != null) Tip(Loc.T("err_" + advErr));
                GUI.enabled = true;
            }
            GUILayout.Space(6);
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var t in sim.Db.Techs)
            {
                if (me.Techs.Contains(t.Id) || !ResearchSystem.CanResearch(sim, me, t)) continue;
                var cmd = new StartResearchCommand { CountryIndex = me.Index, Tech = t.Id };
                string err = cmd.Validate(sim);
                GUI.enabled = err == null;
                if (GUILayout.Button(Loc.T(t.Id) + "  <color=#aaaaaa>" + Loc.T(sim.Db.Eras[t.Era].Id) + " · " + t.Cost + (t.Era > me.Era ? " ×2" : "") + "</color>", button)) Root.Issue(cmd);
                if (err != null) Tip(Loc.T("err_" + err));
                GUI.enabled = true;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ diplomacy
        void DrawDiplomacy()
        {
            var c = BeginPanel(Loc.T("ui_diplomacy"), 840);
            GUILayout.BeginArea(c);
            tabDip = Tabs(tabDip, new[] { Loc.T("ui_relations"), Loc.T("ui_wars"), Loc.T("ui_alliances") },
                                  new[] { Loc.T("ui_tip_tab_relations"), Loc.T("ui_tip_tab_wars"), Loc.T("ui_tip_tab_alliances") }, null);
            GUILayout.Space(8);
            switch (tabDip)
            {
                case 0: DipRelations(); break;
                case 1: DipWars(); break;
                default: DipAlliances(); break;
            }
            GUILayout.EndArea();
        }

        string CountryLine(CountryState c)
        {
            return Loc.T(c.Tag);
        }

        void DipRelations()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            scroll = GUILayout.BeginScrollView(scroll);
            // wars first, then allies, then everybody else
            var order = new List<CountryState>();
            foreach (var c in s.Countries) if (c.Index != me.Index && c.Alive && sim.AtWar(me.Index, c.Index)) order.Add(c);
            foreach (var c in s.Countries) if (c.Index != me.Index && c.Alive && !sim.AtWar(me.Index, c.Index) && sim.Allied(me.Index, c.Index)) order.Add(c);
            foreach (var c in s.Countries) if (c.Index != me.Index && c.Alive && !sim.AtWar(me.Index, c.Index) && !sim.Allied(me.Index, c.Index)) order.Add(c);
            foreach (var c in order)
            {
                bool war = sim.AtWar(me.Index, c.Index), ally = sim.Allied(me.Index, c.Index);
                int rel = sim.Relation(me.Index, c.Index);
                GUILayout.BeginHorizontal();
                var fr = GUILayoutUtility.GetRect(26, 18, GUILayout.Width(26), GUILayout.Height(18));
                DrawFlag(fr, c, false);
                GUILayout.Label("<b>" + CountryLine(c) + "</b>", label, GUILayout.Width(300));
                GUILayout.Label((war ? "<color=#ff7a6a>" + Loc.T("ui_war_short") + "</color>" : (ally ? "<color=#8fd18f>" + Loc.T("ui_ally_short") + "</color>" : "")), small, GUILayout.Width(64));
                GUILayout.Label((rel >= 0 ? "<color=#8fd18f>+" : "<color=#ff8a7a>") + rel + "</color>", label, GUILayout.Width(44));
                Tip(Loc.T("ui_tip_relation"));
                if (!war)
                {
                    var dw = new DeclareWarCommand { CountryIndex = me.Index, Target = c.Index, Reason = "player" };
                    string e1 = dw.Validate(sim);
                    GUI.enabled = e1 == null;
                    if (GUILayout.Button(Loc.T("ui_declare_war"), buttonC, GUILayout.Width(110))) Root.Issue(dw);
                    Tip(e1 == null ? Loc.T("ui_declare_war") : Loc.T("err_" + e1));
                    var ir = new ImproveRelationsCommand { CountryIndex = me.Index, Target = c.Index };
                    string e2 = ir.Validate(sim);
                    GUI.enabled = e2 == null;
                    if (GUILayout.Button(Loc.T("ui_improve_short"), buttonC, GUILayout.Width(80))) Root.Issue(ir);
                    Tip(e2 == null ? Loc.T("ui_improve") : Loc.T("err_" + e2));
                    var fa = new FormAllianceCommand { CountryIndex = me.Index, Target = c.Index };
                    string e3 = ally ? "allied" : fa.Validate(sim);
                    GUI.enabled = !ally && e3 == null;
                    if (GUILayout.Button(Loc.T("ui_alliance"), buttonC, GUILayout.Width(80))) Root.Issue(fa);
                    Tip(ally ? Loc.T("ui_ally_short") : (e3 == null ? Loc.T("ui_alliance") : Loc.T("err_" + e3)));
                    GUI.enabled = true;
                }
                else
                {
                    var pc = new ProposePeaceCommand { CountryIndex = me.Index, Target = c.Index };
                    string e4 = pc.Validate(sim);
                    GUI.enabled = e4 == null;
                    if (GUILayout.Button(Loc.T("ui_peace"), buttonC, GUILayout.Width(150))) Root.Issue(pc);
                    Tip(e4 == null ? Loc.T("ui_peace") : Loc.T("err_" + e4));
                    GUI.enabled = true;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
        }

        string TagList(List<int> members)
        {
            var sb = new StringBuilder();
            foreach (int i in members) { if (sb.Length > 0) sb.Append(", "); sb.Append(Loc.T(Root.Sim.State.Countries[i].Tag)); }
            return sb.ToString();
        }

        void DipWars()
        {
            var s = Root.Sim.State; var me = Root.Player;
            scroll = GUILayout.BeginScrollView(scroll);
            if (s.Wars.Count == 0) GUILayout.Label(Loc.T("ui_no_wars"), wrap);
            foreach (var w in s.Wars)
            {
                bool mine = w.Attackers.Contains(me.Index) || w.Defenders.Contains(me.Index);
                GUILayout.Label((mine ? "<color=#ffcc55>★ </color>" : "") + "<b>" + Loc.T("ui_war") + " #" + w.Id + "</b>  <color=#aaaaaa>" + w.Started + "</color>", label);
                GUILayout.Label("<color=#ff8a7a>" + Loc.T("ui_attackers") + ":</color> " + TagList(w.Attackers), wrap);
                GUILayout.Label("<color=#8fd18f>" + Loc.T("ui_defenders") + ":</color> " + TagList(w.Defenders), wrap);
                GUILayout.Space(6);
            }
            GUILayout.EndScrollView();
        }

        void DipAlliances()
        {
            var s = Root.Sim.State; var me = Root.Player;
            scroll = GUILayout.BeginScrollView(scroll);
            if (s.Alliances.Count == 0) GUILayout.Label(Loc.T("ui_no_alliances"), wrap);
            foreach (var al in s.Alliances)
            {
                bool mine = al.Contains(me.Index);
                GUILayout.Label((mine ? "<color=#ffcc55>★ </color>" : "") + TagList(al), label);
            }
            GUILayout.EndScrollView();
        }

        // ------------------------------------------------------------------ construction & economy
        void DrawEconomy()
        {
            var c = BeginPanel(Loc.T("ui_economy"), 780);
            GUILayout.BeginArea(c);
            tabEco = Tabs(tabEco, new[] { Loc.T("ui_queue"), Loc.T("ui_regions") },
                                  new[] { Loc.T("ui_tip_tab_queue"), Loc.T("ui_tip_tab_regions") }, null);
            GUILayout.Space(8);
            if (tabEco == 0) EcoQueue(); else EcoRegions();
            GUILayout.EndArea();
        }

        void ShowRegion(int ri)
        {
            var r = Root.Sim.State.Regions[ri];
            if (r.CityTile < 0) return;
            Root.Select(r.CityTile);
            Root.Cam.FocusOn(MapSpace.Center(Root.Sim.Graph, r.CityTile));
        }

        void EcoQueue()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            GUILayout.Label(Loc.T("ui_construction") + ": <b>" + Fx.Format(me.ConstructionRate) + "</b>    " + Loc.T("ui_military") + ": <b>" + Fx.Format(me.MilitaryProductionRate) + "</b>    " + Loc.T("ui_income") + ": <b>" + Fx.Format(me.MoneyRate, 1) + "</b> " + Loc.T("ui_per_day"), label);
            scroll = GUILayout.BeginScrollView(scroll);

            Section(Loc.T("ui_build_queue"));
            if (me.Construction.Count == 0) GUILayout.Label("<color=#9aa0ab>" + Loc.T("ui_nothing_queued") + "</color>", wrap);
            foreach (var it in me.Construction)
            {
                var b = sim.Db.BuildingById[it.Building];
                long cost = System.Math.Max(1, it.Cost > 0 ? it.Cost : b.CostFx);
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T(it.Building) + " — " + s.Regions[it.Region].Id, label, GUILayout.Width(380));
                GUILayout.Label((it.Progress * 100 / cost) + "%", label, GUILayout.Width(50));
                if (GUILayout.Button(Loc.T("ui_show"), buttonC, GUILayout.Width(80))) ShowRegion(it.Region);
                GUILayout.EndHorizontal();
                Bar(it.Progress / (float)cost);
            }

            Section(Loc.T("ui_recruit_queue"));
            if (me.Recruitment.Count == 0) GUILayout.Label("<color=#9aa0ab>" + Loc.T("ui_nothing_queued") + "</color>", wrap);
            foreach (var it in me.Recruitment)
            {
                var tpl = Divisions.Find(me, it.Template);
                var qst = sim.Cache.Stats(me.Index, it.Template, null);
                long cost = System.Math.Max(1, qst.CostProduction);
                GUILayout.Label((tpl != null ? TemplateName(tpl) : "?") + "  " + (it.Progress * 100 / cost) + "%", label);
                Bar(it.Progress / (float)cost);
            }

            Section(Loc.T("ui_supply_points") + "  <color=#aaaaaa>" + SupplyPointSystem.CountOf(sim, me.Index) + "/" + sim.Db.Rules.SupplyPointMaxPerCountry + "</color>");
            int n = 0;
            foreach (var sp in s.SupplyPoints)
            {
                if (sp.Owner != me.Index) continue;
                n++;
                int ri = s.Tiles[sp.Tile].Region;
                GUILayout.BeginHorizontal();
                GUILayout.Label((ri >= 0 ? s.Regions[ri].Id : "#" + sp.Tile) + "  " + (sp.DaysLeft > 0 ? "<color=#ffcc55>" + Loc.T("ui_under_construction") + " · " + sp.DaysLeft + " " + Loc.T("ui_days") + "</color>" : "<color=#8fd18f>" + Loc.T("ui_supply_active") + "</color> · " + Loc.T("ui_supply_range") + " " + SupplyPointSystem.EffectiveRange(sim, sp)), label, GUILayout.Width(480));
                if (GUILayout.Button(Loc.T("ui_show"), buttonC, GUILayout.Width(80)) && ri >= 0) ShowRegion(ri);
                GUILayout.EndHorizontal();
            }
            if (n == 0) GUILayout.Label("<color=#9aa0ab>" + Loc.T("ui_no_supply_points") + "</color>", wrap);
            GUILayout.EndScrollView();
        }

        void EcoRegions()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            BuildingDef dev;
            sim.Db.BuildingById.TryGetValue("development", out dev);
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>" + Loc.T("ui_region") + "</b>", small, GUILayout.Width(150));
            GUILayout.Label("<b>" + Loc.T("ui_population") + "</b>", small, GUILayout.Width(100));
            GUILayout.Label("<b>" + Loc.T("ui_development") + "</b>", small, GUILayout.Width(110));
            GUILayout.EndHorizontal();
            scroll = GUILayout.BeginScrollView(scroll);
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                var r = s.Regions[ri];
                if (r.Owner != me.Index) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label(r.Id + (r.BigCity ? " <color=#ffcc55>*</color>" : "") + (r.Controller != me.Index ? " <color=#ff8a7a>(" + Loc.T("ui_occupied") + ")</color>" : ""), label, GUILayout.Width(150));
                GUILayout.Label(Compact(r.Population), label, GUILayout.Width(100));
                GUILayout.Label(r.Development + "/5", label, GUILayout.Width(110));
                if (GUILayout.Button(Loc.T("ui_show"), buttonC, GUILayout.Width(80))) ShowRegion(ri);
                if (dev != null)
                {
                    var cmd = new BuildCommand { CountryIndex = me.Index, Region = ri, Building = "development" };
                    string err = cmd.Validate(sim);
                    GUI.enabled = err == null;
                    if (GUILayout.Button("+ " + Loc.T("ui_develop"), buttonC, GUILayout.Width(110))) Root.Issue(cmd);
                    Tip(err == null ? Loc.T("ui_development") + ": " + Fx.Format(Logistics.BuildPoints(dev, r.Development), 0) + " / $" + Fx.Format(Logistics.BuildMoney(dev, r.Development), 0) : Loc.T("err_" + err));
                    GUI.enabled = true;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
        }
    }
}
