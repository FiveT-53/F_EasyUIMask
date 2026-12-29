Shader "FEasyUIMask/Precision/AlphaExtraction"
{
    Properties
    {
        _MainTex ("Sprite Alpha", 2D) = "white" {}
        _Threshold ("Alpha Threshold", Range(0.001, 1)) = 0.5
        _MaskDepth ("Mask Depth", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off ZWrite Off ZTest Always Blend Off

        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float _Threshold, _HasRect, _Pitch, _StencilAlpha;
        float4 _TargetRect, _Softness;
        struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 canvas : TEXCOORD1; };
        struct v2f { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float2 canvas : TEXCOORD1; };
        v2f vert(appdata v)
        {
            v2f o;
            // z stores the original homogeneous W for perspective-correct interpolation.
            o.position = float4(v.vertex.xy * v.vertex.z, 0, v.vertex.z);
            #if UNITY_UV_STARTS_AT_TOP
            o.position.y = -o.position.y;
            #endif
            o.uv = v.uv;
            o.canvas = v.canvas;
            return o;
        }
        float rectAlpha(float2 pos)
        {
            if (_HasRect < 0.5) return 1;
            float2 dx = ddx(pos), dy = ddy(pos);
            float2 pixel = sqrt(dx * dx + dy * dy) / _Pitch;
            float2 d = _TargetRect.zw - _TargetRect.xy - abs(pos * 2 - _TargetRect.xy - _TargetRect.zw);
            float2 m = saturate(d / max(_Softness.xy + 2 * pixel, 1e-6));
            return m.x * m.y;
        }
        float4 frag(v2f i) : SV_Target
        {
            // Discard to keep earlier sources intact, including under a transparent hole.
            float rectThreshold = max(_Softness.x, _Softness.y) > 0 ? 128.0 / 255.0 : 0.5;
            clip(min(tex2D(_MainTex, i.uv).a - _Threshold, rectAlpha(i.canvas) - rectThreshold));
            return float4(1, 0, 0, 1);
        }
        float4 stencilFrag(v2f i) : SV_Target
        {
            clip(tex2D(_MainTex, i.uv).a * _StencilAlpha * rectAlpha(i.canvas) - 0.001);
            return 0;
        }
        ENDCG

        Pass
        {
            Name "Source"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            Name "ClippedSource"
            Stencil { Ref [_MaskDepth] Comp Equal Pass Keep }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            Name "AncestorMask"
            ColorMask 0
            Stencil { Ref [_MaskDepth] Comp Equal Pass IncrSat }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment stencilFrag
            ENDCG
        }
    }
}
