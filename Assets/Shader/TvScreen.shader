// Picture of an old CRT television (cutscenes, CutsceneTv). Unlit HDR, so the bloom picks it up. A still picture is kept
// alive by a slow drift, line jitter and a rolling bar; _Static mixes in white noise, _Glitch tears the lines on a
// channel switch. _Clock comes from the cutscene time: scrubbing and recording give the same picture every time.
Shader "Crowds/Tv Screen"
{
    Properties
    {
        [MainTexture] _MainTex("Picture", 2D) = "black" {}
        _Static("Static", Range(0, 1)) = 0
        _Glitch("Glitch", Range(0, 1)) = 0
        _Brightness("Brightness", Float) = 1.3
        _Clock("Clock", Float) = 0
        _Window("Part of the picture: size, centre", Vector) = (1, 0.5, 0.5, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Static, _Glitch, _Brightness, _Clock;
                float4 _Window;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                const float lines = 240.0;
                float field = floor(_Clock * 30.0);
                float row = floor(i.uv.y * lines);
                // Lines: a hair of jitter always, torn blocks while switching.
                float2 uv = (i.uv - 0.5) * (0.985 - 0.012 * sin(_Clock * 0.7)) * _Window.x + _Window.yz;
                uv.x += (Hash(float2(row, field)) - 0.5) * 0.0018;
                float block = floor(i.uv.y * 14.0 + Hash(float2(field, 5.0)) * 3.0);
                uv.x += _Glitch * (Hash(float2(block, field)) - 0.5) * 0.5;
                uv.y += _Glitch * (Hash(float2(field, 9.0)) - 0.5) * 0.25;
                float shift = 0.0016 + _Glitch * 0.03;
                float3 c;
                c.r = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(shift, 0)).r;
                c.g = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).g;
                c.b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - float2(shift, 0)).b;

                float2 cell = floor(i.uv * float2(320.0, lines));
                float n = Hash(cell + field * float2(17.13, 7.77));
                float band = 0.72 + 0.28 * sin(i.uv.y * 9.0 - _Clock * 7.0);
                float snow = n * n * 1.15 * band;
                c += (n - 0.5) * 0.05;
                c = lerp(c, snow * float3(0.92, 0.97, 1.08), saturate(_Static + _Glitch * 0.55));

                float roll = frac(i.uv.y + _Clock * 0.13);
                c *= 1.0 + 0.09 * smoothstep(0.12, 0.0, abs(roll - 0.5));
                // Scanlines fade out when they are smaller than a pixel (moire).
                float width = fwidth(i.uv.y) * lines;
                c *= 1.0 - 0.22 * saturate(1.3 - width * 1.6) * (0.5 + 0.5 * cos(i.uv.y * lines * 6.2832));
                float2 d = i.uv * 2.0 - 1.0;
                c *= saturate(1.12 - 0.34 * dot(d * d, d * d));
                return half4(max(c, 0.0) * _Brightness, 1);
            }
            ENDHLSL
        }
    }
}
