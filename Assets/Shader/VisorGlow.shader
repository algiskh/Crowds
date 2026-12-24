// Glow of a visor or a lens: no texture, no light, no bloom needed. The mesh is a curved band in front of the face
// (LiquidatorGearBuilder.Visor): uv0 = metres from the middle of the visor, uv1 = half of its size, normal = where the face looks.
// The glow follows the outline of the visor (a rounded box) instead of being a round blob. Every vertex is pulled along its own view
// ray, so the picture stays in place but the hood doesn't cut it. See Docs/LiquidatorFeature.md.
Shader "Crowds/Visor Glow"
{
	Properties
	{
		[HDR] _Color ("Glow", Color) = (0.05, 0.75, 1, 1)
		[HDR] _Core ("Over the visor", Color) = (0.25, 0.9, 1, 1)
		_Reach ("Reach (m)", Range(0.02, 0.4)) = 0.15
		_Edge ("Soft edge of the visor (m)", Range(0.002, 0.05)) = 0.012
		_Cover ("How much the glow covers what is behind", Range(0, 1)) = 0.6
		_Pull ("Pull to the camera (m)", Range(0, 0.6)) = 0.3
	}
	SubShader
	{
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "VisorGlow"
			Blend One OneMinusSrcAlpha // light that also covers: added to the orange hood it would turn white
			ZWrite Off
			ZTest LEqual
			Cull Off

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half4 _Color;
				half4 _Core;
				float _Reach;
				float _Edge;
				half _Cover;
				float _Pull;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
				float2 uv : TEXCOORD0;
				float2 size : TEXCOORD1;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float4 shape : TEXCOORD0; // xy = place, zw = half size
				half facing : TEXCOORD1;
			};

			Varyings Vert(Attributes input)
			{
				Varyings output;
				float3 world = TransformObjectToWorld(input.positionOS.xyz);
				float3 view = normalize(GetCameraPositionWS() - world);
				output.positionCS = TransformWorldToHClip(world + view * _Pull);
				output.shape = float4(input.uv, input.size);
				// The camera is high above: only the turn counts, not the tilt.
				float2 face = normalize(TransformObjectToWorldNormal(input.normalOS).xz + 1e-5);
				output.facing = (half)smoothstep(-0.25, 0.45, dot(face, normalize(view.xz + 1e-5)));
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				float2 size = input.shape.zw;
				float r = min(size.x, size.y) * 0.8;
				float2 q = abs(input.shape.xy) - size + r;
				float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r; // metres outside the outline
				half core = (half)smoothstep(_Edge, -_Edge, d);
				half halo = (half)saturate(1.0 - max(d, 0.0) / _Reach);
				halo *= halo * halo;
				return half4((_Color.rgb * halo + _Core.rgb * core) * input.facing, saturate(halo * _Cover + core) * input.facing);
			}
			ENDHLSL
		}
	}
}
