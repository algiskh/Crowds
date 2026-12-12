// Snow blown along the ground by the wind: streaks on a flat quad just above the floor (Blizzard, Docs/WinterLevelFeature.md).
// One transparent draw call over the whole screen, so every instruction per pixel counts on phones: the noise is a texture of
// random values (one texel per cell, made by Blizzard), the streaks' axes are computed per vertex. Computing the noise here
// cost 18 ms a frame on a Mali-G52. Fades out away from the camera. _Travel / _Intensity / _Noise come from Blizzard.
Shader "Crowds/Snow Drift"
{
	Properties
	{
		_Color ("Colour", Color) = (0.82, 0.87, 0.96, 1)
		_WindDir ("Wind X, Z", Vector) = (9, -5, 0, 0)
		_Fade ("Fade distance (m)", Float) = 45
		_Intensity ("Intensity", Range(0, 1)) = 0.3
		_Travel ("Way of the wind so far", Vector) = (0, 0, 0, 0)
		[HideInInspector] _Noise ("Random values", 2D) = "black" {} // black = no streaks (edit mode)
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

			TEXTURE2D(_Noise);
			SAMPLER(sampler_Noise);
			#define CELLS 256.0 // Blizzard.NoiseSize

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float4 thinWide : TEXCOORD0; // cells of the noise: thin streaks, wide streaks
				float4 gustBend : TEXCOORD1; // gusts, the streaks' bends
				float4 fade : TEXCOORD2;     // from the camera XZ / fade distance, fog, drowned from high above
			};

			// The wind's way in cells, wrapped to the texture: the coordinates stay small however long the storm lasts.
			float Way(float cells) { return frac(cells / CELLS) * CELLS; }

			Varyings Vert(float4 positionOS : POSITION)
			{
				Varyings o;
				float3 positionWS = TransformObjectToWorld(positionOS.xyz);
				o.positionCS = TransformWorldToHClip(positionWS);
				float2 wind = normalize(_WindDir.xy);
				float along = dot(positionWS.xz, wind), across = dot(positionWS.xz, float2(-wind.y, wind.x));
				float way = dot(_Travel.xz, wind);
				o.thinWide = float4(along * 0.22 - Way(way * 0.286), across * 2.2, along * 0.1 - Way(way * 0.1) + 40.0, across * 0.7);
				o.gustBend = float4(along * 0.06 - Way(way * 0.048), across * 0.09 + 9.0, along * 0.15, across * 0.15);
				o.fade = float4((positionWS.xz - _WorldSpaceCameraPos.xz) / _Fade, ComputeFogFactor(o.positionCS.z),
					saturate((_WorldSpaceCameraPos.y - positionWS.y - 15.0) / 13.0));
				return o;
			}

			// Value noise: the bilinear filter blends the four random values, smoothed by moving the sample inside its cell.
			half Noise(float2 p)
			{
				float2 i = floor(p), f = p - i;
				return (half)SAMPLE_TEXTURE2D_LOD(_Noise, sampler_Noise, (i + f * f * (3.0 - 2.0 * f) + 0.5) / CELLS, 0).r;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				float bend = Noise(input.gustBend.zw) * 2.5;
				half thin = Noise(input.thinWide.xy + float2(0.0, bend));
				half wide = Noise(input.thinWide.zw + float2(0.0, bend));
				half gust = Noise(input.gustBend.xy);
				half a = smoothstep(0.45h, 0.75h, thin * 0.6h + wide * 0.5h) * smoothstep(0.2h, 0.6h, gust);
				a *= (half)(saturate(1.0 - length(input.fade.xy)) * _Intensity);
				// Thinner in the fog, but not darker: white streaks, or they vanish against the snow.
				// From high above they do drown in it: no edge of the streaks is seen.
				half clear = (half)ComputeFogIntensity(input.fade.z);
				a *= lerp(lerp(0.4h, 1.0h, clear), clear, (half)input.fade.w);
				return half4(_Color.rgb, a * 0.75h);
			}
			ENDHLSL
		}
	}
}
