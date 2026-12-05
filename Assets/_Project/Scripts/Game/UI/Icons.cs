using System.Collections.Generic;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// The icon set (Resources/Icons, made by Tools/ui/icons/make_icons.py --export, spec in Docs/UI_STYLE.md section 9). Every icon exists as a 64 px original and as
    /// pre-rendered 16 / 20 / 24 / 28 / 32 / 40 / 48 px versions. The HUD canvas is scaled to the window (0.8 at 1280x720, 1.2 at 1920x1080), so an icon is drawn
    /// with the texture whose size is nearest to its size in SCREEN pixels, 1 texel = 1 pixel, point filtering, snapped to a whole screen pixel: never blurry.
    /// </summary>
    public static class Icons
    {
        static readonly int[] Sizes = { 16, 20, 24, 28, 32, 40, 48, 64 };
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        /// <summary>Screen pixels per canvas unit (the HUD canvas is VirtualHeight units tall).</summary>
        public static float Scale { get { return Screen.height / GameHud.VirtualHeight; } }

        public static int NearestSize(float screenPx)
        {
            int best = Sizes[0];
            foreach (int s in Sizes) if (Mathf.Abs(s - screenPx) < Mathf.Abs(best - screenPx)) best = s;
            return best;
        }

        public static Texture2D Get(string name, int size)
        {
            string key = name + "_" + size;
            Texture2D t;
            if (cache.TryGetValue(key, out t)) return t;
            t = Resources.Load<Texture2D>("Icons/" + (size == 64 ? name : key));
            if (t != null) { t.filterMode = FilterMode.Point; t.wrapMode = TextureWrapMode.Clamp; }   // also set by the import postprocessor; this keeps a player build honest
            cache[key] = t;
            return t;
        }

        /// <summary>The rectangle (canvas units) an icon takes when drawn centred in `box`: the nearest pre-rendered size, snapped to a whole screen pixel. `px` = texture size.</summary>
        public static Rect Place(Rect box, out int px)
        {
            float scale = Scale;
            px = NearestSize(Mathf.Min(box.width, box.height) * scale);
            float size = px / scale;
            // GUIToScreenPoint(zero) = offset of the enclosing groups in canvas units
            Vector2 o = GUIUtility.GUIToScreenPoint(Vector2.zero);
            float ax = o.x + box.x + (box.width - size) * 0.5f, ay = o.y + box.y + (box.height - size) * 0.5f;
            return new Rect(Mathf.Round(ax * scale) / scale - o.x, Mathf.Round(ay * scale) / scale - o.y, size, size);
        }

        /// <summary>Draws an icon centred in `box` (canvas units) at the pixel size of the nearest texture; alpha &lt; 1 = disabled look. Returns the rectangle it took.</summary>
        public static Rect Draw(Rect box, string name, float alpha = 1f)
        {
            int px;
            Rect r = Place(box, out px);
            if (Event.current.type != Repaint || string.IsNullOrEmpty(name)) return r;
            var tex = Get(name, px);
            if (tex != null) GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, alpha), 0f, 0f);
            return r;
        }

        static EventType Repaint { get { return EventType.Repaint; } }

        /// <summary>An icon straight on the map: it never sits on a bare country colour (cream and yellow glyphs vanish on FES / FOR yellow), it gets a dark rounded plate.</summary>
        public static void DrawOnMap(Rect box, string name)
        {
            if (Event.current.type != EventType.Repaint) return;
            UiStyle.Round(new Rect(box.x - 3f, box.y - 3f, box.width + 6f, box.height + 6f), new Color(UiStyle.Ink.r, UiStyle.Ink.g, UiStyle.Ink.b, 0.92f), UiStyle.RadiusSmall);
            Draw(box, name);
        }
    }
}
