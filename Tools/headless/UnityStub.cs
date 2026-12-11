// Minimal UnityEngine stub: ONLY so the Game layer can be compiled headlessly to catch mismatches with GS.Core. Not shipped.
using System;
using System.Collections.Generic;
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } } public static Vector2 one { get { return new Vector2(1, 1); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); } public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float f) { return new Vector2(a.x * f, a.y * f); } public static Vector2 operator /(Vector2 a, float f) { return new Vector2(a.x / f, a.y / f); }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0); } public Vector2 normalized { get { return this; } } public float magnitude { get { return 0; } } public float sqrMagnitude { get { return 0; } }
        public static float Distance(Vector2 a, Vector2 b) { return 0; } public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { return a; } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z = 0) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } } public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return a; } public static Vector3 operator -(Vector3 a, Vector3 b) { return a; }
        public static Vector3 operator *(Vector3 a, float f) { return a; } public static Vector3 operator /(Vector3 a, float f) { return a; }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); } public float magnitude { get { return 0; } }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { return a; } public static Vector3 MoveTowards(Vector3 a, Vector3 b, float d) { return a; } public static float Distance(Vector3 a, Vector3 b) { return 0; } }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a = 1) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color magenta = new Color(1,0,1), white = new Color(1, 1, 1), black = new Color(0, 0, 0), red = new Color(1, 0, 0), clear = new Color(0, 0, 0, 0), yellow = new Color(1, 1, 0), gray = new Color(.5f, .5f, .5f);
        public static Color Lerp(Color a, Color b, float t) { return a; } public static implicit operator Color32(Color c) { return new Color32(); } }
    public static class ColorUtility { public static bool TryParseHtmlString(string s, out Color c) { c = Color.white; return true; } }
    public struct Color32 { public static Color32 Lerp(Color32 a, Color32 b, float t) { return a; } public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } public static implicit operator Color(Color32 c) { return new Color(); } }
    public struct Rect { public float x, y, width, height; public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; } public bool Contains(Vector2 p) { return false; } public bool Overlaps(Rect o) { return false; }
        public float xMin { get { return x; } } public float yMin { get { return y; } } public static Rect MinMaxRect(float a, float b, float c, float d) { return new Rect(a, b, c - a, d - b); } public float xMax { get { return x + width; } } public float yMax { get { return y + height; } } public Vector2 center { get { return new Vector2(); } } public Vector2 position { get { return new Vector2(); } } }
    public struct Bounds { public Vector3 center, size, min, max; public Bounds(Vector3 c, Vector3 s) { center = c; size = s; min = max = c; } }
    public struct RectOffset { public int left, right, top, bottom; public RectOffset(int l, int r, int t, int b) { left = l; right = r; top = t; bottom = b; } }
    public static class Mathf { public const float PI = 3.14159265f; public static float Round(float v) { return v; } public static float Clamp01(float v) { return v; } public static float Clamp(float v, float a, float b) { return v; } public static int Clamp(int v, int a, int b) { return v; }
        public static float Lerp(float a, float b, float t) { return a; } public static float Min(float a, float b) { return a; } public static float Max(float a, float b) { return a; } public static int Min(int a, int b) { return a; } public static int Max(int a, int b) { return a; }
        public static float Exp(float a) { return a; } public static float Pow(float a, float b) { return a; } public static float Log(float a, float b) { return a; } public static float Floor(float a) { return a; } public static float Atan2(float a, float b) { return a; } public static float Repeat(float a, float b) { return a; } public static float SmoothStep(float a, float b, float t) { return a; } public const float Deg2Rad = 0.0174f; public static float Abs(float a) { return a; } public static float Sqrt(float a) { return a; } public static int RoundToInt(float f) { return 0; } public static int FloorToInt(float f) { return 0; } public static int CeilToInt(float f) { return 0; } public static float Sin(float f) { return 0; } public static float Cos(float f) { return 0; } public static float Sign(float f) { return 0; } public static float SmoothDamp(float a, float b, ref float v, float t) { return a; } public static float MoveTowards(float a, float b, float d) { return a; } }
    public class Object { public static T FindFirstObjectByType<T>() { return default(T); } public string name; public static void Destroy(Object o) { } public static void DontDestroyOnLoad(Object o) { } public static implicit operator bool(Object o) { return o != null; } }
    public class Component : Object { public GameObject gameObject; public Transform transform; public T GetComponent<T>() { return default(T); } public T AddComponent<T>() { return default(T); } public string tag; }
    public class Behaviour : Component { public bool enabled; }
    public class MonoBehaviour : Behaviour { public Coroutine StartCoroutine(System.Collections.IEnumerator e) { return null; } }
    public class Coroutine { }
    public class Transform : Component { public Vector3 position, localPosition, localScale; public void SetParent(Transform t, bool b) { } public void SetParent(Transform t) { } public Transform parent; public Transform Find(string n) { return null; } }
    public class GameObject : Object { public Transform transform; public GameObject() { } public GameObject(string n, params Type[] t) { } public T AddComponent<T>() { return default(T); } public T GetComponent<T>() { return default(T); } public string tag; public int layer; public void SetActive(bool b) { } public bool activeSelf; }
    public class Material : Object { public Material(Shader s) { } public Material(Material m) { } public Color color; public void SetFloat(string n, float v) { } public float GetFloat(string n) { return 0; } public void SetColor(string n, Color c) { } public void SetVector(string n, Vector4 v) { } public void SetTexture(string n, Texture t) { } public int renderQueue; }
    public struct Vector4 { public float x, y, z, w; public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; } }
    public enum TextureFormat { RGBA32, R8, ARGB32 }
    public class Shader : Object { public static Shader Find(string n) { return null; } }
    public enum HideFlags { HideAndDontSave }
    public enum TextureWrapMode { Clamp }
    public class Texture : Object { public int anisoLevel; public HideFlags hideFlags; public TextureWrapMode wrapMode; public FilterMode filterMode; public int width, height; }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum RenderTextureFormat { ARGB32 }
    public class RenderTexture : Texture { public RenderTexture(int w, int h, int d, RenderTextureFormat f) { } public bool useMipMap, autoGenerateMips; public bool Create() { return true; } public void Release() { } public static RenderTexture active; }
    public class Texture2D : Texture { public static Texture2D whiteTexture; public byte[] EncodeToPNG() { return null; } public Texture2D(int w, int h) { } public Texture2D(int w, int h, TextureFormat f, bool mip) { } public void SetPixel(int x, int y, Color c) { } public void SetPixels(Color[] c) { } public void SetPixels32(Color32[] c) { } public void Apply() { } }
    public class Sprite : Object { public static Sprite Create(Texture2D t, Rect r, Vector2 p, float ppu) { return null; } }
    public class Renderer : Component { public int sortingOrder; public Material material; public bool enabled; }
    public class SpriteRenderer : Renderer { public Sprite sprite; public Color color; }
    public class LineRenderer : Renderer { public int positionCount; public float widthMultiplier; public Color startColor, endColor; public int numCapVertices, numCornerVertices; public bool useWorldSpace, loop; public void SetPosition(int i, Vector3 v) { } public void SetPositions(Vector3[] v) { } }
    public class MeshRenderer : Renderer { public Material sharedMaterial; }
    public class MeshFilter : Component { public Mesh mesh, sharedMesh; }
    public class Mesh : Object { public Vector3[] vertices; public int[] triangles; public Color32[] colors32; public Color[] colors; public Vector2[] uv; public Bounds bounds; public void RecalculateBounds() { } public Rendering.IndexFormat indexFormat; public void SetVertices(List<Vector3> v) { } public void SetColors(List<Color32> v) { } public void SetTriangles(List<int> v, int sub) { } public void SetUVs(int ch, List<Vector2> uv) { } public void Clear() { } }
    public class Camera : Behaviour { public static Camera main; public bool orthographic; public float orthographicSize, aspect; public Color backgroundColor; public CameraClearFlags clearFlags; public Vector3 ScreenToWorldPoint(Vector3 p) { return p; } public Vector3 WorldToScreenPoint(Vector3 p) { return p; } public int pixelWidth, pixelHeight; public RenderTexture targetTexture; public int cullingMask; public void Render() { } }
    public enum CameraClearFlags { SolidColor }
    public static class Screen { public static int width, height; public static float dpi; public static bool fullScreen; public static void SetResolution(int w, int h, bool f) { } public static Resolution currentResolution; }
    public struct RefreshRate { public double value; }
    public struct Resolution { public int width, height; public RefreshRate refreshRateRatio; }
    public static class Time { public static float deltaTime, unscaledTime, unscaledDeltaTime, time, realtimeSinceStartup; public static float timeScale; }
    public enum LogType { Error, Assert, Warning, Log, Exception }
    public delegate void LogCallback(string condition, string stackTrace, LogType type);
    public static class Application { public static int targetFrameRate; public static string persistentDataPath, streamingAssetsPath, dataPath, unityVersion; public static bool runInBackground, isEditor, isBatchMode; public static void Quit() { } public static void Quit(int code) { } public static event LogCallback logMessageReceivedThreaded; }
    public static class ScreenCapture { public static Texture2D CaptureScreenshotAsTexture() { return null; } }
    public class WaitForEndOfFrame { }
    public static class Debug { public static void Log(object o) { } public static void LogWarning(object o) { } public static void LogError(object o) { } public static void LogException(Exception e) { } }
    public static class Random { public static float value; }
    public enum KeyCode { None, W, A, S, D, UpArrow, DownArrow, LeftArrow, RightArrow, Space, Alpha1, Alpha2, Alpha3, Alpha4, Alpha5, F5, F9, Escape, LeftShift, R, F, G, L, Q, Plus, Minus, Equals, KeypadPlus, KeypadMinus, RightShift, E, P, M, T, V, Return }
    public static class Input { public static bool anyKeyDown; public static bool GetKey(KeyCode k) { return false; } public static bool GetKeyDown(KeyCode k) { return false; } public static Vector3 mousePosition; public static Vector2 mouseScrollDelta; public static bool GetMouseButton(int b) { return false; } public static bool GetMouseButtonDown(int b) { return false; } public static bool GetMouseButtonUp(int b) { return false; } }
    public class RuntimeInitializeOnLoadMethod : Attribute { public RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType t) { } }
    public enum RuntimeInitializeLoadType { AfterSceneLoad }
    public enum FontStyle { Normal, Bold }
    public enum TextAnchor { MiddleLeft, MiddleCenter, UpperLeft, UpperCenter, MiddleRight }
    public enum TextClipping { Clip }
    public class GUIContent { public static GUIContent none; public string text, tooltip; public GUIContent(string s) { text = s; } public GUIContent(string s, string t) { text = s; tooltip = t; } }
    public class GUIStyleState { public Texture2D background; public Color textColor; }
    public class Font : Object { }
    public static class Resources { public static T Load<T>(string path) where T : Object { return null; } }
    public enum ScaleMode { StretchToFill }
    public enum FocusType { Passive }
    public class GUISettings { public Color cursorColor, selectionColor; }
    public class GUIStyle { public GUIStyle() { } public GUIStyle(GUIStyle o) { } public int fontSize; public FontStyle fontStyle; public bool richText, wordWrap; public RectOffset padding, margin; public TextAnchor alignment; public float fixedHeight, fixedWidth; public GUIStyleState normal = new GUIStyleState(), hover = new GUIStyleState(), active = new GUIStyleState(); public GUIStyleState focused = new GUIStyleState(), onNormal = new GUIStyleState(), onHover = new GUIStyleState(), onActive = new GUIStyleState(), onFocused = new GUIStyleState(); public Font font; public RectOffset border; public void Draw(Rect r, GUIContent c, bool hover, bool active, bool on, bool focus) { } public Vector2 CalcSize(GUIContent c) { return new Vector2(); } public float CalcHeight(GUIContent c, float w) { return 0; } public static GUIStyle none; public bool stretchWidth, stretchHeight; }
    public class GUISkin { public GUIStyle box, label, button, toggle, textField, textArea, scrollView, window, verticalScrollbar, horizontalScrollbar, verticalScrollbarThumb, horizontalScrollbarThumb; public GUISettings settings; }
    public static class GUI { public static GUISkin skin; public static bool enabled; public static Color color; public static Matrix4x4 matrix; public static void Label(Rect r, string s, GUIStyle st) { } public static void Label(Rect r, string s) { } public static void Label(Rect r, GUIContent c, GUIStyle st) { } public static bool Button(Rect r, string s, GUIStyle st) { return false; } public static bool Button(Rect r, string s) { return false; } public static bool Button(Rect r, GUIContent c, GUIStyle st) { return false; } public static void SetNextControlName(string n) { } public static void FocusControl(string n) { } public static string GetNameOfFocusedControl() { return ""; } public static void Box(Rect r, string s, GUIStyle st) { } public static void Box(Rect r, GUIContent c, GUIStyle s) { } public static string TextField(Rect r, string s, GUIStyle st) { return s; } public static string TextField(Rect r, string s, int max, GUIStyle st) { return s; } public static void DrawTexture(Rect r, Texture t) { } public static void DrawTexture(Rect r, Texture t, ScaleMode m, bool a, float asp, Color c, float bw, float br) { } public static void DrawTextureWithTexCoords(Rect r, Texture t, Rect uv, bool a) { } public static bool changed; public static int depth; public static void BeginGroup(Rect r) { } public static void EndGroup() { } public static Vector2 BeginScrollView(Rect r, Vector2 p, Rect c) { return p; } public static void EndScrollView() { } }
    public struct Matrix4x4 { public static Matrix4x4 operator *(Matrix4x4 a, Matrix4x4 b) { return a; } public static Matrix4x4 Scale(Vector3 v) { return new Matrix4x4(); } public static Matrix4x4 TRS(Vector3 p, Quaternion q, Vector3 s) { return new Matrix4x4(); } }
    public struct Quaternion { public static Quaternion identity; public static Quaternion Euler(float x, float y, float z) { return identity; } }
    public class GUILayoutOption { }
    public static class GUILayout { public static void Label(string s, params GUILayoutOption[] o) { } public static void Label(string s, GUIStyle st, params GUILayoutOption[] o) { }
        public static bool Button(string s, params GUILayoutOption[] o) { return false; } public static bool Button(string s, GUIStyle st, params GUILayoutOption[] o) { return false; }
        public static string TextField(string s, int max, GUIStyle st, params GUILayoutOption[] o) { return s; } public static string TextField(string s, GUIStyle st, params GUILayoutOption[] o) { return s; } public static string TextField(string s, params GUILayoutOption[] o) { return s; }
        public static void BeginArea(Rect r) { } public static void EndArea() { } public static void BeginHorizontal(params GUILayoutOption[] o) { } public static void EndHorizontal() { } public static void BeginVertical(params GUILayoutOption[] o) { } public static void EndVertical() { }
        public static Vector2 BeginScrollView(Vector2 v, params GUILayoutOption[] o) { return v; } public static void EndScrollView() { } public static void Space(float f) { } public static void FlexibleSpace() { }
        public static GUILayoutOption Width(float f) { return null; } public static GUILayoutOption Height(float f) { return null; } public static GUILayoutOption ExpandWidth(bool b) { return null; } public static GUILayoutOption ExpandHeight(bool b) { return null; } public static GUILayoutOption MinHeight(float f) { return null; }
        public static float HorizontalSlider(float v, float a, float b, params GUILayoutOption[] o) { return v; } public static bool Toggle(bool v, string s, params GUILayoutOption[] o) { return v; } public static bool Toggle(bool v, string s, GUIStyle st, params GUILayoutOption[] o) { return v; } }
    public class Event { public static Event current; public EventType type; public bool shift; public Vector2 mousePosition, delta; public KeyCode keyCode; public int button; public void Use() { } }
    public enum EventType { Repaint, Layout, MouseDown, MouseUp, KeyDown, ScrollWheel }
    public static class GUIUtility { public static void RotateAroundPivot(float a, Vector2 p) { } public static float pixelsPerPoint = 1f; public static int GetControlID(FocusType f) { return 0; } public static int hotControl; public static Vector2 GUIToScreenPoint(Vector2 p) { return p; } }
    public static class GUILayoutUtility { public static Rect GetLastRect() { return new Rect(); } public static Rect GetRect(float w, float h, params GUILayoutOption[] o) { return new Rect(); } public static Rect GetRect(GUIContent c, GUIStyle s, params GUILayoutOption[] o) { return new Rect(); } }
    public static class Gizmos { }
    public class WaitForSeconds { public WaitForSeconds(float f) { } }
    public class ScriptableObject : Object { }
    public class SerializeField : Attribute { } public class HeaderAttribute : Attribute { public HeaderAttribute(string s) { } }
    public class RequireComponent : Attribute { public RequireComponent(Type t) { } }
    public static class QualitySettings { public static int vSyncCount; }
    public static class PlayerPrefs { public static int GetInt(string k, int d) { return d; } public static void SetInt(string k, int v) { } public static string GetString(string k, string d) { return d; } public static void SetString(string k, string v) { } }
}
namespace UnityEngine.SceneManagement { public struct Scene { public string name, path; } public static class SceneManager { public static Scene GetActiveScene() { return new Scene(); } public static void LoadScene(int i) { } } }
namespace UnityEngine.Rendering { public enum IndexFormat { UInt16, UInt32 } }
namespace Unity.Profiling { public struct ProfilerCategory { public static ProfilerCategory Memory; } public struct ProfilerRecorder : System.IDisposable { public static ProfilerRecorder StartNew(ProfilerCategory c, string n) { return new ProfilerRecorder(); } public bool Valid; public long LastValue; public void Dispose() { } } }
namespace UnityEngine.InputSystem { public class Keyboard { public static Keyboard current; } public class Mouse { public static Mouse current; } }
