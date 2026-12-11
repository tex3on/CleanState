using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GS.Game
{
    // The "Clean State" wordmark (Intro polish, item 3). Four variants live in Resources/Ink/logo_a..d.png (Tools/ui/logo/make_logo.py,
    // Docs/ui/logo_variants.png); the one drawn is named in StreamingAssets/Data/ui/logo.json ("variant": "a" by default), so it is switched
    // without code. On the map menu it stands in the top-left corner on the paper margin, never over a menu island. The first time the menu
    // shows (the intro's hand-over) it writes itself: an ink reveal from the top down (1 s, ease-out, a soft wet edge); afterwards it is simply there.
    public sealed partial class GameHud
    {
        public const float LogoRevealSeconds = 1.0f;
        const float LogoAspect = 1200f / 340f;
        Texture2D logoTex; string logoVariant; bool logoLoaded;
        float logoRevealAt = -1f;

        /// <summary>The variant in use ("a".."d"), after loading logo.json.</summary>
        public string LogoVariant { get { LoadLogo(); return logoVariant; } }
        /// <summary>Where the logo was last drawn (canvas units), for the autotest's overlap check.</summary>
        public Rect LogoRect { get; private set; }
        /// <summary>How far the ink has written the logo (0..1).</summary>
        public float LogoReveal { get { return logoRevealAt < 0f ? 0f : (AnimClock.MapAnimations && (!AutoTestRunner.Active || AnimClock.Frozen) ? AnimClock.EaseOut((AnimClock.Now - logoRevealAt) / LogoRevealSeconds) : 1f); } }

        void LoadLogo()
        {
            if (logoLoaded) return;
            logoLoaded = true; logoVariant = "a";
            try
            {
                string path = Path.Combine(Root.DataRoot, "ui", "logo.json");
                if (File.Exists(path))
                {
                    string v = ((string)JObject.Parse(File.ReadAllText(path))["variant"] ?? "a").Trim().ToLowerInvariant();
                    if (v == "a" || v == "b" || v == "c" || v == "d") logoVariant = v;
                    else Debug.LogWarning("[Logo] unknown variant '" + v + "' in logo.json, using a");
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Logo] " + e.Message); }
            logoTex = Resources.Load<Texture2D>("Ink/logo_" + logoVariant);
            if (logoTex == null) Debug.LogWarning("[Logo] Resources/Ink/logo_" + logoVariant + " is missing");
        }

        /// <summary>The menu action whose island (any of its tiles, with a little margin) lies under the canvas rectangle, or null.</summary>
        public string MenuIslandUnder(Rect canvasRect)
        {
            if (!MapMenuReady || canvasRect.width <= 0f) return null;
            float pad = 6f;
            var g = Root.Sim.Graph;
            foreach (var it in menuItems.Values)
                foreach (int t in it.Tiles)
                {
                    var p = WorldToCanvas(MapSpace.Center(g, t));
                    if (p.x > canvasRect.xMin - pad && p.x < canvasRect.xMax + pad && p.y > canvasRect.yMin - pad && p.y < canvasRect.yMax + pad) return it.Action;
                }
            return null;
        }

        /// <summary>Starts the ink reveal the first time the menu shows; later menus show the logo at once.</summary>
        void StartLogoReveal() { if (logoRevealAt < 0f) logoRevealAt = AnimClock.Now; }

        /// <summary>The logo's rectangle: top-left, as wide as the paper margin allows (the menu islands lie on the map, right of the margin).</summary>
        Rect LogoPlace(float margin)
        {
            float w = Mathf.Clamp(margin - 22f, 180f, 380f);
            return new Rect(12f, 10f, w, w / LogoAspect);
        }

        /// <summary>Draws the logo in `r`, written down to `reveal` (0..1) with a soft wet edge (6 bands fading out over 8 % of its height).</summary>
        void DrawLogo(Rect r, float reveal)
        {
            LoadLogo();
            LogoRect = r;
            if (logoTex == null || Event.current.type != EventType.Repaint || reveal <= 0f) return;
            const float Edge = 0.08f; const int Bands = 6;
            float solid = Mathf.Clamp01(reveal * (1f + Edge) - Edge);       // fully inked down to here (share of the height, from the top)
            var c = new Color(1f, 1f, 1f, GUI.color.a);
            if (solid > 0f) DrawLogoRows(r, 0f, solid, c);
            for (int i = 0; i < Bands; i++)
            {
                float a0 = solid + Edge * i / Bands, a1 = solid + Edge * (i + 1) / Bands;
                if (a0 >= 1f) break;
                c.a = GUI.color.a * (1f - (i + 0.5f) / Bands);
                DrawLogoRows(r, a0, Mathf.Min(1f, a1), c);
            }
        }

        void DrawLogoRows(Rect r, float top, float bottom, Color c)
        {
            if (bottom <= top) return;
            var dst = new Rect(r.x, r.y + r.height * top, r.width, r.height * (bottom - top));
            var keep = GUI.color; GUI.color = c;
            GUI.DrawTextureWithTexCoords(dst, logoTex, new Rect(0f, 1f - bottom, 1f, bottom - top), true);   // uv origin bottom-left
            GUI.color = keep;
        }
    }
}
