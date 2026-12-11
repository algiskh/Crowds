// Footprints in deep snow (SnowPrints, Docs/WinterLevelFeature.md): flat quads just above the snow, one draw call.
// An oblong hole, dark blue inside, with a raised rim; the wall facing the light is lit, the other is in shadow.
// _PrintState (per renderer, every frame): time, prints made so far, prints kept, fog density (exp²; computed here for
// the reason in BlobShadow.shader).
Shader "Crowds/Snow Print"
{
	Properties
	{
		_Dark ("Hole", Color) = (0.1, 0.13, 0.24, 0.62)
		_Light ("Lit rim", Color) = (0.8, 0.87, 1, 0.2)
		_Life ("Life (s)", Float) = 28
		_LightDir ("Light comes from X, Z", Vector) = (0.8, 0.6, 0, 0)
		_PrintState ("State", Vector) = (0, 0, 1, 0)
	}
	SubShader
	{
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent-110" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "SnowPrint"
			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			Cull Off

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half4 _Dark;
				half4 _Light;
				float4 _LightDir;
				float4 _PrintState;
				float _Life;
			CBUFFER_END

			struct Attributes
			{
				float3 positionWS : POSITION;
				float4 data : TEXCOORD0;    // corner, birth, serial
				float2 forward : TEXCOORD1; // world XZ
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float4 corner : TEXCOORD0; // corner, light in the print's own axes
				half2 fade : TEXCOORD1;    // opacity, random
			};

			Varyings Vert(Attributes input)
			{
				Varyings o;
				o.positionCS = TransformWorldToHClip(input.positionWS);
				float2 light = normalize(_LightDir.xy);
				o.corner = float4(input.data.xy, dot(light, float2(input.forward.y, -input.forward.x)), dot(light, input.forward));
				float age = (_PrintState.x - input.data.z) / _Life;
				float order = (_PrintState.y - input.data.w) / _PrintState.z; // 1 = about to be overwritten
				float fog = distance(input.positionWS, GetCameraPositionWS()) * _PrintState.w;
				o.fade.x = (half)(saturate((1.0 - age) * 2.5) * saturate((1.0 - order) * 5.0) * exp(-fog * fog));
				o.fade.y = (half)(frac(input.data.w * 0.618) * 6.28);
				return o;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				// A capsule along the step, a bit ragged.
				float2 p = input.corner.xy;
				float2 q = float2(p.x * 0.62, p.y - clamp(p.y, -0.4, 0.4));
				half r = (half)(length(q) / 0.58);
				r += (half)(sin(p.x * 7.0 + input.fade.y) * sin(p.y * 9.0 + input.fade.y * 1.7)) * 0.07h;
				half hole = 1.0h - smoothstep(0.3h, 0.8h, r);
				half rim = smoothstep(0.55h, 0.8h, r) * (1.0h - smoothstep(0.8h, 1.0h, r));
				// Walls look to the centre; the rim outside looks away from it.
				half side = (half)dot(q / max(length(q), 1e-3), input.corner.zw);
				half lit = rim * saturate(0.35h - side);
				half dark = hole * (0.8h + 0.2h * side) + rim * 0.35h * saturate(side);
				half aDark = dark * _Dark.a, aLight = lit * _Light.a;
				half a = saturate(aDark + aLight);
				half3 color = (_Dark.rgb * aDark + _Light.rgb * aLight) / max(a, 1e-3h);
				return half4(color, a * input.fade.x);
			}
			ENDHLSL
		}
	}
}
