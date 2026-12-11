// The globe of «Земля» (week 1 batch, item 4): a latitude / longitude grid whose uv holds (longitude, latitude) in radians.
// The vertex shader places every vertex on an orthographic sphere (rotated by _Lon0 around the vertical axis only) and,
// with _Unroll 0..1, morphs it into its place on the flat map (_MapRect in world units), so the opened sheet lands exactly on the map.
// The map texture covers longitudes -_LonHalf.._LonHalf and latitudes -_LatHalf.._LatHalf (the map's own aspect, about 10 % wider);
// everything else is the flat ocean colour, so there is no texture seam on the back and nothing is pinched at the poles.
// Depth: the front of the sphere is nearer the camera (ZWrite On), so the back hemisphere is hidden while it is round.
// _Tilt (radians) is for the autotest's pole check only; the game never tilts the globe.
// Graticule (week 2, item 1): faint pencil parallels and meridians every _GridStep radians, drawn from the point's OWN longitude / latitude
// (so they turn with the sphere), 1.2 screen px wide whatever the foreshortening (fwidth), meridians stop at 75 degrees so the poles stay clean.
// _GridAlpha fades them out while the globe unrolls. No shading, no gradients: a flat line over a flat fill.
//
// The crumple (Intro polish, item 4: the "paper crumple / uncrumple transition"), all procedural, no texture:
// _Crumple 0..1 = how crumpled the sheet is. Shape: on the ball, every point moves along its radius by a ridged 3D value noise
// (sharp valleys = creases, two octaves); on the way to the flat map, the sheet keeps a decaying 2D ridged wrinkle (xy and depth).
// Shading: Voronoi facets in the paper's own (map) coordinates, each facet tilted at random and lit from the top left, plus dark crease
// lines where two facets meet (F2 - F1 small). Crease shading exists ONLY while _Crumple > 0 (Docs/UI_STYLE.md section 10, the exception):
// at _Crumple 0 the fragment is exactly the flat notebook globe.
Shader "CleanState/NotebookGlobe"
{
    Properties
    {
        _MainTex ("Map", 2D) = "white" {}
        _Ocean ("Ocean", Color) = (0.710, 0.816, 0.886, 1)
        _Center ("Centre (world)", Vector) = (0, 0, 0, 0)
        _R ("Radius (world)", Float) = 50
        _Lon0 ("Rotation (rad)", Float) = 0
        _Tilt ("Tilt (rad, test only)", Float) = 0
        _Unroll ("Unroll 0..1", Float) = 0
        _MapRect ("Flat map rect (x, y, w, h)", Vector) = (0, 0, 100, 70)
        _LonHalf ("Map half width (rad)", Float) = 1.7
        _LatHalf ("Map half height (rad)", Float) = 1.13
        _OutsideAlpha ("Ocean outside the map", Float) = 1
        _Alpha ("Alpha", Float) = 1
        _Pencil ("Graticule pencil", Color) = (0.431, 0.431, 0.431, 0.45)
        _GridStep ("Graticule step (rad)", Float) = 0.5236
        _GridAlpha ("Graticule alpha", Float) = 1
        _Crumple ("Crumple 0..1", Float) = 0
        _Seed ("Crumple seed", Float) = 3.7
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+100" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite On ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Ocean, _Pencil; float4 _Center, _MapRect;
            float _R, _Lon0, _Tilt, _Unroll, _LonHalf, _LatHalf, _OutsideAlpha, _Alpha, _GridStep, _GridAlpha, _Crumple, _Seed;
            struct a2v { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 muv : TEXCOORD0; float2 ll : TEXCOORD1; };

            float hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float vnoise3(float3 x)
            {
                float3 i = floor(x), f = frac(x); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }
            // ridged: 1 at the noise's zero crossings (a crease), lower elsewhere; two octaves
            float ridged3(float3 p)
            {
                float a = 1.0 - abs(vnoise3(p) * 2.0 - 1.0);
                float b = 1.0 - abs(vnoise3(p * 2.13 + 11.7) * 2.0 - 1.0);
                return a * a * 0.65 + b * b * 0.35;
            }
            float2 hash2(float2 p) { p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3))); return frac(sin(p) * 43758.5453); }
            // Voronoi in 2D: x = F1, y = F2, zw = id of the nearest cell
            float4 voronoi(float2 x)
            {
                float2 n = floor(x), f = frac(x); float f1 = 8.0, f2 = 8.0; float2 id = 0;
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        float2 g = float2(i, j); float2 o = hash2(n + g); float2 r = g + o - f; float d = dot(r, r);
                        if (d < f1) { f2 = f1; f1 = d; id = n + g; } else if (d < f2) f2 = d;
                    }
                return float4(sqrt(f1), sqrt(f2), id);
            }

            v2f vert(a2v v)
            {
                float lat = v.uv.y;
                float rot = v.uv.x + _Lon0;                                           // where this point is now (rotation); sin / cos need no wrap
                float cl = cos(lat);
                float3 s = float3(cl * sin(rot), sin(lat), cl * cos(rot));
                float ct = cos(_Tilt), st = sin(_Tilt);
                s = float3(s.x, s.y * ct - s.z * st, s.y * st + s.z * ct);
                float2 muv = float2(v.uv.x / (2.0 * _LonHalf) + 0.5, lat / (2.0 * _LatHalf) + 0.5);   // what is painted there: the point's own longitude, not the rotated one
                float2 flat = _MapRect.xy + muv * _MapRect.zw;
                float t = _Unroll, k = _Crumple;
                // the ball: each point of the paper (its own longitude / latitude, so the creases travel with it) dents along its radius
                float3 own = float3(cos(lat) * sin(v.uv.x), sin(lat), cos(lat) * cos(v.uv.x));
                float dent = (ridged3(own * 1.7 + _Seed) - 0.55) * 0.34 * k;
                float3 ball = s * (1.0 + dent);
                // the opening sheet: a 2D wrinkle in map space that dies away as it flattens
                float w = ridged3(float3(muv * float2(4.0, 3.0), _Seed * 1.7)) - 0.5;
                float2 wrinkle = float2(w, ridged3(float3(muv * float2(3.5, 4.5) + 3.1, _Seed)) - 0.5) * _MapRect.zw * 0.045 * k;
                float2 p = lerp(_Center.xy + ball.xy * _R, flat + wrinkle, t);
                float depth = ball.z * (1.0 - t) + w * 0.4 * k * t;                    // +1 = facing the camera
                float4 wp = float4(p.x, p.y, -depth * 0.5 - 0.6, 1.0);                // nearer the camera than the map (z 0), the front nearest
                v2f o; o.pos = mul(UNITY_MATRIX_VP, wp); o.muv = muv; o.ll = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                bool inside = i.muv.x >= 0 && i.muv.x <= 1 && i.muv.y >= 0 && i.muv.y <= 1;
                fixed4 c = inside ? tex2D(_MainTex, i.muv) : _Ocean;
                c.a = (inside ? 1.0 : _OutsideAlpha) * _Alpha;
                if (_GridAlpha > 0.001)
                {
                    // distance (screen px) to the nearest meridian / parallel; one flat pencil line, anti-aliased over 1 px
                    float2 st = i.ll / _GridStep;
                    float2 d = abs(frac(st + 0.5) - 0.5) / max(fwidth(st), 1e-5);
                    float lat = abs(i.ll.y);
                    float mer = lat < 1.309 ? saturate(1.1 - d.x) : 0;          // meridians up to 75 degrees
                    float par = lat < 1.40 ? saturate(1.1 - d.y) : 0;           // parallels: -60, -30, 0, 30, 60 (not the pole points)
                    float g = max(mer, par) * _Pencil.a * 0.75 * _GridAlpha;    // fainter than a region border (pencil 45 % x 0.75)
                    c.rgb = lerp(c.rgb, _Pencil.rgb, g);
                }
                if (_Crumple > 0.001)
                {
                    // the paper's own coordinates (wrapped longitude so the back of the ball has facets too)
                    float2 q = float2(i.ll.x * 2.2, i.ll.y * 2.6);
                    float4 v1 = voronoi(q * 1.15 + _Seed);
                    float4 v2 = voronoi(q * 2.9 + _Seed * 2.0);
                    float2 n1 = (hash2(v1.zw + 7.1) - 0.5) * 1.2, n2 = (hash2(v2.zw + 3.3) - 0.5) * 0.45;
                    float3 nrm = normalize(float3(n1 + n2, 1.0));
                    float3 L = normalize(float3(-0.45, 0.6, 0.66));
                    float lit = dot(nrm, L) - L.z;                                  // 0 for a flat facet
                    float crease = 1.0 - smoothstep(0.0, 0.045, v1.y - v1.x);        // big folds
                    float crease2 = 1.0 - smoothstep(0.0, 0.04, v2.y - v2.x);       // small wrinkles
                    float shade = 1.0 + _Crumple * (0.7 * lit - 0.3 * crease - 0.1 * crease2);
                    c.rgb = saturate(c.rgb * shade);
                }
                return c;
            }
            ENDCG
        }
    }
}
