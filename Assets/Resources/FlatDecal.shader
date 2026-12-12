// Cheap blood stains for weak phones (FlatDecals, Docs/GraphicsQuality.md): all stains are one mesh of flat quads a few cm
// above the floor, one draw call, instead of a URP DecalProjector each. One texture read per pixel; the light (ambient + sun,
// no shadows, no lamps) is computed per vertex. Fog: _FogDensity (exp²) comes from FlatDecals, see BlobShadow.shader for why.
// In Resources: the material is made at runtime.
Shader "Crowds/Flat Decal"
{
	Properties
	{
		_BaseMap ("Atlas", 2D) = "black" {}
		_FogDensity ("Fog density", Float) = 0
		_Opacity ("Opacity", Range(0, 1)) = 1
	}
	SubShader
	{
		// After the snow prints (-110), under the blob shadows (-100).
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent-105" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "FlatDecal"
			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			Cull Off
			Offset -1, -1

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			TEXTURE2D(_BaseMap);
			SAMPLER(sampler_BaseMap);

			CBUFFER_START(UnityPerMaterial)
				float4 _BaseMap_ST;
				float _FogDensity;
				float _Opacity;
			CBUFFER_END

			struct Attributes
			{
				float3 positionOS : POSITION; // the stains' mesh sits at the origin: world space
				float3 data : TEXCOORD0; // uv, opacity
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float2 uv : TEXCOORD0;
				half4 light : TEXCOORD1; // light on the floor, opacity
			};

			Varyings Vert(Attributes input)
			{
				Varyings o;
				float3 positionWS = TransformObjectToWorld(input.positionOS);
				o.positionCS = TransformWorldToHClip(positionWS);
				o.uv = input.data.xy;
				half3 up = half3(0, 1, 0);
				o.light.rgb = SampleSH(up) + _MainLightColor.rgb * saturate(dot(up, half3(_MainLightPosition.xyz)));
				float fog = distance(positionWS, GetCameraPositionWS()) * _FogDensity;
				o.light.a = (half)(input.data.z * _Opacity * exp(-fog * fog));
				return o;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
				return c * input.light;
			}
			ENDHLSL
		}
	}
}
