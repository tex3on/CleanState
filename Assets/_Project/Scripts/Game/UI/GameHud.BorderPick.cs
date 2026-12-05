using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // HoI4-style "Create front": the player hovers any border of the own country with a neighbour, the whole stretch lights up (a cream band with a soft glow),
    // a plain click gives the WHOLE stretch to the selected army, and so does a plain drag (no accidental partial pick); only Shift + drag along the border picks a part.
    // Right click or Esc cancels.
    // The rules (what a stretch is, what the click does, the error keys) live in Core (BorderStretch.cs); this file only points and draws.
    // Every step is a public method the autotest calls too: StartFrontPick, HoverBorder, ClickBorder, CancelBorderPick.
    public sealed partial class GameHud
    {
        bool picking;
        int pickGroup, pickHoverTile = -3; long pickTick = -1;
        int pickForcedTile = -2;                       // autotest: pretend the mouse stands on this tile (-2 = use the real mouse)
        List<Stretch> pickStretches = new List<Stretch>();
        Stretch pickHover;                             // the stretch under the mouse (null = none)
        List<int> pickBand = new List<int>();          // what is lit: the stretch, or the part between press and mouse while dragging
        int pickPressTile = -1; Stretch pickPressStretch;
        List<int> pickLastTiles; int pickLastEnemy = -1; float pickLastT;   // the border pointed at last: the banner button builds supply for it while the mouse travels up to the button

        public bool PickingBorder { get { return picking; } }

        /// <summary>"Create front" / hotkey F: enters (or leaves) the border picking mode for the selected army.</summary>
        public bool StartFrontPick()
        {
            if (picking) { CancelBorderPick(); return true; }
            if (Root.Player == null) return false;
            int group = CurrentArmyGroup();
            if (group == 0 || DeleteGroupCommand.FindGroup(Root.Player, group) == null) { Toast(Loc.T("ui_pick_need_army")); return false; }
            naming = false; generalList = false; panel = Panel.None;   // the map is what we point at: nothing may stand in the way
            pickGroup = group; pickTick = -1; pickHover = null; pickBand.Clear(); pickLastTiles = null; pickPressStretch = null; pickPressTile = -1; pickHoverTile = -3; pickForcedTile = -2;
            RefreshPickStretches();
            if (pickStretches.Count == 0) { Toast(Loc.T("ui_no_war_front")); return false; }
            picking = true;
            return true;
        }

        public void CancelBorderPick()
        {
            picking = false; pickHover = null; pickBand.Clear(); pickLastTiles = null; pickPressStretch = null; pickPressTile = -1; pickForcedTile = -2;
            if (Root != null && Root.FrontView != null) Root.FrontView.SetPreview(0, null);
        }

        void RefreshPickStretches()
        {
            pickStretches = BorderStretch.All(Root.Sim, Root.Player.Index);
            pickTick = Root.Sim.State.Tick; pickHoverTile = -3;
        }

        /// <summary>Autotest: the mouse stands on this tile (the band lights up as if it were hovered). -1 clears it.</summary>
        public void HoverBorder(int tile) { pickForcedTile = tile < 0 ? -2 : tile; pickHoverTile = -3; }

        // ------------------------------------------------------------------ which stretch is under a tile
        /// <summary>The stretch a tile belongs to or touches (one step is tolerated: the line is thin). Where two neighbours meet on one tile, the one nearer to the mouse wins.</summary>
        Stretch StretchAtTile(int tile, Vector2 mouseWorld)
        {
            if (tile < 0 || pickStretches == null) return null;
            var sim = Root.Sim; var s = sim.State;
            Stretch best = null; int bestD = 2; float bestM = float.MaxValue;
            foreach (var st in pickStretches)
            {
                int d = int.MaxValue;
                foreach (int t in st.Tiles)
                {
                    if (t == tile) { d = 0; break; }
                    if (d > 1 && sim.Graph.Distance(t, tile) <= 1) d = 1;
                }
                if (d > 1) continue;
                // distance of the mouse to the neighbour's land next to the hovered tile (tie-break between two neighbours)
                float md = float.MaxValue;
                for (int k = 0; k < TileGraph.MaxDegree; k++)
                {
                    int nb = sim.Graph.Neighbor(tile, k);
                    if (nb >= 0 && s.Tiles[nb].Controller == st.Enemy) md = Mathf.Min(md, (MapSpace.Center(sim.Graph, nb) - mouseWorld).sqrMagnitude);
                }
                if (s.Tiles[tile].Controller == st.Enemy) md = Mathf.Min(md, (MapSpace.Center(sim.Graph, tile) - mouseWorld).sqrMagnitude);
                if (d < bestD || (d == bestD && md < bestM)) { best = st; bestD = d; bestM = md; }
            }
            return best;
        }

        int NearestTile(Stretch st, int tile)
        {
            int best = -1, bd = int.MaxValue;
            foreach (int t in st.Tiles) { int d = t == tile ? 0 : Root.Sim.Graph.Distance(t, tile); if (d < bd || (d == bd && t < best)) { bd = d; best = t; } }
            return best;
        }

        // ------------------------------------------------------------------ every frame (called on Repaint from DrawPlaying)
        void UpdateBorderPick()
        {
            if (!picking) { if (Root.FrontView != null) Root.FrontView.SetPreview(0, null); return; }
            if (Root.Current != GameRoot.Phase.Playing || CurrentArmyGroup() != pickGroup) { CancelBorderPick(); return; }   // another army was selected: the mode ends
            if (pickTick != Root.Sim.State.Tick) RefreshPickStretches();
            Vector2 m = MouseV();
            Vector2 world = Root.Cam.Cam.ScreenToWorldPoint(MouseScreen());
            int tile = pickForcedTile != -2 ? pickForcedTile : (OverUi(m) ? -1 : MapSpace.TileAt(Root.Sim.Graph, world));
            if (pickPressStretch != null && GInput.LeftHeld && GInput.Held(GKey.Shift))
            {
                // Shift + dragging along the border: light the part between the press and the mouse (without Shift a drag is just a click: the whole stretch stays lit)
                int a = NearestTile(pickPressStretch, pickPressTile), b = tile >= 0 ? NearestTile(pickPressStretch, tile) : a;
                var part = BorderStretch.Between(Root.Sim, pickPressStretch, a, b);
                pickHover = pickPressStretch; pickBand = part ?? new List<int> { a };
            }
            else
            {
                pickHover = StretchAtTile(tile, world);
                pickBand = pickHover != null ? pickHover.Tiles : new List<int>();
            }
            Root.FrontView.SetPreview(pickHover != null ? pickHover.Enemy : 0, pickBand);
            if (pickHover != null && pickBand.Count > 0) { pickLastTiles = new List<int>(pickBand); pickLastEnemy = pickHover.Enemy; pickLastT = Time.unscaledTime; }
            else if (!(OverUi(m) && pickForcedTile == -2) && Time.unscaledTime - pickLastT > 2.5f) pickLastTiles = null;   // over the banner it stays; elsewhere it fades after a moment
        }

        // ------------------------------------------------------------------ supply of a front: "N of M tiles supplied" and the one-click supply point
        readonly Dictionary<string, SupplyFix> fixCache = new Dictionary<string, SupplyFix>(); string fixStamp;

        /// <summary>Advice for a set of tiles of the player's border: where one supply point would help. Cached for the day (the search is not free).</summary>
        SupplyFix FixFor(IList<int> tiles)
        {
            var s = Root.Sim.State; int me = Root.Player.Index;
            string stamp = s.Tick + ":" + s.SupplyPoints.Count + ":" + s.Countries[me].Money;
            if (stamp != fixStamp) { fixCache.Clear(); fixStamp = stamp; }
            var key = new StringBuilder(); foreach (int t in tiles) key.Append(t).Append(',');
            SupplyFix f; string k = key.ToString();
            if (!fixCache.TryGetValue(k, out f)) fixCache[k] = f = StretchSupply.BestPoint(Root.Sim, me, tiles);
            return f;
        }

        /// <summary>"3 of 21 tiles supplied", warn colour when some are missing, bad when none has supply (text carries the meaning, the colour only helps).</summary>
        string SupplyCoverText(int supplied, int total)
        {
            string t = string.Format(Loc.T("ui_supply_cover"), supplied, total);
            return supplied == 0 && total > 0 ? "<color=" + UiStyle.HexBad + "><b>" + t + "</b></color>" : (supplied < total ? "<color=" + UiStyle.HexWarn + ">" + t + "</color>" : t);
        }

        /// <summary>The text of the error of a fix, for a button tooltip or a toast.</summary>
        string FixErrorText(SupplyFix fix)
        {
            string text = Loc.T("err_" + fix.Error);
            if (fix.Error == "no_money") text += " ($" + Fx.Format(fix.Cost, 0) + ")";
            return text;
        }

        /// <summary>The tooltip of the build button: where the point goes, what it gives, what it costs; or why it cannot be built.</summary>
        string FixTip(SupplyFix fix)
        {
            if (fix.Error != null && fix.Tile < 0) return FixErrorText(fix);
            var sim = Root.Sim; int ri = sim.State.Tiles[fix.Tile].Region;
            string tip = string.Format(Loc.T("ui_tip_fix_supply"), ri >= 0 ? sim.State.Regions[ri].Id : "#" + fix.Tile, fix.Covers, fix.Unsupplied - fix.Pending, Fx.Format(fix.Cost, 0), sim.Db.Rules.SupplyPointBuildDays);
            return fix.Error != null ? "<color=" + UiStyle.HexBad + ">" + FixErrorText(fix) + "</color>\n\n" + tip : tip;
        }

        string FixButtonText(SupplyFix fix)
        {
            return Loc.T("ui_fix_supply_short") + "  <color=" + UiStyle.HexMuted + ">$" + Fx.Format(fix.Cost, 0) + "</color>";
        }

        /// <summary>The one-click fix: builds the supply point BestPoint chose for these tiles (the existing BuildSupplyPointCommand). Never called by itself: only a click.</summary>
        bool BuildSupplyFor(IList<int> tiles)
        {
            if (Root.Player == null || tiles == null || tiles.Count == 0) return false;
            var fix = FixFor(tiles);
            if (fix.Tile < 0 || fix.Error != null) { Toast(FixErrorText(fix), 5f); return false; }   // the reason as a toast: no money, region limit, no tile ...
            if (!Root.Issue(new BuildSupplyPointCommand { CountryIndex = Root.Player.Index, Tile = fix.Tile })) return false;
            var s = Root.Sim.State; int ri = s.Tiles[fix.Tile].Region;
            Toast(string.Format(Loc.T("ui_fix_supply_done"), ri >= 0 ? s.Regions[ri].Id : "#" + fix.Tile, fix.Covers, Root.Sim.Db.Rules.SupplyPointBuildDays, Fx.Format(fix.Cost, 0)), 5f);
            fixCache.Clear();
            return true;
        }

        /// <summary>Pick mode: the banner button (autotest too). Builds supply for the border pointed at last.</summary>
        public bool PickBuildSupply() { return picking && BuildSupplyFor(pickLastTiles); }

        /// <summary>Army panel: the button of the front line. Builds supply for the direction of the selected army that has the most tiles without supply.</summary>
        public bool BuildSupplyForArmy()
        {
            var dir = WorstSupplyDirection(CurrentArmyGroup());
            return dir != null && BuildSupplyFor(dir.Tiles);
        }

        /// <summary>The direction of an army with the most tiles without supply (the lowest id on a tie); null = none, or the supply map is not known yet.</summary>
        DirectionState WorstSupplyDirection(int group)
        {
            if (group == 0 || Root.Player == null || !StretchSupply.Known(Root.Sim)) return null;
            DirectionState worst = null; int most = 0;
            foreach (var d in ArmyDirections(group))
            {
                int bad = d.Tiles.Count - StretchSupply.SuppliedCount(Root.Sim, Root.Player.Index, d.Tiles);
                if (bad > most) { most = bad; worst = d; }
            }
            return worst;
        }

        // ------------------------------------------------------------------ mouse (GameRoot forwards press / release; the autotest calls ClickBorder)
        public void BorderPickPress(int tile)
        {
            pickPressTile = tile;
            Vector2 world = Root.Cam.Cam.ScreenToWorldPoint(MouseScreen());
            pickPressStretch = StretchAtTile(tile, world);
        }

        public void BorderPickRelease(int tile, bool dragged, bool shift)
        {
            var st = pickPressStretch; int pt = pickPressTile;
            pickPressStretch = null; pickPressTile = -1;
            if (st == null) { Toast(Loc.T("ui_pick_border_err")); return; }   // clicked away from any border: the mode stays on
            int a = NearestTile(st, pt), end = -1;
            if (dragged && shift && tile >= 0) { int b = NearestTile(st, tile); if (b != a) end = b; }   // only Shift + drag picks a part; a plain click or drag is the whole stretch
            CommitBorderPick(st, a, end);
        }

        /// <summary>Same as clicking the border at `tile` (autotest). `endTile` >= 0 = a drag from `tile` to `endTile` along the border: with `shift` (default) the part between them, without it the whole stretch (a plain drag is a click).</summary>
        public bool ClickBorder(int tile, int endTile = -1, bool shift = true)
        {
            if (!picking) return false;
            if (pickTick != Root.Sim.State.Tick) RefreshPickStretches();
            var st = StretchAtTile(tile, MapSpace.Center(Root.Sim.Graph, tile));
            if (st == null) { Toast(Loc.T("ui_pick_border_err")); return false; }
            return CommitBorderPick(st, NearestTile(st, tile), endTile >= 0 && shift ? NearestTile(st, endTile) : -1);
        }

        bool CommitBorderPick(Stretch st, int tile, int end)
        {
            var me = Root.Player; var sim = Root.Sim; var s = sim.State;
            if (!Root.Issue(new CreateFrontOnStretchCommand { CountryIndex = me.Index, Neighbour = st.Enemy, Group = pickGroup, Tile = tile, EndTile = end })) return false;   // Issue shows the reason; the mode stays on
            var f = FrontSystem.FindFront(sim, me.Index, st.Enemy);
            DirectionState dir = null;
            if (f != null) foreach (var d in f.Directions) if (d.Group == pickGroup && d.Tiles.Contains(tile)) dir = d;
            int tiles = dir != null ? dir.Tiles.Count : st.Tiles.Count, supplied = 0;
            if (dir != null) foreach (int t in dir.Tiles) if (sim.Cache.IsSupplied(me.Index, t)) supplied++;
            var g = DeleteGroupCommand.FindGroup(me, pickGroup);
            string msg = string.Format(Loc.T("ui_front_created_stretch"), g != null ? g.Name : "", Loc.T(s.Countries[st.Enemy].Tag), tiles);
            bool warn = supplied == 0 && StretchSupply.Known(sim);   // the supply map exists only after the first day
            if (warn) msg += " " + Loc.T("ui_pick_no_supply");
            Toast(msg, warn ? 6f : 3f);
            CancelBorderPick();
            return true;
        }

        /// <summary>Neighbouring countries (shared border) plus every country we already have a front against, by country index (Army > Armies: standing fronts).</summary>
        public List<int> FrontCandidates()
        {
            var sim = Root.Sim; var s = sim.State; int me = Root.Player.Index;
            var set = new SortedSet<int>(DiplomacySystem.Neighbors(sim, me));
            foreach (var f in s.Fronts) if (f.Owner == me) set.Add(f.Enemy);
            var list = new List<int>(); foreach (int c in set) if (s.Countries[c].Alive) list.Add(c);
            return list;
        }

        // ------------------------------------------------------------------ banner and hover text
        void DrawBorderPickBanner(float W)
        {
            if (!picking) return;
            // the border pointed at last, when it has tiles without supply: a line about it and the one-click button (the mouse can travel up here: the last border stays for a moment)
            SupplyFix fix = null; int lastSupplied = 0;
            bool known = StretchSupply.Known(Root.Sim);
            if (known && pickLastTiles != null && pickLastTiles.Count > 0)
            {
                lastSupplied = StretchSupply.SuppliedCount(Root.Sim, Root.Player.Index, pickLastTiles);
                if (lastSupplied < pickLastTiles.Count) fix = FixFor(pickLastTiles);
            }
            float h = 62 + (fix != null ? 62 + (fix.Error != null ? 22 : 0) : 0);
            var r = Area(new Rect(W / 2 - 370, TopH + 10, 740, h));   // wide enough for the Russian banner text
            GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 28, 24), UiStyle.Ellipsize(Loc.T("ui_pick_border_banner"), label, r.width - 28), label);
            var g = DeleteGroupCommand.FindGroup(Root.Player, pickGroup);
            string sub = pickHover != null
                ? string.Format(Loc.T("ui_pick_hover"), Loc.T(Root.Sim.State.Countries[pickHover.Enemy].Tag), pickBand.Count)
                : "<color=" + UiStyle.HexMuted + ">" + (g != null ? g.Name : "") + " · F / Esc</color>";
            GUI.Label(new Rect(r.x + 14, r.y + 32, r.width - 28, 24), sub, small);
            if (fix != null)
            {
                string cover = string.Format(Loc.T("ui_supply_cover_front"), Loc.T(Root.Sim.State.Countries[pickLastEnemy].Tag), lastSupplied, pickLastTiles.Count);
                GUI.Label(new Rect(r.x + 14, r.y + 58, r.width - 28, 22), (lastSupplied == 0 ? "<color=" + UiStyle.HexBad + ">" : "<color=" + UiStyle.HexWarn + ">") + cover + "</color>", small);
                var btn = new Rect(r.x + 14, r.y + 82, r.width - 28, 28);
                if (Btn(btn, Loc.T("ui_fix_supply") + "  <color=" + UiStyle.HexMuted + ">$" + Fx.Format(fix.Cost, 0) + " · " + Root.Sim.Db.Rules.SupplyPointBuildDays + " " + Loc.T("ui_days") + "</color>", buttonC)) PickBuildSupply();   // a click that cannot work says why in a toast
                TipRoot(btn, FixTip(fix));
                if (fix.Error != null) GUI.Label(new Rect(r.x + 14, r.y + 112, r.width - 28, 22), "<color=" + UiStyle.HexBad + ">" + FixErrorText(fix) + "</color>", small);
            }

            // the text that follows the mouse: what a click will do, and whether the divisions can be supplied there
            if (Event.current.type != EventType.Repaint || pickHover == null) return;
            Vector2 m = MouseV();
            if (OverUi(m) && pickForcedTile == -2) return;
            var sb = new StringBuilder();
            sb.Append(string.Format(Loc.T("ui_pick_hover"), Loc.T(Root.Sim.State.Countries[pickHover.Enemy].Tag), pickBand.Count));
            int units = ArmyUnits(pickGroup).Count;
            bool part = pickBand.Count < pickHover.Tiles.Count && pickPressStretch != null;
            sb.Append("\n").Append(part ? string.Format(Loc.T("ui_pick_hover_part"), g != null ? g.Name : "", pickBand.Count) : string.Format(Loc.T("ui_pick_hover_click"), g != null ? g.Name : "", units));
            int supplied = StretchSupply.SuppliedCount(Root.Sim, Root.Player.Index, pickBand);
            if (!known) { }   // nothing is known about supply before the first day
            else if (supplied == 0) sb.Append("\n<color=" + UiStyle.HexWarn + ">").Append(Loc.T("ui_pick_no_supply")).Append("</color>");
            else if (supplied < pickBand.Count) sb.Append("\n").Append(string.Format(Loc.T("ui_pick_some_supply"), supplied, pickBand.Count));
            else sb.Append("\n").Append(SupplyCoverText(supplied, pickBand.Count));
            if (known && supplied < pickBand.Count) sb.Append("\n<color=" + UiStyle.HexMuted + ">").Append(Loc.T("ui_pick_fix_hint")).Append("</color>");
            tips.Add(new TipEntry { R = new Rect(m.x - 1, m.y - 1, 2, 2), Text = sb.ToString(), Bounds = new Rect(0, 0, 100000, 100000) });
        }

        // ------------------------------------------------------------------ auto-cover: toast + the covered borders light up for 2 seconds
        /// <summary>Auto-cover on or off. Switching it on makes sure there is a front against every neighbour (a standing front in peace), so there is something to hold, and lights every border for 2 seconds.</summary>
        public bool ToggleAutoCover()
        {
            var me = Root.Player; var sim = Root.Sim;
            bool on = !me.AutoCover;
            if (!Root.Issue(new SetAutoCoverCommand { CountryIndex = me.Index, On = on })) return false;
            if (!on) { Toast(Loc.T("ui_auto_cover_off")); return true; }
            var neighbours = DiplomacySystem.Neighbors(sim, me.Index);
            neighbours.Sort();
            foreach (int c in neighbours)
                if (sim.State.Countries[c].Alive && FrontSystem.FindFront(sim, me.Index, c) == null)
                    Root.Issue(new CreateStandingFrontCommand { CountryIndex = me.Index, Neighbour = c });
            FlashBorders(2f);
            Toast(Loc.T("ui_auto_cover_on"));
            return true;
        }

        /// <summary>Lights every border of the player's country with a neighbour for a moment.</summary>
        public void FlashBorders(float seconds)
        {
            var bands = new List<FrontLayer.Band>();
            foreach (var st in BorderStretch.All(Root.Sim, Root.Player.Index)) bands.Add(new FrontLayer.Band { Enemy = st.Enemy, Tiles = st.Tiles });
            Root.FrontView.Flash(bands, seconds);
        }
    }
}
