// Notebook background (Docs/UI_STYLE.md section 10): cream paper with a faint squared grid fixed to the world,
// a flat ocean wash inside the world frame with sparse pencil wave strokes, a few short strokes along the coasts.
// The strokes "boil" between 3 stepped frames (_Boil = 0, 1, 2 set from C#, at most 3 times a second; 0 when map animations are off).
// No gradients, no noise field: every mark is a deliberate line.
Shader "CleanState/NotebookPaper"
{
    Properties
    {
        _Paper ("Paper", Color) = (0.953, 0.933, 0.875, 1)
        _GridColor ("Grid", Color) = (0.624, 0.698, 0.769, 0.22)
        _GridStep ("Grid step (world)", Float) = 2.4
        _Wpp ("World units per screen pixel", Float) = 0.1
        _Ocean ("Ocean", Color) = (0.710, 0.816, 0.886, 1)
        _OceanRect ("Ocean rect (xmin, ymin, xmax, ymax)", Vector) = (0, -200, 280, 0)
        _Frame ("Frame ink", Color) = (0.08, 0.08, 0.08, 1)
        _Stroke ("Pencil stroke", Color) = (0.369, 0.525, 0.651, 0.45)
        _Boil ("Boil frame", Float) = 0
        _CoastTex ("Coast distance (R = world units / 4)", 2D) = "white" {}
        _CoastST ("World -> coast uv (sx, sy, ox, oy)", Vector) = (0.004, 0.005, 0, 1)
        _OceanAlpha ("Ocean and strokes visibility", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Paper, _GridColor, _Ocean, _Frame, _Stroke;
            float _GridStep, _Wpp, _Boil, _OceanAlpha;
            float4 _OceanRect, _CoastST;
            sampler2D _CoastTex;

            struct v2f { float4 pos : SV_POSITION; float2 w : TEXCOORD0; };

            v2f vert(appdata_base v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex);
                o.w = mul(unity_ObjectToWorld, v.vertex).xy;
                return o;
            }

            float hash(float2 c) { return frac(sin(dot(c, float2(127.1, 311.7))) * 43758.5453); }
            float2 hash2(float2 c) { return frac(sin(float2(dot(c, float2(127.1, 311.7)), dot(c, float2(269.5, 183.3)))) * 43758.5453); }
            float coastDist(float2 p) { return tex2Dlod(_CoastTex, float4(p * _CoastST.xy + _CoastST.zw, 0, 0)).r * 4.0; }

            // alpha of one tilde-shaped pencil stroke centred at c, angle a, length len, amplitude amp, width in pixels
            float stroke(float2 p, float2 c, float a, float len, float amp)
            {
                float2 d = p - c; float s = sin(a), co = cos(a);
                float2 q = float2(d.x * co + d.y * s, -d.x * s + d.y * co);
                float hl = len * 0.5;
                if (abs(q.x) > hl + _Wpp) return 0;
                float k = 6.2831853 / len;
                float y0 = amp * sin(q.x * k);
                float slope = amp * k * cos(q.x * k);
                float dist = abs(q.y - y0) / sqrt(1.0 + slope * slope);
                float taper = saturate((hl - abs(q.x)) / (len * 0.18));          // the pencil lifts at both ends
                float hw = (0.45 + 0.35 * taper) * _Wpp;                             // 0.8 .. 1.6 px wide
                return saturate((hw - dist) / _Wpp + 0.5) * step(abs(q.x), hl);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.w;
                fixed3 col = _Paper.rgb;
                bool ocean = p.x >= _OceanRect.x && p.y >= _OceanRect.y && p.x <= _OceanRect.z && p.y <= _OceanRect.w;
                if (ocean) col = lerp(col, _Ocean.rgb, _OceanAlpha);

                // squared grid: 1 screen px lines every _GridStep world units
                float2 g = abs(frac(p / _GridStep + 0.5) - 0.5) * _GridStep / _Wpp;
                float gl = saturate(1.0 - min(g.x, g.y));
                col = lerp(col, _GridColor.rgb, _GridColor.a * gl);

                if (ocean && _OceanAlpha > 0.001)
                {
                    float sa = 0;
                    float dc = coastDist(p);
                    // open sea: sparse long strokes, kept off the coast
                    float S1 = 4.0; float2 c1 = floor(p / S1);
                    float h1 = hash(c1);
                    if (h1 < 0.13)
                    {
                        float2 cc = (c1 + 0.5) * S1;
                        if (coastDist(cc) > 1.6)
                        {
                            float2 j = (hash2(c1 + 3.1) - 0.5) * (S1 - 2.0);
                            float2 b = (hash2(c1 + _Boil * 17.0) - 0.5) * (2.0 * _Wpp + 0.03);
                            float ang = (hash(c1 + 7.7) - 0.5) * 0.25 + (hash(c1 + _Boil * 5.0) - 0.5) * 0.06;
                            float amp = 0.11 * (0.85 + 0.3 * hash(c1 + _Boil * 9.0));
                            sa = max(sa, stroke(p, cc + j + b, ang, 1.6, amp));
                        }
                    }
                    // coast: a few short strokes that follow the shore
                    float S2 = 1.5; float2 c2 = floor(p / S2);
                    float h2 = hash(c2 + 41.0);
                    if (h2 < 0.26)
                    {
                        float2 cc = (c2 + 0.5) * S2;
                        float d0 = coastDist(cc);
                        if (d0 > 0.5 && d0 < 1.15)
                        {
                            float e = 0.25;
                            float2 grad = float2(coastDist(cc + float2(e, 0)) - coastDist(cc - float2(e, 0)), coastDist(cc + float2(0, e)) - coastDist(cc - float2(0, e)));
                            float ang = atan2(grad.x, -grad.y);                         // along the shore (perpendicular to the distance gradient)
                            float2 b = (hash2(c2 + _Boil * 13.0) - 0.5) * (2.0 * _Wpp + 0.02);
                            ang += (hash(c2 + _Boil * 3.0) - 0.5) * 0.08;
                            sa = max(sa, stroke(p, cc + b, ang, 0.7, 0.05));
                        }
                    }
                    col = lerp(col, _Stroke.rgb, _Stroke.a * sa * _OceanAlpha);
                }
                // ink frame of the ocean (the map's edge on the page): 1.6 screen px
                float2 dl = min(abs(p - _OceanRect.xy), abs(p - _OceanRect.zw)) / _Wpp;
                bool nearX = p.y >= _OceanRect.y - _Wpp && p.y <= _OceanRect.w + _Wpp, nearY = p.x >= _OceanRect.x - _Wpp && p.x <= _OceanRect.z + _Wpp;
                float fl = 0;
                if (nearX) fl = max(fl, saturate(0.8 + 0.5 - dl.x));
                if (nearY) fl = max(fl, saturate(0.8 + 0.5 - dl.y));
                col = lerp(col, _Frame.rgb, fl * _OceanAlpha * _Frame.a);   // alpha 0 = the frame is drawn as an ink mesh instead (TileMapView page edge)
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
