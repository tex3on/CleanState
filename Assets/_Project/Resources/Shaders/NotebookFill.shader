// Map fill (vertex colours) with the map-mode switch "erase and redraw" (Docs/UI_STYLE.md section 10):
// _EraseMode 0 = plain; 1 = erasing (left of the slanted edge at _EraseT is blank paper); 2 = redrawing (right of the edge is still paper).
Shader "CleanState/NotebookFill"
{
    Properties
    {
        _Paper ("Paper", Color) = (0.953, 0.933, 0.875, 1)
        _EraseMode ("Erase mode", Float) = 0
        _EraseT ("Erase edge 0..1", Float) = 0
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
            fixed4 _Paper; float _EraseMode, _EraseT;
            struct a2v { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float4 sp : TEXCOORD0; };
            v2f vert(a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.sp = ComputeScreenPos(o.pos); return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = i.color;
                if (_EraseMode > 0.5)
                {
                    float2 s = i.sp.xy / i.sp.w;
                    float x = s.x * 0.9 + (1.0 - s.y) * 0.1 + 0.004 * sin(s.y * 60.0);   // slanted, slightly uneven edge of an eraser
                    bool blank = _EraseMode < 1.5 ? x < _EraseT : x > _EraseT;
                    if (blank) c = fixed4(_Paper.rgb, c.a);
                }
                return c;
            }
            ENDCG
        }
    }
}
