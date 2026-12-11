// Information hatching (Docs/UI_STYLE.md section 10): diagonal pencil lines in the vertex colour, fixed to the world,
// _Step world units apart and _Width world units wide (C# keeps them at about 7 px / 1.2 px for the current zoom). _Cross 1 = both diagonals.
// _Dir: the direction of the single line family as (dx, dy) of length sqrt(2): (1, 1) = "/" (default), (1, -1) = "\" (battlefield scars), (0, 1.414) = horizontal (old frontiers).
Shader "CleanState/NotebookHatch"
{
    Properties
    {
        _Step ("Step (world)", Float) = 0.7
        _Width ("Line width (world)", Float) = 0.12
        _Wpp ("World units per screen pixel", Float) = 0.1
        _Cross ("Cross hatch", Float) = 1
        _Dir ("Line direction (dx, dy)", Vector) = (1, 1, 0, 0)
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
            float _Step, _Width, _Wpp, _Cross; float4 _Dir;
            struct a2v { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 w : TEXCOORD0; };
            v2f vert(a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.w = mul(unity_ObjectToWorld, v.vertex).xy; return o; }
            float lineA(float t)
            {
                float f = frac(t / _Step);
                float d = min(f, 1.0 - f) * _Step * 0.70710678;
                return saturate((_Width * 0.5 - d) / _Wpp + 0.5);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float a = lineA(dot(i.w, _Dir.xy));
                if (_Cross > 0.5) a = max(a, lineA(i.w.x - i.w.y));
                return fixed4(i.color.rgb, i.color.a * a);
            }
            ENDCG
        }
    }
}
