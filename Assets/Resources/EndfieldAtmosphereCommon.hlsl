#ifndef PROJECT_ART_OF_ALL_ENDFIELD_ATMOSPHERE_COMMON_INCLUDED
#define PROJECT_ART_OF_ALL_ENDFIELD_ATMOSPHERE_COMMON_INCLUDED

// Shared world-space volumetric shaft & lit-mote uniforms populated by EndfieldLightingFeature.
// Both EndfieldAtmospherePass (2.1) and EndfieldLitMotes (2.2) sample the exact same sun-plane
// openings so floating dust sparkles inside the exact sunlit rays and dims inside shadows.
float4 _EndfieldSunDirWS;        // xyz: normalized direction TOWARD directional sun
float4 _EndfieldStageCenterXZ;   // xy: world XZ center of board/stage
float4 _EndfieldVolShaftParams;  // x: intensity, y: minY, z: maxY, w: breakStrength
float4 _EndfieldVolShaftShape;   // x: bandScale, y: boardProtect, z: pitBoost, w: driftSpeed
half4  _EndfieldVolShaftColor;   // rgb: HDR shaft scatter color

// Project any 3D air position along the directional sunlight vector onto a horizontal reference plane.
// Every sample on the same light ray shares the same sun-plane coordinate, creating coherent 3D beams.
float2 EndfieldSunPlane(float3 posWS, float3 sunDirWS)
{
    return posWS.xz + (2.0 - posWS.y) * sunDirWS.xz / max(0.18, sunDirWS.y);
}

// Analytic high-altitude alpine cloud/ridge light breaks projected along sunDirWS.
// Pure math (zero external noise textures), continuous in world space and camera-independent.
float EndfieldSunBreaks(
    float3 posWS,
    float3 sunDirWS,
    float2 stageCenterXZ,
    float bandScale,
    float breakStrength,
    float driftSpeed)
{
    if (breakStrength <= 0.001)
    {
        return 1.0;
    }

    float2 sunXZ = sunDirWS.xz;
    float sunXZLen = max(length(sunXZ), 0.0001);
    float2 along = sunXZ / sunXZLen;
    float2 perp = float2(-along.y, along.x);

    float2 rel = EndfieldSunPlane(posWS, sunDirWS) - stageCenterXZ;
    float drift = _Time.y * driftSpeed;

    // Crisp, sculptural diagonal sunbeam ribbons with near-zero wash between shafts
    // (mirrors Fallen-Utopia's tight exp(-15*u^2) / exp(-52*u^2) light-shaft recipe).
    float u = dot(rel, perp) * bandScale + 0.035 * sin(drift * 0.65 + dot(rel, along) * bandScale * 0.30);
    float v = dot(rel, along) * bandScale * 0.38 - drift * 0.12;

    // 3 sculpted primary diagonal sunbeams across the sunken basin + 2 outer gallery shafts
    // with near-zero air wash between beams so shadows stay ink-crisp.
    float3 dPrimary = (u - float3(-0.72, -0.06, 0.58)) * float3(4.6, 5.0, 4.6);
    float primary = dot(exp(-dPrimary * dPrimary), float3(0.95, 1.00, 0.90));

    float3 dAccent = (u - float3(-1.32, 0.28, 1.24)) * float3(4.8, 9.5, 4.6);
    float accent = dot(exp(-dAccent * dAccent), float3(0.74, 0.46, 0.78));

    // Gentle organic variation along the ray so shafts breathe subtly without washing into flat fog
    float organic = 0.78 + 0.22 * sin(v * 2.2 + u * 2.0 + drift * 0.35);

    float opening = saturate((primary + accent) * organic);
    return lerp(1.0, opening, saturate(breakStrength));
}

#endif
