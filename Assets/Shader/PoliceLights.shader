// Working light bar of the sheriff cruiser: red and blue take turns with a soft double flash that runs along the bar, a halo
// round each lamp and a pool of its colour on the ground. One additive mesh (VehicleBuilder.LightBarGlow), animated by
// _Time only: one draw call, no script, no real lights. Every car starts at its own moment (phase from its position).
// Kept slow (3 flashes a second over both colours at the default rate) for photosensitive players.
Shader "Crowds/Police Lights"
{
	Properties
	{
		_Rate ("Cycles per second", Range(0.2, 2)) = 0.75
		_Lens ("Lens glow", Range(0, 4)) = 1.6
		_Halo ("Halo", Range(0, 2)) = 0.75
		_Ground ("Light on the ground", Range(0, 1)) = 0.3
	}
	SubShader
	{
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent+30" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "PoliceLights"
			Blend One One
			ZWrite Off
			ZTest LEqual
			Cull Off
			Offset -1, -1

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#pragma multi_compile_fog
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float _Rate;
				half _Lens;
				half _Halo;
				half _Ground;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				half4 color : COLOR;
				float2 uv : TEXCOORD0;
				float2 kind : TEXCOORD1; // x: 0 lens, 1 halo, 2 ground; y: halo half size
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				half3 color : COLOR;
				half3 uvRound : TEXCOORD0; // xy −1..1, z: 1 = round falloff, 0 = flat (lens)
				half fog : TEXCOORD1;
			};

			// Two soft flashes in the first half of the cycle, dark in the second.
			half Flash(float cycle)
			{
				float half_ = frac(cycle) * 2.0;
				float q = frac(half_ * 2.0);
				float pulse = smoothstep(0.0, 0.22, q) * (1.0 - smoothstep(0.4, 1.0, q));
				return half_ < 1.0 ? (half)pulse : 0.0h;
			}

			Varyings Vert(Attributes input)
			{
				Varyings output;
				float3 origin = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
				float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
				half strength = _Lens;
				if (input.kind.x > 1.5)
				{
					// The pool fades as the car tips over (a boss throwing it away).
					float up = saturate(TransformObjectToWorldDir(float3(0.0, 1.0, 0.0)).y);
					strength = _Ground * (half)(up * up * up * up * up * up);
				}
				else if (input.kind.x > 0.5)
				{
					float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
					float3 toCamera = normalize(GetCameraPositionWS() - positionWS);
					positionWS += (right * input.uv.x + up * input.uv.y) * input.kind.y + toCamera * 0.45;
					strength = _Halo;
				}
				float start = frac(dot(origin.xz, float2(0.37, 0.71)));
				output.color = input.color.rgb * Flash(_Time.y * _Rate + start - input.color.a) * strength;
				output.uvRound = half3(input.uv, input.kind.x > 0.5 ? 1.0 : 0.0);
				output.positionCS = TransformWorldToHClip(positionWS);
				output.fog = (half)ComputeFogFactor(output.positionCS.z);
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				half d = saturate(1.0h - dot(input.uvRound.xy, input.uvRound.xy));
				half3 color = input.color * lerp(1.0h, d * d, input.uvRound.z);
				return half4(MixFogColor(color, half3(0.0h, 0.0h, 0.0h), input.fog), 0.0h);
			}
			ENDHLSL
		}
	}
}
