Shader "ProjectArtOfAll/GalleryRingFx"
{
    Properties
    {
        [HDR] _Color ("Primary HDR Color", Color) = (1.1, 1.55, 1.95, 1.0)
        [HDR] _SecondaryColor ("Secondary HDR Color", Color) = (1.4, 1.65, 2.0, 1.0)
        _Mode ("Mode (0=PhaseRing, 1=TurnOrbit, 2=WarpLens, 3=Ripple)", Float) = 0.0
        _Opacity ("Global Opacity", Range(0.0, 1.5)) = 1.0
        _OuterRadius ("Outer Ring Radius (UV 0..0.5)", Range(0.1, 0.5)) = 0.475
        _RingWidth ("Primary Ring Width", Range(0.002, 0.08)) = 0.018
        _InnerRadius ("Inner Ring Radius (UV 0..0.5)", Range(0.05, 0.48)) = 0.415
        _ClipRadius ("Circular Outer Clip Radius (UV 0..0.5)", Range(0.2, 0.498)) = 0.494
        _DashCount ("Dash Segment Count", Float) = 12.0
        _RotateSpeed ("Rotation Speed", Float) = 0.32
        _PulseSpeed ("Breathing Speed", Float) = 1.8
        _SweepProgress ("Sweep / Ripple Progress (0..1)", Range(0.0, 1.0)) = 0.0
        _SweepStrength ("Sweep Flash Strength", Range(0.0, 2.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+10"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "GalleryRingFxForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _SecondaryColor;
                half _Mode;
                half _Opacity;
                float _OuterRadius;
                float _RingWidth;
                float _InnerRadius;
                float _ClipRadius;
                float _DashCount;
                float _RotateSpeed;
                float _PulseSpeed;
                float _SweepProgress;
                half _SweepStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            float RingAA(float dist, float halfWidth)
            {
                float aa = max(fwidth(dist), 0.0012);
                return 1.0 - smoothstep(halfWidth - aa, halfWidth + aa, abs(dist));
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv - 0.5;
                float r = length(p);
                float ang = atan2(p.y, p.x); // -PI..PI
                float t = _Time.y;
                float breath = 0.84 + 0.16 * sin(t * _PulseSpeed);

                half3 rgb = _Color.rgb;
                float alpha = 0.0;

                if (_Mode < 0.5h)
                {
                    // Mode 0: Center Pillar Precision Phase Ring + Idle Scanner Arc + Triggered 360 Sweep
                    float primaryRing = RingAA(r - _InnerRadius, _RingWidth * 0.5);
                    float outerHairline = RingAA(r - _OuterRadius, _RingWidth * 0.28);

                    // Slow idle scanner arc along outer hairline
                    float idleAng = frac((ang + t * _RotateSpeed) / (2.0 * PI));
                    float idleArc = smoothstep(0.68, 0.99, idleAng) * outerHairline;

                    // Triggered sweep pulse wave
                    float sweepAng = frac((ang / (2.0 * PI) + 0.5) - _SweepProgress);
                    float sweepTrail = smoothstep(0.55, 0.98, 1.0 - sweepAng) * _SweepStrength;

                    // Soft halo biased inward toward disc center so it never spills past the cylinder rim or hits quad edges
                    float haloSigma = (r > _InnerRadius) ? max(_RingWidth * 1.45, 0.008) : max(_RingWidth * 2.6, 0.012);
                    float softHalo = exp(-pow((r - _InnerRadius) / haloSigma, 2.0)) * 0.26;

                    // Strict circular boundary mask inside the cylinder top rim (prevents square quad cutoff artifacts)
                    float clipEdge = min(_ClipRadius, 0.495);
                    float clipAA = max(fwidth(r) * 2.0, 0.006);
                    float discMask = 1.0 - smoothstep(clipEdge - clipAA, clipEdge, r);

                    float baseMask = primaryRing * (0.92 * breath) + outerHairline * 0.28 + idleArc * 0.85 + softHalo * breath;
                    float totalMask = saturate(baseMask + (primaryRing + outerHairline) * sweepTrail) * discMask;
                    rgb = lerp(_Color.rgb, _SecondaryColor.rgb, saturate(idleArc + sweepTrail * 0.7));
                    rgb *= (half)(1.0 + sweepTrail * 0.55);
                    alpha = totalMask;
                }
                else if (_Mode < 1.5h)
                {
                    // Mode 1: Current-Turn Standee Dual Precision Orbit (solid inner + rotating dashed outer)
                    float innerRing = RingAA(r - _InnerRadius, _RingWidth * 0.48);

                    // Rotating outer 12-segment precision dashed ring
                    float rotAng = ang + t * _RotateSpeed;
                    float segPhase = frac((rotAng / (2.0 * PI) + 0.5) * max(_DashCount, 4.0));
                    float dashAA = max(fwidth(segPhase), 0.02);
                    float dashMask = smoothstep(0.14 - dashAA, 0.14 + dashAA, segPhase) *
                                     (1.0 - smoothstep(0.76 - dashAA, 0.76 + dashAA, segPhase));
                    float outerDash = RingAA(r - _OuterRadius, _RingWidth * 0.42) * dashMask;

                    // 4 tiny cardinal ticks jutting slightly inward from inner ring
                    float tickPhase = frac(((ang - t * _RotateSpeed * 0.5) / (2.0 * PI) + 0.5) * 4.0);
                    float tickDist = abs(tickPhase - 0.5);
                    float tickMask = (1.0 - smoothstep(0.015, 0.032, tickDist)) *
                                     smoothstep(_InnerRadius - 0.055, _InnerRadius - 0.045, r) *
                                     (1.0 - smoothstep(_InnerRadius - 0.005, _InnerRadius + 0.005, r));

                    // Ultra-subtle floor pool glow beneath the standee
                    float floorPool = smoothstep(_OuterRadius, _InnerRadius * 0.55, r) * 0.14 * breath;

                    float lineMask = saturate(innerRing * breath + outerDash * 0.88 + tickMask * 0.85);
                    rgb = lerp(_Color.rgb, _SecondaryColor.rgb, (half)saturate(outerDash * 0.45 + tickMask * 0.5));
                    alpha = saturate(lineMask + floorPool);
                }
                else if (_Mode < 2.5h)
                {
                    // Mode 2: Warp Tile Counter-Rotating Precision Lens Rings
                    float outerRing = RingAA(r - _OuterRadius, _RingWidth * 0.45);
                    float rotOut = ang + t * _RotateSpeed;
                    float notch4 = frac((rotOut / (2.0 * PI) + 0.5) * 4.0);
                    float outerNotched = outerRing * (1.0 - smoothstep(0.42, 0.47, abs(notch4 - 0.5)));

                    float rotIn = ang - t * (_RotateSpeed * 1.45);
                    float segIn = frac((rotIn / (2.0 * PI) + 0.5) * max(_DashCount, 8.0));
                    float dashAA = max(fwidth(segIn), 0.025);
                    float inDash = smoothstep(0.18 - dashAA, 0.18 + dashAA, segIn) *
                                   (1.0 - smoothstep(0.72 - dashAA, 0.72 + dashAA, segIn));
                    float innerRing = RingAA(r - _InnerRadius, _RingWidth * 0.42) * inDash;

                    // Soft radial aura around perimeter, leaving center clean for the tile icon
                    float rimGlow = exp(-pow((r - (_InnerRadius + _OuterRadius) * 0.5) / 0.065, 2.0)) * 0.26 * breath;

                    rgb = lerp(_Color.rgb, _SecondaryColor.rgb, (half)saturate(innerRing));
                    alpha = saturate(outerNotched * 0.92 + innerRing * 0.85 + rimGlow);
                }
                else
                {
                    // Mode 3: Expanding Optical Ripple Wave
                    float currentR = lerp(_InnerRadius, _OuterRadius, _SweepProgress);
                    float fade = (1.0 - _SweepProgress) * smoothstep(0.0, 0.08, _SweepProgress);
                    float width = lerp(_RingWidth, _RingWidth * 0.35, _SweepProgress);
                    float wave = RingAA(r - currentR, width * 0.5);
                    float trail = exp(-pow(max(0.0, currentR - r) / max(width * 3.0, 0.015), 2.0)) *
                                  step(r, currentR) * 0.35;
                    alpha = saturate(wave + trail) * fade;
                    rgb = _SecondaryColor.rgb;
                }

                // Universal safety circular clip inside quad UV [0..0.5] so no mode can ever show square quad borders
                alpha *= (1.0 - smoothstep(0.490, 0.498, r));
                alpha *= _Opacity * _Color.a;
                clip(alpha - 0.002);
                return half4(rgb, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
