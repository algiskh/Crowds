// Soft round "blob" shadow under a character: a flat quad (BlobShadows.Mesh) a few cm above the ground, black with a
// radial falloff, GPU-instanced. Replaces real shadow casting for mobs (Docs/BlobShadowFeature.md). Lives in
// Resources so BlobShadows can load it in builds without a material asset.
Shader "Crowds/Blob Shadow"
{
	Properties
	{
		_Opacity ("Opacity", Range(0, 1)) = 0.55
		_Softness ("Softness (edge fade, share of the radius)", Range(0.05, 1)) = 0.65
	}
	SubShader
	{
		Tags
		{
			"RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline"
			"IgnoreProjector" = "True"
		}

		Pass
		{
			Name "BlobShadow"
			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			ZTest LEqual
			Cull Off

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#pragma multi_compile_instancing
			#pragma multi_compile_fog
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half _Opacity;
				half _Softness;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float2 uv : TEXCOORD0;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float2 uv : TEXCOORD0;
				half fog : TEXCOORD1;
			};

			Varyings Vert(Attributes input)
			{
				UNITY_SETUP_INSTANCE_ID(input);
				Varyings output;
				output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
				output.uv = input.uv * 2.0 - 1.0;
				output.fog = ComputeFogFactor(output.positionCS.z);
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				half d = length(input.uv);
				half alpha = _Opacity * (1.0h - smoothstep(1.0h - _Softness, 1.0h, d));
				// In fog the shadow fades with the ground it lies on.
				// (MixFogColor: lerp(fog, colour, fog intensity) — 1 here without fog.)
				alpha *= MixFogColor(half3(1.0h, 1.0h, 1.0h), half3(0.0h, 0.0h, 0.0h), input.fog).r;
				return half4(0.0h, 0.0h, 0.0h, alpha);
			}
			ENDHLSL
		}
	}
}
