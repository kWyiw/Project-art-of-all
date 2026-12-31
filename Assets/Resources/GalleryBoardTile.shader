Shader "ProjectArtOfAll/GalleryBoardTile"
{
    Properties
    {
        [Header(Base Stone Plate)]
        [MainColor] _BaseColor ("Stone Plate Albedo (Runtime Compatible)", Color) = (0.935, 0.940, 0.950, 1.0)
        _ShadowTint ("Cool Shadow Tint", Color) = (0.58, 0.63, 0.72, 1.0)
        _Smoothness ("Top Smoothness", Range(0.0, 1.0)) = 0.56
        _SpecStrength ("Specular Strength", Range(0.0, 2.0)) = 0.58
        _EnvReflectionStrength ("Env Reflection Strength", Range(0.0, 1.5)) = 0.42
        _RimStrength ("Edge Sheen Strength", Range(0.0, 0.6)) = 0.12
        _GrainScale ("Micro Stone Grain Scale", Float) = 2.4
        _GrainStrength ("Grain Color Strength", Range(0.0, 0.12)) = 0.022
        _GrainNormalStrength ("Grain Normal Strength", Range(0.0, 0.25)) = 0.045

        [Header(Tactical Frame and Corner Tab)]
        _AccentColor ("Tactical Accent Color", Color) = (0.95, 0.72, 0.16, 1.0)
        [HDR] _AccentGlow ("Accent Micro Emission", Color) = (0.0, 0.0, 0.0, 1.0)
        _FrameColor ("Hairline Frame Color", Color) = (0.16, 0.19, 0.24, 1.0)
        _FrameOpacity ("Hairline Frame Opacity", Range(0.0, 1.0)) = 0.52
        _CornerStyle ("Corner Style (0=Tab, 1=Hazard, 2=WarpRing, 3=HomeAnchor)", Float) = 0.0
        _AccentStrength ("Accent Coverage Strength", Range(0.0, 1.0)) = 1.0

        [Header(Side Chassis and Reveal Seam)]
        _TopSurfaceY ("Tile Top World Y", Float) = 0.63
        _CapThickness ("Stone Cap Thickness (m)", Float) = 0.44
        _SideAccentHeight ("Side Inlay Stripe Height (m)", Float) = 0.058
        _SeamThickness ("Shadow Reveal Seam (m)", Float) = 0.075
        _ChassisColor ("Gunmetal Titanium Chassis", Color) = (0.19, 0.21, 0.25, 1.0)
        _ChassisSmoothness ("Chassis Smoothness", Range(0.0, 1.0)) = 0.58
        _ChassisWallBottomY ("Chassis Darken Bottom Y", Float) = -2.2

        [Header(Scheme B Precision Obsidian)]
        _FrameGlowStrength ("Luminous Frame Glow (Scheme B)", Range(0.0, 1.5)) = 0.0
        _BevelRimBoost ("Bevel Rim Edge Lift (Scheme B)", Range(0.0, 0.35)) = 0.0
        _DarkPlateAmbientFloor ("Dark Plate Shadow Floor", Range(0.0, 0.35)) = 0.0

        [Header(Scheme C Architectural Stepping Stone)]
        _SteppingStoneBoost ("Stepping Stone Tactile Relief", Range(0.0, 1.0)) = 0.0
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

            half4 _AccentColor;
            half4 _AccentGlow;
            half4 _FrameColor;
            half _FrameOpacity;
            float _CornerStyle;
            half _AccentStrength;

            float _TopSurfaceY;
            float _CapThickness;
            float _SideAccentHeight;
            float _SeamThickness;
            half4 _ChassisColor;
            half _ChassisSmoothness;
            float _ChassisWallBottomY;

            half _FrameGlowStrength;
            half _BevelRimBoost;
            half _DarkPlateAmbientFloor;

            half _SteppingStoneBoost;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "GalleryBoardTileForward"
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
                float aa = max(fwidth(dist), 0.0008);
                return 1.0 - smoothstep(halfWidth - aa, halfWidth + aa, abs(dist));
            }

            float AntiAliasedStep(float edge, float val)
            {
                float aa = max(fwidth(val), 0.001);
                return smoothstep(edge - aa, edge + aa, val);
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
                half isTopFace = smoothstep(0.78h, 0.96h, geomN.y);
                half isBevelFace = smoothstep(0.22h, 0.58h, geomN.y) * (1.0h - isTopFace);
                half isSideFace = 1.0h - smoothstep(0.18h, 0.50h, abs(geomN.y));

                // Dual-frequency subtle architectural limestone/marble grain matching GalleryStageSurface
                float2 grainUV = (isTopFace > 0.5h ? posWS.xz : float2(posWS.x + posWS.z, posWS.y)) * _GrainScale;
                float n1 = ValueNoise(grainUV);
                float n2 = ValueNoise(grainUV * 3.8 + float2(17.1, 9.4));
                float nFine = ValueNoise(grainUV * 10.5 + float2(4.7, 33.2));
                float stoneNoise = (n1 * 0.55 + n2 * 0.30 + nFine * 0.15) - 0.5;

                float2 fineUV = grainUV * 3.8 + float2(17.1, 9.4);
                float nDx = (ValueNoise(fineUV + float2(0.14, 0.0)) - n2) * 0.72 + (ValueNoise(grainUV + float2(0.08, 0.0)) - n1) * 0.28;
                float nDz = (ValueNoise(fineUV + float2(0.0, 0.14)) - n2) * 0.72 + (ValueNoise(grainUV + float2(0.0, 0.08)) - n1) * 0.28;
                half3 N = normalize(geomN + half3(nDx, 0.0, nDz) * (_GrainNormalStrength * isTopFace));

                // Runtime BoardTileView compatibility:
                // _BaseColor holds the actual plate albedo so Boss tint and 6-level Endgame pure-white fade
                // work seamlessly on both light marble and dark gunmetal tiles.
                half endgameWhite = smoothstep(0.975h, 0.999h, min(_BaseColor.r, min(_BaseColor.g, _BaseColor.b)));
                half effectiveAccent = _AccentStrength * (1.0h - endgameWhite);
                half effectiveFrame = _FrameOpacity * (1.0h - endgameWhite * 0.75h);

                half3 albedo = _BaseColor.rgb * (1.0h + (half)(stoneNoise * 2.0) * _GrainStrength);
                half smoothness = saturate(_Smoothness + (half)(stoneNoise * 0.18));
                half3 emission = 0.0h;

                // ── 1) TOP FACE: Precision Arknights/Endfield Tactical Architectural Frame ──
                if (isTopFace > 0.05h)
                {
                    if (_SteppingStoneBoost > 0.001h)
                    {
                        // Natural honed limestone world-space macro slab variation + fine mineral micro-speckle
                        float slabMacro = ValueNoise(posWS.xz * 0.42 + float2(7.3, 19.1)) - 0.5;
                        float slabMid = ValueNoise(posWS.xz * 1.65 + float2(31.4, 5.8)) - 0.5;
                        float microSpeckle = ValueNoise(posWS.xz * 14.5 + float2(11.2, 47.9)) - 0.5;
                        half stoneVar = (half)(slabMacro * 0.62 + slabMid * 0.24 + microSpeckle * 0.14);
                        half stoneFactor = _SteppingStoneBoost * (1.0h - endgameWhite * 0.85h);

                        half3 warmLimestone = half3(1.012h, 1.004h, 0.988h);
                        half3 coolLimestone = half3(0.988h, 0.996h, 1.012h);
                        half3 slabTint = lerp(coolLimestone, warmLimestone, saturate((half)(slabMacro + 0.5)));
                        albedo *= lerp(1.0h, slabTint, stoneFactor * 0.55h);
                        albedo *= (1.0h + stoneVar * (2.0h * 0.028h * stoneFactor));
                        smoothness = saturate(smoothness + (half)(microSpeckle * 0.07) * stoneFactor);
                    }

                    // Rotate UV to match TileIcon camera orientation (top = -X, right = +Z)
                    float2 tuv = float2(input.uv.y, 1.0 - input.uv.x);
                    float2 p = abs(tuv - 0.5);
                    float edgeDist = 0.5 - max(p.x, p.y); // 0 at outer border, 0.5 at center

                    // Clean hairline inner frame (mirrors GalleryTileOverlay.shader)
                    const float frameInset = 0.072;
                    float hairline = AntiAliasedLine(edgeDist - frameInset, 0.0055) * effectiveFrame;

                    // Precision L-shaped corner brackets tucked neatly at all 4 corners
                    float nearCorner = step(0.5 - 0.165, min(p.x, p.y));
                    float cornerL = AntiAliasedLine(edgeDist - frameInset, 0.0115) * nearCorner * saturate(effectiveFrame + 0.25);

                    // Subtle recessed inner step shadow just inside the bevel
                    float innerRimAO = 1.0 - (1.0 - smoothstep(0.025, 0.068, edgeDist)) * 0.085;
                    if (_SteppingStoneBoost > 0.001h)
                    {
                        // Crisp tread-rim shadow groove separating individual stepping-stone slabs along the 6.75cm joints
                        float rimGroove = 1.0 - smoothstep(0.015, 0.065, edgeDist);
                        float stoneRimAO = 1.0 - rimGroove * (0.085 + 0.075 * _SteppingStoneBoost);
                        innerRimAO = lerp(innerRimAO, stoneRimAO, _SteppingStoneBoost);
                    }
                    albedo *= (half)innerRimAO;

                    // Apply crisp ink/titanium hairline frame (softened slightly on honed limestone stepping stones)
                    float frameSoften = _SteppingStoneBoost > 0.001h ? (1.0 - _SteppingStoneBoost * 0.26) : 1.0;
                    float frameMask = saturate(max(hairline, cornerL)) * isTopFace * frameSoften;
                    albedo = lerp(albedo, _FrameColor.rgb, (half)frameMask);
                    smoothness = lerp(smoothness, smoothness * 0.45h, (half)frameMask);
                    if (_FrameGlowStrength > 0.001h)
                    {
                        emission += lerp(_FrameColor.rgb, _AccentColor.rgb, 0.42h) * (half)(saturate(hairline * 0.45 + cornerL * 1.0) * _FrameGlowStrength * (1.0h - endgameWhite) * isTopFace);
                    }

                    // Style-specific tactical accent markings (strictly 10-15% area, high readability)
                    float accentMask = 0.0;
                    float glowMask = 0.0;
                    int style = (int)(_CornerStyle + 0.5);

                    if (style == 0)
                    {
                        // Standard Tactical Tile (Shop / Reward / Event):
                        // Arknights-style 45-deg chamfered upper-left corner tab + slim top accent bar + bottom-right index notch
                        float topBar = AntiAliasedStep(0.848, tuv.y)
                            * (1.0 - AntiAliasedStep(0.916, tuv.y))
                            * AntiAliasedStep(0.084, tuv.x)
                            * (1.0 - AntiAliasedStep(0.46, tuv.x + (tuv.y - 0.848) * 1.0));
                        float cornerTri = AntiAliasedStep(0.078, tuv.x)
                            * (1.0 - AntiAliasedStep(0.922, tuv.y))
                            * (1.0 - AntiAliasedStep(0.245, (tuv.x - 0.078) + (0.922 - tuv.y)));
                        float oppositeTick = AntiAliasedStep(0.74, tuv.x)
                            * (1.0 - AntiAliasedStep(0.916, tuv.x))
                            * AntiAliasedStep(0.084, tuv.y)
                            * (1.0 - AntiAliasedStep(0.118, tuv.y));

                        accentMask = saturate(max(max(topBar, cornerTri), oppositeTick));
                        glowMask = oppositeTick * 0.45;
                    }
                    else if (style == 1)
                    {
                        // Monster / Threat Tile:
                        // Dark gunmetal obsidian slate + crisp Endfield 45-deg caution diagonal stripes on top strip + corner warning ticks
                        float inStripeBand = AntiAliasedStep(0.832, tuv.y)
                            * (1.0 - AntiAliasedStep(0.918, tuv.y))
                            * AntiAliasedStep(0.082, tuv.x)
                            * (1.0 - AntiAliasedStep(0.918, tuv.x));
                        float diagPhase = frac((tuv.x - tuv.y) * 9.5);
                        float diagBar = AntiAliasedStep(0.42, diagPhase) * (1.0 - AntiAliasedStep(0.88, diagPhase));
                        float hazardBand = inStripeBand * diagBar;

                        float bottomAccent = AntiAliasedStep(0.082, tuv.y)
                            * (1.0 - AntiAliasedStep(0.116, tuv.y))
                            * AntiAliasedStep(0.32, tuv.x)
                            * (1.0 - AntiAliasedStep(0.68, tuv.x));

                        accentMask = saturate(max(hazardBand, bottomAccent));
                        glowMask = saturate(hazardBand * 0.55 + bottomAccent * 0.85);
                    }
                    else if (style == 2)
                    {
                        // Warp / Phase Portal Tile:
                        // Precision concentric calibration micro-ring & cardinal ticks echoing BoardCenterPhaseRing
                        float2 c = tuv - 0.5;
                        float r = length(c);
                        float outerCalib = AntiAliasedLine(r - 0.375, 0.0085);
                        float ang = atan2(c.y, c.x);
                        float arcGap = step(0.16, abs(sin(ang * 2.0)));
                        float brokenRing = outerCalib * arcGap;

                        float cardinalDist = min(abs(c.x), abs(c.y));
                        float cardinalTicks = AntiAliasedLine(cardinalDist, 0.008)
                            * AntiAliasedStep(0.335, r) * (1.0 - AntiAliasedStep(0.415, r));

                        accentMask = saturate(max(brokenRing, cardinalTicks));
                        glowMask = accentMask;
                    }
                    else
                    {
                        // Home / Deployment Pad Tile:
                        // Crisp seat-colored double corner anchor frame that stays unmistakably readable around standee bases
                        float anchorOuter = AntiAliasedLine(edgeDist - 0.072, 0.022) * nearCorner;
                        float anchorInner = AntiAliasedLine(edgeDist - 0.122, 0.0085) * nearCorner;
                        float sideStrip = AntiAliasedStep(0.080, tuv.x)
                            * (1.0 - AntiAliasedStep(0.132, tuv.x))
                            * AntiAliasedStep(0.22, tuv.y)
                            * (1.0 - AntiAliasedStep(0.78, tuv.y));

                        accentMask = saturate(max(max(anchorOuter, anchorInner), sideStrip));
                        glowMask = anchorInner * 0.42;
                    }

                    accentMask *= effectiveAccent * isTopFace;
                    albedo = lerp(albedo, _AccentColor.rgb, (half)accentMask);
                    smoothness = lerp(smoothness, saturate(smoothness + 0.06h), (half)accentMask);
                    emission += _AccentGlow.rgb * (half)(glowMask * effectiveAccent * isTopFace);
                }

                // ── 2) 45-DEG BEVEL RIM: Crisp Machined Chamfer Edge Catch ──
                if (isBevelFace > 0.05h)
                {
                    half bevelMix = isBevelFace * (_BevelRimBoost > 0.001h ? 0.68h : 0.58h);
                    half3 bevelTarget = albedo * 1.04h + half3(0.014h, 0.018h, 0.024h) + half3(0.84h, 0.93h, 1.06h) * _BevelRimBoost;
                    half bevelSmoothBoost = 0.06h;
                    if (_SteppingStoneBoost > 0.001h)
                    {
                        // Refined warm daylight edge sheen + subtle honed stone grain variation on the 45-deg chamfer
                        half bevelGrain = (half)(ValueNoise(posWS.xz * 7.5 + float2(23.4, 13.7)) - 0.5);
                        bevelTarget += half3(1.03h, 1.00h, 0.94h) * (0.055h * _SteppingStoneBoost);
                        bevelTarget *= (1.0h + bevelGrain * (0.032h * _SteppingStoneBoost));
                        bevelMix = max(bevelMix, isBevelFace * lerp(0.58h, 0.78h, _SteppingStoneBoost));
                        bevelSmoothBoost += (0.05h + bevelGrain * 0.09h) * _SteppingStoneBoost;
                    }
                    albedo = lerp(albedo, min(bevelTarget, 1.0h), bevelMix);
                    smoothness = lerp(smoothness, saturate(smoothness + bevelSmoothBoost), isBevelFace);
                }

                // ── 3) VERTICAL SIDE FACES: Honed Stone Cap + Accent Inlay + Dark Titanium Chassis ──
                if (isSideFace > 0.05h)
                {
                    float depthFromTop = max(0.0, _TopSurfaceY - posWS.y);

                    // Zone A: Stone cap (0 .. _CapThickness) with crisp horizontal accent inlay band
                    float inlayCenter = _CapThickness * 0.56;
                    float inlayMask = (1.0 - AntiAliasedStep(_SideAccentHeight * 0.5, abs(depthFromTop - inlayCenter)))
                        * effectiveAccent * 0.92;

                    // Zone B: Recessed dark architectural reveal seam (_CapThickness .. _CapThickness + _SeamThickness)
                    float inSeam = AntiAliasedStep(_CapThickness, depthFromTop)
                        * (1.0 - AntiAliasedStep(_CapThickness + _SeamThickness, depthFromTop));

                    // Zone C: Anodized gunmetal titanium structural chassis below the seam
                    float inChassis = AntiAliasedStep(_CapThickness + _SeamThickness, depthFromTop);

                    // Subtle vertical panel seam lines along the dark titanium chassis
                    float horizCoord = abs(geomN.x) > 0.5 ? posWS.z : posWS.x;
                    float panelLine = AntiAliasedLine(frac(horizCoord * 0.85) - 0.5, 0.015) * 0.22;

                    // Depth gradient darkening down toward the concrete plinth / meadow
                    float bottomSpan = max(_TopSurfaceY - _ChassisWallBottomY, 0.5);
                    float heightDarken = lerp(1.0, 0.56, saturate(depthFromTop / bottomSpan));

                    half3 sideCapCol = lerp(albedo * 0.94h, _AccentColor.rgb, (half)inlayMask);
                    half3 seamCol = half3(0.055h, 0.062h, 0.078h);
                    half3 chassisCol = _ChassisColor.rgb * (half)(heightDarken * (1.0 - panelLine));

                    if (_SteppingStoneBoost > 0.001h)
                    {
                        // Horizontal stratified limestone bedding grain for natural cut-stone side walls
                        float strata1 = ValueNoise(float2(posWS.x + posWS.z, posWS.y * 6.5) * 1.8) - 0.5;
                        float strata2 = ValueNoise(float2(posWS.x - posWS.z, posWS.y * 14.0) * 2.4 + float2(9.2, 4.1)) - 0.5;
                        half strataGrain = (half)(strata1 * 0.68 + strata2 * 0.32);

                        // Suppress machined titanium vertical panel seams on carved stone blocks
                        panelLine *= (1.0 - _SteppingStoneBoost * 0.88);
                        chassisCol = _ChassisColor.rgb * (half)(heightDarken * (1.0 - panelLine));

                        sideCapCol *= (1.0h + strataGrain * (0.095h * _SteppingStoneBoost));
                        chassisCol *= (1.0h + strataGrain * (0.12h * _SteppingStoneBoost));

                        // Soften dark metallic seam into a crisp architectural shadow under-lip (yLip step reveal)
                        half3 stoneUnderLip = min(sideCapCol, chassisCol) * 0.56h;
                        seamCol = lerp(seamCol, stoneUnderLip, _SteppingStoneBoost);

                        float underLipDist = depthFromTop - (_CapThickness - 0.04);
                        float underLipMask = smoothstep(-0.015, 0.018, underLipDist)
                            * (1.0 - smoothstep(0.025, 0.115, underLipDist));
                        chassisCol *= (half)(1.0 - underLipMask * 0.28 * _SteppingStoneBoost);
                    }

                    half3 sideResult = sideCapCol;
                    sideResult = lerp(sideResult, seamCol, (half)inSeam);
                    sideResult = lerp(sideResult, chassisCol, (half)inChassis);

                    albedo = lerp(albedo, sideResult, isSideFace);
                    half sideSmooth = lerp(smoothness * 0.85h, _ChassisSmoothness, (half)inChassis);
                    sideSmooth = lerp(sideSmooth, 0.12h, (half)inSeam);
                    if (_SteppingStoneBoost > 0.001h)
                    {
                        half chiseledSmooth = saturate(smoothness * 0.58h);
                        sideSmooth = lerp(sideSmooth, chiseledSmooth, _SteppingStoneBoost * 0.72h);
                    }
                    smoothness = lerp(smoothness, sideSmooth, isSideFace);

                    emission += _AccentGlow.rgb * (half)(inlayMask * 0.45 * isSideFace);
                }

                // ── 4) URP LIGHTING (Crisp cool-alpine dielectric PBR model matching GalleryStageSurface) ──
                half3 V = GetWorldSpaceNormalizeViewDir(posWS);
                Light mainLight = GetMainLight(input.shadowCoord);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);

                half ndotl = saturate(dot(N, mainLight.direction));
                half directMask = ndotl * mainLight.shadowAttenuation;

                half3 litDiffuse = albedo * mainLight.color * aoFactor.directAmbientOcclusion;
                half3 shAmbient = SampleSH(N);
                half3 shadedDiffuse = albedo * (_ShadowTint.rgb * 0.34h + shAmbient * 0.44h) * aoFactor.indirectAmbientOcclusion
                    + albedo * _DarkPlateAmbientFloor * aoFactor.indirectAmbientOcclusion;
                half3 diffuse = lerp(shadedDiffuse, litDiffuse, directMask);
                diffuse += albedo * shAmbient * 0.14h * aoFactor.indirectAmbientOcclusion * directMask;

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

                half3 R = reflect(-V, N);
                half3 envReflect = GlossyEnvironmentReflection(R, posWS, perceptualRoughness, aoFactor.indirectAmbientOcclusion);
                half fresnel = pow(1.0h - saturate(dot(N, V)), 5.0h);
                half reflFactor = lerp(0.02h, 0.18h, fresnel) * smoothness * _EnvReflectionStrength;
                half3 reflection = envReflect * reflFactor;

                half3 rim = shAmbient * (fresnel * _RimStrength * aoFactor.indirectAmbientOcclusion);

                half3 finalColor = diffuse + specular + reflection + rim + emission;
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
