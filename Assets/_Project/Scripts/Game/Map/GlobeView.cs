using UnityEngine;
using UnityEngine.Rendering;

namespace GS.Game
{
    /// <summary>
    /// The globe of «Земля» (week 1 batch, item 4; reusable: the intro now, a mini-globe later).
    /// Build(): the political map (notebook palette fills, ink borders and coast, flat ocean) is rendered ONCE into a texture by a
    /// temporary camera; a latitude / longitude grid then draws it on an orthographic sphere (NotebookGlobe shader).
    /// Rotation is around the vertical axis only (Lon0). Unroll 0..1 morphs the sphere into the flat map lying exactly on the world map
    /// (MapRect = the ocean frame of TileMapView), so an unrolled globe hands over to the real map without a jump.
    /// Coverage (week 2, item 1): the map is stretched horizontally over LonCoverDeg = 340 degrees of longitude (latitudes stay -65..65), so a turn
    /// always shows land; a 20 degree strip of flat ocean is left at the back, where the map's left and right edges would meet (no seam), and
    /// no land reaches the poles (no pinching). An ink outline sits just inside the limb and a faint pencil graticule (every 30 degrees) turns
    /// with the sphere; both fade out as it unrolls (the flat map has neither). No shading, no gradients. Pure view.
    /// </summary>
    public sealed class GlobeView : MonoBehaviour
    {
        public const float LatHalfDeg = 65f;          // the map covers latitudes -65..65
        public const float LonCoverDeg = 340f;        // ... and 340 degrees of longitude (a horizontal stretch: it is our world); 20 degrees of ocean at the back
        public const float GraticuleDeg = 30f;        // pencil parallels and meridians every 30 degrees
        const int BakeLayer = 31;                     // an unused layer: only the bake objects are on it
        const int GridLon = 192, GridLat = 96;

        public Vector2 Center;                        // world position of the sphere centre
        public float Radius = 50f;                    // world units
        public float Lon0;                            // rotation, radians (0 = the centre of the map faces the player)
        public float Unroll;                          // 0 = sphere (or the paper ball), 1 = the flat map on MapRect
        public float Crumple;                         // 0 = smooth paper, 1 = a crumpled ball (Intro polish, item 4: dents and crease shading in the shader)
        public float Alpha = 1f;
        public float TiltForTest;                     // autotest only (pole check); the game never tilts
        public float BackdropAlpha;                   // a black sheet between the map and the globe (the intro's dark screen; it fades as the paper comes in)
        public Rect MapRect { get; private set; }
        public float LonHalf { get; private set; }
        public float LatHalf { get { return LatHalfDeg * Mathf.Deg2Rad; } }
        public bool Built { get { return tex != null; } }

        Material mat, ringMat, backMat; Mesh mesh, ring, back; RenderTexture tex; MeshRenderer mr, ringMr, backMr;

        /// <summary>Renders the political map of `map` into the globe texture (2048 px wide) and builds the sphere mesh. Call once per new map.</summary>
        public void Build(TileMapView map)
        {
            MapRect = map.OceanRect;
            LonHalf = LonCoverDeg * 0.5f * Mathf.Deg2Rad;
            int w = 2048, h = Mathf.Max(256, Mathf.RoundToInt(2048f * MapRect.height / MapRect.width));
            if (tex != null) { tex.Release(); Destroy(tex); }
            tex = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32) { useMipMap = true, autoGenerateMips = true, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "GlobeMap" };
            tex.Create();
            Bake(map, w);
            if (mat == null)
            {
                var sh = Resources.Load<Shader>("Shaders/NotebookGlobe");
                mat = new Material(sh != null ? sh : Shader.Find("Sprites/Default"));
                ringMat = new Material(Shader.Find("Sprites/Default")) { renderQueue = 3101 };
            }
            mat.SetTexture("_MainTex", tex);
            mat.SetColor("_Ocean", NotebookPalette.Ocean);
            mat.SetVector("_MapRect", new Vector4(MapRect.x, MapRect.y, MapRect.width, MapRect.height));
            mat.SetFloat("_LonHalf", LonHalf); mat.SetFloat("_LatHalf", LatHalf);
            if (mesh == null)
            {
                mesh = BuildGrid();
                var go = new GameObject("GlobeMesh"); go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.sortingOrder = 1001;   // the built-in pipeline sorts transparent renderers by order before the queue: above every map layer
                ring = new Mesh { name = "GlobeRing" };
                var rg = new GameObject("GlobeRing"); rg.transform.SetParent(transform, false);
                rg.AddComponent<MeshFilter>().sharedMesh = ring;
                ringMr = rg.AddComponent<MeshRenderer>(); ringMr.sharedMaterial = ringMat; ringMr.sortingOrder = 1002;
                back = new Mesh { name = "GlobeBackdrop" };
                backMat = new Material(Shader.Find("Sprites/Default")) { renderQueue = 3050 };   // after the map (3000), before the globe (3100)
                var bg = new GameObject("GlobeBackdrop"); bg.transform.SetParent(transform, false);
                bg.AddComponent<MeshFilter>().sharedMesh = back;
                backMr = bg.AddComponent<MeshRenderer>(); backMr.sharedMaterial = backMat; backMr.sortingOrder = 1000;
            }
            Apply();
        }

