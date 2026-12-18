Shader "ProjectArtOfAll/AcrylicStandee"
{
    Properties
    {
        _BaseColor ("Base Tint", Color) = (0.92, 0.97, 1.0, 1.0)
        _EdgeColor ("Edge Rim Tint", Color) = (0.88, 0.96, 1.0, 1.0)
        _BaseAlpha ("Center Opacity", Range(0.0, 0.5)) = 0.06
        _EdgeAlpha ("Edge Opacity", Range(0.0, 1.0)) = 0.58
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 2.6
        _Shininess ("Specular Shininess", Range(8.0, 256.0)) = 96.0
        _SpecularStrength ("Specular Strength", Range(0.0, 3.0)) = 1.15
        _Translucency ("Backlight Translucency", Range(0.0, 2.0)) = 0.65
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull [_Cull]

        Pass
        {
            Name "AcrylicForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EdgeColor;
                half _BaseAlpha;
                half _EdgeAlpha;
                half _FresnelPower;
                half _Shininess;
                half _SpecularStrength;
                half _Translucency;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                output.positionHCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                return output;
            }

            void AccumulateAcrylicLight(
                Light light,
                half3 N,
                half3 V,
                half fresnel,
                inout half3 totalSpec,
                inout half3 totalTranslucency)
            {
                half3 L = normalize(light.direction);
                half3 H = normalize(L + V);
                half ndotl = saturate(dot(N, L) * 0.5h + 0.5h);
                half spec = pow(saturate(dot(N, H)), _Shininess) * _SpecularStrength;
                half backGlow = pow(saturate(dot(V, -L)), 2.5h) * (0.25h + 0.75h * fresnel) * _Translucency;
                half3 radiance = light.color * light.distanceAttenuation;
                totalSpec += radiance * spec * ndotl;
                totalTranslucency += radiance * backGlow;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 N = normalize(input.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half fresnel = pow(1.0h - saturate(abs(dot(N, V))), _FresnelPower);

                half3 totalSpec = 0;
                half3 totalTranslucency = 0;

                Light mainLight = GetMainLight();
                AccumulateAcrylicLight(mainLight, N, V, fresnel, totalSpec, totalTranslucency);

                #ifdef _ADDITIONAL_LIGHTS
                uint additionalCount = GetAdditionalLightsCount();
                for (uint i = 0u; i < additionalCount; ++i)
                {
                    Light addLight = GetAdditionalLight(i, input.positionWS);
                    AccumulateAcrylicLight(addLight, N, V, fresnel, totalSpec, totalTranslucency);
                }
                #endif

                half3 ambient = SampleSH(N) * 0.28h;
                half3 studioRim = _EdgeColor.rgb * (fresnel * 0.65h);
                half3 bodyColor = _BaseColor.rgb * (0.65h + ambient) + studioRim;
                half3 finalRgb = bodyColor + totalSpec + _EdgeColor.rgb * totalTranslucency;

                half specAlpha = saturate(max(totalSpec.r, max(totalSpec.g, totalSpec.b)) * 0.55h);
                half transAlpha = saturate(max(totalTranslucency.r, max(totalTranslucency.g, totalTranslucency.b)) * 0.25h);
                half finalAlpha = saturate(_BaseAlpha + fresnel * _EdgeAlpha + specAlpha + transAlpha);

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
