#ifndef CROWDS_LEVEL_SURFACE_INCLUDED
#define CROWDS_LEVEL_SURFACE_INCLUDED

// Level surface helpers for Crowds/Lit See-Through (ForwardLit pass only).
//
// 1. World UVs (_CROWDS_WORLD_UV, a material keyword): box projection of the world position on the plane of the
//    dominant world normal axis — floors use XZ, walls ZY / XY — so one texture keeps the same metric scale on every
//    stretched primitive cube, floor mesh and painted patch, and stays continuous from one piece to the next.
//    Tiling = _BaseMap_ST = 1 / metres per texture. Per vertex (the cubes have flat per-face normals): ~10 ALU.
//
// 2. Void mask (globals set by the level's LevelVoidMask component): everything outside the playable area — the far
//    sides of the outer walls, cut wall ends, floor skirts, props standing out there — fades to _CrowdsVoidColor.
//    _CrowdsVoidMask   R8 top-down mask, 1 = playable (+ wall margin), 0 = void; soft edge baked in; clamp
//    _CrowdsVoidRect   xy = world XZ of the mask's min corner, zw = 1 / world size
//    _CrowdsVoidColor  rgb = void colour, a = strength (0 = off: menus, levels without a mask)
//    Cost: one bilinear sample + a world position from depth per pixel when on; a uniform branch when off.

float2 CrowdsWorldUV(float3 positionWS, float3 normalWS)
{
    float3 n = abs(normalWS);
    if (n.y >= max(n.x, n.z))
        return positionWS.xz;
    return n.x >= n.z ? positionWS.zy : positionWS.xy;
}

TEXTURE2D(_CrowdsVoidMask);
SAMPLER(sampler_CrowdsVoidMask);
float4 _CrowdsVoidRect;
float4 _CrowdsVoidColor;

half3 CrowdsApplyVoid(half3 color, float4 positionCS)
{
    if (_CrowdsVoidColor.a <= 0.0)
        return color;
    float2 screenUV = GetNormalizedScreenSpaceUV(positionCS);
    float3 positionWS = ComputeWorldSpacePosition(screenUV, positionCS.z, UNITY_MATRIX_I_VP);
    float2 uv = (positionWS.xz - _CrowdsVoidRect.xy) * _CrowdsVoidRect.zw;
    half visible = SAMPLE_TEXTURE2D_LOD(_CrowdsVoidMask, sampler_CrowdsVoidMask, uv, 0).r;
    return lerp(color, (half3)_CrowdsVoidColor.rgb, (1.0h - visible) * (half)_CrowdsVoidColor.a);
}

#endif