        /// <summary>A latitude / longitude grid: uv = (longitude, latitude) in radians; the shader does the projection (bounds are huge: never culled).</summary>
        static Mesh BuildGrid()
        {
            var v = new Vector3[(GridLon + 1) * (GridLat + 1)]; var uv = new Vector2[v.Length]; var t = new int[GridLon * GridLat * 6];
            for (int j = 0; j <= GridLat; j++)
                for (int i = 0; i <= GridLon; i++)
                {
                    int k = j * (GridLon + 1) + i;
                    uv[k] = new Vector2(-Mathf.PI + 2f * Mathf.PI * i / GridLon, -Mathf.PI * 0.5f + Mathf.PI * j / GridLat);
                    v[k] = Vector3.zero;
                }
            int n = 0;
            for (int j = 0; j < GridLat; j++)
                for (int i = 0; i < GridLon; i++)
                {
                    int a = j * (GridLon + 1) + i, b = a + 1, c = a + GridLon + 1, d = c + 1;
                    t[n++] = a; t[n++] = c; t[n++] = b; t[n++] = b; t[n++] = c; t[n++] = d;
                }
            var m = new Mesh { name = "Globe", indexFormat = IndexFormat.UInt32 };
            m.vertices = v; m.uv = uv; m.triangles = t;
            m.bounds = new Bounds(Vector3.zero, new Vector3(100000f, 100000f, 1000f));
            return m;
        }

