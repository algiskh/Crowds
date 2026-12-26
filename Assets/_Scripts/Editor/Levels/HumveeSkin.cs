using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Crowds.EditorTools
{
	// HMMWV slant-back, after ArtSource/VehicleRef/hummer_hmmv-blueprint 2.jpg.
	// Reuse unused lamp/plate cells of this variant only. Pixel rectangles start at the top left.
	internal static class HumveeSkin
	{
		static readonly RectInt Roof = new(4, 4, 216, 152), Hood = new(232, 4, 128, 154),
			Vent = new(370, 4, 136, 54), Screen = new(4, 170, 330, 80),
			Back = new(4, 262, 166, 114), Door = new(180, 262, 100, 110), Window = new(290, 270, 100, 57);

		// VehicleMesh owns three independent vertices per triangle. Select whole faces before projection
		// so roof segments share a continuous drawing and the existing hardware keeps its palette UVs.
		public static void Map(IList<Vector3> v, IList<Vector3> normals, IList<Vector2> uv, IList<int> indices)
		{
			for (int i = 0; i < indices.Count; i += 3)
			{
				int a = indices[i], b = indices[i+1], c = indices[i+2];
				var p = (v[a] + v[b] + v[c]) / 3;
				var n = normals[a];
				void Project(RectInt r, float left, float right, float bottom, float top, bool side = false)
				{
					for (int j = i; j < i+3; j++)
					{
						int k = indices[j];
						float x = InverseLerp(left, right, side ? v[k].z : v[k].x);
						float y = InverseLerp(bottom, top, side || r == Screen ? v[k].y : v[k].z);
						uv[k] = new Vector2(r.x + x*r.width, 512 - r.yMax + y*r.height) / 512;
					}
				}

				if (n.y > .99f && p.y > 1.76f)
					Project(Roof, -1, 1, -.74f, .66f);
				else if (n.z > .9f && p.y > 1.29f && p.z > .65f && p.z < .87f && Abs(p.x) > .1f && Abs(p.x) < 1)
					Project(Screen, -1.02f, 1.02f, 1.292f, 1.77f);
				else if (n.y > .98f && p.z > .9f && p.z < 2.11f && Abs(p.x) < .5f)
				{
					float lift = p.y - (1.29f - .19f*(p.z-.86f)/1.3f);
					if (lift > .049f) Project(Vent, -.35f, .35f, .98f, 1.26f);
					else if (lift > .04f) Project(Hood, -.5f, .5f, .9f, 2.1f);
				}
				else if (n.y > .93f && n.z < -.2f && p.z < -.91f && p.y > 1.31f && Abs(p.x) < 1)
				{
					if (Abs(v[a].x) > .9f) Project(Back, -1, 1, -2.26f, -.9f);
				}
				else if (Abs(n.x) > .99f && p.y < 1.25f && Abs(p.x) > 1.07f &&
					Max(v[a].z,v[b].z,v[c].z) - Min(v[a].z,v[b].z,v[c].z) > 1.8f)
					Project(Door, -1.06f, .86f, .47f, 1.25f, true);
				else if (Abs(n.x) > .99f && Abs(p.x) < 1.061f && Abs(p.x) > 1.049f && p.y > 1.27f && p.z > -.9f && p.z < .6f)
				{
					if (p.z < -.3f) Project(Window, -.9f, -.3f, 1.27f, 1.72f, true);
					else if (p.z > -.18f) Project(Window, -.18f, .6f, 1.27f, 1.72f, true);
				}
			}
		}

		public static void Paint(Texture2D colour, Texture2D ms)
		{
			const int olive = 0x4c5733, shade = 0x3c4529, edge = 0x667047, seam = 0x29301f,
				dark = 0x151911, glass = 0x131b23, reflection = 0x202c34;
			void Panel(RectInt r, Func<float,float,int> draw)
			{
				for (int y = -4; y < r.height+4; y++)
				for (int x = -4; x < r.width+4; x++)
				{
					int rgb = draw(Clamp(x,0,r.width-1)+.5f, Clamp(y,0,r.height-1)+.5f);
					int u = r.x+x, w = 511-r.y-y;
					colour.SetPixel(u,w,new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255));
					ms.SetPixel(u,w,rgb == glass || rgb == reflection ? new Color(.07f,0,0,.92f) : new Color(.05f,0,0,.25f));
				}
			}
			float Box(float x,float y,float w,float h,float radius = 0) =>
				new Vector2(Max(0,Abs(x)-w+radius),Max(0,Abs(y)-h+radius)).magnitude-radius + Min(0,Max(Abs(x)-w,Abs(y)-h)+radius);
			Panel(Roof,(x,y) =>
			{
				x = Abs(x-108); y -= 76;
				float d = Sqrt(x*x+y*y);
				if (d < 41)
				{
					if (d > 38) return seam;
					if (d > 34) return y < 0 ? edge : shade;
					if (d > 31 || Abs(y) < 1) return seam;
					return d > 29 && y < 0 ? edge : olive;
				}
				float stamp = Box(x-65,Abs(y)-34,26,26,5);
				if (stamp <= 0) return stamp > -2 ? shade : stamp > -4 ? edge : olive;
				return x > 104 || Abs(y) > 72 ? shade : olive;
			});
			Panel(Hood,(x,y) =>
			{
				float d = Min(Min(x,128-x),Min(y,154-y));
				if (d < 2) return shade;
				if (d < 5) return edge;
				return y > 102 && Abs(x-64) < 48 && y < 146 ? shade : olive;
			});
			Panel(Vent,(x,y) =>
			{
				float d = Min(Min(x,136-x),Min(y,54-y));
				if (d < 4) return seam;
				return (x-4)%8 < 2 || (y-4)%8 < 2 ? 0x474e39 : dark;
			});
			Panel(Back,(x,y) =>
			{
				float d = Box(x-83,y-57,62,54,4);
				if (d <= 0 && d > -2) return seam;
				if (d <= -2 && d > -4) return edge;
				return Abs(x-83) > 79 ? shade : olive;
			});
			Panel(Door,(x,y) =>
			{
				// Rear and front door split at z = -0.22.
				x = (x-7.29f)*1.26316f;
				x = x < 46 ? (x-23)*1.15f : x-73;
				float d = Box(x,y-48,24,46,5);
				if (d > 0) return y > 97 ? shade : olive;
				if (d > -2) return seam;
				float cross = Abs(Abs(x)-Abs(y-54)*.59f);
				if (y < 17 || y > 90 || cross < 3) return olive;
				return cross < 5 || d > -4 ? edge : cross < 7 || d > -6 ? shade : 0x424c2d;
			});
			int Pane(float x,float y,float w,float h)
			{
				float d = Box(x,y,w,h,5);
				if (d > 0) return olive;
				if (d > -2) return shade;
				if (d > -5) return dark;
				return y < 7-x*.32f ? reflection : glass;
			}
			Panel(Window,(x,y) => Pane(x-50,y-28,47,26));
			Panel(Screen,(x,y) => Pane(Abs(x-165)-83,y-40,78,36));
		}
	}
}
