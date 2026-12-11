using System;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// The intro (week 1 batch, item 5; Intro polish, items 1, 2 and 4). After the Unity splash: a black screen; the globe comes down from above the screen to the centre
    /// (2.5 s, ease-out) while it turns (one turn in 24 s); 3 s after the start the hint "Click the globe" (display face) fades in under it and breathes.
    /// Any key or click during the descent jumps to the resting globe. A click ON the globe: it stops and CRUMPLES into a ball of paper (0.5 s), then the
    /// ball is pulled open and UNCRUMPLES into the flat map (1.2 s, creases fading as the sheet flattens) that lands exactly on the real map; the map
    /// layers switch on under the flat sheet, which then fades (settle, 0.3 s), and the game lands on the map menu. All procedural (NotebookGlobe shader).
    /// With "Map animations" off a click is a short cross-fade (0.35 s) from the globe to the map instead.
    /// Every time comes from AnimClock (the autotest freezes and steps it). Skipped with the setting "Skip intro" and in every autotest
    /// script that does not ask for it ("intro": true). Pure view: the game state is not touched.
    /// </summary>
    public sealed class IntroController : MonoBehaviour
    {
        public const float DescentSeconds = 2.5f, HintAfterSeconds = 3f, HintFadeIn = 0.8f, HintBreath = 3.2f, HintFadeOut = 0.35f,
                           CrumpleSeconds = 0.5f, UncrumpleSeconds = 1.2f, SettleSeconds = 0.3f, CrossFadeSeconds = 0.35f,
                           BallShare = 0.5f, TurnPeriod = 24f, RadiusShare = 0.38f;
        public enum Stage { Off, Descent, Rest, Crumple, Uncrumple, Settle, CrossFade, Done }

        /// <summary>Sound hooks (no audio files yet): "crumple" at the click, "uncrumple" when the ball starts to open.</summary>
        public static event Action<string> Sound;

        public Stage Current { get; private set; }
        public GameRoot Root;
        float startAt, clickAt, openAt, settleAt, spinAt, lonAtClick, radiusAtClick, hintGoneFrom = -1f;
        int warmFrames;   // the first frames draw the map layers under the black sheet, so their first real draw costs nothing (Intro polish, item 1)

        public bool Active { get { return Current != Stage.Off && Current != Stage.Done; } }
        /// <summary>Opening parameter now (0 = the ball, 1 = the flat map), for the autotest and the HUD.</summary>
        public float UnrollNow { get; private set; }
        /// <summary>How crumpled the paper is now (0..1).</summary>
        public float CrumpleNow { get; private set; }
        /// <summary>Progress of the whole crumple transition (0 = the click, 1 = the flat sheet on the map), for the autotest.</summary>
        public float TransitionNow { get; private set; }

        /// <summary>Seconds the hint has been shown (negative = not yet).</summary>
        public float HintAge { get { return AnimClock.Now - startAt - HintAfterSeconds; } }

        /// <summary>
        /// Opacity of the hint "Click the globe" (Intro polish, item 2): 0 for the first 3 s of the descent / rest, then a fade-in (0.8 s ease-out)
        /// and a slow breathing (a 3.2 s cosine between 100 % and 40 %, never lower); a click on the globe fades it out (0.35 s) from where it was.
        /// </summary>
        public float HintAlpha
        {
            get
            {
                if (Current == Stage.Rest) return HintAt(HintAge);
                if (hintGoneFrom > 0f && (Current == Stage.Crumple || Current == Stage.Uncrumple || Current == Stage.CrossFade))
                    return hintGoneFrom * (1f - AnimClock.EaseOut((AnimClock.Now - clickAt) / HintFadeOut));
                return 0f;
            }
        }
        public bool HintVisible { get { return HintAlpha > 0.001f; } }

        static float HintAt(float age)
        {
            if (age <= 0f) return 0f;
            float breath = 0.7f + 0.3f * Mathf.Cos(2f * Mathf.PI * age / HintBreath);   // 1.0 .. 0.4
            return AnimClock.EaseOut(age / HintFadeIn) * breath;
        }

        /// <summary>Smooth both ways (crumpling accelerates and settles): 3t^2 - 2t^3.</summary>
        static float EaseInOut(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        public void Begin()
        {
            var g = Root.Globe;
            if (!g.Built) g.Build(Root.Map);
            Root.Cam.Frame(MapSpace.Bounds(Root.Sim.Graph));
            startAt = spinAt = AnimClock.Now; Current = Stage.Descent; UnrollNow = 0f; CrumpleNow = 0f; TransitionNow = 0f; hintGoneFrom = -1f;
            g.Unroll = 0f; g.Crumple = 0f; g.Alpha = 1f; g.BackdropAlpha = 1f; g.TiltForTest = 0f;
            g.SetVisible(true);
            Root.Hud.Suppressed = true;
            Root.Units.SetVisible(false);
            Root.Map.SetIntroReveal(1f);   // warm-up: the layers draw once under the opaque black sheet (no first-use hitch when the map comes in)
            Root.Map.HoldBoil = true;      // the ocean strokes stand still during the intro (the stepped boil is for the game map only)
            warmFrames = 2;
            Root.Hud.PrewarmMenu();
            Place();
        }

        /// <summary>Any key or click: during the descent it jumps to the resting globe; on the resting globe a click inside it starts the crumple.</summary>
        public void Input(bool click, bool key, Vector2 screenPos)
        {
            if (Current == Stage.Descent && (click || key)) { startAt = AnimClock.Now - DescentSeconds; Current = Stage.Rest; return; }
            if (Current == Stage.Rest && click && OnGlobe(screenPos)) ClickGlobe();
        }

        /// <summary>True when the screen point (pixels, origin bottom-left) is on the globe.</summary>
        public bool OnGlobe(Vector2 screenPos)
        {
            var cam = Root.Cam.Cam; Vector2 w = cam.ScreenToWorldPoint(screenPos);
            return (w - Root.Globe.Center).magnitude <= Root.Globe.Radius;
        }

        /// <summary>The click on the resting globe (the autotest calls it directly).</summary>
        public void ClickGlobe()
        {
            if (Current == Stage.Descent) { startAt = AnimClock.Now - DescentSeconds; Current = Stage.Rest; }
            if (Current != Stage.Rest) return;
            hintGoneFrom = HintAt(HintAge);   // the hint fades out from the opacity it had at the click
            lonAtClick = Mathf.Repeat(Root.Globe.Lon0 + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;   // -pi..pi: the short way back to 0 while it crumples
            radiusAtClick = Root.Globe.Radius;
            clickAt = AnimClock.Now;
            Current = AnimClock.MapAnimations ? Stage.Crumple : Stage.CrossFade;
            if (Current == Stage.CrossFade) Root.Map.SetIntroReveal(1f);
            if (Sound != null && Current == Stage.Crumple) Sound("crumple");
        }

        void Update()
        {
            if (!Active || Root == null || Root.Globe == null) return;
            var mouse = GInput.MousePosition;
            Input(GInput.LeftClick, GInput.AnyKeyDown && !GInput.LeftClick, mouse);
            Advance();
        }

        /// <summary>Moves the stage on by the clock, then places the globe (Update, and the autotest after it moved a frozen clock).</summary>
        void Advance()
        {
            float now = AnimClock.Now;
            if (Current == Stage.Descent && now - startAt >= DescentSeconds) Current = Stage.Rest;
            if (Current == Stage.Crumple && now - clickAt >= CrumpleSeconds) { Current = Stage.Uncrumple; openAt = clickAt + CrumpleSeconds; if (Sound != null) Sound("uncrumple"); }
            if (Current == Stage.Uncrumple && now - openAt >= UncrumpleSeconds) { Current = Stage.Settle; settleAt = openAt + UncrumpleSeconds; }
            if (Current == Stage.Settle && now - settleAt >= SettleSeconds) { Finish(); return; }
            if (Current == Stage.CrossFade && now - clickAt >= CrossFadeSeconds) { Finish(); return; }
            Place();
        }

        /// <summary>Puts the globe where the current stage says (also right after Begin, so the first frame is right).</summary>
        void Place()
        {
            var g = Root.Globe; var cam = Root.Cam.Cam; float now = AnimClock.Now;
            Vector2 c = new Vector2(cam.transform.position.x, cam.transform.position.y);
            float r = RadiusShare * 2f * cam.orthographicSize;
            float d = AnimClock.EaseOut((now - startAt) / DescentSeconds);
            g.Center = Current == Stage.Descent ? Vector2.Lerp(c + new Vector2(0f, cam.orthographicSize + r * 1.05f), c, d) : c;
            float alpha = 1f, backdrop = 1f;
            switch (Current)
            {
                case Stage.Descent:
                case Stage.Rest:
                    g.Lon0 = -2f * Mathf.PI * (now - spinAt) / TurnPeriod;
                    g.Radius = r; UnrollNow = 0f; CrumpleNow = 0f; TransitionNow = 0f;
                    break;
                case Stage.Crumple:
                {
                    // the globe stops and is squeezed into a ball: the radius shrinks, the dents grow, it turns the map's centre to you on the way
                    float k = EaseInOut((now - clickAt) / CrumpleSeconds);
                    g.Lon0 = Mathf.Lerp(lonAtClick, 0f, k);
                    g.Radius = Mathf.Lerp(radiusAtClick, radiusAtClick * BallShare, k);
                    CrumpleNow = k; UnrollNow = 0f;
                    TransitionNow = (now - clickAt) / (CrumpleSeconds + UncrumpleSeconds);
                    break;
                }
                case Stage.Uncrumple:
                {
                    // the ball is pulled open: it grows into the flat sheet (ease-out); the creases fade on their own, slower curve (smooth in time),
                    // so the sheet is already open while its folds are still flattening out, and both reach 0 together at the end
                    float lin = Mathf.Clamp01((now - openAt) / UncrumpleSeconds), u = AnimClock.EaseOut(lin);
                    g.Lon0 = 0f; g.Radius = radiusAtClick * BallShare;
                    UnrollNow = u; CrumpleNow = 1f - EaseInOut(lin);
                    backdrop = 1f - u;
                    TransitionNow = (CrumpleSeconds + (now - openAt)) / (CrumpleSeconds + UncrumpleSeconds);
                    break;
                }
                case Stage.Settle:
                    g.Lon0 = 0f; UnrollNow = 1f; CrumpleNow = 0f; TransitionNow = 1f; backdrop = 0f;
                    // the flat sheet lies exactly on the map and is opaque; the map layers are on under it, and it fades out: no layer pops in
                    alpha = 1f - AnimClock.EaseOut((now - settleAt) / SettleSeconds);
                    break;
                case Stage.CrossFade:
                {
                    // Map animations off: no crumple, the globe and the black sheet fade out over the map (already drawn under them)
                    float f = AnimClock.EaseOut((now - clickAt) / CrossFadeSeconds);
                    g.Radius = radiusAtClick; UnrollNow = 0f; CrumpleNow = 0f; TransitionNow = f;
                    alpha = 1f - f; backdrop = 1f - f;
                    break;
                }
            }
            TransitionNow = Mathf.Clamp01(TransitionNow);
            g.Unroll = UnrollNow; g.Crumple = CrumpleNow;
            g.BackdropAlpha = backdrop;
            g.Alpha = alpha;
            if (warmFrames > 0) warmFrames--;
            else if (Current != Stage.CrossFade) Root.Map.SetIntroReveal(Current == Stage.Settle ? 1f : Mathf.Min(UnrollNow, 0.999f));
            g.Apply();
        }

        /// <summary>The flat globe lies on the map: hide it and hand over to the map menu.</summary>
        public void Finish()
        {
            Current = Stage.Done;
            var g = Root.Globe; g.SetVisible(false); g.BackdropAlpha = 0f; g.Crumple = 0f;
            Root.Hud.Suppressed = false;
            Root.Units.SetVisible(true);
            Root.Map.SetIntroReveal(1f);
            Root.Map.HoldBoil = false;
            Root.EndIntro();
        }

        /// <summary>Autotest: puts a frozen clock where the crumple transition is at p (0 = the click, 1 = the flat sheet on the map, before the settle).</summary>
        public void JumpToTransition(float p)
        {
            if (Current == Stage.Descent || Current == Stage.Rest) ClickGlobe();
            if (Current != Stage.Crumple && Current != Stage.Uncrumple && Current != Stage.CrossFade) return;
            float total = Current == Stage.CrossFade ? CrossFadeSeconds : CrumpleSeconds + UncrumpleSeconds;
            float target = clickAt + Mathf.Clamp(p, 0f, 0.9999f) * total;
            AnimClock.Advance(target - AnimClock.Now);
            Advance();
        }
    }
}