        /// <summary>One render of the political map into the texture: a temporary orthographic camera that sees only the bake layer.</summary>
        void Bake(TileMapView map, int texWidth)
        {
            float wpp = MapRect.width / texWidth;
            var fill = map.BuildPoliticalFillMesh();
            var ink = map.BuildInkMesh(2.2f * wpp, 1.5f * wpp);
            var root = new GameObject("GlobeBake");
            var spr = new Material(Shader.Find("Sprites/Default"));
            AddBakeObject(root, fill, spr, 0); AddBakeObject(root, ink, spr, 1);
            var camGo = new GameObject("GlobeBakeCamera"); camGo.transform.SetParent(root.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true;
            cam.orthographicSize = MapRect.height * 0.5f; cam.aspect = MapRect.width / MapRect.height;
            cam.transform.position = new Vector3(MapRect.center.x, MapRect.center.y, -10f);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = NotebookPalette.Ocean;
            cam.cullingMask = 1 << BakeLayer; cam.targetTexture = tex;
            cam.Render();
            cam.targetTexture = null;
            Destroy(root); Destroy(fill); Destroy(ink); Destroy(spr);
        }

        static void AddBakeObject(GameObject root, Mesh m, Material mat, int order)
        {
            var go = new GameObject("Bake" + order) { layer = BakeLayer };
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.sortingOrder = order;
        }

        void LateUpdate() { Apply(); }

        /// <summary>Pushes the parameters to the material and redraws the silhouette ring (ink, 2.4 px; it fades out as the globe unrolls).</summary>
        public void Apply()
        {
            if (mat == null) return;
            mat.SetVector("_Center", new Vector4(Center.x, Center.y, 0f, 0f));
            mat.SetFloat("_R", Radius); mat.SetFloat("_Lon0", Mathf.Repeat(Lon0 + Mathf.PI, 2f * Mathf.PI) - Mathf.PI);
            mat.SetFloat("_Unroll", Mathf.Clamp01(Unroll)); mat.SetFloat("_Alpha", Alpha); mat.SetFloat("_Tilt", TiltForTest); mat.SetFloat("_Crumple", Mathf.Clamp01(Crumple));
            mat.SetFloat("_OutsideAlpha", 1f - AnimClock.EaseOut(Mathf.Clamp01((Unroll - 0.05f) / 0.35f)));   // the sea beyond the map is gone early as the sheet opens (no ghost frame round it)
            mat.SetFloat("_GridAlpha", (1f - Mathf.Clamp01(Unroll * 3f)) * (1f - Mathf.Clamp01(Crumple * 2.5f)));   // the graticule belongs to the sphere: gone as it crumples or opens
            mat.SetFloat("_GridStep", GraticuleDeg * Mathf.Deg2Rad);
            mat.SetColor("_Pencil", NotebookPalette.Pencil);
            float ra = Alpha * (1f - Mathf.Clamp01(Unroll * 4f)) * (1f - Mathf.Clamp01(Crumple * 3f));   // the round outline goes as soon as the ball dents
            var cam = Camera.main; float wpp = cam != null && Screen.height > 0 ? 2f * cam.orthographicSize / Screen.height : 0.1f;
            // the ink outline lies just inside the limb (3 px in, 0.5 px out): it reads on the light globe and on the black intro screen alike
            BuildRing(ring, Center, Radius - 1.25f * wpp, 3.5f * wpp, new Color(0.078f, 0.078f, 0.078f, ra));
            // the black sheet covers the whole view (camera-sized, a little bigger)
            if (cam != null && back != null)
            {
                float hh = cam.orthographicSize * 1.2f, hw = hh * Mathf.Max(1f, cam.aspect); var p = cam.transform.position;
                back.Clear();
                back.vertices = new[] { new Vector3(p.x - hw, p.y - hh, -0.05f), new Vector3(p.x - hw, p.y + hh, -0.05f), new Vector3(p.x + hw, p.y + hh, -0.05f), new Vector3(p.x + hw, p.y - hh, -0.05f) };
                var bc = new Color(0f, 0f, 0f, Mathf.Clamp01(BackdropAlpha)); back.colors = new[] { bc, bc, bc, bc };
                back.triangles = new[] { 0, 1, 2, 0, 2, 3 }; back.RecalculateBounds();
                backMr.enabled = BackdropAlpha > 0.001f && mr != null && mr.enabled;
            }
        }

        static void BuildRing(Mesh m, Vector2 c, float r, float w, Color col)
        {
            const int N = 160;
            var v = new Vector3[N * 2]; var cs = new Color[N * 2]; var t = new int[N * 6];
            for (int i = 0; i < N; i++)
            {
                float a = 2f * Mathf.PI * i / N; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                v[i * 2] = new Vector3(c.x + d.x * (r - w * 0.5f), c.y + d.y * (r - w * 0.5f), -1.2f);
                v[i * 2 + 1] = new Vector3(c.x + d.x * (r + w * 0.5f), c.y + d.y * (r + w * 0.5f), -1.2f);
                cs[i * 2] = cs[i * 2 + 1] = col;
                int a0 = i * 2, b0 = ((i + 1) % N) * 2;
                t[i * 6] = a0; t[i * 6 + 1] = a0 + 1; t[i * 6 + 2] = b0 + 1; t[i * 6 + 3] = a0; t[i * 6 + 4] = b0 + 1; t[i * 6 + 5] = b0;
            }
            m.Clear(); m.vertices = v; m.colors = cs; m.triangles = t; m.RecalculateBounds();
        }

        public void SetVisible(bool on) { if (mr != null) mr.enabled = on; if (ringMr != null) ringMr.enabled = on; if (backMr != null && !on) backMr.enabled = false; }
        public bool Visible { get { return mr != null && mr.enabled; } }

        void OnDestroy() { if (tex != null) tex.Release(); }
    }
}
