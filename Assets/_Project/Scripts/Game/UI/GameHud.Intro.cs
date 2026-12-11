using UnityEngine;

namespace GS.Game
{
    // The intro's only HUD element (Intro polish, item 2): "Click the globe" in the display face (Caveat, paper on black), centred under the
    // globe. It fades in 3 s after the start and breathes slowly (opacity 100 % .. 40 %, never lower); a click on the globe fades it out.
    // The opacity comes from IntroController.HintAlpha (AnimClock: continuous, no steps).
    public sealed partial class GameHud
    {
        int introWarm;   // repaints during the descent that already drew the hint invisibly (its glyphs are rasterised before it shows: no hitch at 3 s)

        /// <summary>The hint's rectangle on the canvas: centred under the globe (22 units below its lowest point), always on the screen.</summary>
        Rect IntroHintRect(float W, float H)
        {
            var cam = Root.Cam.Cam; var g = Root.Globe;
            Vector3 bottom = cam.WorldToScreenPoint(new Vector3(g.Center.x, g.Center.y - g.Radius, 0f));
            float h = UiStyle.HandSize * 1.5f;
            float y = (Screen.height - bottom.y) / scale + 22f;
            return new Rect(0f, Mathf.Min(y, H - h - 8f), W, h);
        }

        partial void DrawIntroOverlay(float W, float H)
        {
            var intro = Root.Intro;
            if (intro == null || Event.current.type != EventType.Repaint) return;
            float a = intro.HintAlpha;
            if (a <= 0.001f)
            {
                if (intro.Current == IntroController.Stage.Descent && introWarm < 2)
                {
                    introWarm++;
                    BeginFade(0.004f);   // invisible (alpha 0 may be skipped by IMGUI)
                    GUI.Label(new Rect(0f, -200f, W, 60f), Loc.T("ui_intro_hint"), hand);
                    if (menuWarm < 1 && MapMenuReady) { menuWarm++; DrawMapMenu(W, H); }   // the plate's glyphs and panels, drawn invisibly once
                    EndFade();
                }
                return;
            }
            BeginFade(a);
            GUI.Label(IntroHintRect(W, H), Loc.T("ui_intro_hint"), hand);
            EndFade();
        }
    }
}
