using System;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// The intro (week 1 batch, item 5). After the Unity splash: a black screen; the globe comes down from above the screen to the centre
    /// (2.5 s, ease-out) while it turns (one turn in 24 s); 3 s after the start a quiet hint "Click the globe" appears under it.
    /// Any key or click during the descent jumps to the resting globe. A click ON the globe: it stops, turns so the centre of the map faces
    /// the player (0.6 s), then unrolls into the flat map (1.4 s) while the paper fades in under it, and the game lands on the map menu.
    /// Every time comes from AnimClock (the autotest freezes and steps it). Skipped with the setting "Skip intro" and in every autotest
    /// script that does not ask for it ("intro": true). Pure view: the game state is not touched.
    /// </summary>
    public sealed class IntroController : MonoBehaviour
    {
        public const float DescentSeconds = 2.5f, HintAfterSeconds = 3f, TurnSeconds = 0.6f, UnrollSeconds = 1.4f, SettleSeconds = 0.3f, TurnPeriod = 24f, RadiusShare = 0.38f;
        public enum Stage { Off, Descent, Rest, Turn, Unroll, Settle, Done }

        /// <summary>Sound hooks (no audio files yet): "page_turn" when the globe starts to unroll.</summary>
        public static event Action<string> Sound;

        public Stage Current { get; private set; }
        public GameRoot Root;
        float startAt, turnAt, unrollAt, settleAt, spinAt, lonAtTurn;
        int warmFrames;   // the first frames draw the map layers under the black sheet, so their first real draw costs nothing (Intro polish, item 1)

        public bool Active { get { return Current != Stage.Off && Current != Stage.Done; } }
        /// <summary>Unroll parameter now (0..1), for the autotest and the HUD.</summary>
        public float UnrollNow { get; private set; }
        public bool HintVisible { get { return Current == Stage.Rest && AnimClock.Now - startAt >= HintAfterSeconds; } }
        /// <summary>Seconds the hint has been shown (its short fade-in).</summary>
        public float HintAge { get { return AnimClock.Now - startAt - HintAfterSeconds; } }

        public void Begin()
        {
            var g = Root.Globe;
            if (!g.Built) g.Build(Root.Map);
            Root.Cam.Frame(MapSpace.Bounds(Root.Sim.Graph));
            startAt = spinAt = AnimClock.Now; Current = Stage.Descent; UnrollNow = 0f;
            g.Unroll = 0f; g.Alpha = 1f; g.BackdropAlpha = 1f; g.TiltForTest = 0f;
            g.SetVisible(true);
            Root.Hud.Suppressed = true;
            Root.Units.SetVisible(false);
            Root.Map.SetIntroReveal(1f);   // warm-up: the layers draw once under the opaque black sheet (no first-use hitch when the map comes in)
            Root.Map.HoldBoil = true;      // the ocean strokes stand still during the intro (the stepped boil is for the game map only)
            warmFrames = 2;
            Root.Hud.PrewarmMenu();
            Place();
        }

        /// <summary>Any key or click: during the descent it jumps to the resting globe; on the resting globe a click inside it starts the turn.</summary>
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
            lonAtTurn = Mathf.Repeat(Root.Globe.Lon0 + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;   // -pi..pi: the short way back to 0
            turnAt = AnimClock.Now; Current = Stage.Turn;
        }

        void Update()
        {
            if (!Active || Root == null || Root.Globe == null) return;
            var mouse = GInput.MousePosition;
            Input(GInput.LeftClick, GInput.AnyKeyDown && !GInput.LeftClick, mouse);
            float now = AnimClock.Now;
            if (Current == Stage.Descent && now - startAt >= DescentSeconds) Current = Stage.Rest;
            if (Current == Stage.Turn && now - turnAt >= TurnSeconds) { Current = Stage.Unroll; unrollAt = turnAt + TurnSeconds; if (Sound != null) Sound("page_turn"); }
            if (Current == Stage.Unroll && now - unrollAt >= UnrollSeconds) { Current = Stage.Settle; settleAt = unrollAt + UnrollSeconds; }
            if (Current == Stage.Settle && now - settleAt >= SettleSeconds) { Finish(); return; }
            Place();
        }

        /// <summary>Puts the globe where the current stage says (also right after Begin, so the first frame is right).</summary>
        void Place()
        {
            var g = Root.Globe; var cam = Root.Cam.Cam; float now = AnimClock.Now;
            Vector2 c = new Vector2(cam.transform.position.x, cam.transform.position.y);
            float r = RadiusShare * 2f * cam.orthographicSize;
            g.Radius = r;
            float d = AnimClock.EaseOut((now - startAt) / DescentSeconds);
            g.Center = Current == Stage.Descent ? Vector2.Lerp(c + new Vector2(0f, cam.orthographicSize + r * 1.05f), c, d) : c;
            if (Current == Stage.Descent || Current == Stage.Rest) g.Lon0 = -2f * Mathf.PI * (now - spinAt) / TurnPeriod;
            else if (Current == Stage.Turn) g.Lon0 = Mathf.Lerp(lonAtTurn, 0f, AnimClock.EaseOut((now - turnAt) / TurnSeconds));
            else g.Lon0 = 0f;
            UnrollNow = Current == Stage.Settle ? 1f : Current == Stage.Unroll ? AnimClock.EaseOut((now - unrollAt) / UnrollSeconds) : 0f;
            g.Unroll = UnrollNow;
            g.BackdropAlpha = 1f - UnrollNow;              // the paper comes in as the globe opens
            // the flat sheet lies exactly on the map and stays opaque; the map layers switch on under it, then it fades out (settle): no layer pops in
            g.Alpha = Current == Stage.Settle ? 1f - AnimClock.EaseOut((now - settleAt) / SettleSeconds) : 1f;
            if (warmFrames > 0) warmFrames--; else Root.Map.SetIntroReveal(Current == Stage.Settle ? 1f : Mathf.Min(UnrollNow, 0.999f));
            g.Apply();
        }

        /// <summary>The flat globe lies on the map: hide it and hand over to the map menu.</summary>
        public void Finish()
        {
            Current = Stage.Done;
            var g = Root.Globe; g.SetVisible(false); g.BackdropAlpha = 0f;
            Root.Hud.Suppressed = false;
            Root.Units.SetVisible(true);
            Root.Map.SetIntroReveal(1f);
            Root.Map.HoldBoil = false;
            Root.EndIntro();
        }

        /// <summary>Autotest: puts a frozen clock where the unroll parameter is p (0..1) after the turn.</summary>
        public void JumpToUnroll(float p)
        {
            if (Current == Stage.Descent || Current == Stage.Rest) ClickGlobe();
            if (Current == Stage.Turn) { AnimClock.Advance(turnAt + TurnSeconds - AnimClock.Now + 0.0001f); Update(); }
            if (Current != Stage.Unroll) return;
            float u = 1f - Mathf.Pow(1f - Mathf.Clamp(p, 0f, 0.9999f), 1f / 3f);   // inverse of the cubic ease-out
            AnimClock.Advance(unrollAt + u * UnrollSeconds - AnimClock.Now);
            Place();
        }
    }
}
