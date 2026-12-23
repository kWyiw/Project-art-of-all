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

        float4 _EndfieldContactParams;     // x: intensity, y: rayLength, z: thickness, w: bias
        half4 _EndfieldContactTint;

        float4 _EndfieldPitMistParams;     // x: intensity, y: topY, z: bottomY
        half4 _EndfieldPitMistUpperColor;
        half4 _EndfieldPitMistDeepColor;

        float4 _EndfieldRadialHazeParams;  // x: intensity, y: startR, z: endR
        float4 _EndfieldStageCenterXZ;     // xy: center XZ
        half4 _EndfieldRadialHazeColor;

        half4 _EndfieldSunScatterColor;
        float4 _EndfieldSunScatterParams;  // x: intensity, y: power
        float4 _EndfieldSunDirWS;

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

                // Offset ray origin slightly along surface normal so flat sunlit walls/floors never self-hit
                float3 rayOrigin = posWS + surfaceN * max(0.04, depthBias * 1.2);

                const int STEP_COUNT = 8;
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

        // Pass 1: Zero-copy premultiplied-alpha Talos-II Alpine Glacier Mist + Radial Haze + Sun Scatter
        Pass
        {
            Name "EndfieldAlpineAtmosphere"
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragAlpineAtmosphere

            half4 FragAlpineAtmosphere(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float rawDepth = SampleSceneDepth(uv);
                bool isSky = IsSkyPixel(rawDepth);

                float3 posWS = ComputeWorldSpacePosition(uv, SampleDeviceDepth(uv), UNITY_MATRIX_I_VP);
                if (isSky)
                {
                    // Intersect camera ray with virtual pit floor so empty pit chasm receives glacier abyss mist
                    float3 pNear = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                    float3 pFar = ComputeWorldSpacePosition(uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                    float3 rayDir = normalize(pFar - pNear);
                    if (rayDir.y < -0.01)
                    {
                        float tPlane = (_EndfieldPitMistParams.z - pNear.y) / rayDir.y;
                        posWS = pNear + rayDir * max(tPlane, 0.0);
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

                // 3) Subtle diagonal alpine sunlight aerial scatter (Endfield crisp sunlit air wash)
                float scatterIntensity = _EndfieldSunScatterParams.x;
                float scatterPower = _EndfieldSunScatterParams.y;
                half3 sunScatter = 0.0h;

                if (scatterIntensity > 0.001)
                {
                    // Project sun direction onto screen space to create an upper-left crisp sunlit atmospheric sheen
                    float3 sunOffsetWS = float3(_EndfieldStageCenterXZ.x, 2.0, _EndfieldStageCenterXZ.y) + normalize(_EndfieldSunDirWS.xyz) * 30.0;
                    float2 sunCenterNDC = ComputeNormalizedDeviceCoordinatesWithZ(float3(_EndfieldStageCenterXZ.x, 2.0, _EndfieldStageCenterXZ.y), UNITY_MATRIX_VP).xy;
                    float2 sunTowardNDC = ComputeNormalizedDeviceCoordinatesWithZ(sunOffsetWS, UNITY_MATRIX_VP).xy;
                    float2 sunDir2D = normalize(sunTowardNDC - sunCenterNDC + float2(0.0001, 0.0001));

                    float directionalGrad = saturate(dot(uv - float2(0.5, 0.5), sunDir2D) + 0.55);
                    float shaftBand = pow(directionalGrad, scatterPower);

                    // Slightly stronger on raised sunlit air & pit mist, restrained over center tiles so icons stay ultra-readable
                    float boardKeepClear = smoothstep(6.0, 26.0, radius);
                    float mistLift = saturate(pitAlpha * 0.85 + boardKeepClear * 0.65 + 0.25);
                    sunScatter = _EndfieldSunScatterColor.rgb * (half)(shaftBand * mistLift * scatterIntensity * 0.35);
                }

                // Premultiplied alpha output: dst = (totalFogColor * totalFogAlpha + sunScatter) + dst * (1 - totalFogAlpha)
                half3 outRgb = totalFogColor * (half)totalFogAlpha + sunScatter;
                return half4(outRgb, (half)totalFogAlpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
