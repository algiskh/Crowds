// Snow blown along the ground by the wind: streaks on a flat quad just above the floor (Blizzard, Docs/WinterLevelFeature.md).
// Procedural noise, one transparent draw call; fades out away from the camera. _Travel / _Intensity come from Blizzard.
Shader "Crowds/Snow Drift"
{
	Properties
	{
		_Color ("Colour", Color) = (0.82, 0.87, 0.96, 1)
		_WindDir ("Wind X, Z", Vector) = (9, -5, 0, 0)
		_Fade ("Fade distance (m)", Float) = 45
		_Intensity ("Intensity", Range(0, 1)) = 0.3
		_Travel ("Way of the wind so far", Vector) = (0, 0, 0, 0)
	}
	SubShader
	{
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent+40" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "SnowDrift"
			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#pragma multi_compile_fog
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half4 _Color;
				float4 _WindDir;
				float4 _Travel;
				float _Fade;
				float _Intensity;
			CBUFFER_END

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float3 positionWS : TEXCOORD0;
				float fog : TEXCOORD1;
			};

			Varyings Vert(float4 positionOS : POSITION)
			{
				Varyings o;
				o.positionWS = TransformObjectToWorld(positionOS.xyz);
				o.positionCS = TransformWorldToHClip(o.positionWS);
				o.fog = ComputeFogFactor(o.positionCS.z);
				return o;
			}

			float Hash(float2 p)
			{
				p = frac(p * float2(0.1031, 0.1137));
				p += dot(p, p.yx + 33.33);
				return frac((p.x + p.y) * p.x);
			}

			float Noise(float2 p)
			{
				float2 i = floor(p), f = frac(p);
				f = f * f * (3.0 - 2.0 * f);
				return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
					lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
			}

			half4 Frag(Varyings input) : SV_Target
			{
				float2 wind = normalize(_WindDir.xy);
				float2 p = input.positionWS.xz + 500.0;
				float along = dot(p, wind), across = dot(p, float2(-wind.y, wind.x));
				float way = dot(_Travel.xz, wind);
				float bend = Noise(float2(along, across) * 0.15) * 2.5;
				float thin = Noise(float2((along - way * 1.3) * 0.22, across * 2.2 + bend));
				float wide = Noise(float2((along - way) * 0.1 + 40.0, across * 0.7 + bend));
				float gust = Noise(float2((along - way * 0.8) * 0.06, across * 0.09 + 9.0));
				half a = smoothstep(0.45, 0.75, thin * 0.6 + wide * 0.5) * smoothstep(0.2, 0.6, gust);
				a *= saturate(1.0 - distance(input.positionWS.xz, _WorldSpaceCameraPos.xz) / _Fade) * _Intensity;
				// Thinner in the fog, but not darker: white streaks, or they vanish against the snow.
				// From high above they do drown in it: no edge of the streaks is seen.
				half clear = ComputeFogIntensity(input.fog);
				half high = saturate((_WorldSpaceCameraPos.y - input.positionWS.y - 15.0) / 13.0);
				a *= lerp(lerp(0.4, 1.0, clear), clear, high);
				return half4(_Color.rgb, a * 0.75);
			}
			ENDHLSL
		}
	}
}
