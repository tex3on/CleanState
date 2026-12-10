using UnityEngine;

namespace GS.Game
{
    // The intro's only HUD element: the quiet hint "Click the globe" under the resting globe (3 s after the start, a short fade-in).
    public sealed partial class GameHud
    {
        partial void DrawIntroOverlay(float W, float H)
        {
            var intro = Root.Intro;
            if (intro == null || !intro.HintVisible || Event.current.type != EventType.Repaint) return;
            var cam = Root.Cam.Cam; var g = Root.Globe;
            Vector3 bottom = cam.WorldToScreenPoint(new Vector3(g.Center.x, g.Center.y - g.Radius, 0f));
            float y = (Screen.height - bottom.y) / scale + 18f;
            var st = new GUIStyle(label) { alignment = TextAnchor.UpperCenter, wordWrap = false };
            var c = UiStyle.Muted; c.a = Mathf.Clamp01(intro.HintAge / 0.4f);
            st.normal.textColor = c;
            GUI.Label(new Rect(0f, Mathf.Min(y, H - 40f), W, 30f), Loc.T("ui_intro_hint"), st);
        }
    }
}
