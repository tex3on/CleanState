using UnityEngine;

namespace GS.Game
{
    // The intro's only HUD element: the quiet hint "Click the globe" under the resting globe (3 s after the start, a short fade-in).
    public sealed partial class GameHud
    {
        int introWarm;   // repaints during the descent that already drew the hint invisibly (its glyphs are rasterised before it shows: no hitch at 3 s)

        partial void DrawIntroOverlay(float W, float H)
        {
            var intro = Root.Intro;
            if (intro == null || Event.current.type != EventType.Repaint) return;
            var st = new GUIStyle(label) { alignment = TextAnchor.UpperCenter, wordWrap = false };
            if (!intro.HintVisible)
            {
                if (intro.Current == IntroController.Stage.Descent && introWarm < 2)
                {
                    introWarm++;
                    BeginFade(0.004f);   // invisible (alpha 0 may be skipped by IMGUI)
                    GUI.Label(new Rect(0f, -200f, W, 30f), Loc.T("ui_intro_hint"), st);
                    if (menuWarm < 1 && MapMenuReady) { menuWarm++; DrawMapMenu(W, H); }   // the plate's glyphs and panels, drawn invisibly once
                    EndFade();
                }
                return;
            }
            var cam = Root.Cam.Cam; var g = Root.Globe;
            Vector3 bottom = cam.WorldToScreenPoint(new Vector3(g.Center.x, g.Center.y - g.Radius, 0f));
            float y = (Screen.height - bottom.y) / scale + 18f;
            var c = UiStyle.Muted; c.a = Mathf.Clamp01(intro.HintAge / 0.4f);
            st.normal.textColor = c;
            GUI.Label(new Rect(0f, Mathf.Min(y, H - 40f), W, 30f), Loc.T("ui_intro_hint"), st);
        }
    }
}
