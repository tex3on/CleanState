using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// The one clock every view animation reads (map events, ocean boil, clock face, intro, menu). Real time by default;
    /// the autotest can freeze it and step it, so a screenshot catches an animation at an exact moment.
    /// Also the view settings that switch motion on and off (PlayerPrefs, never part of the game state).
    /// </summary>
    public static class AnimClock
    {
        static bool frozen;
        static float frozenAt, offset;   // offset: after a release the clock goes on from where it was frozen (it never runs backwards)

        /// <summary>Seconds of real time (unscaled), or the frozen value while the autotest holds the clock.</summary>
        public static float Now { get { return frozen ? frozenAt : Time.unscaledTime + offset; } }

        public static bool Frozen { get { return frozen; } }

        /// <summary>Holds the clock at its current value (autotest).</summary>
        public static void Freeze() { if (!frozen) { frozenAt = Time.unscaledTime + offset; frozen = true; } }

        /// <summary>Moves a frozen clock forward by `seconds` (autotest).</summary>
        public static void Advance(float seconds) { if (frozen) frozenAt += seconds; }

        public static void Release() { if (frozen) { offset = frozenAt - Time.unscaledTime; frozen = false; } }

        /// <summary>Cubic ease-out (Docs/UI_STYLE.md section 10): 1 - (1 - t)^3, t clamped to 0..1.</summary>
        public static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t); float u = 1f - t;
            return 1f - u * u * u;
        }

        // ------------------------------------------------------------------ view settings (PlayerPrefs)
        const string KeyMapAnim = "gs_map_animations", KeySkipIntro = "gs_skip_intro", KeyGhost = "gs_ghost_borders";
        static int mapAnim = -1, skipIntro = -1, ghost = -1;

        /// <summary>"Last cycle's borders" (on by default): the faint grey ghost lines of the borders at the end of the last cycle (Political mode).</summary>
        public static bool GhostBorders
        {
            get { if (ghost < 0) ghost = PlayerPrefs.GetInt(KeyGhost, 1); return ghost == 1; }
            set { ghost = value ? 1 : 0; PlayerPrefs.SetInt(KeyGhost, ghost); }
        }

        /// <summary>"Map animations" (on by default): when off, nothing on the map moves, the ocean included.</summary>
        public static bool MapAnimations
        {
            get { if (mapAnim < 0) mapAnim = PlayerPrefs.GetInt(KeyMapAnim, 1); return mapAnim == 1; }
            set { mapAnim = value ? 1 : 0; PlayerPrefs.SetInt(KeyMapAnim, mapAnim); }
        }

        // ------------------------------------------------------------------ frame rate (Intro polish, item 1)
        const string KeyFrameRate = "gs_frame_rate";
        public static readonly int[] FrameRates = { 0, 120, 60, 30 };   // 0 = follow the monitor (vSync, no cap)
        static int frameRate = -1;

        /// <summary>"Frame rate": 0 = Monitor (default: vSync on, no cap, so a 240 Hz monitor gets 240 fps), else a cap of 120 / 60 / 30 fps with vSync off.</summary>
        public static int FrameRate
        {
            get { if (frameRate < 0) { frameRate = PlayerPrefs.GetInt(KeyFrameRate, 0); if (System.Array.IndexOf(FrameRates, frameRate) < 0) frameRate = 0; } return frameRate; }
            set { frameRate = System.Array.IndexOf(FrameRates, value) < 0 ? 0 : value; PlayerPrefs.SetInt(KeyFrameRate, frameRate); ApplyFrameRate(); }
        }

        /// <summary>Applies the "Frame rate" setting (game start and every change).</summary>
        public static void ApplyFrameRate()
        {
            int f = FrameRate;
            if (f == 0) { QualitySettings.vSyncCount = 1; Application.targetFrameRate = -1; }
            else { QualitySettings.vSyncCount = 0; Application.targetFrameRate = f; }
        }

        /// <summary>"Skip intro" (off by default): the game opens straight on the map menu.</summary>
        public static bool SkipIntro
        {
            get { if (skipIntro < 0) skipIntro = PlayerPrefs.GetInt(KeySkipIntro, 0); return skipIntro == 1; }
            set { skipIntro = value ? 1 : 0; PlayerPrefs.SetInt(KeySkipIntro, skipIntro); }
        }
    }
}
