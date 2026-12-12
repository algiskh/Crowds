// Auto-aim target marker (TargetMarker, Docs/AutoAimFeature.md): flat vertex colour × _Color, no texture, no light, no fog.
// One material draws the ground ring (depth-tested), the other the arrow over the target (always on top).
Shader "Crowds/Target Marker"
{
	Properties
	{
		_Color ("Colour", Color) = (1, 1, 1, 1)
		[Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
	}
	SubShader
	{
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent-90" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "TargetMarker"
			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			ZTest [_ZTest]
			Cull Off

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half4 _Color;
				float _ZTest;
			CBUFFER_END

			struct Attributes
			{
				float3 positionOS : POSITION;
				half4 color : COLOR;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				half4 color : COLOR;
			};

			Varyings Vert(Attributes input)
			{
				Varyings o;
				o.positionCS = TransformObjectToHClip(input.positionOS);
				o.color = input.color * _Color;
				return o;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				return input.color;
			}
			ENDHLSL
		}
	}
}
