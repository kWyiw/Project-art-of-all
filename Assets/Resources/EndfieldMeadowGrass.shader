Shader "ProjectArtOfAll/EndfieldMeadowGrass"
{
    Properties
    {
        [Header(Alpine Meadow Blade Palette)]
        _RootColor ("Blade Root Color", Color) = (0.14, 0.23, 0.14, 1.0)
        _MidColor ("Blade Mid Color", Color) = (0.31, 0.47, 0.24, 1.0)
        _TipColor ("Sunlit Blade Tip Color", Color) = (0.59, 0.69, 0.34, 1.0)
        _DryTipColor ("Dry Alpine Tip Variant", Color) = (0.68, 0.65, 0.40, 1.0)
        _ShadowTint ("Cool Shadow Bounce Tint", Color) = (0.45, 0.54, 0.66, 1.0)

        [Header(Subsurface Translucency And Specular)]
        _TranslucencyStrength ("Sun Backlight SSS", Range(0.0, 1.5)) = 0.45
        _SpecStrength ("Blade Specular Glint", Range(0.0, 1.0)) = 0.26
        _SpecPower ("Blade Specular Sharpness", Range(4.0, 64.0)) = 22.0

        [Header(Valley Wind Gusts)]
        _WindSpeed ("Wind Speed", Range(0.0, 4.0)) = 1.45
        _WindStrength ("Wind Bend Amplitude", Range(0.0, 0.6)) = 0.20
        _WindFrequency ("Wind Spatial Frequency", Range(0.05, 0.6)) = 0.20
        _WindDirection ("Wind Direction XZ", Vector) = (0.85, 0.52, 0.0, 0.0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry+1"
        }

        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _RootColor;
            half4 _MidColor;
            half4 _TipColor;
            half4 _DryTipColor;
            half4 _ShadowTint;
            half _TranslucencyStrength;
            half _SpecStrength;
            half _SpecPower;
            float _WindSpeed;
            float _WindStrength;
            float _WindFrequency;
            float4 _WindDirection;
        CBUFFER_END

        float3 ApplyGrassWind(float3 posWS, float heightT, float phaseSeed, out float gustMask)
        {
            float2 windDir = normalize(_WindDirection.xy + float2(0.0001, 0.0001));
            float travel = dot(posWS.xz, windDir) * _WindFrequency - _Time.y * _WindSpeed;
            float primaryWave = sin(travel + phaseSeed * 6.2831);
            float gustWave = sin(travel * 0.43 + posWS.z * 0.09 - _Time.y * (_WindSpeed * 0.65));
            float flutter = sin(_Time.y * (_WindSpeed * 2.4) + phaseSeed * 19.3) * 0.22;

            float bendWeight = heightT * heightT;
            float totalSway = (primaryWave * 0.55 + gustWave * 0.45 + flutter) * _WindStrength * bendWeight;
            gustMask = saturate(gustWave * 0.5 + 0.5);

            float3 displaced = posWS;
            displaced.xz += windDir * totalSway;
            // Subtle downward arc conservation when bending strongly
            displaced.y -= abs(totalSway) * 0.26 * heightT;
            return displaced;
        }
        ENDHLSL

        Pass
        {
            Name "MeadowGrassForward"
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
                float2 uv : TEXCOORD0;   // x = blade across (-1..1), y = heightT (0..1)
                half4 color : COLOR;     // r = dryVariant, g = phaseSeed, b = rootAO, a = heightTint
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
                half4 bladeData : TEXCOORD4;
                half gustMask : TEXCOORD5;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float gustMask;
                posWS = ApplyGrassWind(posWS, input.uv.y, input.color.g, gustMask);

                output.positionWS = posWS;
                output.positionHCS = TransformWorldToHClip(posWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;

                VertexPositionInputs posInputs;
                posInputs.positionWS = posWS;
                posInputs.positionCS = output.positionHCS;
                posInputs.positionVS = TransformWorldToView(posWS);
                posInputs.positionNDC = output.positionHCS;
                output.shadowCoord = GetShadowCoord(posInputs);

                output.bladeData = input.color;
                output.gustMask = (half)gustMask;
                return output;
            }

            half4 frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half heightT = saturate((half)input.uv.y);
                half dryVar = input.bladeData.r;
                half rootAO = input.bladeData.b;

                // Blend curved blade normal slightly upward for cohesive stylized-PBR Endfield grass lighting
                half3 rawN = normalize(input.normalWS) * (isFrontFace ? 1.0h : -1.0h);
                half3 N = normalize(lerp(rawN, half3(0.0h, 1.0h, 0.0h), 0.42h));
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);

                // Root -> Mid -> Sunlit Alpine Tip color gradient
                half3 tipPalette = lerp(_TipColor.rgb, _DryTipColor.rgb, dryVar);
                half3 bladeColor = lerp(_RootColor.rgb, _MidColor.rgb, smoothstep(0.0h, 0.55h, heightT));
                bladeColor = lerp(bladeColor, tipPalette, smoothstep(0.45h, 1.0h, heightT));

                // Subtle luminous wind-ripple highlight on swaying tips
                bladeColor *= lerp(0.92h, 1.12h, input.gustMask * heightT);

                // Root grounding AO so blade bases fuse seamlessly with the normal-mapped turf
                half selfAO = lerp(0.52h * rootAO, 1.0h, smoothstep(0.0h, 0.65h, heightT));
                bladeColor *= selfAO;

                Light mainLight = GetMainLight(input.shadowCoord);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);

                // Soft wrapped diffuse so thin foliage stays lush and never goes harsh black on side-lighting
                half ndotlWrap = saturate((dot(N, mainLight.direction) + 0.35h) / 1.35h);
                half directMask = ndotlWrap * mainLight.shadowAttenuation;

                half3 shAmbient = SampleSH(N);
                half3 litDiffuse = bladeColor * mainLight.color * aoFactor.directAmbientOcclusion;
                half3 shadedDiffuse = bladeColor * (_ShadowTint.rgb * 0.48h + shAmbient * 0.58h) * aoFactor.indirectAmbientOcclusion;
                half3 diffuse = lerp(shadedDiffuse, litDiffuse, smoothstep(0.0h, 0.78h, directMask));
                diffuse += bladeColor * shAmbient * 0.16h * aoFactor.indirectAmbientOcclusion * directMask;

                // Subsurface translucency when sunlight grazes through upper blades
                half backLight = pow(saturate(dot(V, -mainLight.direction)), 2.5h) * 0.6h + 0.4h;
                half3 sss = tipPalette * mainLight.color * (backLight * heightT * heightT * _TranslucencyStrength * mainLight.shadowAttenuation);

                // Crisp sunlit specular sheen along curved upper blade ridge
                half3 H = normalize(mainLight.direction + V);
                half spec = pow(saturate(dot(N, H)), _SpecPower) * _SpecStrength * heightT * mainLight.shadowAttenuation;
                half3 specular = mainLight.color * spec;

                return half4(diffuse + sss + specular, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct ShadowVaryings { float4 positionCS : SV_POSITION; };

            ShadowVaryings vertShadow(ShadowAttributes input)
            {
                ShadowVaryings o;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float gustMask;
                posWS = ApplyGrassWind(posWS, input.uv.y, input.color.g, gustMask);
                float3 normWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }

            half4 fragShadow(ShadowVaryings input) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };
            struct DepthVaryings { float4 positionCS : SV_POSITION; };

            DepthVaryings vertDepth(DepthAttributes input)
            {
                DepthVaryings o;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float gustMask;
                posWS = ApplyGrassWind(posWS, input.uv.y, input.color.g, gustMask);
                o.positionCS = TransformWorldToHClip(posWS);
                return o;
            }

            half fragDepth(DepthVaryings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DNAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };
            struct DNVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            DNVaryings vertDN(DNAttributes input)
            {
                DNVaryings o;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float gustMask;
                posWS = ApplyGrassWind(posWS, input.uv.y, input.color.g, gustMask);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = normalize(lerp(TransformObjectToWorldNormal(input.normalOS), float3(0.0, 1.0, 0.0), 0.45));
                return o;
            }

            half4 fragDN(DNVaryings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
