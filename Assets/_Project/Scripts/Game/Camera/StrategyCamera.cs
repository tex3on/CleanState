using UnityEngine;

namespace GS.Game
{
    /// <summary>Top-down orthographic camera: WASD/arrows/middle-drag to pan, wheel to zoom toward the cursor, clamped to the map.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class StrategyCamera : MonoBehaviour
    {
        public float MinSize = 4f, MaxSize = 70f, PanSpeed = 1.2f, ZoomStep = 0.15f, Smooth = 12f;
        public Rect Bounds = new Rect(0, -100, 200, 100);
        Camera cam;
        float targetSize;
        Vector3 targetPos;
        Vector2 lastMouse;

        public Camera Cam { get { return cam; } }

        void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            targetSize = cam.orthographicSize;
            targetPos = transform.position;
        }

        public void Frame(Rect bounds)
        {
            Bounds = bounds;
            targetPos = new Vector3(bounds.center.x, bounds.center.y, -10f);
            targetSize = Mathf.Clamp(bounds.height * 0.55f, MinSize, MaxSize);
            MaxSize = Mathf.Max(MaxSize, bounds.height * 0.6f);
            transform.position = targetPos;
            if (cam != null) cam.orthographicSize = targetSize;
        }

        public void FocusOn(Vector2 p) { targetPos = new Vector3(p.x, p.y, -10f); }

        public void SetSize(float size) { targetSize = Mathf.Clamp(size, MinSize, MaxSize); }

        public void Tick(bool pointerOverUi)
        {
            float dt = Time.unscaledDeltaTime;
            Vector3 move = Vector3.zero;
            if (GInput.Held(GKey.W) || GInput.Held(GKey.Up)) move.y += 1;
            if (GInput.Held(GKey.S) || GInput.Held(GKey.Down)) move.y -= 1;
            if (GInput.Held(GKey.A) || GInput.Held(GKey.Left)) move.x -= 1;
            if (GInput.Held(GKey.D) || GInput.Held(GKey.Right)) move.x += 1;
            targetPos += move * PanSpeed * targetSize * dt;

            Vector2 mouse = GInput.MousePosition;
            if (GInput.MiddleHeld)
            {
                Vector3 a = cam.ScreenToWorldPoint(lastMouse), b = cam.ScreenToWorldPoint(mouse);
                targetPos += a - b;
                transform.position += a - b; // drag follows the cursor 1:1
            }
            lastMouse = mouse;

            float scroll = pointerOverUi ? 0f : GInput.Scroll;
            if (scroll != 0f)
            {
                Vector3 before = cam.ScreenToWorldPoint(mouse);
                float newSize = Mathf.Clamp(targetSize * (1f - scroll * ZoomStep), MinSize, MaxSize);
                // zoom toward the cursor
                float k = 1f - newSize / targetSize;
                targetPos += new Vector3(before.x - targetPos.x, before.y - targetPos.y, 0f) * k;
                targetSize = newSize;
            }

            // clamp
            float halfH = targetSize, halfW = targetSize * cam.aspect;
            targetPos.x = Mathf.Clamp(targetPos.x, Bounds.xMin + halfW * 0.3f, Bounds.xMax - halfW * 0.3f);
            targetPos.y = Mathf.Clamp(targetPos.y, Bounds.yMin + halfH * 0.3f, Bounds.yMax - halfH * 0.3f);
            targetPos.z = -10f;

            float t = 1f - Mathf.Exp(-Smooth * dt);
            transform.position = Vector3.Lerp(transform.position, targetPos, t);
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, targetSize, t);
        }
    }
}
