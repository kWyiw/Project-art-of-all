Shader "ProjectArtOfAll/GalleryTileIcon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Dual-Channel Etched Icon (R=Primary, G=Accent, A=Mask)", 2D) = "white" {}
        _PrimaryColor ("Primary Etched Ink / Metal", Color) = (0.11, 0.13, 0.17, 1.0)
        _AccentColor ("Secondary Tactical Accent", Color) = (0.95, 0.72, 0.16, 1.0)
        [HDR] _AccentEmission ("Accent Micro Emission", Color) = (0.0, 0.0, 0.0, 1.0)
        [HDR] _PrimaryEmission ("Primary Line Micro Emission (Scheme B)", Color) = (0.0, 0.0, 0.0, 1.0)
        _Opacity ("Overall Opacity", Range(0.0, 1.0)) = 0.94
        _EtchDepth ("Engraved Micro Bevel Strength", Range(0.0, 0.6)) = 0.24
        _MetallicSheen ("Inlay Metallic Sheen", Range(0.0, 1.0)) = 0.32
        _ShadowTint ("Shadow Tint", Color) = (0.58, 0.63, 0.72, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-30"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "GalleryTileIconForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            float4 _BaseMap_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _PrimaryColor;
                half4 _AccentColor;
                half4 _AccentEmission;
                half4 _PrimaryEmission;
                half _Opacity;
                half _EtchDepth;
                half _MetallicSheen;
                half4 _ShadowTint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 shadowCoord : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.shadowCoord = GetShadowCoord(posInputs);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half alpha = tex.a * _Opacity;
                if (alpha <= 0.005h)
                {
                    discard;
                }

                // Subtle crisp 1-texel engraved relief so the icon looks laser-etched / metal-inlaid into stone
                float2 bevelStep = _BaseMap_TexelSize.xy * 1.15;
                half aUp = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv + float2(-bevelStep.x, bevelStep.y)).a;
                half aDown = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv + float2(bevelStep.x, -bevelStep.y)).a;
                half etchShade = saturate(1.0h + (aUp - aDown) * _EtchDepth);

                // Two-tone pigment blend: R = primary ink/silver, G = tactical accent
                half accentWeight = saturate(tex.g / max(tex.r + tex.g, 0.001h));
                half3 baseAlbedo = lerp(_PrimaryColor.rgb, _AccentColor.rgb, accentWeight) * etchShade;

                // Receive real URP sunlight, standee shadows, and crisp restrained inlay specular
                half3 N = half3(0.0h, 1.0h, 0.0h);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light mainLight = GetMainLight(input.shadowCoord);

                half directMask = saturate(dot(N, mainLight.direction)) * mainLight.shadowAttenuation;
                half3 shAmbient = SampleSH(N);
                half3 litColor = baseAlbedo * (mainLight.color * 0.94h + shAmbient * 0.14h);
                half3 shadedColor = baseAlbedo * (_ShadowTint.rgb * 0.34h + shAmbient * 0.44h);
                half3 diffuse = lerp(shadedColor, litColor, directMask);

                half3 H = normalize(mainLight.direction + V);
                half spec = pow(saturate(dot(N, H)), 110.0h) * _MetallicSheen * 0.55h * directMask;
                half3 specular = mainLight.color * spec;

                #ifdef _ADDITIONAL_LIGHTS
                uint addCount = GetAdditionalLightsCount();
                for (uint i = 0u; i < addCount; ++i)
                {
                    Light addLight = GetAdditionalLight(i, input.positionWS);
                    half atten = addLight.distanceAttenuation * addLight.shadowAttenuation;
                    diffuse += baseAlbedo * addLight.color * (saturate(dot(N, addLight.direction)) * atten * 0.65h);
                }
                #endif

                half primaryWeight = 1.0h - accentWeight;
                half3 emit = _AccentEmission.rgb * accentWeight + _PrimaryEmission.rgb * primaryWeight;
                return half4(diffuse + specular + emit, alpha);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Unlit"
}
