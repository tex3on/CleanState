using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GS.Game
{
    public enum GKey { W, A, S, D, Up, Down, Left, Right, Space, D1, D2, D3, D4, D5, F5, F9, Escape, Shift, R, F, G, L, Q, E, P, M, T, V, Plus, Minus }

    /// <summary>
    /// One place that reads input. Works with the new Input System (Unity 6 default) and with the old Input Manager,
    /// so the project compiles whatever "Active Input Handling" is set to.
    /// </summary>
    public static class GInput
    {
        public static Vector2 MousePosition
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
                return Input.mousePosition;
#endif
            }
        }

        /// <summary>+1 / -1 per wheel notch.</summary>
        public static float Scroll
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                if (Mouse.current == null) return 0f;
                float y = Mouse.current.scroll.ReadValue().y;
                return Mathf.Abs(y) < 0.01f ? 0f : Mathf.Sign(y);
#else
                float y = Input.mouseScrollDelta.y;
                return Mathf.Abs(y) < 0.01f ? 0f : Mathf.Sign(y);
#endif
            }
        }

        public static bool LeftClick { get { return ButtonDown(0); } }
        /// <summary>Any keyboard key went down this frame (the intro: skip the descent).</summary>
        public static bool AnyKeyDown
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current; return kb != null && kb.anyKey.wasPressedThisFrame;
#else
                return Input.anyKeyDown;
#endif
            }
        }
        public static bool LeftHeld { get { return ButtonHeld(0); } }
        public static bool LeftReleased { get { return ButtonUp(0); } }
        public static bool RightClick { get { return ButtonDown(1); } }
        public static bool MiddleHeld { get { return ButtonHeld(2); } }

        static bool ButtonDown(int b)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current; if (m == null) return false;
            return b == 0 ? m.leftButton.wasPressedThisFrame : (b == 1 ? m.rightButton.wasPressedThisFrame : m.middleButton.wasPressedThisFrame);
#else
            return Input.GetMouseButtonDown(b);
#endif
        }

        static bool ButtonUp(int b)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current; if (m == null) return false;
            return b == 0 ? m.leftButton.wasReleasedThisFrame : (b == 1 ? m.rightButton.wasReleasedThisFrame : m.middleButton.wasReleasedThisFrame);
#else
            return Input.GetMouseButtonUp(b);
#endif
        }

        static bool ButtonHeld(int b)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current; if (m == null) return false;
            return b == 0 ? m.leftButton.isPressed : (b == 1 ? m.rightButton.isPressed : m.middleButton.isPressed);
#else
            return Input.GetMouseButton(b);
#endif
        }

        public static bool Held(GKey k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return false;
            return kb[Map(k)].isPressed;
#else
            return Input.GetKey(Map(k));
#endif
        }

        public static bool Down(GKey k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return false;
            return kb[Map(k)].wasPressedThisFrame;
#else
            return Input.GetKeyDown(Map(k));
#endif
        }

#if ENABLE_INPUT_SYSTEM
        static Key Map(GKey k)
        {
            switch (k)
            {
                case GKey.W: return Key.W; case GKey.A: return Key.A; case GKey.S: return Key.S; case GKey.D: return Key.D;
                case GKey.Up: return Key.UpArrow; case GKey.Down: return Key.DownArrow; case GKey.Left: return Key.LeftArrow; case GKey.Right: return Key.RightArrow;
                case GKey.Space: return Key.Space; case GKey.D1: return Key.Digit1; case GKey.D2: return Key.Digit2; case GKey.D3: return Key.Digit3;
                case GKey.D4: return Key.Digit4; case GKey.D5: return Key.Digit5; case GKey.F5: return Key.F5; case GKey.F9: return Key.F9;
                case GKey.Escape: return Key.Escape; case GKey.Shift: return Key.LeftShift; case GKey.R: return Key.R; case GKey.F: return Key.F;
                case GKey.G: return Key.G; case GKey.L: return Key.L; case GKey.Q: return Key.Q; case GKey.E: return Key.E; case GKey.P: return Key.P; case GKey.M: return Key.M; case GKey.T: return Key.T; case GKey.V: return Key.V; case GKey.Plus: return Key.Equals; case GKey.Minus: return Key.Minus;
            }
            return Key.None;
        }
#else
        static KeyCode Map(GKey k)
        {
            switch (k)
            {
                case GKey.W: return KeyCode.W; case GKey.A: return KeyCode.A; case GKey.S: return KeyCode.S; case GKey.D: return KeyCode.D;
                case GKey.Up: return KeyCode.UpArrow; case GKey.Down: return KeyCode.DownArrow; case GKey.Left: return KeyCode.LeftArrow; case GKey.Right: return KeyCode.RightArrow;
                case GKey.Space: return KeyCode.Space; case GKey.D1: return KeyCode.Alpha1; case GKey.D2: return KeyCode.Alpha2; case GKey.D3: return KeyCode.Alpha3;
                case GKey.D4: return KeyCode.Alpha4; case GKey.D5: return KeyCode.Alpha5; case GKey.F5: return KeyCode.F5; case GKey.F9: return KeyCode.F9;
                case GKey.Escape: return KeyCode.Escape; case GKey.Shift: return KeyCode.LeftShift; case GKey.R: return KeyCode.R; case GKey.F: return KeyCode.F;
                case GKey.G: return KeyCode.G; case GKey.L: return KeyCode.L; case GKey.Q: return KeyCode.Q; case GKey.E: return KeyCode.E; case GKey.P: return KeyCode.P; case GKey.M: return KeyCode.M; case GKey.T: return KeyCode.T; case GKey.V: return KeyCode.V; case GKey.Plus: return KeyCode.Equals; case GKey.Minus: return KeyCode.Minus;
            }
            return KeyCode.None;
        }
#endif
    }
}
