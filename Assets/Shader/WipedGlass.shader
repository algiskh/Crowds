// Rain on a windshield with two wipers (cutscene «Счётчик» 3): drops that settle, runs that flow down, and the sectors the blades keep
// clean. Everything is a function of _CutsceneTime (set by CutscenePlayer), in step with the blades, which a CutsceneMover swings from
// _Angles.x to _Angles.y and back, _Swing seconds each way. The plate lies in the axes of the glass: object xy = metres on the glass.
Shader "Crowds/Wiped Glass"
{
    Properties
    {
        _Color("Water", Color) = (0.82, 0.89, 0.96, 1)
        _Drops("Drops", Range(0, 1)) = 0.5
        _Runs("Runs", Range(0, 1)) = 0.25
        _RunsMap("Runs (alpha)", 2D) = "black" {}
        _RunSpeed("Speed of the runs, m/s", Float) = 0.4
        _Pivots("Pivots of the blades: xy, zw", Vector) = (-0.72, -0.46, 0.1, -0.46)
        _Blade("Blade: from, to, m", Vector) = (0.17, 0.67, 0, 0)
        _Angles("Angles, degrees", Vector) = (2, 98, 0, 0)
        _Swing("One swing, s", Float) = 0.75
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_RunsMap); SAMPLER(sampler_RunsMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _RunsMap_ST, _Pivots, _Blade, _Angles;
                float _Drops, _Runs, _RunSpeed, _Swing;
            CBUFFER_END
            float _CutsceneTime;

            struct Varyings { float4 positionCS : SV_POSITION; float2 at : TEXCOORD0; };

            Varyings Vert(float4 p : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(p.xyz);
                o.at = p.xy;
                return o;
            }

            float4 Hash(float2 p)
            {
                float4 q = frac(float4(p.xyxy) * float4(0.1031, 0.1030, 0.0973, 0.1099));
                q += dot(q, q.wzxy + 33.33);
                return frac((q.xxyz + q.yzzw) * q.zywx);
            }

            // Seconds since a blade went over the point; a lot where none ever does.
            float Age(float2 at, float2 pivot)
            {
                float2 d = at - pivot;
                float r = length(d), angle = degrees(atan2(d.y, d.x));
                if (r < _Blade.x || r > _Blade.y || angle < _Angles.x || angle > _Angles.y)
                    return 100.0;
                // The blade goes by SmoothStep: when was it at this angle?
                float k = (angle - _Angles.x) / (_Angles.y - _Angles.x);
                float s = 0.5 - sin(asin(clamp(1.0 - 2.0 * k, -1.0, 1.0)) / 3.0);
                float whole = 2.0 * _Swing, now = _CutsceneTime + 10.0 * whole;
                float up = now - s * _Swing, back = now - (2.0 - s) * _Swing;
                return min(up - whole * floor(up / whole), back - whole * floor(back / whole));
            }

            float Age(float2 at) { return min(Age(at, _Pivots.xy), Age(at, _Pivots.zw)); }

            // x = how bright, y = how dense.
            float2 Drops(float2 at, float size, float seed, float share)
            {
                float2 cell = floor(at / size);
                float4 h = Hash(cell + seed), g = Hash(cell.yx + seed + 17.0);
                if (g.x > share)
                    return 0.0;
                float2 middle = (cell + 0.36 + 0.28 * h.xy) * size;
                float grown = smoothstep(0.0, 0.22, Age(middle) - 0.3 - h.z * 6.0);
                float radius = size * lerp(0.12, 0.34, h.w * h.w) * grown;
                if (radius <= 0.0)
                    return 0.0;
                float2 q = (at - middle) / radius;
                q.y *= q.y > 0.0 ? 0.8 : 1.0; // heavier below
                float l = length(q), edge = 1.0 - smoothstep(0.8, 1.0, l);
                float rim = smoothstep(0.45, 0.95, l) * (0.6 - 0.4 * q.y), spark = 1.0 - smoothstep(0.12, 0.3, length(q - float2(-0.3, 0.42)));
                return float2(0.55 + 0.45 * spark, edge * saturate(0.16 + 0.7 * rim + spark));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float age = Age(i.at);
                float2 big = Drops(i.at, 0.034, 3.0, 0.75), small = Drops(i.at + 0.011, 0.015, 41.0, 0.6);
                float2 drop = big.y > small.y ? big : small;
                float run = SAMPLE_TEXTURE2D(_RunsMap, sampler_RunsMap, i.at + float2(0.0, _CutsceneTime * _RunSpeed)).a * smoothstep(0.7, 1.9, age);
                float film = 0.1 * (1.0 - saturate(age / 0.16)); // what the blade drags behind it
                float alpha = max(max(drop.y * _Drops, run * _Runs), film);
                return half4(_Color.rgb * lerp(1.0, drop.x * 1.25, step(run * _Runs, drop.y * _Drops)), alpha);
            }
            ENDHLSL
        }
    }
}
