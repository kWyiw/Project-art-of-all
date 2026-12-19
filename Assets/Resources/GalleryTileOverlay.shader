Shader "ProjectArtOfAll/GalleryTileOverlay"
{
    Properties
    {
        [HDR] _Color ("Frame HDR Color", Color) = (1.35, 1.15, 0.65, 1.0)
        _Opacity ("Opacity", Range(0.0, 1.5)) = 1.0
        _BorderWidth ("Border Hairline Width", Range(0.005, 0.08)) = 0.024
        _CornerWidth ("Corner Bracket Width", Range(0.01, 0.12)) = 0.044
        _CornerLength ("Corner Bracket Length", Range(0.05, 0.35)) = 0.22
        _FillOpacity ("Center Subtle Fill", Range(0.0, 0.4)) = 0.11
        _ScanSpeed ("Perimeter Glint Speed", Float) = 1.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+15"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "GalleryTileOverlayForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Opacity;
                float _BorderWidth;
                float _CornerWidth;
                float _CornerLength;
                half _FillOpacity;
                float _ScanSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 p = abs(uv - 0.5); // 0..0.5
                float edgeDist = 0.5 - max(p.x, p.y); // 0 at outer edge
                float aa = max(fwidth(edgeDist), 0.0015);

                // Clean hairline frame around the whole perimeter
                float outerFrame = 1.0 - smoothstep(_BorderWidth - aa, _BorderWidth + aa, edgeDist);

                // Bold precision L-shaped corner brackets
                float nearCorner = step(0.5 - _CornerLength, min(p.x, p.y));
                float cornerBand = (1.0 - smoothstep(_CornerWidth - aa, _CornerWidth + aa, edgeDist)) * nearCorner;

                // Subtle travelling glint sweeping around the perimeter
                float ang = atan2(uv.y - 0.5, uv.x - 0.5);
                float glint = pow(0.5 + 0.5 * sin(ang * 2.0 - _Time.y * _ScanSpeed * 3.0), 4.0);

                // Gentle breathing hollow fill so tile icons remain crystal clear
                float pulse = 0.78 + 0.22 * sin(_Time.y * 3.2);
                float insideMask = smoothstep(0.0, _BorderWidth * 1.5, edgeDist);
                float innerSoftGlow = (1.0 - smoothstep(_BorderWidth, _BorderWidth + 0.14, edgeDist)) * 0.26;

                float frameAlpha = saturate(outerFrame * (0.78 + 0.22 * glint) + cornerBand * 1.0);
                float fillAlpha = insideMask * (_FillOpacity * pulse + innerSoftGlow * pulse);

                float alpha = saturate(max(frameAlpha, fillAlpha)) * _Opacity * _Color.a;
                half3 rgb = _Color.rgb * (half)(1.0 + (cornerBand * 0.28 + outerFrame * glint * 0.35));

                clip(alpha - 0.002);
                return half4(rgb, (half)alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
