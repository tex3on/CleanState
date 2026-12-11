// The globe of «Земля» (week 1 batch, item 4): a latitude / longitude grid whose uv holds (longitude, latitude) in radians.
// The vertex shader places every vertex on an orthographic sphere (rotated by _Lon0 around the vertical axis only) and,
// with _Unroll 0..1, morphs it into its place on the flat map (_MapRect in world units), so the unrolled globe lands exactly on the map.
// The map texture covers longitudes -_LonHalf.._LonHalf and latitudes -_LatHalf.._LatHalf (the map's own aspect, about 10 % wider);
// everything else is the flat ocean colour, so there is no texture seam on the back and nothing is pinched at the poles.
// Depth: the front of the sphere is nearer the camera (ZWrite On), so the back hemisphere is hidden while it is round.
// _Tilt (radians) is for the autotest's pole check only; the game never tilts the globe.
// Graticule (week 2, item 1): faint pencil parallels and meridians every _GridStep radians, drawn from the point's OWN longitude / latitude
// (so they turn with the sphere), 1.2 screen px wide whatever the foreshortening (fwidth), meridians stop at 75 degrees so the poles stay clean.
// _GridAlpha fades them out while the globe unrolls. No shading, no gradients: a flat line over a flat fill.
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
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Ocean, _Pencil; float4 _Center, _MapRect;
            float _R, _Lon0, _Tilt, _Unroll, _LonHalf, _LatHalf, _OutsideAlpha, _Alpha, _GridStep, _GridAlpha;
            struct a2v { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 muv : TEXCOORD0; float2 ll : TEXCOORD1; };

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
                float t = _Unroll;
                float2 p = lerp(_Center.xy + s.xy * _R, flat, t);
                float depth = s.z * (1.0 - t);                                       // +1 = facing the camera
                float4 w = float4(p.x, p.y, -depth * 0.5 - 0.6, 1.0);                 // nearer the camera than the map (z 0), the front nearest
                v2f o; o.pos = mul(UNITY_MATRIX_VP, w); o.muv = muv; o.ll = v.uv;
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
                return c;
            }
            ENDCG
        }
    }
}
