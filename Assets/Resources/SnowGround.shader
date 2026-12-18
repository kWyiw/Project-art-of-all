Shader "ProjectArtOfAll/SnowGround"
{
    Properties
    {
        _BaseColor ("Snow Color", Color) = (0.96, 0.98, 1.0, 1.0)
        _ShadowTint ("Ice Shadow Tint", Color) = (0.58, 0.68, 0.84, 1.0)
        _RimColor ("Powder Rim Tint", Color) = (0.86, 0.93, 1.0, 1.0)
        _RimPower ("Powder Rim Power", Range(1.0, 8.0)) = 3.5
        _RimStrength ("Powder Rim Strength", Range(0.0, 1.0)) = 0.22
        _SparkleDensity ("Sparkle Density", Range(10.0, 200.0)) = 85.0
        _SparkleStrength ("Sparkle Strength", Range(0.0, 2.0)) = 0.55
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "SnowForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"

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
                float4 shadowCoord : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                float _SparkleDensity;
                half _SparkleStrength;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                output.positionHCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.shadowCoord = GetShadowCoord(posInputs);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 N = normalize(input.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light mainLight = GetMainLight(input.shadowCoord);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);

                half ndotl = saturate(dot(N, mainLight.direction));
                half lightFactor = ndotl * mainLight.shadowAttenuation;

                // Soft snow wrap + cool ice-blue shadow tint
                half3 litSnow = _BaseColor.rgb * mainLight.color * aoFactor.directAmbientOcclusion;
                half3 shadedSnow = _BaseColor.rgb * _ShadowTint.rgb * aoFactor.indirectAmbientOcclusion;
                half3 baseSnow = lerp(shadedSnow, litSnow, smoothstep(0.0, 0.75, lightFactor));

                // Powdery snow rim sheen
                half fresnel = pow(1.0h - saturate(dot(N, V)), _RimPower);
                half3 rim = _RimColor.rgb * fresnel * _RimStrength * aoFactor.indirectAmbientOcclusion;

                // Subtle crystalline snow sparkles on lit surface
                float2 cell = floor(input.positionWS.xz * _SparkleDensity);
                float rnd = Hash21(cell);
                half sparkleMask = step(0.985, rnd) * lightFactor;
                half3 H = normalize(mainLight.direction + V);
                half glint = pow(saturate(dot(N, H)), 12.0h) * sparkleMask * _SparkleStrength * aoFactor.directAmbientOcclusion;

                half3 ambient = SampleSH(N) * 0.25h * _BaseColor.rgb * aoFactor.indirectAmbientOcclusion;
                return half4(baseSnow + rim + glint + ambient, 1.0h);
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

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                float _SparkleDensity;
                half _SparkleStrength;
            CBUFFER_END

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
            };

            struct DepthVaryings
            {
                float4 positionHCS : SV_POSITION;
            };

            DepthVaryings vertDepth(DepthAttributes input)
            {
                DepthVaryings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half fragDepth(DepthVaryings input) : SV_Target
            {
                return input.positionHCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertDepthNormals
            #pragma fragment fragDepthNormals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                float _SparkleDensity;
                half _SparkleStrength;
            CBUFFER_END

            struct DepthNormalsAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct DepthNormalsVaryings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            DepthNormalsVaryings vertDepthNormals(DepthNormalsAttributes input)
            {
                DepthNormalsVaryings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 fragDepthNormals(DepthNormalsVaryings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Lit"
}
