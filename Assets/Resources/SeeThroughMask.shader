// Marks the circle of the see-through hole in the stencil before anything else is drawn (ECS.SeeThroughCulling,
// Docs/SeeThroughFeature.md). Occluders then draw with a plain, non-discarding material outside the circle and with the
// cutting one only inside it, so the GPU keeps rejecting hidden pixels on the rest of the screen.
Shader "Crowds/See-Through Mask"
{
	SubShader
	{
		Tags { "RenderType" = "Opaque" "Queue" = "Background" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "SeeThroughMask"
			Tags { "LightMode" = "UniversalForward" }
			ColorMask 0
			ZWrite Off
			ZTest Always
			Cull Off
			Stencil
			{
				Ref 1
				WriteMask 1
				Pass Replace
			}

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			float4 Vert(float3 positionOS : POSITION) : SV_POSITION
			{
				return TransformObjectToHClip(positionOS);
			}

			half4 Frag() : SV_Target
			{
				return 0;
			}
			ENDHLSL
		}
	}
}
