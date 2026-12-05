using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    // The persistent start hint (batch item 5): while the human country has little supply on its border, a chip stands in the left rail above the event log (and a small warning badge sits
    // on the Fronts button) until a hub is built, supply reaches 30 % or the player closes it. The toast on day 1 is only the first nudge: it is gone after a few seconds and was missed
    // when the game starts paused, so the chip never depends on the player being quick. The rules and the numbers live in GameRoot (UpdateStartHint); this file only draws.
    public sealed partial class GameHud
    {
        float StartHintRailHeight() { return toast != null && Time.unscaledTime < toastUntil && Root.Current == GameRoot.Phase.Playing ? ToastHeight() + 8f : 0f; }

        /// <summary>Height of the toast as drawn in the left rail (the hint chip stands above it, never over it).</summary>
        float ToastHeight()
        {
            float iconW = toastIcon != null ? 34f : 0f;
            return Mathf.Max(label.CalcHeight(new GUIContent(toast), SideW - 28f - iconW) + 20f, toastIcon != null ? 44f : 0f);
        }

        /// <summary>The chip's button: builds the hub the one-click advice names for the border with the most tiles without supply (the same command as everywhere; only a click).</summary>
        public bool StartHintBuild()
        {
            var tiles = Root.StartHintTiles;
            if (!Root.StartHintActive || tiles == null || tiles.Count == 0) return false;
            return BuildSupplyFor(tiles);
        }

        void DrawStartHint(float W, float H)
        {
            if (!Root.StartHintActive || Root.Current != GameRoot.Phase.Playing || Root.StartHintTiles == null) return;
            string text = string.Format(Loc.T("ui_start_hint_chip"), Root.StartHintSupplied, Root.StartHintBorder);
            const float w = 244f, pad = 12f;
            float textW = w - pad * 2 - 30f - 26f;   // warning icon on the left, the close button on the right
            float th = label.CalcHeight(new GUIContent(text), textW);
            float h = pad + Mathf.Max(th, 28f) + 8f + 30f + pad;
            var r = new Rect(SideX, logTop - 12f - StartHintRailHeight() - h, w, h);
            Area(r); uiRects.Add(r);
            Icons.Draw(new Rect(r.x + pad, r.y + pad, 24, 24), "warning");
            GUI.Label(new Rect(r.x + pad + 30f, r.y + pad - 2f, textW, th + 4f), text, label);
            var close = new Rect(r.xMax - 26f - 4f, r.y + 6f, 24f, 24f);
            if (Btn(close, "×", buttonC)) Root.DismissStartHint();
            TipRoot(close, Loc.T("ui_tip_hint_dismiss"));
            var fix = FixFor(Root.StartHintTiles);
            var btn = new Rect(r.x + pad, r.yMax - pad - 30f, w - pad * 2, 30f);
            if (Btn(btn, FixButtonText(fix), buttonOnC, "supply_point")) StartHintBuild();   // a click that cannot work says why in a toast
            TipRoot(btn, Loc.T("ui_fix_supply") + "\n\n" + FixTip(fix));
        }

        /// <summary>A small warning badge on the Fronts button while the hint is up (the chip is the real message; the badge says where else to look).</summary>
        void DrawStartHintBadge(Rect frontsButton)
        {
            if (!Root.StartHintActive) return;
            var b = new Rect(frontsButton.xMax - 14f, frontsButton.y - 6f, 20f, 20f);
            UiStyle.Round(b, UiStyle.Ink, 10f);
            Icons.Draw(new Rect(b.x + 2, b.y + 2, 16, 16), "warning");
            TipRoot(b, string.Format(Loc.T("ui_start_hint_chip"), Root.StartHintSupplied, Root.StartHintBorder));
        }
    }
}
