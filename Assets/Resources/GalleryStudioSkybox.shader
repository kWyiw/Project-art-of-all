Shader "ProjectArtOfAll/GalleryStudioSkybox"
{
    Properties
    {
        _ZenithColor ("Zenith Studio White", Color) = (0.94, 0.96, 0.99, 1.0)
        _HorizonColor ("Horizon Cool Gray", Color) = (0.82, 0.85, 0.90, 1.0)
        _NadirColor ("Ground Slate", Color) = (0.42, 0.46, 0.53, 1.0)
        _SoftboxColor ("Overhead Softbox Tint", Color) = (1.15, 1.13, 1.08, 1.0)
        _SoftboxDir ("Overhead Softbox Dir", Vector) = (0.28, 0.88, -0.38, 0.0)
        _SoftboxSharpness ("Softbox Falloff", Range(1.0, 64.0)) = 6.0
        _SoftboxStrength ("Softbox Strength", Range(0.0, 3.0)) = 0.42
        _HorizonGlowColor ("Horizon Alpine Mist Glow", Color) = (0.94, 0.97, 1.0, 1.0)
        _HorizonGlowStrength ("Horizon Glow Strength", Range(0.0, 1.5)) = 0.0
        _SunDiskStrength ("Crisp Solar Disk Strength", Range(0.0, 5.0)) = 0.0
        _Exposure ("Exposure", Range(0.5, 2.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _NadirColor;
                half4 _SoftboxColor;
                float4 _SoftboxDir;
                half _SoftboxSharpness;
                half _SoftboxStrength;
                half4 _HorizonGlowColor;
                half _HorizonGlowStrength;
                half _SunDiskStrength;
                half _Exposure;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.dir = input.positionOS.xyz;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 d = normalize(input.dir);
                half upT = saturate(d.y);
                half downT = saturate(-d.y);

                half3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(upT, 0.65h));
                sky = lerp(sky, _NadirColor.rgb, pow(downT, 0.55h));

                // Gallery ceiling softbox highlight for crisp marble & acrylic reflections
                half3 sbDir = normalize(_SoftboxDir.xyz);
                half sbDot = saturate(dot(d, sbDir));
                half softbox = pow(sbDot, _SoftboxSharpness) * _SoftboxStrength;

                // Subtle cool fill strip opposite the softbox
                half3 fillDir = normalize(float3(-sbDir.x, 0.72, -sbDir.z));
                half fillStrip = pow(saturate(dot(d, fillDir)), _SoftboxSharpness * 1.4h) * (_SoftboxStrength * 0.45h);

                // Crisp alpine horizon scatter + high-intensity HDR solar core for metallic/acrylic IBL reflections
                half horizonBand = exp(-abs(d.y) * 5.2h);
                half3 horizonGlow = _HorizonGlowColor.rgb * (horizonBand * _HorizonGlowStrength * (0.55h + 0.45h * sbDot));
                half sunDisk = pow(sbDot, 96.0h) * _SunDiskStrength;

                half3 col = (sky + horizonGlow + _SoftboxColor.rgb * (softbox + sunDisk) + _ZenithColor.rgb * fillStrip) * _Exposure;
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
