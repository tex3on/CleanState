using System.Collections.Generic;
using System.Text;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // The end of a cycle (week 2 batch, items 4-7), in the notebook style (Docs/UI_STYLE.md section 10):
    //   Erasing  - the Great Coming: a blank sheet of squared paper sweeps over the map (2 s, ease-out; instant with "Map animations" off);
    //   Summary  - a notebook page: cycle number, years, the player's country (regions, wars, peace deals, style), the biggest event, the world (top 3, scars);
    //   Cards    - "Choose your Legacy": the three offered cards (one plus, one minus each) and the cards already held;
    //   Replace  - the legacy is full: which held card gives way to the new one;
    //   PageTurn - the world is rebuilt (GameRoot.StartNextCycle) and the blank page turns away with an ink page edge (0.6 s).
    // Pages are paper (NotebookPalette.Paper) with the faint grid, ink text and an ink page edge; buttons are the HUD buttons (UiStyle).
    public sealed partial class GameHud
    {
        public enum CycleStage { None, Erasing, Summary, Cards, Replace, PageTurn }
        public const float EraseSeconds = 2.0f, PageTurnSeconds = 0.6f;

        CycleStage cycleStage = CycleStage.None;
        float cycleStageAt;
        string replacePick;
        GUIStyle pageTitle, pageH2, pageText, pageSmall, pageWrap, pageCaps;

        public CycleStage Stage { get { return cycleStage; } }

        /// <summary>The Great Coming happened (GameRoot saw "cycle:end"): the erase starts, then the summary page.</summary>
        public void BeginCycleEnd()
        {
            panel = Panel.None; armyWindowOpen = false; dealWar = 0;
            cycleStageAt = AnimClock.Now;
            cycleStage = AnimClock.MapAnimations ? CycleStage.Erasing : CycleStage.Summary;
            Root.Map.SetCover(0f, cycleStage == CycleStage.Erasing ? 0f : 1f, false);
        }

        /// <summary>A save loaded while the cards wait: the page is already blank, the summary is open.</summary>
        public void ShowCycleSummaryNow() { cycleStage = CycleStage.Summary; Root.Map.SetCover(0f, 1f, false); }

        /// <summary>The world was rebuilt: the blank page turns away (or vanishes at once with animations off).</summary>
        public void BeginPageTurn()
        {
            cycleStageAt = AnimClock.Now;
            cycleStage = CycleStage.PageTurn;
            Root.Map.SetCover(0f, 1f, false);
            if (!AnimClock.MapAnimations) FinishPageTurn();
        }

        void FinishPageTurn()
        {
            Root.Map.SetCover(0f, 0f, false);
            cycleStage = CycleStage.None;
            Root.EnterNewCycle();
        }

        /// <summary>Animation steps of the erase and the page turn (called every frame from Update).</summary>
        void UpdateCycle()
        {
            if (cycleStage == CycleStage.Erasing)
            {
                float t = (AnimClock.Now - cycleStageAt) / EraseSeconds;
                Root.Map.SetCover(0f, AnimClock.EaseOut(t), false);
                if (t >= 1f) { cycleStage = CycleStage.Summary; Root.Map.SetCover(0f, 1f, false); }
            }
            else if (cycleStage == CycleStage.PageTurn)
            {
                float t = (AnimClock.Now - cycleStageAt) / PageTurnSeconds;
                if (t >= 1f) FinishPageTurn();
                else Root.Map.SetCover(AnimClock.EaseOut(t), 1f, true);
            }
        }

        /// <summary>"Choose your Legacy" on the summary page.</summary>
        public bool CycleContinue()
        {
            if (cycleStage != CycleStage.Summary) return false;
            var s = Root.Sim.State;
            if (Legacy.OfferOf(s, s.PlayerCountry) == null) { NextCycleIfReady(); return true; }   // nothing to choose (no human offer): straight on
            cycleStage = CycleStage.Cards; return true;
        }

        /// <summary>Take a card: at once when there is room, else the replacement dialog opens.</summary>
        public bool CyclePick(string card)
        {
            var s = Root.Sim.State; var me = Root.Player;
            if (cycleStage != CycleStage.Cards || me == null) return false;
            var offer = Legacy.OfferOf(s, me.Index);
            if (offer == null || !offer.Cards.Contains(card)) return false;
            if (me.Legacy.Count >= Root.Sim.Db.Rules.LegacyMaxCards) { replacePick = card; cycleStage = CycleStage.Replace; return true; }
            if (!Root.Issue(new ChooseLegacyCommand { CountryIndex = me.Index, Card = card })) return false;
            NextCycleIfReady();
            return true;
        }

        /// <summary>In the replacement dialog: give up `held` for the picked card.</summary>
        public bool CycleReplace(string held)
        {
            var me = Root.Player;
            if (cycleStage != CycleStage.Replace || me == null || replacePick == null) return false;
            if (!Root.Issue(new ChooseLegacyCommand { CountryIndex = me.Index, Card = replacePick, Replace = held })) return false;
            replacePick = null;
            NextCycleIfReady();
            return true;
        }

        /// <summary>Back from the replacement dialog to the three cards.</summary>
        public void CycleBack() { if (cycleStage == CycleStage.Replace) { cycleStage = CycleStage.Cards; replacePick = null; } }

        void NextCycleIfReady()
        {
            if (!Cycles.ReadyToReset(Root.Sim.State)) return;
            Root.StartNextCycle();
        }

        // ------------------------------------------------------------------ drawing
        void PageStyles()
        {
            if (pageTitle != null && pageTitle.font == title.font) return;
            System.Func<GUIStyle, Color, GUIStyle> ink = (b, c) =>
            {
                var st = new GUIStyle(b) { richText = true };
                st.normal.textColor = st.hover.textColor = st.active.textColor = st.focused.textColor = c;
                return st;
            };
            var inkC = NotebookPalette.PageLine; Color pencil; ColorUtility.TryParseHtmlString(NotebookPalette.HexPencilText, out pencil);
            pageTitle = ink(title, inkC); pageH2 = ink(h2, inkC); pageText = ink(label, inkC); pageSmall = ink(small, pencil);
            pageWrap = ink(wrap, inkC); pageWrap.wordWrap = true;
            pageCaps = ink(chipCap, pencil);
        }

        /// <summary>A notebook page: paper, the faint squared grid fixed to the page, an ink edge (2 px). It takes the clicks (a UI rectangle).</summary>
        Rect Page(Rect r)
        {
            uiRects.Add(r);
            if (Event.current.type == EventType.Repaint)
            {
                UiStyle.Fill(r, NotebookPalette.Paper);
                float step = 24f;
                for (float x = r.x + step; x < r.xMax - 1f; x += step) UiStyle.Fill(new Rect(x, r.y, 1f, r.height), NotebookPalette.Grid);
                for (float y = r.y + step; y < r.yMax - 1f; y += step) UiStyle.Fill(new Rect(r.x, y, r.width, 1f), NotebookPalette.Grid);
                Outline(r, 2f);
            }
            return r;
        }

        static void Outline(Rect r, float w)
        {
            var c = NotebookPalette.PageLine;
            UiStyle.Fill(new Rect(r.x, r.y, r.width, w), c); UiStyle.Fill(new Rect(r.x, r.yMax - w, r.width, w), c);
            UiStyle.Fill(new Rect(r.x, r.y, w, r.height), c); UiStyle.Fill(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        void DrawCycleEnd(float W, float H)
        {
            if (Root.Sim == null) return;
            PageStyles();
            switch (cycleStage)
            {
                case CycleStage.Erasing: DrawErasingCaption(W); break;
                case CycleStage.Summary: DrawCycleSummary(W, H); break;
                case CycleStage.Cards: DrawLegacyCards(W, H); break;
                case CycleStage.Replace: DrawLegacyCards(W, H); DrawReplaceDialog(W, H); break;
            }
        }

        void DrawErasingCaption(float W)
        {
            string t = Loc.T("ui_cycle_great_coming");
            float w = pageTitle.CalcSize(new GUIContent(t)).x + 48f;
            var r = Page(new Rect(W * 0.5f - w * 0.5f, 40f, w, 56f));
            GUI.Label(r, t, new GUIStyle(pageTitle) { alignment = TextAnchor.MiddleCenter });
        }

        CycleRecord LastRecord { get { var h = Root.Sim.State.CycleHistory; return h.Count > 0 ? h[h.Count - 1] : null; } }

        /// <summary>The cycle summary page (item 5).</summary>
        void DrawCycleSummary(float W, float H)
        {
            var s = Root.Sim.State; var rec = LastRecord; var me = Root.Player;
            if (rec == null) return;
            float pw = Mathf.Min(760f, W - 80f), ph = Mathf.Min(700f, H - 60f);
            var r = Page(new Rect(W * 0.5f - pw * 0.5f, H * 0.5f - ph * 0.5f, pw, ph));
            float x = r.x + 40f, w = r.width - 80f, y = r.y + 28f;
            GUI.Label(new Rect(x, y, w, 18f), UiStyle.Caps(Loc.T("ui_cycle_great_coming")), pageCaps); y += 22f;
            GUI.Label(new Rect(x, y, w, 36f), string.Format(Loc.T("ui_cycle_summary_title"), rec.Number), pageTitle); y += 40f;
            double years = rec.Days / 365.0;
            GUI.Label(new Rect(x, y, w, 22f), string.Format(Loc.T("ui_cycle_years"), rec.Start, rec.End, years.ToString("0.0")), pageSmall); y += 34f;

            // the player's country
            if (me != null && me.Index < rec.Countries.Count)
            {
                var c = rec.Countries[me.Index];
                PageSection(ref y, x, w, Loc.T("ui_cycle_your_country") + " · " + Loc.T(me.Tag));
                PageLine(ref y, x, w, string.Format(Loc.T("ui_cycle_regions"), c.RegionsStart, c.RegionsEnd, Signed(c.RegionsEnd - c.RegionsStart)));
                PageLine(ref y, x, w, string.Format(Loc.T("ui_cycle_wars"), c.WarsWon, c.WarsLost, c.WarsDrawn));
                PageLine(ref y, x, w, string.Format(Loc.T("ui_cycle_peace"), c.PeaceDeals));
                PageLine(ref y, x, w, string.Format(Loc.T("ui_cycle_style"), "<b>" + Loc.T("style_" + c.Style) + "</b>"));
                y += 10f;
            }
            // the biggest event
            PageSection(ref y, x, w, Loc.T("ui_cycle_biggest"));
            PageLine(ref y, x, w, rec.Biggest != null ? rec.Biggest.Date + "  " + CauseText(s, rec.Biggest) + "  <color=" + NotebookPalette.HexMinus + ">+" + Fx.Format(rec.Biggest.Amount, 1) + "</color>" : Loc.T("ui_cycle_none"));
            y += 10f;
            // the world
            PageSection(ref y, x, w, Loc.T("ui_cycle_world"));
            var order = new List<int>(); for (int i = 0; i < rec.Countries.Count; i++) order.Add(i);
            order.Sort((a, b) => rec.Countries[a].RegionsEnd != rec.Countries[b].RegionsEnd ? rec.Countries[b].RegionsEnd.CompareTo(rec.Countries[a].RegionsEnd) : a.CompareTo(b));
            PageLine(ref y, x, w, Loc.T("ui_cycle_top") + ":");
            for (int k = 0; k < 3 && k < order.Count; k++)   // one line each: long country names never run off the page
                PageLine(ref y, x + 18f, w - 18f, (k + 1) + ".  " + Loc.T(s.Countries[order[k]].Tag) + "  <b>" + rec.Countries[order[k]].RegionsEnd + "</b>");
            PageLine(ref y, x, w, string.Format(Loc.T("ui_cycle_scars"), rec.NewBattleScars, rec.NewFrontierScars));
            PageLine(ref y, x, w, "<color=" + NotebookPalette.HexPencilText + ">" + string.Format(Loc.T("ui_cycle_winner"), Loc.T(s.Countries[rec.Winner].Tag), (int)System.Math.Abs(System.Math.Round(Root.Sim.Db.Rules.CycleWinnerOpinion))) + "</color>", true);

            var br = new Rect(r.x + r.width * 0.5f - 170f, r.yMax - 66f, 340f, 42f);
            if (UiStyle.PageButton(br, Loc.T("ui_cycle_choose"), pageH2)) CycleContinue();
        }

        static string Signed(int v) { return v > 0 ? "+" + v : (v < 0 ? "−" + (-v) : "±0"); }

        void PageSection(ref float y, float x, float w, string text)
        {
            GUI.Label(new Rect(x, y, w, 26f), text, pageH2); y += 28f;
            if (Event.current.type == EventType.Repaint) UiStyle.Fill(new Rect(x, y - 2f, w, 1f), NotebookPalette.PageLine);
            y += 6f;
        }

        void PageLine(ref float y, float x, float w, string text, bool wrapIt = false)
        {
            var st = wrapIt ? pageWrap : pageText;
            float h = wrapIt ? Mathf.Max(22f, st.CalcHeight(new GUIContent(text), w)) : 24f;
            GUI.Label(new Rect(x, y, w, h), text, st); y += h + 2f;
        }

        // ------------------------------------------------------------------ legacy cards (item 6)
        void DrawLegacyCards(float W, float H)
        {
            var s = Root.Sim.State; var me = Root.Player; if (me == null) return;
            var offer = Legacy.OfferOf(s, me.Index);
            float pw = Mathf.Min(1040f, W - 60f), ph = Mathf.Min(560f, H - 40f);
            var r = Page(new Rect(W * 0.5f - pw * 0.5f, H * 0.5f - ph * 0.5f, pw, ph));
            float x = r.x + 36f, w = r.width - 72f, y = r.y + 26f;
            GUI.Label(new Rect(x, y, w, 36f), Loc.T("ui_legacy_title"), pageTitle); y += 40f;
            string intro = string.Format(Loc.T("ui_legacy_text"), Loc.T(me.Tag), Root.Sim.Db.Rules.LegacyMaxCards);
            float ih = pageWrap.CalcHeight(new GUIContent(intro), w);
            GUI.Label(new Rect(x, y, w, ih), intro, pageWrap); y += ih + 14f;
            if (offer == null) return;
            float gap = 18f, cw = (w - gap * 2f) / 3f, ch = Mathf.Min(250f, r.yMax - y - 150f);
            for (int i = 0; i < offer.Cards.Count && i < 3; i++)
            {
                var cr = new Rect(x + i * (cw + gap), y, cw, ch);
                DrawCard(cr, offer.Cards[i], offer.Cards[i] == Legacy.Revanche ? offer.RevancheTarget : (offer.Cards[i] == Legacy.OldOaths ? offer.OathPartner : -1), true);
            }
            y += ch + 18f;
            // the cards already held
            PageSection(ref y, x, w, string.Format(Loc.T("ui_legacy_held"), me.Legacy.Count, Root.Sim.Db.Rules.LegacyMaxCards));
            if (me.Legacy.Count == 0) { PageLine(ref y, x, w, "<color=" + NotebookPalette.HexPencilText + ">" + Loc.T("ui_legacy_none") + "</color>"); return; }
            float hw = (w - gap * 2f) / 3f;
            for (int i = 0; i < me.Legacy.Count; i++)
            {
                var l = me.Legacy[i]; var hr = new Rect(x + i * (hw + gap), y, hw, 52f);
                if (Event.current.type == EventType.Repaint) Outline(hr, 1.5f);
                GUI.Label(new Rect(hr.x + 10f, hr.y + 4f, hr.width - 20f, 22f), "<b>" + Loc.T(l.Id) + "</b>", pageText);
                GUI.Label(new Rect(hr.x + 10f, hr.y + 26f, hr.width - 20f, 20f), UiStyle.Caps(Loc.T("style_" + Legacy.StyleOf(l.Id))) + " · " + string.Format(Loc.T("ui_legacy_since"), l.Cycle), pageSmall);
                TipRoot(hr, CardTip(l.Id, l.Target));
            }
        }

        /// <summary>One card: style, name, the plus (green ink), the minus (red ink), and the Take button. Hover: the outline gets 1 px thicker.</summary>
        void DrawCard(Rect cr, string id, int target, bool take)
        {
            bool hover = cr.Contains(MouseV());
            if (Event.current.type == EventType.Repaint) Outline(cr, hover ? 2.5f : 1.5f);
            float x = cr.x + 16f, w = cr.width - 32f, y = cr.y + 14f;
            GUI.Label(new Rect(x, y, w, 18f), UiStyle.Caps(Loc.T("style_" + Legacy.StyleOf(id))), pageCaps); y += 20f;
            GUI.Label(new Rect(x, y, w, 30f), Loc.T(id), pageH2); y += 36f;
            string plus, minus; CardLines(id, target, out plus, out minus);
            string pt = "<color=" + NotebookPalette.HexPlus + ">+  " + plus + "</color>", mt = "<color=" + NotebookPalette.HexMinus + ">−  " + minus + "</color>";
            float h1 = pageWrap.CalcHeight(new GUIContent(pt), w), h2 = pageWrap.CalcHeight(new GUIContent(mt), w);
            GUI.Label(new Rect(x, y, w, h1), pt, pageWrap); y += h1 + 8f;
            GUI.Label(new Rect(x, y, w, h2), mt, pageWrap);
            if (take)
            {
                var br = new Rect(x, cr.yMax - 46f, w, 32f);
                if (UiStyle.PageButton(br, Loc.T("ui_legacy_take"), pageText)) CyclePick(id);
            }
        }

        string CardTip(string id, int target)
        {
            string plus, minus; CardLines(id, target, out plus, out minus);
            return "<b>" + Loc.T(id) + "</b>\n+ " + plus + "\n− " + minus;
        }

        static string SPct(double v) { int p = (int)System.Math.Round(v * 100); return (p >= 0 ? "+" : "−") + System.Math.Abs(p) + " %"; }
        static string Num(double v) { int p = (int)System.Math.Round(v); return (p >= 0 ? "+" : "−") + System.Math.Abs(p); }

        /// <summary>The plus and the minus of a card with the numbers from rules.json (and its target country, if it has one).</summary>
        void CardLines(string id, int target, out string plus, out string minus)
        {
            var r = Root.Sim.Db.Rules; var s = Root.Sim.State;
            string who = target >= 0 && target < s.Countries.Count ? Loc.T(s.Countries[target].Tag) : "?";
            switch (id)
            {
                case Legacy.Veterans: plus = string.Format(Loc.T(id + "_plus"), Num(r.LegacyVeteransExperience), SPct(r.LegacyVeteransExperience / r.ExperienceMax * r.ExperienceBonusMax)); minus = string.Format(Loc.T(id + "_minus"), Num(r.LegacyVeteransOpinion)); break;
                case Legacy.OldTrenches: plus = string.Format(Loc.T(id + "_plus"), SPct(r.LegacyTrenchesDefence)); minus = string.Format(Loc.T(id + "_minus"), SPct(r.LegacyTrenchesConstruction)); break;
                case Legacy.Revanche: plus = string.Format(Loc.T(id + "_plus"), SPct(r.LegacyRevancheAttack), who); minus = string.Format(Loc.T(id + "_minus"), SPct(r.LegacyRevancheStability)); break;
                case Legacy.Factories: plus = string.Format(Loc.T(id + "_plus"), SPct(r.LegacyFactoriesProduction)); minus = string.Format(Loc.T(id + "_minus"), r.LegacyFactoriesDivisions); break;
                case Legacy.OldRoads: plus = string.Format(Loc.T(id + "_plus"), Num(r.LegacyRoadsHubs)); minus = string.Format(Loc.T(id + "_minus"), SPct(r.LegacyRoadsIncome)); break;
                case Legacy.Granaries: plus = string.Format(Loc.T(id + "_plus"), SPct(r.LegacyGranariesFood)); minus = string.Format(Loc.T(id + "_minus"), SPct(r.LegacyGranariesManpower)); break;
                case Legacy.OldOaths: plus = string.Format(Loc.T(id + "_plus"), who, r.LegacyOathsYears); minus = string.Format(Loc.T(id + "_minus"), who); break;
                case Legacy.Peacemaker: plus = string.Format(Loc.T(id + "_plus"), SPct(-r.LegacyPeacemakerTension).TrimStart('+')); minus = string.Format(Loc.T(id + "_minus"), SPct(r.LegacyPeacemakerWarScore)); break;
                case Legacy.TrustedName: plus = string.Format(Loc.T(id + "_plus"), Num(r.LegacyTrustedOpinion)); minus = string.Format(Loc.T(id + "_minus"), SPct(r.LegacyTrustedUpkeep)); break;
                default: plus = minus = "?"; break;
            }
        }

        /// <summary>The legacy is full: a smaller page over the cards asks which held card gives way.</summary>
        void DrawReplaceDialog(float W, float H)
        {
            var me = Root.Player; if (me == null || replacePick == null) return;
            float pw = Mathf.Min(620f, W - 120f);
            string text = string.Format(Loc.T("ui_legacy_replace_text"), Loc.T(replacePick));
            PageStyles();
            float th = pageWrap.CalcHeight(new GUIContent(text), pw - 64f);
            float ph = 30f + 36f + th + 16f + me.Legacy.Count * 66f + 64f;
            var r = Page(new Rect(W * 0.5f - pw * 0.5f, H * 0.5f - ph * 0.5f, pw, ph));
            float x = r.x + 32f, w = r.width - 64f, y = r.y + 24f;
            GUI.Label(new Rect(x, y, w, 34f), Loc.T("ui_legacy_replace_title"), pageTitle); y += 40f;
            GUI.Label(new Rect(x, y, w, th), text, pageWrap); y += th + 16f;
            foreach (var l in new List<LegacyCard>(me.Legacy))
            {
                var row = new Rect(x, y, w, 56f);
                if (Event.current.type == EventType.Repaint) Outline(row, 1.5f);
                GUI.Label(new Rect(row.x + 12f, row.y + 4f, row.width - 190f, 24f), "<b>" + Loc.T(l.Id) + "</b>", pageText);
                string plus, minus; CardLines(l.Id, l.Target, out plus, out minus);
                GUI.Label(new Rect(row.x + 12f, row.y + 28f, row.width - 190f, 24f), UiStyle.Ellipsize(plus, pageSmall, row.width - 190f), pageSmall);
                TipRoot(row, CardTip(l.Id, l.Target));
                if (UiStyle.PageButton(new Rect(row.xMax - 168f, row.y + 12f, 156f, 32f), Loc.T("ui_legacy_give_up"), pageText)) CycleReplace(l.Id);
                y += 66f;
            }
            if (UiStyle.PageButton(new Rect(r.x + r.width * 0.5f - 90f, r.yMax - 50f, 180f, 34f), Loc.T("ui_back"), pageText)) CycleBack();
        }
    }
}
