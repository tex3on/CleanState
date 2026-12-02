using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // Diplomacy > Wars: every war with the score and the tiles held by both sides, and the peace deal screen
    // (pick regions of the enemy side, the total price is shown against the score of your side, "Accept" is a PeaceDealCommand).
    // Every button calls a public method (OpenDeal, DealToggle, DealAccept, CloseDeal) that the autotest calls too.
    public sealed partial class GameHud
    {
        int dealWar;                                        // WarState.Id of the open deal screen, 0 = the war list
        readonly HashSet<int> dealPick = new HashSet<int>();
        Vector2 scrollDeal;

        // ------------------------------------------------------------------ actions (buttons and autotest)
        /// <summary>Opens the deal screen of a war the player is in (warId 0 = the first such war) on Diplomacy > Wars. False when there is no such war.</summary>
        public bool OpenDeal(int warId)
        {
            var sim = Root.Sim; var me = Root.Player;
            WarState w = null;
            foreach (var x in sim.State.Wars)
                if ((warId == 0 || x.Id == warId) && WarScore.SideOf(x, me.Index) != 0) { w = x; break; }
            if (w == null) return false;
            dealWar = w.Id; dealPick.Clear(); scrollDeal = Vector2.zero;
            tabDip = 1; panel = Panel.Diplomacy; slide = 1f;
            return true;
        }

        public void CloseDeal() { dealWar = 0; dealPick.Clear(); }

        /// <summary>Adds or removes a region of the enemy side to the deal (`on` forces the state). False when the deal screen is closed or the region is not an enemy one.</summary>
        public bool DealToggle(int region, bool? on = null)
        {
            var w = DealWar();
            if (w == null || region < 0 || region >= Root.Sim.State.Regions.Count) return false;
            bool att = WarScore.SideOf(w, Root.Player.Index) == 1;
            int owner = Root.Sim.State.Regions[region].Owner;
            if (owner < 0 || !PeaceDeal.Side(w, !att).Contains(owner)) return false;
            bool want = on ?? !dealPick.Contains(region);
            if (want) dealPick.Add(region); else dealPick.Remove(region);
            return true;
        }

        /// <summary>Accepts the deal with the picked regions (PeaceDealCommand). True when the war ended; a refusal shows the toast of the error.</summary>
        public bool DealAccept()
        {
            var w = DealWar();
            if (w == null) return false;
            var list = new List<int>(dealPick); list.Sort();
            int n = list.Count;
            var cmd = new PeaceDealCommand { CountryIndex = Root.Player.Index, War = w.Id, Regions = list };
            if (!Root.Issue(cmd)) return false;
            CloseDeal();
            Toast(string.Format(Loc.T("ui_deal_done"), n));
            return true;
        }

        /// <summary>Offers white peace to every enemy of the war (each one answers for itself; the AI refuses a peace it would lose by).</summary>
        public bool DealWhitePeace()
        {
            var w = DealWar();
            if (w == null) return false;
            bool att = WarScore.SideOf(w, Root.Player.Index) == 1; bool any = false;
            foreach (int e in new List<int>(PeaceDeal.Side(w, !att)))
                if (Root.Issue(new ProposePeaceCommand { CountryIndex = Root.Player.Index, Target = e })) any = true;
            if (any && PeaceDeal.FindWar(Root.Sim, w.Id) == null) CloseDeal();
            return any;
        }

        WarState DealWar()
        {
            if (dealWar == 0 || Root == null || Root.Sim == null || Root.Player == null) return null;
            var w = PeaceDeal.FindWar(Root.Sim, dealWar);
            return w != null && WarScore.SideOf(w, Root.Player.Index) != 0 ? w : null;
        }

        // ------------------------------------------------------------------ Diplomacy > Wars
        void DipWars()
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            var open = DealWar();
            if (open != null) { DrawDeal(open); return; }
            dealWar = 0;

            int openId = 0;
            scroll = GUILayout.BeginScrollView(scroll);
            if (s.Wars.Count == 0) GUILayout.Label(Loc.T("ui_no_wars"), wrap);
            foreach (var w in s.Wars)
            {
                bool mine = WarScore.SideOf(w, me.Index) != 0;
                GUILayout.BeginHorizontal();
                GUILayout.Label((mine ? "<color=" + UiStyle.HexWarn + ">★ </color>" : "") + "<b>" + Loc.T("ui_war") + " #" + w.Id + "</b>  <color=" + UiStyle.HexMuted + ">" + w.Started + "</color>", label);
                if (mine)
                {
                    if (LBtn(Loc.T("ui_peace_btn"), buttonC, GUILayout.Width(120), GUILayout.Height(28))) openId = w.Id;
                    Tip(Loc.T("ui_tip_peace_btn"));
                }
                GUILayout.EndHorizontal();
                WarSideRows(w, true);
                WarSideRows(w, false);
                GUILayout.Space(8);
            }
            GUILayout.EndScrollView();
            if (openId != 0) OpenDeal(openId);
        }

        void WarSideRows(WarState w, bool attackers)
        {
            var sim = Root.Sim;
            string head = attackers ? "<color=" + UiStyle.HexBad + ">" + Loc.T("ui_attackers") + ":</color> " : "<color=" + UiStyle.HexGood + ">" + Loc.T("ui_defenders") + ":</color> ";
            GUILayout.Label(head + TagList(PeaceDeal.Side(w, attackers)), wrap);
            GUILayout.Label("      " + Loc.T("ui_score") + ": <b>" + Fx.Format(WarScore.Of(w, attackers), 0) + "</b>      " + Loc.T("ui_tiles_held") + ": <b>" + PeaceDeal.OccupiedTiles(sim, w, attackers) + "</b>", small);
            Tip(Loc.T("ui_tip_score"));
        }

        // ------------------------------------------------------------------ the deal screen
        sealed class DealRow { public int Region; public long Cost, Share; }

        void DrawDeal(WarState w)
        {
            var sim = Root.Sim; var s = sim.State; var me = Root.Player;
            bool att = WarScore.SideOf(w, me.Index) == 1;
            var mine = PeaceDeal.Side(w, att); var theirs = PeaceDeal.Side(w, !att);
            long myScore = WarScore.Of(w, att), theirScore = WarScore.Of(w, !att);

            // the regions of the other side, most occupied first
            var stale = new List<int>();                       // picks that stopped being regions of the other side (the war moved on)
            foreach (int pi in dealPick) if (s.Regions[pi].Owner < 0 || !theirs.Contains(s.Regions[pi].Owner)) stale.Add(pi);
            foreach (int pi in stale) dealPick.Remove(pi);
            var rows = new List<DealRow>();
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                int owner = s.Regions[ri].Owner;
                if (owner < 0 || !theirs.Contains(owner)) continue;
                rows.Add(new DealRow { Region = ri, Cost = PeaceDeal.RegionCost(sim, ri, mine), Share = PeaceDeal.OccupiedShare(sim, ri, mine) });
            }
            rows.Sort(CompareRows);
            long total = 0; foreach (int ri in dealPick) total += PeaceDeal.RegionCost(sim, ri, mine);
            var picked = new List<int>(dealPick); picked.Sort();
            string err = PeaceDeal.Validate(sim, me.Index, w.Id, picked);

            bool back = false, accept = false, white = false; int toggle = -1;

            GUILayout.BeginHorizontal();
            back = LBtn("← " + Loc.T("ui_back"), buttonC, GUILayout.Width(120), GUILayout.Height(30));
            Tip(Loc.T("ui_tip_back_wars"));
            GUILayout.Label("<b>" + string.Format(Loc.T("ui_deal_title"), w.Id) + "</b>", label);
            GUILayout.EndHorizontal();
            GUILayout.Label(string.Format(Loc.T("ui_deal_scores"), "<b>" + Fx.Format(myScore, 0) + "</b>", "<b>" + Fx.Format(theirScore, 0) + "</b>"), small);
            Tip(Loc.T("ui_tip_score"));
            GUILayout.Label(string.Format(Loc.T("ui_deal_tiles"), "<b>" + PeaceDeal.OccupiedTiles(sim, w, att) + "</b>", "<b>" + PeaceDeal.OccupiedTiles(sim, w, !att) + "</b>"), small);
            Tip(Loc.T("ui_tip_held_tiles"));
            GUILayout.Label("<color=" + UiStyle.HexMuted + ">" + Loc.T("ui_deal_hint") + "</color>", wrap);

            GUILayout.BeginHorizontal();
            GUILayout.Space(40);
            GUILayout.Label("<b>" + Loc.T("ui_region") + "</b>", small, GUILayout.Width(130));
            GUILayout.Label("<b>" + Loc.T("ui_owner") + "</b>", small, GUILayout.Width(60));
            GUILayout.Label("<b>" + Loc.T("ui_held") + "</b>", small, GUILayout.Width(66));
            GUILayout.Label("<b>" + Loc.T("ui_dev_short") + "</b>", small, GUILayout.Width(52));
            GUILayout.Label("<b>" + Loc.T("ui_population") + "</b>", small, GUILayout.Width(86));
            GUILayout.Label("<b>" + Loc.T("ui_price") + "</b>", small, GUILayout.Width(66));
            GUILayout.EndHorizontal();

            scrollDeal = GUILayout.BeginScrollView(scrollDeal, GUILayout.ExpandHeight(true));
            if (rows.Count == 0) GUILayout.Label(Loc.T("ui_deal_no_regions"), wrap);
            foreach (var row in rows)
            {
                var r = s.Regions[row.Region];
                bool on = dealPick.Contains(row.Region);
                GUILayout.BeginHorizontal();
                if (LBtn(on ? "✓" : "+", on ? buttonOnC : buttonC, GUILayout.Width(34), GUILayout.Height(24))) toggle = row.Region;
                Tip(Loc.T("ui_tip_deal_pick"));
                string mark = r.CityTile >= 0 && s.Countries[r.Owner].CapitalRegion == row.Region ? " <color=" + UiStyle.HexWarn + ">(" + Loc.T("ui_capital") + ")</color>" : (r.BigCity ? " <color=" + UiStyle.HexWarn + ">*</color>" : "");
                GUILayout.Label(r.Id + mark, small, GUILayout.Width(130));
                GUILayout.Label(s.Countries[r.Owner].Tag, small, GUILayout.Width(60));
                GUILayout.Label((row.Share * 100 / Fx.One) + " %", small, GUILayout.Width(66));
                Tip(Loc.T("ui_tip_held"));
                GUILayout.Label(r.Development + "/5", small, GUILayout.Width(52));
                GUILayout.Label(Compact(r.Population), small, GUILayout.Width(86));
                GUILayout.Label((on ? "<b>" : "") + Fx.Format(row.Cost, 0) + (on ? "</b>" : ""), small, GUILayout.Width(66));
                Tip(Loc.T("ui_tip_price"));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            GUILayout.Space(4);
            string col = total > myScore ? UiStyle.HexBad : UiStyle.HexGood;
            GUILayout.Label(string.Format(Loc.T("ui_deal_total"), "<color=" + col + "><b>" + Fx.Format(total, 0) + "</b></color>", "<b>" + Fx.Format(myScore, 0) + "</b>", picked.Count), label);
            Tip(Loc.T("ui_tip_total"));
            GUILayout.BeginHorizontal();
            GUI.enabled = err == null;
            accept = LBtn(picked.Count == 0 ? Loc.T("ui_deal_end") : string.Format(Loc.T("ui_deal_accept"), picked.Count), buttonC, GUILayout.Width(290), GUILayout.Height(32));
            Tip(err == null ? Loc.T(picked.Count == 0 ? "ui_tip_deal_end" : "ui_tip_deal_accept") : Loc.T("err_" + err));
            GUI.enabled = true;
            white = LBtn(Loc.T("ui_deal_white"), buttonC, GUILayout.Width(240), GUILayout.Height(32));
            Tip(Loc.T("ui_tip_deal_white"));
            GUILayout.EndHorizontal();

            // state changes after the layout is done
            if (toggle >= 0) DealToggle(toggle);
            if (accept) DealAccept();
            else if (white) DealWhitePeace();
            if (back) CloseDeal();
        }

        static int CompareRows(DealRow a, DealRow b)
        {
            int c = b.Share.CompareTo(a.Share);
            return c != 0 ? c : a.Region.CompareTo(b.Region);
        }
    }
}
