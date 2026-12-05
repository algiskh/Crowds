// Soft round "blob" shadow under a character: a flat quad (BlobShadows.Mesh) a few cm above the ground, black with a
// radial falloff, GPU-instanced. Replaces real shadow casting for mobs (Docs/BlobShadowFeature.md). Lives in
// Resources next to its material asset (BlobShadowMaterial.mat, instancing on — keeps the instancing variant in builds).
//
// Fog: computed here from _BlobFogDensity (exp², set every draw by BlobShadows from RenderSettings), not with URP's
// multi_compile_fog / MixFogColor. On the Moto G31 (Vulkan, Unity 6 dynamic fog keywords) the URP fog term came out
// near zero for these code-drawn quads even with fog off, and the shadows were invisible on the device.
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
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half _Opacity;
				half _Softness;
			CBUFFER_END

			// Global, set by BlobShadows.Draw: RenderSettings.fogDensity when fog is on, else 0.
			float _BlobFogDensity;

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
				float3 positionWS : TEXCOORD1;
			};

			Varyings Vert(Attributes input)
			{
				UNITY_SETUP_INSTANCE_ID(input);
				Varyings output;
				output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
				output.positionCS = TransformWorldToHClip(output.positionWS);
				output.uv = input.uv * 2.0 - 1.0;
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				half d = length(input.uv);
				half alpha = _Opacity * (1.0h - smoothstep(1.0h - _Softness, 1.0h, d));
				// In fog the shadow fades with the ground it lies on (exp² fog, as NightLighting / the menu use).
				float fog = _BlobFogDensity * distance(_WorldSpaceCameraPos, input.positionWS);
				alpha *= (half)exp(-fog * fog);
				return half4(0.0h, 0.0h, 0.0h, alpha);
			}
			ENDHLSL
		}
	}
}
