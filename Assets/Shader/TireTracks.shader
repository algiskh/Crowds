// Tire tracks on the ground (editor TireTracks, Docs/LevelSurfacesFeature.md ▸ Tire tracks): one mesh of flat strips per
// level. The tread is the texture's alpha, the colour and the strength come from the vertices. Unlit: the prints are close to
// black, so they look right in any light. Fog from _FogDensity (exp²), see BlobShadow.shader for why not multi_compile_fog.
Shader "Crowds/Tire Tracks"
{
	Properties
	{
		_BaseMap ("Treads (alpha)", 2D) = "white" {}
		_FogDensity ("Fog density", Float) = 0
	}
	SubShader
	{
		// Under everything else that lies on the ground (snow prints -110, stains -105, blob shadows -100).
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent-115" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "TireTracks"
			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			Cull Off
			Offset -1, -1

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			TEXTURE2D(_BaseMap);
			SAMPLER(sampler_BaseMap);

			CBUFFER_START(UnityPerMaterial)
				float4 _BaseMap_ST;
				float _FogDensity;
			CBUFFER_END

			struct Attributes
			{
				float3 positionOS : POSITION;
				float2 uv : TEXCOORD0;
				half4 color : COLOR;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float2 uv : TEXCOORD0;
				half4 color : COLOR;
			};

			Varyings Vert(Attributes input)
			{
				Varyings o;
				float3 positionWS = TransformObjectToWorld(input.positionOS);
				o.positionCS = TransformWorldToHClip(positionWS);
				o.uv = input.uv;
				o.color = input.color;
				float fog = distance(positionWS, GetCameraPositionWS()) * _FogDensity;
				o.color.a *= (half)exp(-fog * fog);
				return o;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				half tread = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
				return half4(input.color.rgb, input.color.a * tread);
			}
			ENDHLSL
		}
	}
}
