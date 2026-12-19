Shader "ProjectArtOfAll/GalleryBeamFx"
{
    Properties
    {
        [HDR] _Color ("Beam HDR Color", Color) = (1.15, 1.45, 2.25, 1.0)
        _Opacity ("Opacity", Range(0.0, 2.0)) = 1.0
        _FresnelPower ("Edge Falloff Power", Range(0.5, 4.0)) = 1.6
        _ScrollSpeed ("Vertical Shimmer Speed", Float) = 3.2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+20"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "GalleryBeamFxForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Opacity;
                half _FresnelPower;
                float _ScrollSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                output.positionHCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 N = normalize(input.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half facing = pow(saturate(abs(dot(N, V))), _FresnelPower);

                // Smooth fade at bottom and top of the vertical cylinder
                float vFade = smoothstep(0.0, 0.14, input.uv.y) * (1.0 - smoothstep(0.45, 1.0, input.uv.y));
                float shimmer = 0.78 + 0.22 * sin(input.uv.y * 18.0 - _Time.y * _ScrollSpeed);
                float streaks = 0.80 + 0.20 * sin(input.uv.x * 24.0 * PI);

                float alpha = facing * vFade * shimmer * streaks * _Opacity * _Color.a;
                clip(alpha - 0.002);
                return half4(_Color.rgb, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
