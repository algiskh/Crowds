using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Debug ▸ Render Vehicle Previews: renders every prefab in Assets/_Prefabs/Vehicles from six angles
	/// (front 3/4, rear 3/4, side, front, top, game camera) into one contact sheet per vehicle,
	/// Temp/VehiclePreviews/&lt;name&gt;.png — to check the models (and their proportions on a 1 m grid) without a scene.
	/// </summary>
	public static class VehiclePreviewRenderer
	{
		private const string Folder = "Assets/_Prefabs/Vehicles";
		private const string OutDir = "Temp/VehiclePreviews";
		private const int TileW = 640, TileH = 420;

		private static readonly (string label, float yaw, float pitch, bool ortho)[] Views =
		{
			("front 3/4", 145f, 22f, false),
			("rear 3/4", -35f, 22f, false),
			("side", 90f, 0f, true),
			("front", 180f, 0f, true),
			("top", 180f, 89f, true),
			("game", 160f, 55f, false),
		};

		/// <summary>Batch mode: -executeMethod Crowds.EditorTools.VehiclePreviewRenderer.BuildModelsAndRender</summary>
		public static void BuildModelsAndRender()
		{
			VehicleBuilder.BuildModelsOnly();
			RenderAll();
		}

		/// <summary>Batch mode: full build (with the Level_01 placement), then the previews.</summary>
		public static void BuildAllAndRender()
		{
			VehicleBuilder.Build();
			RenderAll();
		}

		[MenuItem("Tools/Crowds/Debug/Render Vehicle Previews")]
		public static void RenderAll()
		{
			Directory.CreateDirectory(OutDir);
			var pru = new PreviewRenderUtility();
			var grid = BuildGrid();
			try
			{
				var cam = pru.camera;
				cam.clearFlags = CameraClearFlags.SolidColor;
				cam.backgroundColor = new Color(0.32f, 0.34f, 0.37f);
				cam.nearClipPlane = 0.05f;
				cam.farClipPlane = 200f;
				pru.lights[0].intensity = 1.25f;
				pru.lights[0].transform.rotation = Quaternion.Euler(50f, -40f, 0f);
				pru.lights[1].intensity = 0.55f;
				pru.lights[1].transform.rotation = Quaternion.Euler(20f, 140f, 0f);
				pru.ambientColor = new Color(0.42f, 0.43f, 0.46f);
				pru.AddSingleGO(grid);

				foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Folder }))
				{
					var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
					if (prefab == null || prefab.GetComponentInChildren<MeshRenderer>() == null) continue;
					var go = pru.InstantiatePrefabInScene(prefab);
					try
					{
						RenderSheet(pru, go, prefab.name);
					}
					finally
					{
						Object.DestroyImmediate(go);
					}
				}
			}
			finally
			{
				pru.Cleanup();
				Object.DestroyImmediate(grid);
			}
			Debug.Log($"[VehiclePreview] Sheets written to {Path.GetFullPath(OutDir)}");
		}

		private static void RenderSheet(PreviewRenderUtility pru, GameObject go, string name)
		{
			var bounds = new Bounds(go.transform.position, Vector3.zero);
			foreach (var r in go.GetComponentsInChildren<Renderer>())
				bounds.Encapsulate(r.bounds);
			float size = bounds.extents.magnitude;
			var sheet = new Texture2D(TileW * 3, TileH * 2, TextureFormat.RGBA32, false);
			for (int i = 0; i < Views.Length; i++)
			{
				var (_, yaw, pitch, ortho) = Views[i];
				var cam = pru.camera;
				var rot = Quaternion.Euler(pitch, yaw, 0f);
				cam.orthographic = ortho;
				cam.orthographicSize = pitch > 80f ? Mathf.Max(bounds.extents.z, bounds.extents.x * TileH / TileW) * 1.1f : size * 0.72f;
				cam.fieldOfView = 30f;
				float dist = ortho ? size * 4f : size / Mathf.Tan(15f * Mathf.Deg2Rad) * 1.05f;
				cam.transform.SetPositionAndRotation(bounds.center - rot * Vector3.forward * dist, rot);
				pru.BeginStaticPreview(new Rect(0, 0, TileW, TileH));
				pru.Render(true);
				var tex = pru.EndStaticPreview();
				var px = tex.width == TileW && tex.height == TileH ? tex.GetPixels() : Resize(tex);
				sheet.SetPixels((i % 3) * TileW, (1 - i / 3) * TileH, TileW, TileH, px);
				Object.DestroyImmediate(tex);
			}
			sheet.Apply();
			File.WriteAllBytes($"{OutDir}/{name}.png", sheet.EncodeToPNG());
			Object.DestroyImmediate(sheet);
		}

		private static Color[] Resize(Texture2D tex)
		{
			var result = new Color[TileW * TileH];
			for (int y = 0; y < TileH; y++)
				for (int x = 0; x < TileW; x++)
					result[y * TileW + x] = tex.GetPixelBilinear((x + 0.5f) / TileW, (y + 0.5f) / TileH);
			return result;
		}

		// Ground plane with 1 m lines (thin boxes), so the proportions read in every view.
		private static GameObject BuildGrid()
		{
			var root = new GameObject("PreviewGrid") { hideFlags = HideFlags.HideAndDontSave };
			var shader = SeeThroughShader.FindLit();
			var ground = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
			ground.SetColor("_BaseColor", new Color(0.46f, 0.47f, 0.48f));
			var line = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
			line.SetColor("_BaseColor", new Color(0.3f, 0.31f, 0.33f));
			void Add(Material m, Vector3 pos, Vector3 scale)
			{
				var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
				Object.DestroyImmediate(g.GetComponent<Collider>());
				g.hideFlags = HideFlags.HideAndDontSave;
				g.transform.SetParent(root.transform, false);
				g.transform.localPosition = pos;
				g.transform.localScale = scale;
				g.GetComponent<MeshRenderer>().sharedMaterial = m;
			}
			Add(ground, new Vector3(0, -0.01f, 0), new Vector3(16f, 0.02f, 16f));
			for (int i = -8; i <= 8; i++)
			{
				Add(line, new Vector3(i, 0.001f, 0), new Vector3(0.02f, 0.002f, 16f));
				Add(line, new Vector3(0, 0.001f, i), new Vector3(16f, 0.002f, 0.02f));
			}
			return root;
		}
	}
}
