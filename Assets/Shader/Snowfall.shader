// Falling snow (Snowfall component, Docs/WinterLevelFeature.md). One mesh of camera-facing quads, one draw call, no
// CPU work per frame: every flake's path is computed here from its random seed and _Time and wrapped into a box that
// travels with the camera, so the snow never runs out. Stops with the pause (_Time follows timeScale).
// Flakes inside the beam of a headlight (_SnowBeam*, set per renderer by Snowfall) light up.
// Mesh: POSITION = seed 0..1, TEXCOORD0 = quad corner -1..1, TEXCOORD1 = random (size, speed, sway phase, opacity).
Shader "Crowds/Snowfall"
{
	Properties
	{
		_Color ("Colour", Color) = (0.72, 0.8, 0.95, 0.8)
		_Box ("Box size (m)", Vector) = (44, 14, 44, 0)
		_Ahead ("Box centre ahead of the camera (m)", Float) = 12
		_GroundY ("Ground height", Float) = -0.5
		_Wind ("Wind X, fall speed, wind Z (m/s)", Vector) = (1.1, 1.7, -0.6, 0)
		_Sway ("Sway (m)", Float) = 0.35
		_Size ("Flake radius min / max (m)", Vector) = (0.022, 0.052, 0, 0)
		_AirBox ("High camera: box around it (m)", Vector) = (80, 50, 80, 0)
		_Air ("High camera: from / full height (m), share of flakes, size x", Vector) = (15, 28, 0.8, 2.2)
		[HDR] _BeamColor ("Headlight colour", Color) = (2.2, 1.9, 1.4, 1)
	}
	SubShader
	{
		Tags { "RenderType" = "Transparent" "Queue" = "Transparent+50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
		Pass
		{
			Name "Snowfall"
			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			ZTest LEqual
			Cull Off

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half4 _Color;
				float4 _Box;
				float4 _Wind;
				float4 _Size;
				float4 _AirBox;
				float4 _Air;
				half4 _BeamColor;
				float _Ahead;
				float _GroundY;
				float _Sway;
			CBUFFER_END

			// Headlights: xyz = position, w = range; xyz = direction, w = cos of the half angle. Range 0 = unused.
			float4 _SnowBeamPos[2];
			float4 _SnowBeamDir[2];
			// Storm override (Blizzard), per renderer. _Travel.w 1 = on: xyz = the wind's way so far.
			float4 _Travel;
			float4 _StormDir;
			float4 _Storm; // x = share of the flakes shown, y = stretch along the wind

			struct Attributes
			{
				float3 seed : POSITION;
				float2 corner : TEXCOORD0;
				float4 random : TEXCOORD1;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float2 corner : TEXCOORD0;
				half4 color : TEXCOORD1;
			};

			Varyings Vert(Attributes input)
			{
				Varyings output;
				float3 viewForward = -UNITY_MATRIX_V[2].xyz;
				float3 ahead = float3(viewForward.x, 0.0, viewForward.z);
				float flat = length(ahead);
				ahead *= saturate(flat * 1.5) / max(flat, 1e-3); // a camera looking straight down: nothing ahead
				float3 eye = GetCameraPositionWS();
				float3 box = _Box.xyz;
				float3 center = float3(eye.x + ahead.x * _Ahead, _GroundY + _Box.y * 0.5, eye.z + ahead.z * _Ahead);

				// A camera high above the field (the intro's fly-in and fly-out): most of the flakes move into a big box
				// hanging from the camera, or the snow would be a patch far below. A flake changes boxes once, by its seed.
				float lift = saturate((eye.y - _GroundY - _Air.x) / max(_Air.y - _Air.x, 0.01));
				float air = step(frac(input.random.y * 53.3 + input.random.w), lift * _Air.z - 1e-4);
				box = lerp(box, _AirBox.xyz, air);
				center = lerp(center, float3(eye.x, eye.y + 2.0 - _AirBox.y * 0.5, eye.z), air);

				float t = _Time.y;
				float speed = lerp(0.7, 1.3, input.random.y);
				float phase = input.random.z * 6.2832;
				float3 p = input.seed * box + (_Travel.w > 0.5 ? _Travel.xyz : float3(_Wind.x, -_Wind.y, _Wind.z) * t) * speed;
				p.x += sin(t * 1.3 * speed + phase) * _Sway;
				p.z += cos(t * 1.1 * speed + phase * 1.7) * _Sway;

				// Wrap into the box around the camera's view: -0.5..0.5 of the box.
				float3 rel = frac((p - center) / box) - 0.5;
				float3 positionWS = center + rel * box;

				// Fade at the box sides and top (no popping on the wrap), and right in front of the lens.
				float2 side = saturate((0.5 - abs(rel.xz)) / 0.12);
				float fade = side.x * side.y * saturate((0.5 - rel.y) / 0.1);
				float away = distance(positionWS, eye);
				fade *= saturate((away - 1.5) / 2.0);
				// From high above neither box may show its edges: the far flakes drown in the haze.
				fade *= lerp(1.0 - lift, lerp(1.0, saturate((46.0 - away) / 18.0), lift), air);

				half beam = 0.0h;
				for (int i = 0; i < 2; i++)
				{
					float range = _SnowBeamPos[i].w;
					if (range > 0.0)
					{
						float3 d = positionWS - _SnowBeamPos[i].xyz;
						float dist = max(length(d), 1e-3);
						float cosOuter = _SnowBeamDir[i].w;
						float cone = smoothstep(cosOuter, lerp(cosOuter, 1.0, 0.6), dot(d / dist, _SnowBeamDir[i].xyz));
						beam += (half)(cone * saturate(1.0 - dist / range));
					}
				}

				float size = lerp(_Size.x, _Size.y, input.random.x) * lerp(1.0, _Air.w, air);
				float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
				if (_Travel.w > 0.5)
				{
					size *= step(frac(input.random.x * 91.7 + input.random.z), max(_Storm.x, air * 0.8));
					float3 across = cross(viewForward, _StormDir.xyz);
					right = _StormDir.xyz * (1.0 + _Storm.y);
					up = across / max(length(across), 0.05);
				}
				positionWS += (right * input.corner.x + up * input.corner.y) * size;
				output.positionCS = TransformWorldToHClip(positionWS);
				output.corner = input.corner;
				half4 color = _Color;
				color.rgb += _BeamColor.rgb * beam;
				color.a = saturate(color.a * lerp(0.55h, 1.0h, (half)input.random.w) + beam * 0.3h) * (half)fade;
				output.color = color;
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				half r = dot(input.corner, input.corner);
				half4 color = input.color;
				color.a *= saturate((1.0h - r) * 1.6h);
				return color;
			}
			ENDHLSL
		}
	}
}
