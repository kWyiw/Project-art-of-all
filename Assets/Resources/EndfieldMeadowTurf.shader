Shader "ProjectArtOfAll/EndfieldMeadowTurf"
{
    Properties
    {
        [Header(Meadow Albedo)]
        _MainTex ("Turf Detail Map (RGB=Albedo, A=Roughness)", 2D) = "white" {}
        _BaseColor ("Meadow Base Color", Color) = (0.31, 0.43, 0.25, 1.0)
        _DryPatchColor ("Sunlit Dry Grass Patch", Color) = (0.48, 0.53, 0.31, 1.0)
        _DeepMossColor ("Cool Shaded Moss/Soil", Color) = (0.17, 0.25, 0.17, 1.0)
        _ShadowTint ("Cool Shadow Bounce Tint", Color) = (0.50, 0.58, 0.68, 1.0)

        [Header(Normal Map)]
        [Normal] _BumpMap ("Turf Normal Map", 2D) = "bump" {}
        _BumpScale ("Primary Normal Scale", Range(0.0, 2.5)) = 1.25
        _DetailBumpScale ("Micro Normal Scale", Range(0.0, 1.5)) = 0.55
        _DetailTiling ("Micro Tiling Multiplier", Float) = 3.2

        [Header(Surface Response)]
        _Smoothness ("Smoothness", Range(0.0, 0.8)) = 0.18
        _SpecStrength ("Specular Strength", Range(0.0, 1.0)) = 0.22
        _RimStrength ("Velvet Grazing Sheen", Range(0.0, 0.6)) = 0.16

        [Header(Stage Alignment And Grounding AO)]
        _StageCenterXZ ("Stage Center XZ", Vector) = (0.81, 0.81, 0.0, 0.0)
        _PitRadius ("Pit Radius", Float) = 25.0
        _WallAOStrength ("Inner Ring Wall AO", Range(0.0, 0.85)) = 0.22
        _WallAOWidth ("Inner Ring Wall AO Width", Float) = 2.6
        _WallCreviceStrength ("Wall Crevice Contact AO", Range(0.0, 0.9)) = 0.20
        _WallCreviceWidth ("Wall Crevice Width", Float) = 0.65
        _MacroPatchScale ("Macro Meadow Patch Scale", Float) = 0.095
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float4 _BumpMap_ST;
            half4 _BaseColor;
            half4 _DryPatchColor;
            half4 _DeepMossColor;
            half4 _ShadowTint;
            half _BumpScale;
            half _DetailBumpScale;
            float _DetailTiling;
            half _Smoothness;
            half _SpecStrength;
            half _RimStrength;
            float4 _StageCenterXZ;
            float _PitRadius;
            half _WallAOStrength;
            float _WallAOWidth;
            half _WallCreviceStrength;
            float _WallCreviceWidth;
            float _MacroPatchScale;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "MeadowTurfForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // r = pedestal proximity AO (0 near pedestal, 1 open meadow)
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                half4 vertColor : TEXCOORD5;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionHCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.tangentWS = float4(normInputs.tangentWS, input.tangentOS.w);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.shadowCoord = GetShadowCoord(posInputs);
                output.vertColor = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                float2 uvPrimary = input.uv;
                float2 uvDetail = input.uv * _DetailTiling + float2(0.37, 0.61);

                // Dual-scale tangent-space normal map sampling
                half3 nPrimary = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvPrimary), _BumpScale);
                half3 nDetail = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvDetail), _DetailBumpScale);
                half3 tangentNormal = normalize(half3(nPrimary.xy + nDetail.xy, nPrimary.z * nDetail.z));

                half3 geomN = normalize(input.normalWS);
                half3 T = normalize(input.tangentWS.xyz);
                half3 B = cross(geomN, T) * input.tangentWS.w;
                half3 N = normalize(tangentNormal.x * T + tangentNormal.y * B + tangentNormal.z * geomN);

                // Albedo texture + natural Endfield Valley IV alpine grass patches
                half4 texSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvPrimary);
                half4 texDetail = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvDetail);
                half texLuma = lerp(texSample.g, texDetail.g, 0.35h);

                float macro1 = ValueNoise(posWS.xz * _MacroPatchScale);
                float macro2 = ValueNoise(posWS.xz * (_MacroPatchScale * 2.4) + float2(17.2, 9.8));
                float patchMask = saturate(macro1 * 0.65 + macro2 * 0.35);

                half3 meadowTone = lerp(_DeepMossColor.rgb, _BaseColor.rgb, (half)smoothstep(0.18, 0.62, patchMask));
                meadowTone = lerp(meadowTone, _DryPatchColor.rgb, (half)(smoothstep(0.58, 0.88, patchMask) * 0.68));
                half3 albedo = meadowTone * lerp(0.76h, 1.24h, texLuma);

                // Soft grounding AO near stone apron edge and board pedestal skirt (avoids harsh dark ring band)
                float r = length(posWS.xz - _StageCenterXZ.xy);
                float wallDist = max(0.0, _PitRadius - r);
                float wallBroadAO = lerp(1.0 - _WallAOStrength, 1.0, smoothstep(0.0, max(_WallAOWidth, 0.1), wallDist));
                float wallCreviceMask = 1.0 - smoothstep(0.0, max(_WallCreviceWidth, 0.08), wallDist);
                float wallCreviceAO = 1.0 - wallCreviceMask * (_WallCreviceStrength * 0.55);

                half pedBroadAO = lerp(0.66h, 1.0h, input.vertColor.r);
                half pedCreviceMask = 1.0h - smoothstep(0.0h, 0.35h, input.vertColor.r);
                half pedCreviceAO = 1.0h - pedCreviceMask * (_WallCreviceStrength * 0.45h);

                half creviceMask = max((half)wallCreviceMask, pedCreviceMask);
                half groundAO = max(0.42h, (half)(wallBroadAO * wallCreviceAO) * pedBroadAO * pedCreviceAO);

                // Subtle soft moss shift right at the contact edge without turning muddy/black
                albedo = lerp(albedo, _DeepMossColor.rgb, creviceMask * 0.20h);
                albedo *= groundAO;

                // Lighting (URP Main Light + Shadows + SSAO + Velvet Grazing Sheen)
                half3 V = GetWorldSpaceNormalizeViewDir(posWS);
                Light mainLight = GetMainLight(input.shadowCoord);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);

                half ndotl = saturate(dot(N, mainLight.direction));
                half directMask = ndotl * mainLight.shadowAttenuation;

                half3 litCol = albedo * mainLight.color * aoFactor.directAmbientOcclusion;
                half3 shAmbient = SampleSH(N);
                half3 shadedCol = albedo * (_ShadowTint.rgb * 0.34h + shAmbient * 0.46h) * aoFactor.indirectAmbientOcclusion;
                half3 diffuse = lerp(shadedCol, litCol, directMask);
                diffuse += albedo * shAmbient * 0.12h * aoFactor.indirectAmbientOcclusion * directMask;

                // Crisp dry turf specular + restrained cool grazing sheen (zero waxy plastic smear)
                half specCreviceAO = groundAO * groundAO;
                half smoothness = saturate(_Smoothness * lerp(0.65h, 1.25h, texSample.a));
                half3 H = normalize(mainLight.direction + V);
                half specPower = exp2(6.0h * smoothness + 4.5h);
                half specTerm = pow(saturate(dot(N, H)), specPower) * _SpecStrength * smoothness * ndotl;
                half3 specular = mainLight.color * (specTerm * mainLight.shadowAttenuation * aoFactor.directAmbientOcclusion * specCreviceAO);

                half fresnel = pow(1.0h - saturate(dot(N, V)), 4.5h);
                half3 velvetRim = shAmbient * (0.75h * fresnel * _RimStrength * aoFactor.indirectAmbientOcclusion * specCreviceAO);

                #ifdef _ADDITIONAL_LIGHTS
                uint addCount = GetAdditionalLightsCount();
                for (uint i = 0u; i < addCount; ++i)
                {
                    Light addLight = GetAdditionalLight(i, posWS);
                    half addNdotL = saturate(dot(N, addLight.direction));
                    diffuse += albedo * addLight.color * (addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation);
                }
                #endif

                return half4(diffuse + specular + velvetRim, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DepthAttributes { float4 positionOS : POSITION; };
            struct DepthVaryings { float4 positionCS : SV_POSITION; };

            DepthVaryings vertDepth(DepthAttributes input)
            {
                DepthVaryings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half fragDepth(DepthVaryings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DNAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct DNVaryings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            DNVaryings vertDN(DNAttributes input)
            {
                DNVaryings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 fragDN(DNVaryings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Lit"
}
