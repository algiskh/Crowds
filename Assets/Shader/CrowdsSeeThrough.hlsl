#ifndef CROWDS_SEE_THROUGH_INCLUDED
#define CROWDS_SEE_THROUGH_INCLUDED

// "See-through" hole for occluders between the camera and the player (Crowds/Lit See-Through).
// Globals are set every frame by ECS.SeeThroughSystem (Shader.SetGlobalVector), so the cost is a handful of ALU
// per fragment — no extra passes, no transparency sorting, shadows untouched. With strength 0 (menu, edit mode,
// no player) the shader is plain Lit.
//
// _CrowdsSeeThrough       xy = player position in normalized screen UV, z = radius (fraction of screen height),
//                         w = player eye depth (distance along the camera forward)
// _CrowdsSeeThroughParams x = edge softness (share of the radius), y = depth margin (world units in front of the
//                         player before the cut starts), z = depth fade length (world units), w = strength 0..1
// _CrowdsSeeThroughHeight x = world Y where the cut starts (player feet + offset), y = height fade length
//                         — keeps the floor in front of the player intact, so floors may share the shader;
//                         z = ghost radius (fraction of screen height), w = ghost cut share 0..1
// _CrowdsSeeThroughOccluder x = world Y an occluder's top must reach to be cut (feet + share of the player height),
//                         y = fade length above it, z = per-frame noise offset (0 without TAA, so the rim stays still),
//                         w = world Y a BIG occluder's top must reach for the ghost zone (buildings, not cars)
// Ghost zone: around the hole, out to the ghost radius, big occluders in front of the player lose a share of their
// pixels (dithered; with TAA it reads as translucency), so behind a building the player sees the mobs around too,
// not only themselves through a small hole, while the building's silhouette still reads.
//                         — low occluders (crates, kerbs, low fences) don't hide the player's upper body, so they
//                         keep their pixels; the top is the renderer's world bounds (unity_RendererBounds_Max).
float4 _CrowdsSeeThrough;
float4 _CrowdsSeeThroughParams;
float4 _CrowdsSeeThroughHeight;
float4 _CrowdsSeeThroughOccluder;

float CrowdsEyeDepth(float deviceDepth)
{
    if (unity_OrthoParams.w == 0)
        return LinearEyeDepth(deviceDepth, _ZBufferParams);
    #if UNITY_REVERSED_Z
        deviceDepth = 1.0 - deviceDepth;
    #endif
    return lerp(_ProjectionParams.y, _ProjectionParams.z, deviceDepth);
}

// Discards the fragment if it lies inside the circle around the player, is closer to the camera than the player
// is above the player's feet and belongs to an occluder tall enough to hide the player's upper body. The rim is dithered (interleaved gradient noise in screen pixels), which reads
// as a soft round edge while the surface stays opaque.
void CrowdsSeeThroughClip(float4 positionCS)
{
// _CROWDS_NO_CUT: compiled without the cut, so the pass has no discard (see CrowdsLitSeeThrough.shader).
#if !defined(_CROWDS_NO_CUT)
    float strength = _CrowdsSeeThroughParams.w;
    if (strength <= 0.0)
        return;

    // Bounds not provided (min == max) → treat the occluder as tall rather than never cutting it.
    bool hasBounds = any(unity_RendererBounds_Max.xyz != unity_RendererBounds_Min.xyz);
    float tallFade = hasBounds
        ? saturate((unity_RendererBounds_Max.y - _CrowdsSeeThroughOccluder.x) / max(_CrowdsSeeThroughOccluder.y, 1e-3))
        : 1.0;
    if (tallFade <= 0.0)
        return;

    float2 uv = GetNormalizedScreenSpaceUV(positionCS);
    float2 screen = GetScaledScreenParams().xy;
    float2 delta = (uv - _CrowdsSeeThrough.xy) * float2(screen.x / screen.y, 1.0);
    float dist = length(delta);
    float radial = saturate((1.0 - dist / max(_CrowdsSeeThrough.z, 1e-4)) / max(_CrowdsSeeThroughParams.x, 1e-3));
    float bigFade = hasBounds
        ? saturate((unity_RendererBounds_Max.y - _CrowdsSeeThroughOccluder.w) / max(_CrowdsSeeThroughOccluder.y, 1e-3))
        : 1.0;
    float ghost = saturate((1.0 - dist / max(_CrowdsSeeThroughHeight.z, 1e-4)) / 0.35) * _CrowdsSeeThroughHeight.w * bigFade;
    radial = max(radial, ghost);
    if (radial <= 0.0)
        return;

    float inFront = _CrowdsSeeThrough.w - CrowdsEyeDepth(positionCS.z) - _CrowdsSeeThroughParams.y;
    float depthFade = saturate(inFront / max(_CrowdsSeeThroughParams.z, 1e-3));

    float3 positionWS = ComputeWorldSpacePosition(uv, positionCS.z, UNITY_MATRIX_I_VP);
    float heightFade = saturate((positionWS.y - _CrowdsSeeThroughHeight.x) / max(_CrowdsSeeThroughHeight.y, 1e-3));

    float cut = radial * depthFade * heightFade * tallFade * strength;
    if (cut <= 0.0)
        return;
    // Interleaved gradient noise; with TAA the pattern shifts every frame (offset 5.588238 * frame) and the
    // temporal accumulation turns the dithered rim into real partial coverage — a smooth, blurred edge.
    float2 pixel = positionCS.xy + _CrowdsSeeThroughOccluder.z;
    float noise = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
    clip(noise - cut * 1.0001);
#endif
}

#endif
