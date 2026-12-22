using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Compares walks on Ray — Tools ▸ Crowds ▸ Debug ▸ Render Ray Walks → Temp/Previews/RayWalk_&lt;clip&gt;.png: eight moments
	/// of the clip from the side, from the front and from behind with the AR on his back; measurements in the log.
	/// Docs/CutsceneFeature.md.
	/// </summary>
	public static class RayWalkSheet
	{
		private const int Columns = 8, Layer = 31, PixelsPerMetre = 240;
		private const float CellWidth = 1.1f, CellHeight = 2f;

		[MenuItem("Tools/Crowds/Debug/Render Ray Walks")]
		public static void Render()
		{
			System.IO.Directory.CreateDirectory(CutsceneCharacters.OutDir);
			foreach (var clip in new[]
			         {
				         CutsceneCharacters.RayWalk, CutsceneCharacters.RayOtherWalk,
			         })
			{
				if (clip == null)
				{
					Debug.LogError("[RayWalkSheet] A clip is missing.");
					continue;
				}
				Measure(clip);
				Sheet(clip);
			}
		}

		private static void Sheet(AnimationClip clip)
		{
			var root = new GameObject("RayWalkSheet");
			var rt = new RenderTexture(Mathf.RoundToInt(Columns * CellWidth * PixelsPerMetre), Mathf.RoundToInt(3 * CellHeight * PixelsPerMetre), 24);
			var picture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
			try
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.RayPrefab);
				var gun = AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ARConfig.asset");
				float[] yaws = { 90f, 180f, 0f };
				for (int row = 0; row < yaws.Length; row++)
					for (int i = 0; i < Columns; i++)
					{
						var cell = new GameObject("Cell").transform;
						cell.SetParent(root.transform, false);
						cell.SetPositionAndRotation(new Vector3((i + 0.5f) * CellWidth, (2 - row) * CellHeight + 0.1f, 0f), Quaternion.Euler(0f, yaws[row], 0f));
						var go = Object.Instantiate(prefab, cell);
						go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
						if (row == 2)
							CutsceneCharacters.SlingOnBack(go, gun);
						clip.SampleAnimation(go, clip.length * i / Columns);
						go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
					}
				foreach (var t in root.GetComponentsInChildren<Transform>(true))
					t.gameObject.layer = Layer;

				var cam = new GameObject("Cam").AddComponent<Camera>();
				cam.transform.SetParent(root.transform, false);
				cam.transform.position = new Vector3(Columns * CellWidth * 0.5f, CellHeight * 1.5f, -10f);
				cam.orthographic = true;
				cam.orthographicSize = CellHeight * 1.5f;
				cam.clearFlags = CameraClearFlags.SolidColor;
				cam.backgroundColor = new Color(0.4f, 0.42f, 0.45f);
				cam.cullingMask = 1 << Layer;
				cam.targetTexture = rt;
				var data = cam.GetUniversalAdditionalCameraData();
				data.renderPostProcessing = true; // without it there is no intermediate texture and the decal pass throws
				data.volumeLayerMask = 0;
				var sun = new GameObject("Sun").AddComponent<Light>();
				sun.transform.SetParent(root.transform, false);
				sun.transform.rotation = Quaternion.Euler(35f, 25f, 0f);
				sun.type = LightType.Directional;
				sun.cullingMask = 1 << Layer;
				cam.Render();
				RenderTexture.active = rt;
				picture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
				RenderTexture.active = null;
				cam.targetTexture = null;
				string path = $"{CutsceneCharacters.OutDir}/RayWalk_{clip.name}.png";
				System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
				Debug.Log($"[RayWalkSheet] {path}");
			}
			finally
			{
				Object.DestroyImmediate(root);
				Object.DestroyImmediate(rt);
				Object.DestroyImmediate(picture);
			}
		}

		// What the task asks of the walk: still shoulders, loose arms close to the body, a usual step.
		private static void Measure(AnimationClip clip)
		{
			var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.RayPrefab));
			try
			{
				go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				float speed = CutsceneCharacters.Stride(go, clip, new List<float>());
				Transform B(string name) => CutsceneCharacters.Bone(go, name);
				Range shoulders = new(), hips = new(), swing = new(), side = new(), lift = new();
				const int n = 60;
				for (int i = 0; i < n; i++)
				{
					clip.SampleAnimation(go, clip.length * i / n);
					go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
					Vector3 across = B("RightArm").position - B("LeftArm").position, pelvis = B("RightUpLeg").position - B("LeftUpLeg").position;
					Vector3 hand = B("RightHand").position - B("Hips").position;
					shoulders.Add(-Mathf.Atan2(across.z, across.x) * Mathf.Rad2Deg);
					hips.Add(-Mathf.Atan2(pelvis.z, pelvis.x) * Mathf.Rad2Deg);
					swing.Add(hand.z);
					side.Add(hand.x);
					lift.Add(B("RightFoot").position.y);
				}
				Debug.Log($"[RayWalkSheet] {clip.name}: {clip.length:0.00} s, {speed:0.00} m/s; shoulders turn {shoulders.Size:0}°, hips {hips.Size:0}°; " +
				          $"right hand swings {swing.Size:0.00} m, {side.Min:0.00}–{side.Max:0.00} m from the middle; the ankle rises {lift.Size:0.00} m.");
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
		}

		private sealed class Range
		{
			public float Min = float.MaxValue, Max = float.MinValue;
			public float Size => Max - Min;

			public void Add(float value)
			{
				Min = Mathf.Min(Min, value);
				Max = Mathf.Max(Max, value);
			}
		}
	}
}
