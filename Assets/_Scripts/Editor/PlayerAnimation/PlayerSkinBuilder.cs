using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Player skins: a body prefab (PlayerAnimator + WeaponHandIK on another Humanoid model) that a level puts on the
	/// player instead of the scene's Body (LevelConfig.PlayerBody → Player.SetBody). Everything tuned on the scene's Body
	/// (controller, weapon pose, IK, kicks) is copied from it, so re-run the menu after retuning the player.
	/// See Docs/PlayerAnimation.md.
	/// </summary>
	public static class PlayerSkinBuilder
	{
		private const string Log = "[PlayerSkin]";
		private const string ScenePath = "Assets/Scenes/SampleScene.unity";
		private const string Folder = "Assets/_Prefabs/Player";
		// Ray in the winter uniform: the SoldierUCP_Survivor body with the head of the cutscene Ray (ArtSource/Models/RayHead/build.py).
		private const string SoldierFolder = "Assets/Model/Ray_Winter", SoldierName = "Ray_Winter";
		private const string SoldierModel = SoldierFolder + "/" + SoldierName + ".fbx";
		public const string SoldierPrefab = Folder + "/PlayerBody_Soldier.prefab";
		private const string RightHandBone = "mixamorig:RightHand";

		[MenuItem("Tools/Crowds/Content/Build Player Skins")]
		public static void Build()
		{
			if (AssetImporter.GetAtPath(SoldierModel) == null)
			{
				Debug.LogError($"{Log} No model {SoldierModel}.");
				return;
			}
			if (PlayerModelPipeline.SetupModel(SoldierModel, AllySoldierBuilder.SetupMaterial(SoldierFolder, SoldierName)) == null)
				return;
			var prefab = BuildSkin(SoldierModel, SoldierPrefab);
			if (prefab == null)
				return;
			var winter = AssetDatabase.LoadAssetAtPath<LevelConfig>(WinterLevelBuilder.ConfigPath);
			if (winter != null)
			{
				var so = new SerializedObject(winter);
				so.FindProperty("_playerBody").objectReferenceValue = prefab;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(winter);
			}
			WinterLevelBuilder.UseWinterHero();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Done: {SoldierPrefab}{(winter != null ? $", set on {winter.name}" : "")}.");
		}

		private static PlayerAnimator BuildSkin(string modelPath, string prefabPath)
		{
			var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
			if (model == null)
			{
				Debug.LogError($"{Log} No model {modelPath}.");
				return null;
			}
			if (!AssetDatabase.IsValidFolder(Folder))
				AssetDatabase.CreateFolder("Assets/_Prefabs", "Player");

			// A preview scene: neither the open scenes nor SampleScene change.
			var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
			try
			{
				var player = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Player>(true)).FirstOrDefault();
				var source = player != null ? player.BodyAnimator : null;
				if (source == null)
				{
					Debug.LogError($"{Log} No player body in {ScenePath}.");
					return null;
				}

				var body = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
				var t = body.transform;
				t.SetParent(player.transform, false);
				body.name = System.IO.Path.GetFileNameWithoutExtension(prefabPath);
				foreach (var x in body.GetComponentsInChildren<Transform>(true))
					x.gameObject.layer = source.gameObject.layer;

				// Same height and the same soles as the scene's body (bind pose of both).
				t.SetLocalPositionAndRotation(source.transform.localPosition, source.transform.localRotation);
				t.localScale = Vector3.one;
				Bounds want = BodyBounds(source.gameObject), have = BodyBounds(body);
				t.localScale = Vector3.one * (want.size.y / have.size.y);
				t.position += Vector3.up * (want.min.y - BodyBounds(body).min.y);

				var animator = body.GetComponent<Animator>();
				var sourceAnimator = source.Animator != null ? source.Animator : source.GetComponent<Animator>();
				animator.runtimeAnimatorController = sourceAnimator.runtimeAnimatorController;
				animator.applyRootMotion = false;
				animator.cullingMode = sourceAnimator.cullingMode;

				var view = body.AddComponent<PlayerAnimator>();
				EditorUtility.CopySerialized(source, view);
				var so = new SerializedObject(view);
				so.FindProperty("_animator").objectReferenceValue = animator;
				so.FindProperty("_weaponBone").objectReferenceValue =
					body.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == RightHandBone);

				var sourceIk = source.GetComponent<WeaponHandIK>();
				if (sourceIk != null)
				{
					var ik = body.AddComponent<WeaponHandIK>();
					EditorUtility.CopySerialized(sourceIk, ik);
					var iso = new SerializedObject(ik);
					iso.FindProperty("_animator").objectReferenceValue = animator;
					iso.ApplyModifiedPropertiesWithoutUndo();
					so.FindProperty("_leftHandIK").objectReferenceValue = ik;
				}
				so.ApplyModifiedPropertiesWithoutUndo();

				// Detach keeping the pose relative to the player: Instantiate(prefab, player) restores it.
				Vector3 pos = t.localPosition, scale = t.localScale;
				var rot = t.localRotation;
				t.SetParent(null, false);
				t.SetLocalPositionAndRotation(pos, rot);
				t.localScale = scale;

				var saved = PrefabUtility.SaveAsPrefabAsset(body, prefabPath, out bool ok);
				Debug.Log($"{Log} {prefabPath}: y {pos.y:F3}, scale {scale.x:F3}, source y {source.transform.localPosition.y:F3} scale {source.transform.localScale.x:F3}, height {want.size.y:F3}, soles {want.min.y - player.transform.position.y:F3}, model height {have.size.y:F3}.");
				Object.DestroyImmediate(body);
				if (!ok)
				{
					Debug.LogError($"{Log} Failed to save {prefabPath}.");
					return null;
				}
				return saved.GetComponent<PlayerAnimator>();
			}
			finally
			{
				EditorSceneManager.ClosePreviewScene(scene);
			}
		}

		// Real vertices of the bind pose: the renderer's own bounds are loose.
		private static Bounds BodyBounds(GameObject go)
		{
			var b = new Bounds();
			bool first = true;
			var mesh = new Mesh();
			foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
			{
				r.BakeMesh(mesh, true);
				foreach (var v in mesh.vertices)
				{
					var w = r.transform.TransformPoint(v);
					if (first) b = new Bounds(w, Vector3.zero);
					else b.Encapsulate(w);
					first = false;
				}
			}
			Object.DestroyImmediate(mesh);
			return b;
		}
	}
}
