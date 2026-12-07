#ifndef CROWDS_LEVEL_SURFACE_INCLUDED
#define CROWDS_LEVEL_SURFACE_INCLUDED

// Level surface helpers for Crowds/Lit See-Through (ForwardLit pass only).
//
// 1. World UVs (_CROWDS_WORLD_UV, a material keyword): box projection of the world position on the plane of the
//    dominant world normal axis — floors use XZ, walls ZY / XY — so one texture keeps the same metric scale on every
//    stretched primitive cube, floor mesh and painted patch, and stays continuous from one piece to the next.
//    Tiling = _BaseMap_ST = 1 / metres per texture. Per vertex (the cubes have flat per-face normals): ~10 ALU.
//    _CrowdsWorldUvOffset (global) shifts the projection for geometry that moves through the world (menu street).
//
// 2. Void mask (globals set by the level's LevelVoidMask component): everything outside the playable area — the far
//    sides of the outer walls, cut wall ends, floor skirts, props standing out there — fades to _CrowdsVoidColor.
//    _CrowdsVoidMask   R8 top-down mask, 1 = playable (+ wall margin), 0 = void; soft edge baked in; clamp
//    _CrowdsVoidRect   xy = world XZ of the mask's min corner, zw = 1 / world size
//    _CrowdsVoidColor  rgb = void colour, a = strength (0 = off: menus, levels without a mask)
//    Cost: one bilinear sample + a world position from depth per pixel when on; a uniform branch when off.

// Global shift of the world-UV projection (xyz, metres): the menu backdrop scrolls its street through the world and
// moves the projection with it (MenuBackdrop), so the textures ride on the ground. Zero in gameplay.
float4 _CrowdsWorldUvOffset;

float2 CrowdsWorldUV(float3 positionWS, float3 normalWS)
{
    positionWS += _CrowdsWorldUvOffset.xyz;
    float3 n = abs(normalWS);
    if (n.y >= max(n.x, n.z))
        return positionWS.xz;
    return n.x >= n.z ? positionWS.zy : positionWS.xy;
}

TEXTURE2D(_CrowdsVoidMask);
SAMPLER(sampler_CrowdsVoidMask);
float4 _CrowdsVoidRect;
float4 _CrowdsVoidColor;

// Outward faces: a side face (wall, skirt, cap edge) is checked one probe length in front of it. If that point is
// already fading into the void, the face looks out of the level and gets the plain void colour (no light, no
// reflections) — the outer sides of the boundary walls stand within the mask's wall margin and would stay lit.
#define CROWDS_VOID_FACE_PROBE 1.0
#define CROWDS_VOID_FACE_MIN 0.8   // mask value ahead at or below which the face is fully void
#define CROWDS_VOID_FACE_MAX 0.95  // ... and at or above which it is fully visible

half CrowdsVoidMaskAt(float2 xz)
{
    float2 uv = (xz - _CrowdsVoidRect.xy) * _CrowdsVoidRect.zw;
    return SAMPLE_TEXTURE2D_LOD(_CrowdsVoidMask, sampler_CrowdsVoidMask, uv, 0).r;
}

half3 CrowdsApplyVoid(half3 color, float4 positionCS, float3 normalWS)
{
    if (_CrowdsVoidColor.a <= 0.0)
        return color;
    float2 screenUV = GetNormalizedScreenSpaceUV(positionCS);
    float3 positionWS = ComputeWorldSpacePosition(screenUV, positionCS.z, UNITY_MATRIX_I_VP);
    half visible = CrowdsVoidMaskAt(positionWS.xz);

    float2 side = normalWS.xz;
    float sideLength = length(side);
    if (sideLength > 0.7) // mostly vertical face (floors and wall tops are skipped)
    {
        half ahead = CrowdsVoidMaskAt(positionWS.xz + side / sideLength * CROWDS_VOID_FACE_PROBE);
        visible = min(visible, (half)smoothstep(CROWDS_VOID_FACE_MIN, CROWDS_VOID_FACE_MAX, ahead));
    }
    return lerp(color, (half3)_CrowdsVoidColor.rgb, (1.0h - visible) * (half)_CrowdsVoidColor.a);
}

#endif
