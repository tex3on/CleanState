// An ink stroke that draws itself (Docs/UI_STYLE.md section 10): uv.x of every vertex is its place along its own line (0 = start, 1 = end),
// uv.y the moment the line was born (seconds of the view clock). Progress = ease-out of (_Now - born) / _Dur; the part beyond it is not drawn yet.
Shader "CleanState/NotebookInk"
{
    Properties { _Now ("Now", Float) = 0 _Dur ("Duration", Float) = 0.3 }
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
            float _Now, _Dur;
            struct a2v { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert(a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv; return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float t = saturate((_Now - i.uv.y) / max(_Dur, 0.001));
                float u = 1.0 - t;
                clip(1.0 - u * u * u - i.uv.x);
                return i.color;
            }
            ENDCG
        }
    }
}
