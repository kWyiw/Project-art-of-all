Shader "ProjectArtOfAll/GalleryStageSurface"
{
    Properties
    {
        [Header(Base Surface)]
        _BaseColor ("Base Color", Color) = (0.91, 0.90, 0.88, 1.0)
        _ShadowTint ("Shadow Tint", Color) = (0.76, 0.80, 0.87, 1.0)
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 0.62
        _SpecStrength ("Specular Strength", Range(0.0, 2.0)) = 0.55
        _EnvReflectionStrength ("Env Reflection Strength", Range(0.0, 1.5)) = 0.45
        _RimStrength ("Edge Sheen Strength", Range(0.0, 0.6)) = 0.10

        [Header(Micro Stone Grain)]
        _GrainScale ("Grain Scale", Float) = 1.8
        _GrainStrength ("Grain Color Strength", Range(0.0, 0.15)) = 0.025
        _GrainNormalStrength ("Grain Normal Strength", Range(0.0, 0.35)) = 0.06
        _FrostSparkleStrength ("Alpine Frost Micro-Glint", Range(0.0, 1.5)) = 0.0
        _FrostSparkleDensity ("Alpine Frost Glint Density", Float) = 24.0

        [Header(Polar Center)]
        _RingCenter ("Ring Center XZ", Vector) = (0.81, 0.81, 0.0, 0.0)
        _InnerRadius ("Surface Inner Radius", Float) = 25.0
        _OuterRadius ("Surface Outer Radius", Float) = 32.5

        [Header(Precision Dial Engraving)]
        _EnableDial ("Enable Dial Engraving (0 or 1)", Range(0.0, 1.0)) = 1.0
        _GrooveColor ("Groove Line Color", Color) = (0.46, 0.49, 0.54, 1.0)
        _GrooveStrength ("Groove Opacity", Range(0.0, 1.0)) = 0.65
        _ConcentricR1 ("Concentric Groove 1 Radius", Float) = 26.25
        _ConcentricR2 ("Concentric Groove 2 Radius", Float) = 31.25
        _ConcentricWidth ("Concentric Groove Width", Float) = 0.055
        _TickInnerR ("Tick Band Inner Radius", Float) = 26.50
        _TickOuterR ("Tick Band Outer Radius", Float) = 27.30
        _MajorTickOuterR ("Major Tick Outer Radius", Float) = 28.20
        _TickCount ("Minor Tick Count", Float) = 72.0
        _MajorTickStep ("Major Tick Every N", Float) = 6.0
        _CardinalSpan ("Cardinal Full-Span Lines (0 or 1)", Range(0.0, 1.0)) = 1.0

        [Header(Edge Trim Band)]
        _EdgeTrimColor ("Edge Trim Color", Color) = (0.64, 0.67, 0.72, 1.0)
        _EdgeTrimWidth ("Edge Trim Width", Float) = 0.28
        _EdgeTrimStrength ("Edge Trim Opacity", Range(0.0, 1.0)) = 0.55

        [Header(Courtyard Slab Grid)]
        _EnableCourtyardGrid ("Enable Courtyard Grid (0 or 1)", Range(0.0, 1.0)) = 0.0
        _GridStartR ("Grid Start Radius", Float) = 41.2
        _GridRingStep ("Concentric Ring Step", Float) = 9.5
        _GridRadialCount ("Radial Joint Count", Float) = 16.0
        _GridLineWidth ("Grid Line Width", Float) = 0.075
        _GridLineColor ("Grid Line Color", Color) = (0.62, 0.66, 0.72, 1.0)
        _GridLineStrength ("Grid Opacity", Range(0.0, 1.0)) = 0.55
        _GridFadeEndR ("Grid Outer Fade Radius", Float) = 94.0

        [Header(Contact AO And Wall Gradient)]
        _ContactAOInnerR ("Contact AO Start Radius", Float) = 40.6
        _ContactAOWidth ("Contact AO Width", Float) = 5.5
        _ContactAOStrength ("Contact AO Strength", Range(0.0, 0.7)) = 0.24
        _WallTopY ("Wall Top Reference Y", Float) = 1.5
        _WallFadeHeight ("Wall Fade Height", Float) = 10.0
        _WallBottomColor ("Wall Bottom Shade", Color) = (0.45, 0.48, 0.54, 1.0)
        _WallGrooveStep ("Wall Horizontal Reveal Step", Float) = 2.4
        _WallGrooveStrength ("Wall Reveal Strength", Range(0.0, 0.5)) = 0.16

        [Header(Archway Interior Depth Fade)]
        _EnableArchDepthFade ("Enable Archway Depth Fade (0 or 1)", Range(0.0, 1.0)) = 0.0
        _ArchFadeStart ("Archway Fade Start (UV.x)", Range(0.0, 0.5)) = 0.0
        _ArchFadeEnd ("Archway Fade End (UV.x)", Range(0.1, 1.0)) = 0.58
        _ArchDeepColor ("Archway Deep Black Shadow", Color) = (0.012, 0.012, 0.014, 1.0)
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

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadowTint;
            half _Smoothness;
            half _SpecStrength;
            half _EnvReflectionStrength;
            half _RimStrength;

            float _GrainScale;
            half _GrainStrength;
            half _GrainNormalStrength;
            half _FrostSparkleStrength;
            float _FrostSparkleDensity;

            float4 _RingCenter;
            float _InnerRadius;
            float _OuterRadius;

            half _EnableDial;
            half4 _GrooveColor;
            half _GrooveStrength;
            float _ConcentricR1;
            float _ConcentricR2;
            float _ConcentricWidth;
            float _TickInnerR;
            float _TickOuterR;
            float _MajorTickOuterR;
            float _TickCount;
            float _MajorTickStep;
            half _CardinalSpan;

            half4 _EdgeTrimColor;
            float _EdgeTrimWidth;
            half _EdgeTrimStrength;

            half _EnableCourtyardGrid;
            float _GridStartR;
            float _GridRingStep;
            float _GridRadialCount;
            float _GridLineWidth;
            half4 _GridLineColor;
            half _GridLineStrength;
            float _GridFadeEndR;

            float _ContactAOInnerR;
            float _ContactAOWidth;
            half _ContactAOStrength;
            float _WallTopY;
            float _WallFadeHeight;
            half4 _WallBottomColor;
            float _WallGrooveStep;
            half _WallGrooveStrength;

            half _EnableArchDepthFade;
            float _ArchFadeStart;
            float _ArchFadeEnd;
            half4 _ArchDeepColor;
        CBUFFER_END

        // Global meadow-to-wall contact AO driven live by BoardCenterMeadow (0 when meadow is inactive)
        float _MeadowContactEnabled;
        float4 _MeadowContactParams;   // x = baseY, y = moundAmp, z = rimLift, w = innerRingRadius
        float4 _MeadowContactCenterXZ; // xy = ringCenterXZ, z = aoStrength, w = aoHeight
        ENDHLSL

        Pass
        {
            Name "GalleryStageForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"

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
                float4 shadowCoord : TEXCOORD2;
                float2 uv : TEXCOORD3;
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

            float AntiAliasedLine(float dist, float halfWidth)
            {
                float aa = max(fwidth(dist), 0.0005);
                return 1.0 - smoothstep(halfWidth - aa, halfWidth + aa, abs(dist));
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
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                half3 geomN = normalize(input.normalWS);
                half isTopFace = smoothstep(0.65h, 0.92h, geomN.y);
                half isBevelFace = smoothstep(0.20h, 0.55h, geomN.y) * (1.0h - isTopFace);
                half isWallFace = 1.0h - smoothstep(0.25h, 0.65h, abs(geomN.y));

                // Dual-frequency subtle architectural stone/plaster grain
                float2 grainUV = posWS.xz * _GrainScale;
                float n1 = ValueNoise(grainUV);
                float n2 = ValueNoise(grainUV * 3.7 + float2(19.3, 7.1));
                float nFine = ValueNoise(grainUV * 11.5 + float2(3.1, 41.7));
                float stoneNoise = (n1 * 0.55 + n2 * 0.30 + nFine * 0.15) - 0.5;

                // Subtle high-frequency micro-normal perturbation on horizontal surfaces (stone micro-tooth)
                float2 fineUV = grainUV * 3.7 + float2(19.3, 7.1);
                float nDx = (ValueNoise(fineUV + float2(0.14, 0.0)) - n2) * 0.72 + (ValueNoise(grainUV + float2(0.08, 0.0)) - n1) * 0.28;
                float nDz = (ValueNoise(fineUV + float2(0.0, 0.14)) - n2) * 0.72 + (ValueNoise(grainUV + float2(0.0, 0.08)) - n1) * 0.28;
                half3 N = normalize(geomN + half3(nDx, 0.0, nDz) * (_GrainNormalStrength * isTopFace));

                // Polar coordinates around board center
                float2 rel = posWS.xz - _RingCenter.xy;
                float r = length(rel);
                float angle = atan2(rel.y, rel.x); // -PI..PI

                half3 albedo = _BaseColor.rgb * (1.0h + (half)(stoneNoise * 2.0) * _GrainStrength);
                half smoothness = saturate(_Smoothness + (half)(stoneNoise * 0.20));

                // Subtle tonal variation across architectural slabs
                float slabTone = 0.0;

                // 1) Precision Dial Engraving (typically on BoardCenterRing top surface)
                if (_EnableDial > 0.5h && isTopFace > 0.05h)
                {
                    float c1 = AntiAliasedLine(r - _ConcentricR1, _ConcentricWidth * 0.5);
                    float c2 = AntiAliasedLine(r - _ConcentricR2, _ConcentricWidth * 0.5);
                    float cMid = AntiAliasedLine(r - (_ConcentricR1 + _ConcentricR2) * 0.5, _ConcentricWidth * 0.32) * 0.32;

                    // Radial tick marks with arc-length-consistent width
                    float tickPhase = (angle / (2.0 * PI) + 0.5) * _TickCount;
                    float nearestTick = round(tickPhase);
                    float arcDist = abs(tickPhase - nearestTick) * (2.0 * PI * max(r, 1.0) / max(_TickCount, 1.0));
                    float tickLine = AntiAliasedLine(arcDist, _ConcentricWidth * 0.42);

                    float isMajor = step(abs(frac(nearestTick / max(_MajorTickStep, 1.0) + 0.5) - 0.5), 0.02);
                    float tickOuter = lerp(_TickOuterR, _MajorTickOuterR, isMajor);
                    float inTickBand = smoothstep(_TickInnerR - 0.04, _TickInnerR + 0.04, r) *
                                       (1.0 - smoothstep(tickOuter - 0.04, tickOuter + 0.04, r));
                    float ticks = tickLine * inTickBand * lerp(0.55, 0.95, isMajor);

                    // 4 Cardinal precision axes (0, 90, 180, 270 deg)
                    float cardinal = 0.0;
                    if (_CardinalSpan > 0.5h)
                    {
                        float axisDist = min(abs(rel.x), abs(rel.y));
                        float inRingSpan = smoothstep(_InnerRadius + 0.25, _InnerRadius + 0.45, r) *
                                           (1.0 - smoothstep(_OuterRadius - 0.45, _OuterRadius - 0.25, r));
                        cardinal = AntiAliasedLine(axisDist, _ConcentricWidth * 0.72) * inRingSpan * 0.95;
                    }

                    // Subtle metallic trim bands at inner and outer edges
                    float innerEdgeDist = abs(r - (_InnerRadius + _EdgeTrimWidth * 0.5));
                    float outerEdgeDist = abs(r - (_OuterRadius - _EdgeTrimWidth * 0.5));
                    float trimMask = max(
                        AntiAliasedLine(innerEdgeDist, _EdgeTrimWidth * 0.5),
                        AntiAliasedLine(outerEdgeDist, _EdgeTrimWidth * 0.5)
                    ) * _EdgeTrimStrength;

                    float grooveMask = saturate(max(max(c1, c2), max(cMid, max(ticks, cardinal)))) * _GrooveStrength * isTopFace;
                    albedo = lerp(albedo, _EdgeTrimColor.rgb, (half)(trimMask * isTopFace));
                    albedo = lerp(albedo, _GrooveColor.rgb, (half)grooveMask);
                    smoothness = lerp(smoothness, smoothness * 0.35h, (half)grooveMask);
                }

                // 2) Courtyard Architectural Floor Slab Grid (typically on sunken outer deck `plant`)
                if (_EnableCourtyardGrid > 0.5h && isTopFace > 0.05h)
                {
                    float rFromStart = max(0.0, r - _GridStartR);
                    float ringIdx = floor(rFromStart / max(_GridRingStep, 0.5));
                    float ringLocal = frac(rFromStart / max(_GridRingStep, 0.5));
                    float distToRing = min(ringLocal, 1.0 - ringLocal) * _GridRingStep;
                    float ringJoint = AntiAliasedLine(distToRing, _GridLineWidth * 0.5);

                    // Radial joints (stagger slightly every second ring? Keep clean aligned gallery axes!)
                    float radialPhase = (angle / (2.0 * PI) + 0.5) * _GridRadialCount;
                    float radialIdx = floor(radialPhase);
                    float nearestRadial = round(radialPhase);
                    float radialArcDist = abs(radialPhase - nearestRadial) * (2.0 * PI * max(r, 1.0) / max(_GridRadialCount, 1.0));
                    float radialJoint = AntiAliasedLine(radialArcDist, _GridLineWidth * 0.52);

                    // Secondary finer concentric sub-line halfway between major rings near inner deck
                    float subRingDist = abs(ringLocal - 0.5) * _GridRingStep;
                    float subRingJoint = AntiAliasedLine(subRingDist, _GridLineWidth * 0.32) * 0.28 *
                                         (1.0 - smoothstep(_GridStartR + 18.0, _GridStartR + 42.0, r));

                    float inGrid = smoothstep(_GridStartR - 0.2, _GridStartR + 0.4, r) *
                                   (1.0 - smoothstep(_GridFadeEndR - 14.0, _GridFadeEndR, r));

                    // Very subtle per-slab limestone tonal variation (makes each slab feel crafted!)
                    slabTone = (Hash21(float2(ringIdx + 3.0, radialIdx + 11.0)) - 0.5) * 0.052 * inGrid * isTopFace;
                    albedo *= (1.0h + (half)slabTone);

                    float jointMask = saturate(max(max(ringJoint, radialJoint), subRingJoint)) * _GridLineStrength * inGrid * isTopFace;
                    albedo = lerp(albedo, _GridLineColor.rgb, (half)jointMask);
                    smoothness = lerp(smoothness, smoothness * 0.3h, (half)jointMask);
                }

                // 3) Radial Contact AO around raised plinth base
                if (_ContactAOStrength > 0.001h && isTopFace > 0.05h)
                {
                    float aoT = saturate((r - _ContactAOInnerR) / max(_ContactAOWidth, 0.1));
                    float contactAO = lerp(1.0 - _ContactAOStrength, 1.0, smoothstep(0.0, 1.0, aoT));
                    albedo *= (half)contactAO;
                }

                // 4) Vertical wall architectural depth gradient + subtle horizontal reveal lines
                half meadowWallAO = 1.0h;
                if (isWallFace > 0.05h)
                {
                    float depthDown = saturate((_WallTopY - posWS.y) / max(_WallFadeHeight, 0.5));
                    half3 wallCol = lerp(albedo, albedo * _WallBottomColor.rgb, (half)(depthDown * isWallFace));
                    if (_WallGrooveStrength > 0.001h && _WallGrooveStep > 0.1)
                    {
                        float hLocal = frac(max(0.0, _WallTopY - posWS.y) / _WallGrooveStep);
                        float hDist = min(hLocal, 1.0 - hLocal) * _WallGrooveStep;
                        float hGroove = AntiAliasedLine(hDist, 0.045) * _WallGrooveStrength * isWallFace;
                        wallCol = lerp(wallCol, wallCol * 0.72h, (half)hGroove);
                    }

                    // Soft architectural corner AO where vertical walls meet the meadow / stone apron
                    if (_MeadowContactEnabled > 0.5)
                    {
                        float2 mRel = posWS.xz - _MeadowContactCenterXZ.xy;
                        float mR = length(mRel);
                        float innerWallR = max(_MeadowContactParams.w, 1.0);
                        float inPitMask = 1.0 - smoothstep(innerWallR + 0.15, innerWallR + 0.48, mR);
                        if (inPitMask > 0.001)
                        {
                            float mn1 = sin(posWS.x * 0.21 + 0.6) * cos(posWS.z * 0.19 - 0.4);
                            float mn2 = sin((posWS.x + posWS.z) * 0.34 + 1.3) * 0.45;
                            float mn3 = cos((posWS.x - posWS.z) * 0.48 - 0.9) * 0.22;
                            float rNorm = saturate(mR / innerWallR);
                            float rimFlatMask = 1.0 - smoothstep(0.72, 0.96, rNorm) * 0.96;
                            float mound = (mn1 * 0.58 + mn2 * 0.28 + mn3 * 0.14) * _MeadowContactParams.y * rimFlatMask;
                            float bank = smoothstep(0.68, 1.0, rNorm) * _MeadowContactParams.z;
                            float meadowY = _MeadowContactParams.x + mound + bank;

                            float hAboveMeadow = max(0.0, posWS.y - meadowY);
                            float aoHeight = max(_MeadowContactCenterXZ.w, 0.35);
                            float aoStrength = saturate(_MeadowContactCenterXZ.z);

                            // Smooth, gentle single-band architectural corner shade (no harsh dark seam or muddy moss stripe)
                            float softMask = (1.0 - smoothstep(0.0, aoHeight, hAboveMeadow)) * inPitMask * isWallFace;
                            meadowWallAO = (half)lerp(1.0, 1.0 - aoStrength * 0.34, softMask);
                            wallCol *= meadowWallAO;
                            smoothness = lerp(smoothness, smoothness * 0.65h, (half)(softMask * aoStrength));
                        }
                    }

                    albedo = wallCol;
                }

                // Crisp machined chamfer edge catch on 45-degree bevel edges (dry, non-waxy)
                albedo = lerp(albedo, min(albedo * 1.04h + half3(0.012h, 0.016h, 0.022h), 1.0h), isBevelFace * 0.55h);
                smoothness = lerp(smoothness, saturate(smoothness + 0.06h), isBevelFace);

                // Lighting (URP Main Light + Shadows + SSAO + Dielectric GGX Specular + Environment Reflection + Additional Lights)
                half3 V = GetWorldSpaceNormalizeViewDir(posWS);
                Light mainLight = GetMainLight(input.shadowCoord);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);

                half ndotl = saturate(dot(N, mainLight.direction));
                half directMask = ndotl * mainLight.shadowAttenuation;

                // Diffuse with airy cool-neutral shadow depth (bright gallery feel, cleaner than original)
                half3 litDiffuse = albedo * mainLight.color * aoFactor.directAmbientOcclusion;
                half3 shAmbient = SampleSH(N);
                half3 shadedDiffuse = albedo * (_ShadowTint.rgb * 0.34h + shAmbient * 0.44h) * aoFactor.indirectAmbientOcclusion;
                half3 diffuse = lerp(shadedDiffuse, litDiffuse, directMask);
                diffuse += albedo * shAmbient * 0.14h * aoFactor.indirectAmbientOcclusion * directMask;

                // Energy-conserving dielectric GGX specular (dry mineral sheen, zero plastic HDR blow-out)
                half3 H = normalize(mainLight.direction + V);
                half ndoth = saturate(dot(N, H));
                half vdoth = saturate(dot(V, H));
                half perceptualRoughness = 1.0h - smoothness;
                half roughness = max(perceptualRoughness * perceptualRoughness, 0.045h);
                half r2 = roughness * roughness;
                half denom = ndoth * ndoth * (r2 - 1.0h) + 1.0h;
                half ggxD = r2 / max(PI * denom * denom, 0.0005h);
                half fresnelH = 0.04h + 0.96h * pow(1.0h - vdoth, 5.0h);
                half specTerm = min(ggxD * fresnelH, 2.0h);
                half3 specular = mainLight.color * (specTerm * _SpecStrength * ndotl * mainLight.shadowAttenuation * aoFactor.directAmbientOcclusion);

                // Additional lights (for turn spotlight / accent point lights)
                #ifdef _ADDITIONAL_LIGHTS
                uint addCount = GetAdditionalLightsCount();
                half addSpecPower = lerp(24.0h, 160.0h, smoothness);
                for (uint i = 0u; i < addCount; ++i)
                {
                    Light addLight = GetAdditionalLight(i, posWS);
                    half addNdotL = saturate(dot(N, addLight.direction));
                    half atten = addLight.distanceAttenuation * addLight.shadowAttenuation;
                    diffuse += albedo * addLight.color * (addNdotL * atten);
                    half3 addH = normalize(addLight.direction + V);
                    half addSpec = pow(saturate(dot(N, addH)), addSpecPower) * _SpecStrength * 0.12h * addNdotL;
                    specular += addLight.color * (addSpec * atten * smoothness);
                }
                #endif

                // Restrained dielectric environment reflection (samples Skybox / ReflectionProbe)
                half3 R = reflect(-V, N);
                half3 envReflect = GlossyEnvironmentReflection(R, posWS, perceptualRoughness, aoFactor.indirectAmbientOcclusion);
                half fresnel = pow(1.0h - saturate(dot(N, V)), 5.0h);
                half reflFactor = lerp(0.02h, 0.18h, fresnel) * smoothness * _EnvReflectionStrength;
                half3 reflection = envReflect * reflFactor;

                // Crisp minimal grazing rim
                half3 rim = shAmbient * (fresnel * _RimStrength * aoFactor.indirectAmbientOcclusion);

                // Suppress specular, glossy reflection, and rim light inside the meadow-to-wall contact crevice
                half wallSpecAO = meadowWallAO * meadowWallAO;
                specular *= wallSpecAO;
                reflection *= meadowWallAO;
                rim *= meadowWallAO;

                // Optional crisp alpine frost/mineral micro-sparkle on sunlit horizontal stone
                half3 frostGlint = 0.0h;
                if (_FrostSparkleStrength > 0.001h && isTopFace > 0.25h)
                {
                    float2 sparkleCell = floor(posWS.xz * _FrostSparkleDensity);
                    float rnd = Hash21(sparkleCell);
                    half sparkleMask = step(0.986, rnd) * directMask * isTopFace;
                    frostGlint = mainLight.color * (pow(ndoth, 10.0h) * sparkleMask * _FrostSparkleStrength);
                }

                half3 finalColor = diffuse + specular + reflection + rim + frostGlint;

                // Unified archway interior depth fade: exact pixel match at entrance (uv.x = 0),
                // smoothly plunging walls, ceiling, and floor together into neutral deep black shadow
                if (_EnableArchDepthFade > 0.5h)
                {
                    float depthT = saturate((input.uv.x - _ArchFadeStart) / max(_ArchFadeEnd - _ArchFadeStart, 0.05));
                    half fade = (half)(depthT * depthT * (3.0 - 2.0 * depthT));
                    finalColor = lerp(finalColor, _ArchDeepColor.rgb, fade);
                }

                return half4(finalColor, 1.0h);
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
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings vertShadow(ShadowAttributes input)
            {
                ShadowVaryings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                #if UNITY_REVERSED_Z
                output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 fragShadow(ShadowVaryings input) : SV_Target
            {
                return 0;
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

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            DepthVaryings vertDepth(DepthAttributes input)
            {
                DepthVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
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

            struct DNAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct DNVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            DNVaryings vertDN(DNAttributes input)
            {
                DNVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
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
