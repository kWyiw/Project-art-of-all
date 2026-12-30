Shader "ProjectArtOfAll/EndfieldLitMotes"
{
    Properties
    {
        [MainTexture] _BaseMap ("Mote Soft Bokeh", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Tint", Color) = (1, 1, 1, 1)
        _SunlitBoost ("Sunlit Radiance Boost", Range(0.5, 6.0)) = 2.6
        _SparkleStrength ("Sunlit Micro-Glint", Range(0.0, 6.0)) = 2.8
        _ShadowFloor ("Shadow Ambient Floor", Range(0.0, 1.0)) = 0.22
        _ShadowAlphaScale ("Shadow Opacity Scale", Range(0.05, 1.0)) = 0.28
        _AdditionalLightBoost ("Additional Point Light Boost", Range(0.0, 4.0)) = 1.65
        _ShaftAlignStrength ("Volumetric Shaft Alignment", Range(0.0, 1.0)) = 0.72
        _SoftParticleRange ("Soft Particle Depth Fade", Range(0.05, 3.0)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+12"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        // Premultiplied alpha: allows sunlit motes to sparkle into HDR (catching subtle Bloom)
        // while shadowed motes dim smoothly into quiet cool-slate dust without washing out bright stone.
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "EndfieldLitMotesForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            // Omit _MAIN_LIGHT_SHADOWS_SCREEN so particles sample the 3D ShadowMap at their world position.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "EndfieldAtmosphereCommon.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _SunlitBoost;
                half _SparkleStrength;
                half _ShadowFloor;
                half _ShadowAlphaScale;
                half _AdditionalLightBoost;
                half _ShaftAlignStrength;
                float _SoftParticleRange;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half4 color : TEXCOORD2;
            };

            bool IsSkyRawDepth(float rawDepth)
            {
                #if UNITY_REVERSED_Z
                    return rawDepth <= 0.0001;
                #else
                    return rawDepth >= 0.9999;
                #endif
            }

            float GetLinearEyeDepthAnyProj(float rawDepth)
            {
                #if UNITY_REVERSED_Z
                    float deviceDepth = rawDepth;
                #else
                    float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif

                if (unity_OrthoParams.w > 0.5)
                {
                    #if UNITY_REVERSED_Z
                        return lerp(_ProjectionParams.z, _ProjectionParams.y, deviceDepth);
                    #else
                        return lerp(_ProjectionParams.y, _ProjectionParams.z, deviceDepth);
                    #endif
                }
                return LinearEyeDepth(deviceDepth, _ZBufferParams);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color * _BaseColor;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half baseAlpha = tex.a * input.color.a;
                if (baseAlpha <= 0.002h)
                {
                    discard;
                }

                // Soft-particle depth fade against scene geometry (works in both Ortho & Perspective)
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float softFade = 1.0;
                if (IsSkyRawDepth(rawDepth))
                {
                    softFade = 0.32;
                }
                else
                {
                    float sceneEye = GetLinearEyeDepthAnyProj(rawDepth);
                    float particleEye = -TransformWorldToView(input.positionWS).z;
                    softFade = saturate((sceneEye - particleEye) / max(_SoftParticleRange, 0.05));
                }

                // 1) Real-time URP Main Light + 3D ShadowMap + shared volumetric shaft openings
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float shaftOpen = 1.0;
                if (_EndfieldVolShaftParams.x > 0.001 && _ShaftAlignStrength > 0.001h)
                {
                    float breaks = EndfieldSunBreaks(
                        input.positionWS,
                        mainLight.direction,
                        _EndfieldStageCenterXZ.xy,
                        _EndfieldVolShaftShape.x,
                        _EndfieldVolShaftParams.w,
                        _EndfieldVolShaftShape.w);
                    shaftOpen = lerp(1.0, lerp(0.24, 1.0, breaks), (float)_ShaftAlignStrength);
                }

                half sunVis = (half)(mainLight.shadowAttenuation * shaftOpen);

                // World-coherent sunlit sparkle (inspired by Fallen-Utopia LitDust)
                float phase = dot(input.positionWS, float3(0.95, 1.45, 0.85)) + _Time.y * 2.1;
                half sparkle = (half)pow(0.5 + 0.5 * sin(phase), 4.0);

                half3 ambient = max(SampleSH(half3(0.0h, 1.0h, 0.0h)), half3(0.14h, 0.19h, 0.28h));
                half3 coolGlint = lerp(half3(0.90h, 0.96h, 1.04h), half3(0.92h, 1.08h, 1.26h), sparkle);
                half3 directSun = mainLight.color * coolGlint * sunVis * (_SunlitBoost + sparkle * _SparkleStrength);
                half3 lightAccum = ambient * _ShadowFloor + directSun;

                // 2) Additional point lights (e.g. BoardTurnHighlightRig active-seat spotlight)
                half pointEnergy = 0.0h;
                #if defined(_ADDITIONAL_LIGHTS)
                uint addCount = GetAdditionalLightsCount();
                for (uint k = 0u; k < addCount; ++k)
                {
                    Light lamp = GetAdditionalLight(k, input.positionWS);
                    half atten = (half)min(lamp.distanceAttenuation, 1.6);
                    half3 pt = lamp.color * (atten * _AdditionalLightBoost);
                    lightAccum += pt;
                    pointEnergy += dot(pt, half3(0.213h, 0.715h, 0.072h));
                }
                #endif

                half litWeight = saturate(sunVis + pointEnergy * 0.65h);
                half finalAlpha = saturate(baseAlpha * (half)softFade * lerp(_ShadowAlphaScale, 1.0h, litWeight));

                // Premultiplied HDR output: bright sunlit sparkles glow gently; shadowed motes stay calm
                half3 tintRgb = tex.rgb * input.color.rgb;
                half3 outRgb = tintRgb * lightAccum * finalAlpha;
                return half4(outRgb, finalAlpha);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Particles/Unlit"
}
