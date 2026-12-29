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
        float4x4 _ToScreen, _ToCanvas;
        float4 _Region;
        struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
        struct v2f { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float2 canvas : TEXCOORD1; };
        v2f vert(appdata v)
        {
            v2f o;
            // Keep the camera's homogeneous W for perspective-correct interpolation.
            float4 p = mul(_ToScreen, v.vertex);
            o.position = float4((p.xy - _Region.xy * p.w) * _Region.zw - p.w, 0, p.w);
            #if UNITY_UV_STARTS_AT_TOP
            o.position.y = -o.position.y;
            #endif
            o.uv = v.uv;
            o.canvas = mul(_ToCanvas, v.vertex).xy;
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

        // Exact nearest opposite texel within the requested radius. The horizontal
        // offset fits in one byte (128 px maximum, pitch >= 1); 255 means absent.
        float4 _MainTex_TexelSize;
        float _SearchRadius, _Margin, _StrokeWidth, _Feather;
        float2 readRow(float2 uv)
        {
            return tex2Dlod(_MainTex, float4(saturate(uv), 0, 0)).rg;
        }
        float4 rowDistance(v2f_img i) : SV_Target
        {
            float shape = readRow(i.uv).r;
            float distanceX = 255;
            [loop] for (int x = 1; x <= (int)_SearchRadius; x++)
            {
                float2 offset = float2(_MainTex_TexelSize.x * x, 0);
                if (shape != readRow(i.uv + offset).r || shape != readRow(i.uv - offset).r)
                {
                    distanceX = x;
                    break;
                }
            }
            return float4(shape, distanceX / 255.0, 0, 1);
        }
        float columnDistance(float2 uv, out float shape)
        {
            float2 center = readRow(uv);
            shape = center.r;
            float best = round(center.g * 255);
            best *= best;
            [loop] for (int y = 1; y <= (int)_SearchRadius && y * y < best; y++)
            {
                float2 offset = float2(0, _MainTex_TexelSize.y * y);
                float2 a = readRow(uv + offset);
                float2 b = readRow(uv - offset);
                float dx = (a.r != shape || b.r != shape) ? 0 : round(min(a.g, b.g) * 255);
                best = min(best, dx * dx + y * y);
            }
            return (sqrt(best) - 0.5) * _Pitch * (2 * shape - 1);
        }
        float4 marginFrag(v2f_img i) : SV_Target
        {
            float shape;
            float d = columnDistance(i.uv, shape);
            return float4(step(0, d + _Margin), 0, 0, 1);
        }
        float4 decorateFrag(v2f_img i) : SV_Target
        {
            float shape;
            float d = columnDistance(i.uv, shape);
            float opacity = _Feather > 0 ? saturate(0.5 + d / _Feather) : shape;
            float stroke = _StrokeWidth > 0 ? saturate(0.5 + (0.5 * _StrokeWidth - abs(d)) / _Pitch) : 0;
            return float4(shape, opacity, stroke, 1);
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
        Pass
        {
            Name "RowDistance"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment rowDistance
            ENDCG
        }
        Pass
        {
            Name "AdjustMargin"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment marginFrag
            ENDCG
        }
        Pass
        {
            Name "Decorate"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment decorateFrag
            ENDCG
        }
    }
}
