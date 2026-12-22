// Night sky for cutscenes (skybox): gradient, stars, and the glow of a distant fire behind the horizon.
Shader "Crowds/Night Sky"
{
    Properties
    {
        _Zenith("Zenith", Color) = (0.012, 0.016, 0.045, 1)
        _Horizon("Horizon", Color) = (0.075, 0.07, 0.15, 1)
        [HDR] _Fire("Fire glow", Color) = (1.1, 0.34, 0.07, 1)
        _FireDir("Fire direction (xyz)", Vector) = (-0.55, 0, 0.83, 0)
        _FireSize("Fire size", Float) = 0.42
        _Flicker("Flicker", Float) = 1
        _Stars("Stars", Float) = 0.8
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Zenith, _Horizon, _Fire, _FireDir;
                float _FireSize, _Flicker, _Stars;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float4 p : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(p.xyz);
                o.dir = p.xyz;
                return o;
            }
            float Hash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(float3(i, 0)), Hash(float3(i + float2(1, 0), 0)), f.x),
                            lerp(Hash(float3(i + float2(0, 1), 0)), Hash(float3(i + 1, 0)), f.x), f.y);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                float3 c = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, 0.42));
                float3 q = d * 190.0, cell = floor(q);
                float star = Hash(cell);
                float size = length(frac(q) - 0.5);
                c += step(0.9965, star) * smoothstep(0.42, 0.05, size) * saturate(up * 5.0) * (0.25 + 0.75 * Hash(cell + 7.0)) * _Stars;
                // Fire: a wide low dome and smoke that rises from it.
                float3 f = normalize(_FireDir.xyz);
                float2 side = float2(dot(d, normalize(cross(float3(0, 1, 0), f))), d.y);
                float front = saturate(dot(d, f) * 2.0);
                float glow = exp(-dot(side * float2(1.0, 2.1), side * float2(1.0, 2.1)) / (_FireSize * _FireSize * 0.22)) * front;
                float smoke = Noise(side * float2(9.0, 7.0) + float2(0, 3.1)) * 0.6 + Noise(side * 21.0) * 0.4;
                c += _Fire.rgb * glow * _Flicker * lerp(1.0, smoothstep(0.25, 0.75, smoke), saturate(d.y * 5.0));
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
