#ifndef ACE_SPILL_COMMON_INCLUDED
#define ACE_SPILL_COMMON_INCLUDED

// Shared by Ace/SpillLiquid and Ace/SpillPowder.
// Requires _SpillWorldToZone (float4x4) and _SpillZoneSize (float4) in the including shader's
// UnityPerMaterial CBUFFER. SpillVisual.cs writes the mask, matrix, and zone size at runtime.

TEXTURE2D(_SpillMask);
SAMPLER(sampler_SpillMask);

// World position -> WipeZone local XZ (the mask has one texel per wipe cell on this plane)
float2 SpillZonePosition(float3 positionWS)
{
    return mul(_SpillWorldToZone, float4(positionWS, 1.0)).xz;
}

// 1 = spill present, 0 = wiped. Bilinear filtering softens the edge between cells.
float SampleSpillMask(float2 zonePos)
{
    float2 uv = zonePos / max(_SpillZoneSize.xy, 1e-4) + 0.5;
    return SAMPLE_TEXTURE2D(_SpillMask, sampler_SpillMask, uv).r;
}

float SpillHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// Smooth value noise in [0, 1]
float SpillNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float a = SpillHash(i);
    float b = SpillHash(i + float2(1.0, 0.0));
    float c = SpillHash(i + float2(0.0, 1.0));
    float d = SpillHash(i + float2(1.0, 1.0));
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

#endif
