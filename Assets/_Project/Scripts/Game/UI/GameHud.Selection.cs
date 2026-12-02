using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Selected tile / region (right side). Selection and map interaction are unchanged.
    public sealed partial class GameHud
    {
        void DrawSelection(float W, float H)
        {
            var sim = Root.Sim; var s = sim.State;
            if (Root.SelectedTile < 0) return;
            var tile = s.Tiles[Root.SelectedTile];
            var r = Area(new Rect(W - RightW - 8, TopH + 8, RightW, H - TopH - 8 - 66));
            tipBounds = r;
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(Loc.T(sim.Db.Terrains[tile.Terrain].Id) + (tile.Resource >= 0 ? "  ·  " + Loc.T(sim.Db.Resources[tile.Resource].Id) : ""), label);
            if (tile.Owner >= 0) GUILayout.Label(Loc.T("ui_owner") + ": " + Loc.T(s.Countries[tile.Owner].Tag) + (tile.Controller != tile.Owner && tile.Controller >= 0 ? "   " + Loc.T("ui_controller") + ": " + Loc.T(s.Countries[tile.Controller].Tag) : ""), wrap);

            int ri = Root.SelectedRegion;
            if (ri >= 0)
            {
                var reg = s.Regions[ri];
                GUILayout.Label(Loc.T("ui_region") + " " + reg.Id + "   " + Loc.T("ui_population") + ": " + reg.Population.ToString("N0"), wrap);
                GUILayout.Label(Loc.T("ui_food") + " " + Fx.Format(reg.FoodFx) + "   " + Loc.T("ui_production") + " " + Fx.Format(reg.ProductionFx) + "   " + Loc.T("ui_money") + " " + Fx.Format(reg.MoneyFx), wrap);
                var b = new StringBuilder();
                foreach (var kv in reg.Buildings) if (kv.Value > 0) b.Append(Loc.T(kv.Key)).Append(" ×").Append(kv.Value).Append("   ");
                GUILayout.Label(b.ToString(), wrap);
                GUILayout.Label(Loc.T("ui_development") + ": " + reg.Development + "/5" + (reg.BigCity ? "   <color=" + UiStyle.HexWarn + ">" + Loc.T("ui_big_city") + "</color>" : ""), wrap);
                if (reg.BigCity && reg.CityTile >= 0)
                {
                    int need = (int)(sim.Db.Rules.SiegeBaseDays + sim.Db.Rules.SiegeDaysPerFort * Logistics.FortOf(sim, reg) + sim.Db.Rules.SiegeDaysPerDevelopment * reg.Development);
                    if (reg.SiegeProgress > 0) GUILayout.Label("<color=" + UiStyle.HexBad + ">" + Loc.T("ui_siege") + ": " + Fx.Format(reg.SiegeProgress, 1) + " / " + need + " " + Loc.T("ui_days") + "</color>", wrap);
                    else GUILayout.Label(Loc.T("ui_siege_time") + ": " + need + " " + Loc.T("ui_days"), wrap);
                }

                scroll = GUILayout.BeginScrollView(scroll);
                DrawSupplyPoint(sim, Root.SelectedTile);
                if (reg.Owner == s.PlayerCountry && reg.Controller == s.PlayerCountry)
                {
                    GUILayout.Space(8);
                    GUILayout.Label("<b>" + Loc.T("ui_build") + "</b>", label);
                    foreach (var bd in sim.Db.Buildings)
                    {
                        var cmd = new BuildCommand { CountryIndex = s.PlayerCountry, Region = ri, Building = bd.Id };
                        string err = cmd.Validate(sim);
                        if (err == "locked" || err == "tech_required" || err == "era_required") continue;
                        GUI.enabled = err == null;
                        int have = reg.BuildingCount(bd.Id);
                        if (LBtn(Loc.T(bd.Id) + (bd.MaxPerRegion > 1 ? " " + have + "/" + bd.MaxPerRegion : "") + "  <color=" + UiStyle.HexMuted + ">" + Fx.Format(Logistics.BuildPoints(bd, have), 0) + " / $" + Fx.Format(Logistics.BuildMoney(bd, have), 0) + "</color>", button)) Root.Issue(cmd);
                        if (err != null) Tip(Loc.T("err_" + err));
                        GUI.enabled = true;
                    }
                    GUILayout.Space(8);
                    GUILayout.Label("<b>" + Loc.T("ui_recruit") + "</b>", label);
                    foreach (var tpl in Root.Player.Templates)
                    {
                        var cmd = new RecruitCommand { CountryIndex = s.PlayerCountry, Region = ri, Template = tpl.Id };
                        var st = sim.Cache.Stats(s.PlayerCountry, tpl.Id, null);
                        GUI.enabled = cmd.Validate(sim) == null;
                        if (LBtn(TemplateName(tpl) + "  <color=" + UiStyle.HexMuted + ">" + Loc.T("ui_atk") + " " + Fx.Format(st.Attack, 0) + " / " + Loc.T("ui_def") + " " + Fx.Format(st.Defense, 0) + "  · " + st.Manpower + " " + Loc.T("ui_people") + "</color>", button)) Root.Issue(cmd);
                        { string rerr = cmd.Validate(sim); if (rerr != null) Tip(Loc.T("err_" + rerr)); }
                        GUI.enabled = true;
                    }
                }
                // links to neighbouring regions: roads and rails
                GUILayout.Space(8);
                GUILayout.Label("<b>" + Loc.T("ui_links") + "</b>", label);
                foreach (var l in s.Links)
                {
                    if (l.A != ri && l.B != ri) continue;
                    int other = l.A == ri ? l.B : l.A;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(s.Regions[other].Id + "  " + Loc.T("ui_road") + " " + l.Road + "  " + Loc.T("ui_rail") + " " + l.Rail + (l.Upgrading != 0 ? "  <color=" + UiStyle.HexWarn + ">… " + l.DaysLeft + "</color>" : ""), wrap);
                    if (reg.Controller == s.PlayerCountry && s.Regions[other].Controller == s.PlayerCountry)
                    {
                        var up1 = new UpgradeLinkCommand { CountryIndex = s.PlayerCountry, RegionA = l.A, RegionB = l.B, Kind = 1 };
                        var up2 = new UpgradeLinkCommand { CountryIndex = s.PlayerCountry, RegionA = l.A, RegionB = l.B, Kind = 2 };
                        GUI.enabled = up1.Validate(sim) == null;
                        if (LBtn("+" + Loc.T("ui_road"), button, GUILayout.Width(90))) Root.Issue(up1);
                        GUI.enabled = up2.Validate(sim) == null;
                        if (LBtn("+" + Loc.T("ui_rail"), button, GUILayout.Width(90))) Root.Issue(up2);
                        GUI.enabled = true;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.Space(8);
                GUILayout.Label("<b>" + Loc.T("ui_units") + "</b>", label);
                foreach (var u in sim.Cache.UnitsAt(Root.SelectedTile))
                {
                    var ust = Divisions.StatsOf(sim, u);
                    var utpl = Divisions.Find(s.Countries[u.Owner], u.TemplateId);
                    GUILayout.Label((utpl != null ? TemplateName(utpl) : Loc.T(u.Def)) + " (" + Loc.T(s.Countries[u.Owner].Tag) + ")  " + Fx.Format(u.Strength, 0) + "/" + Fx.Format(ust.MaxStrength, 0) + "  org " + Fx.Format(u.Organization, 0) + "/" + Fx.Format(ust.MaxOrganization, 0)
                        + (u.Trench > 0 ? "  " + Loc.T("ui_trench") + " " + (u.Trench / 10) + "%" : "") + (u.Pinned ? "  [" + Loc.T("ui_pinned") + "]" : ""), wrap);
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

        /// <summary>Supply point of the selected tile: status + remove, or the build button (cost and days) with the limits. Every line is its own layout row, so nothing overlaps.</summary>
        void DrawSupplyPoint(Simulation sim, int tileIndex)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            var tile = s.Tiles[tileIndex];
            int me = s.PlayerCountry;
            var sp = sim.Cache.SupplyPointAt(tileIndex);
            bool mine = me >= 0 && tile.Owner == me && tile.Controller == me && !sim.Db.Terrains[tile.Terrain].IsWater;
            if (sp == null && !mine) return;

            GUILayout.Space(6);
            GUILayout.Label("<b>" + Loc.T("ui_supply_point") + "</b>", label);
            if (sp != null)
            {
                string state = sp.DaysLeft > 0
                    ? "<color=" + UiStyle.HexWarn + ">" + Loc.T("ui_under_construction") + " · " + sp.DaysLeft + " " + Loc.T("ui_days") + "</color>"
                    : "<color=" + UiStyle.HexGood + ">" + Loc.T("ui_supply_active") + "</color>";
                int range = SupplyPointSystem.EffectiveRange(sim, sp);
                GUILayout.Label(Loc.T(s.Countries[sp.Owner].Tag) + " · " + state + " · " + Loc.T("ui_supply_range") + ": " + range, wrap);
                if (sp.Owner == me && LBtn(Loc.T("ui_remove_supply_point"), buttonWrap))
                    Root.Issue(new RemoveSupplyPointCommand { CountryIndex = me, Tile = tileIndex });
            }
            else
            {
                var cmd = new BuildSupplyPointCommand { CountryIndex = me, Tile = tileIndex };
                string err = cmd.Validate(sim);
                GUI.enabled = err == null;
                if (LBtn(Loc.T("ui_build_supply_point") + "  <color=" + UiStyle.HexMuted + ">$" + Fx.Format(SupplyPointSystem.CostMoney(sim), 0) + " · " + rules.SupplyPointBuildDays + " " + Loc.T("ui_days") + "</color>", buttonWrap))
                    Root.Issue(cmd);
                GUI.enabled = true;
                if (err != null) GUILayout.Label("<color=" + UiStyle.HexBad + ">" + Loc.T("err_" + err) + "</color>", wrap);
            }
            if (mine)
            {
                int inRegion = tile.Region >= 0 ? SupplyPointSystem.CountInRegion(sim, tile.Region) : 0;
                GUILayout.Label(string.Format(Loc.T("ui_supply_limits"), inRegion, rules.SupplyPointMaxPerRegion, SupplyPointSystem.CountOf(sim, me), rules.SupplyPointMaxPerCountry), wrap);
            }
        }
    }
}
