// Visible beam of a headlight in snow / dust: an additive cone mesh (apex at the lamp, +Z along the beam, UV.y = 0 at
// the lamp .. 1 at the far end) that fades with the distance, toward its silhouette and above the ground, so no hard
// line shows where it meets the floor. No depth texture needed. Used by the winter level (Docs/WinterLevelFeature.md).
Shader "Crowds/Light Beam"
{
	Properties
	{
		[HDR] _Color ("Colour", Color) = (1, 0.86, 0.62, 1)
		_Strength ("Strength", Range(0, 2)) = 0.3
		_GroundY ("Ground height", Float) = -0.5
		_GroundFade ("Fade above the ground (m)", Float) = 0.9
	}
	SubShader
	{
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent+40" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "LightBeam"
			Blend One One
			ZWrite Off
			ZTest LEqual
			Cull Back

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half4 _Color;
				half _Strength;
				float _GroundY;
				float _GroundFade;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
				float2 uv : TEXCOORD0;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float3 positionWS : TEXCOORD0;
				float3 normalWS : TEXCOORD1;
				float along : TEXCOORD2;
			};

			Varyings Vert(Attributes input)
			{
				Varyings output;
				output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
				output.positionCS = TransformWorldToHClip(output.positionWS);
				output.normalWS = TransformObjectToWorldNormal(input.normalOS);
				output.along = input.uv.y;
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				float3 view = normalize(GetCameraPositionWS() - input.positionWS);
				half edge = saturate(dot(normalize(input.normalWS), view));
				half fade = (half)(1.0 - input.along);
				half a = edge * edge * fade * fade * _Strength;
				a *= (half)smoothstep(0.0, _GroundFade, input.positionWS.y - _GroundY);
				return half4(_Color.rgb * a, 0.0h);
			}
			ENDHLSL
		}
	}
}
