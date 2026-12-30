Shader "Hidden/ProjectArtOfAll/EndfieldAtmospherePass"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
        }

        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "EndfieldAtmosphereCommon.hlsl"

        float4 _EndfieldContactParams;     // x: intensity, y: rayLength, z: thickness, w: bias
        half4 _EndfieldContactTint;

        float4 _EndfieldPitMistParams;     // x: intensity, y: topY, z: bottomY
        half4 _EndfieldPitMistUpperColor;
        half4 _EndfieldPitMistDeepColor;

        float4 _EndfieldRadialHazeParams;  // x: intensity, y: startR, z: endR
        half4 _EndfieldRadialHazeColor;

        half4 _EndfieldSunScatterColor;
        float4 _EndfieldSunScatterParams;  // x: intensity, y: power

        float4 _EndfieldVolPointParams;    // x: pointScatterScale, y: unused, z: outerRadiusLimit, w: unused
        float _EndfieldPointLightCount;
        float4 _EndfieldPointLightPosRange[4];
        float4 _EndfieldPointLightColor[4];

        float SampleDeviceDepth(float2 uv)
        {
            float raw = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                return raw;
            #else
                return lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
            #endif
        }

        bool IsSkyPixel(float rawDepth)
        {
            #if UNITY_REVERSED_Z
                return rawDepth <= 0.0001;
            #else
                return rawDepth >= 0.9999;
            #endif
        }

        float GetEyeDepthFromDevice(float deviceDepth)
        {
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

        float InterleavedGradientNoiseLocal(float2 screenPos)
        {
            float3 magic = float3(0.06711056, 0.00583715, 52.9829189);
            return frac(magic.z * frac(dot(screenPos, magic.xy)));
        }

        float3 ReconstructWorldPosFromDepth(float2 uv, out float rawDepth)
        {
            rawDepth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                float deviceDepth = rawDepth;
            #else
                float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
            #endif
            return ComputeWorldSpacePosition(uv, deviceDepth, UNITY_MATRIX_I_VP);
        }

        // Reconstruct clean per-pixel surface normal from depth using smallest-delta neighbor taps
        // to avoid silhouette seam artifacts and prevent grazing/back-lit walls from self-shadowing.
        float3 ReconstructDepthNormalWS(float2 uv, float3 centerWS)
        {
            float2 texel = _ScreenSize.zw;
            float dTmp;
            float3 pR = ReconstructWorldPosFromDepth(saturate(uv + float2(texel.x, 0.0)), dTmp);
            float3 pL = ReconstructWorldPosFromDepth(saturate(uv - float2(texel.x, 0.0)), dTmp);
            float3 pU = ReconstructWorldPosFromDepth(saturate(uv + float2(0.0, texel.y)), dTmp);
            float3 pD = ReconstructWorldPosFromDepth(saturate(uv - float2(0.0, texel.y)), dTmp);

            float3 dX = (dot(pR - centerWS, pR - centerWS) < dot(centerWS - pL, centerWS - pL))
                ? (pR - centerWS)
                : (centerWS - pL);
            float3 dY = (dot(pU - centerWS, pU - centerWS) < dot(centerWS - pD, centerWS - pD))
                ? (pU - centerWS)
                : (centerWS - pD);

            float3 n = cross(dX, dY);
            float lenSq = dot(n, n);
            if (lenSq < 1e-10)
            {
                return float3(0.0, 1.0, 0.0);
            }
            n *= rsqrt(lenSq);

            // Ensure normal faces toward the camera
            float3 viewDir = (unity_OrthoParams.w > 0.5)
                ? -UNITY_MATRIX_V[2].xyz
                : normalize(_WorldSpaceCameraPos - centerWS);
            if (dot(n, viewDir) < 0.0)
            {
                n = -n;
            }
            return n;
        }
        ENDHLSL

        // Pass 0: Zero-copy multiplicative Screen-Space Contact Shadows (works on Ortho & Perspective + MSAA)
        Pass
        {
            Name "EndfieldContactShadows"
            Blend DstColor Zero

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragContactShadows

            half4 FragContactShadows(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float rawDepth;
                float3 posWS = ReconstructWorldPosFromDepth(uv, rawDepth);
                if (IsSkyPixel(rawDepth))
                {
                    return half4(1.0h, 1.0h, 1.0h, 1.0h);
                }

                float intensity = _EndfieldContactParams.x;
                float rayLength = _EndfieldContactParams.y;
                float thickness = _EndfieldContactParams.z;
                float depthBias = _EndfieldContactParams.w;

                float3 sunDir = normalize(_EndfieldSunDirWS.xyz);
                float3 surfaceN = ReconstructDepthNormalWS(uv, posWS);

                // Back-facing or grazing surfaces are already in directional shadow; skip to prevent self-shadowing
                // and eliminate the bright dithered strip when rays exit the left viewport border.
                float ndotl = dot(surfaceN, sunDir);
                float litMask = smoothstep(0.08, 0.28, ndotl);
                if (litMask <= 0.001)
                {
                    return half4(1.0h, 1.0h, 1.0h, 1.0h);
                }

                // Offset ray origin tightly along surface normal for crisp crevice grounding without self-hits
                float3 rayOrigin = posWS + surfaceN * max(0.018, depthBias);

                const int STEP_COUNT = 12;
                float stepLen = rayLength / (float)STEP_COUNT;
                float jitter = InterleavedGradientNoiseLocal(input.positionCS.xy);

                float occlusion = 0.0;
                [unroll]
                for (int i = 0; i < STEP_COUNT; i++)
                {
                    float t = ((float)i + 0.40 + jitter * 0.60) * stepLen;
                    float3 sampleWS = rayOrigin + sunDir * t;
                    float3 sampleNDC = ComputeNormalizedDeviceCoordinatesWithZ(sampleWS, UNITY_MATRIX_VP);

                    float sampleEdgeDist = min(min(sampleNDC.x, 1.0 - sampleNDC.x), min(sampleNDC.y, 1.0 - sampleNDC.y));
                    if (sampleEdgeDist <= 0.001)
                    {
                        break;
                    }

                    float sceneRaw = SampleSceneDepth(sampleNDC.xy);
                    if (IsSkyPixel(sceneRaw))
                    {
                        continue;
                    }

                    float sampleEye = GetEyeDepthFromDevice(sampleNDC.z);
                    float sceneEye = GetEyeDepthFromDevice(sceneRaw);
                    float depthDiff = sampleEye - sceneEye;
                    float adaptiveBias = depthBias + t * 0.085;

                    // Positive depthDiff means scene geometry is closer to camera than the ray sample -> occluding sun
                    if (depthDiff > adaptiveBias && depthDiff < thickness)
                    {
                        float distFade = 1.0 - saturate(t / max(rayLength, 0.001));
                        float thickFade = 1.0 - smoothstep(thickness * 0.62, thickness, depthDiff);
                        float edgeSoft = smoothstep(0.001, 0.028, sampleEdgeDist);
                        float stepWeight = distFade * thickFade * edgeSoft;
                        occlusion = max(occlusion, stepWeight);
                    }
                }

                // Smoothly fade near screen border and inside very deep pit walls
                float screenEdge = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
                float screenBorderFade = smoothstep(0.0, 0.025, screenEdge);
                float heightMask = smoothstep(-7.5, -2.5, posWS.y);
                float finalOcc = saturate(occlusion * intensity * litMask * screenBorderFade * lerp(0.55, 1.0, heightMask));
                half3 mulColor = lerp(half3(1.0h, 1.0h, 1.0h), _EndfieldContactTint.rgb, (half)finalOcc);
                return half4(mulColor, 1.0h);
            }
            ENDHLSL
        }

        // Pass 1: Zero-copy premultiplied-alpha Talos-II Alpine Glacier Mist + Radial Haze
        // + World-Space Shadow-Clipped Volumetric Sun Shafts (inspired by Fallen-Utopia LightInAir)
        Pass
        {
            Name "EndfieldAlpineAtmosphere"
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment FragAlpineAtmosphere
            // Deliberately omit _MAIN_LIGHT_SHADOWS_SCREEN so MainLightRealtimeShadow always samples
            // the 3D shadow map at mid-air raymarch points (matching Fallen-Utopia's LightInAir).
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float SampleAirMistMod(float3 p, float driftSpeed)
            {
                float t = _Time.y * max(driftSpeed, 0.05);
                return 0.84
                    + 0.09 * sin(dot(p, float3(0.24, 0.38, 0.16)) + t * 0.85)
                    + 0.07 * sin(0.32 * p.z - 0.19 * p.x + 0.25 * p.y - t * 0.62);
            }

            half4 FragAlpineAtmosphere(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float rawDepth = SampleSceneDepth(uv);
                bool isSky = IsSkyPixel(rawDepth);

                float3 pNear = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 posWS = ComputeWorldSpacePosition(uv, SampleDeviceDepth(uv), UNITY_MATRIX_I_VP);
                if (isSky)
                {
                    // Intersect camera ray with virtual pit floor so empty pit chasm receives glacier abyss mist
                    float3 pFar = ComputeWorldSpacePosition(uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                    float3 skyRayDir = normalize(pFar - pNear);
                    if (skyRayDir.y < -0.01)
                    {
                        float tPlane = (_EndfieldPitMistParams.z - pNear.y) / skyRayDir.y;
                        posWS = pNear + skyRayDir * max(tPlane, 0.0);
                    }
                }
                float2 relXZ = posWS.xz - _EndfieldStageCenterXZ.xy;
                float radius = length(relXZ);

                // 1) Pit & low-elevation glacier mist (strictly below playable board top Y)
                float pitIntensity = _EndfieldPitMistParams.x;
                float pitTopY = _EndfieldPitMistParams.y;
                float pitBottomY = _EndfieldPitMistParams.z;
                float pitAlpha = 0.0;
                half3 pitColor = _EndfieldPitMistUpperColor.rgb;

                if (pitIntensity > 0.001)
                {
                    float hT = saturate((pitTopY - posWS.y) / max(pitTopY - pitBottomY, 0.25));
                    // Stronger inside the central chasm (r < 26) than on the outer courtyard deck
                    float insidePitMask = 1.0 - smoothstep(23.5, 29.0, radius);
                    float outerDropMask = isSky ? 0.0 : (1.0 - insidePitMask) * 0.32;
                    float regionWeight = max(insidePitMask, outerDropMask);

                    // Soft exponential build-up with subtle sunlit gradient across pit width
                    float mistCurve = 1.0 - exp(-hT * 2.15);
                    pitAlpha = saturate(mistCurve * regionWeight * pitIntensity);

                    // Upper mist catches cold sunlit alpine air; deeper chasm holds rich glacier slate-blue
                    float sunSide = saturate(dot(normalize(relXZ + float2(0.001, 0.001)), normalize(_EndfieldSunDirWS.xz + float2(0.001, 0.001))) * 0.5 + 0.5);
                    half3 upperLit = lerp(_EndfieldPitMistUpperColor.rgb * 0.88h, _EndfieldPitMistUpperColor.rgb * 1.12h, (half)sunSide);
                    pitColor = lerp(upperLit, _EndfieldPitMistDeepColor.rgb, (half)pow(hT, 0.85));
                }

                // 2) Outer alpine aerial perspective (pushes distant courtyard/monoliths cleanly back)
                float radialIntensity = _EndfieldRadialHazeParams.x;
                float startR = _EndfieldRadialHazeParams.y;
                float endR = _EndfieldRadialHazeParams.z;
                float radialAlpha = 0.0;
                if (!isSky && radialIntensity > 0.001)
                {
                    float rT = smoothstep(startR, endR, radius);
                    radialAlpha = rT * rT * radialIntensity;
                }

                // Combine pit mist and outer aerial haze cleanly
                float totalFogAlpha = saturate(pitAlpha + radialAlpha * (1.0 - pitAlpha));
                half3 totalFogColor = (pitColor * (half)pitAlpha + _EndfieldRadialHazeColor.rgb * (half)(radialAlpha * (1.0 - pitAlpha))) / max((half)totalFogAlpha, 0.0001h);

                // 3) World-Space Shadow-Clipped Volumetric Sun Shafts + Local Point Light Air Scatter
                float shaftIntensity = _EndfieldVolShaftParams.x;
                half3 volScatter = 0.0h;

                if (shaftIntensity > 0.001 && !isSky)
                {
                    float3 rayVec = posWS - pNear;
                    float rayDist = length(rayVec);
                    float3 rayDir = rayVec / max(rayDist, 0.0001);

                    float minY = _EndfieldVolShaftParams.y;
                    float maxY = max(_EndfieldVolShaftParams.z, minY + 1.0);

                    float tEnter = 0.0;
                    float tExit = rayDist;
                    if (abs(rayDir.y) > 0.0001)
                    {
                        float tA = (minY - pNear.y) / rayDir.y;
                        float tB = (maxY - pNear.y) / rayDir.y;
                        tEnter = max(tEnter, min(tA, tB));
                        tExit = min(tExit, max(tA, tB));
                    }
                    else if (pNear.y < minY || pNear.y > maxY)
                    {
                        tExit = tEnter;
                    }

                    // Keep march steps densely concentrated in the active shadow-casting volume
                    tEnter = max(tEnter, tExit - 26.0);
                    float marchLen = tExit - tEnter;

                    if (marchLen > 0.05)
                    {
                        const int STEP_COUNT = 28;
                        float stepLen = marchLen / (float)STEP_COUNT;
                        float jitter = InterleavedGradientNoiseLocal(input.positionCS.xy);
                        float3 sunDir = normalize(_EndfieldSunDirWS.xyz);
                        float2 stageCenter = _EndfieldStageCenterXZ.xy;
                        float bandScale = _EndfieldVolShaftShape.x;
                        float boardProtect = _EndfieldVolShaftShape.y;
                        float pitBoost = _EndfieldVolShaftShape.z;
                        float driftSpeed = _EndfieldVolShaftShape.w;
                        float breakStrength = _EndfieldVolShaftParams.w;
                        float pointScatterScale = _EndfieldVolPointParams.x;
                        float outerRadiusLimit = max(_EndfieldVolPointParams.z, 30.0);
                        int ptCount = (int)(_EndfieldPointLightCount + 0.5);

                        float sunAccum = 0.0;
                        float3 ptAccum = 0.0;
                        float trans = 1.0;

                        [loop]
                        for (int s = 0; s < STEP_COUNT; s++)
                        {
                            float t = tEnter + ((float)s + jitter) * stepLen;
                            float3 p = pNear + rayDir * t;

                            float2 pRel = p.xz - stageCenter;
                            float pR = length(pRel);
                            float radialEnv = 1.0 - smoothstep(outerRadiusLimit * 0.68, outerRadiusLimit, pR);
                            if (radialEnv <= 0.002)
                            {
                                continue;
                            }

                            // Height shaping: fade smoothly before slab ceiling so shadows never get veiled by high empty air,
                            // and enrich shafts inside the sunken meadow pit & stepped plinth shadows.
                            float topFade = smoothstep(maxY, maxY - 2.8, p.y);
                            float bottomFade = smoothstep(minY - 0.4, minY + 0.8, p.y);
                            float inPit = 1.0 - smoothstep(23.5, 32.0, pR);
                            float basinWeight = lerp(0.82, pitBoost, smoothstep(2.4, -4.5, p.y) * inPit);

                            // Keep central playable board tile tops crisp and saturated; let beams shine in the
                            // sunken pit, along the inner rim overhang, around standees, and across outer plinths/pavilions
                            float overBoardTiles = (1.0 - smoothstep(15.0, 22.0, pR))
                                * smoothstep(0.35, 1.05, p.y)
                                * (1.0 - smoothstep(2.5, 4.2, p.y));
                            float readabilityGuard = 1.0 - overBoardTiles * boardProtect;

                            // Soft depth contact fade near opaque geometry
                            float surfaceSoft = 0.45 + 0.55 * smoothstep(0.0, 1.0, rayDist - t);

                            float airDensity = topFade * bottomFade * radialEnv * basinWeight * readabilityGuard
                                * SampleAirMistMod(p, driftSpeed) * surfaceSoft;

                            // Real-time 3D URP ShadowMap clipping + projected alpine sun-plane light breaks
                            float vis = MainLightRealtimeShadow(TransformWorldToShadowCoord(p));
                            float breaks = EndfieldSunBreaks(p, sunDir, stageCenter, bandScale, breakStrength, driftSpeed);

                            float w = airDensity * stepLen;
                            sunAccum += trans * w * vis * breaks;

                            // Additional point/spot lights (e.g. BoardTurnHighlightRig standee accent light)
                            if (ptCount > 0 && pointScatterScale > 0.001)
                            {
                                [unroll]
                                for (int k = 0; k < 4; k++)
                                {
                                    if (k >= ptCount) break;
                                    float4 pr = _EndfieldPointLightPosRange[k];
                                    float3 toLight = pr.xyz - p;
                                    float distSq = dot(toLight, toLight);
                                    float rangeSq = max(pr.w * pr.w, 0.01);
                                    if (distSq < rangeSq)
                                    {
                                        float norm = saturate(1.0 - distSq / rangeSq);
                                        float atten = (norm * norm) / (1.0 + 0.22 * distSq);
                                        ptAccum += trans * w * _EndfieldPointLightColor[k].rgb * atten;
                                    }
                                }
                            }

                            trans *= exp(-w * 0.004);
                        }

                        // Calibrated shouldered optical response: restrained cool shafts without washing out contrast
                        float shaftOptical = 1.0 - exp(-sunAccum * shaftIntensity * 0.064);
                        half3 sunLightCol = max(_MainLightColor.rgb, half3(0.25h, 0.25h, 0.25h));
                        half3 shaftCol = _EndfieldVolShaftColor.rgb * lerp(half3(1.0h, 1.0h, 1.0h), sunLightCol, 0.35h);
                        volScatter = shaftCol * (half)(shaftOptical * 0.30)
                                   + (half3)ptAccum * (half)(pointScatterScale * 0.010);
                    }
                }

                // 4) Subtle diagonal alpine sunlight aerial scatter (zero center-board veil)
                float scatterIntensity = _EndfieldSunScatterParams.x;
                float scatterPower = _EndfieldSunScatterParams.y;
                half3 sunScatter = 0.0h;

                if (scatterIntensity > 0.001)
                {
                    float fallbackScale = lerp(1.0, 0.35, saturate(shaftIntensity * 1.4));
                    // Project sun direction onto screen space to create an upper-left crisp sunlit atmospheric sheen
                    float3 sunOffsetWS = float3(_EndfieldStageCenterXZ.x, 2.0, _EndfieldStageCenterXZ.y) + normalize(_EndfieldSunDirWS.xyz) * 30.0;
                    float2 sunCenterNDC = ComputeNormalizedDeviceCoordinatesWithZ(float3(_EndfieldStageCenterXZ.x, 2.0, _EndfieldStageCenterXZ.y), UNITY_MATRIX_VP).xy;
                    float2 sunTowardNDC = ComputeNormalizedDeviceCoordinatesWithZ(sunOffsetWS, UNITY_MATRIX_VP).xy;
                    float2 sunDir2D = normalize(sunTowardNDC - sunCenterNDC + float2(0.0001, 0.0001));

                    float directionalGrad = saturate(dot(uv - float2(0.5, 0.5), sunDir2D) + 0.55);
                    float shaftBand = pow(directionalGrad, scatterPower);

                    // Keep center playable board completely clear; confine subtle cold air scatter to pit & outer deck
                    float boardKeepClear = smoothstep(14.0, 30.0, radius);
                    float mistLift = saturate(pitAlpha * 0.70 + boardKeepClear * 0.55);
                    sunScatter = _EndfieldSunScatterColor.rgb * (half)(shaftBand * mistLift * scatterIntensity * fallbackScale * 0.28);
                }

                // Premultiplied alpha output: dst = (totalFogColor * totalFogAlpha + sunScatter + volScatter) + dst * (1 - totalFogAlpha)
                half3 outRgb = totalFogColor * (half)totalFogAlpha + sunScatter + volScatter;
                return half4(outRgb, (half)totalFogAlpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
