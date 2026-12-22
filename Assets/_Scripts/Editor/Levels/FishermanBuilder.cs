using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Content ▸ Build Fisherman NPC: the bitten man of the "Колонна" level (Assets/Model/Fisherman, Mixamo rig) →
	/// material, Generic clips, controller (jog, idle, wave, fall) and <c>_Prefabs/Npc/Fisherman.prefab</c>. He has no death clip of his
	/// own: the soldier's one is moved to his rig (<see cref="MobClipRetargeter"/>). Moved about by <see cref="ConvoyTraffic"/>.
	/// </summary>
	public static class FishermanBuilder
	{
		private const string Folder = "Assets/Model/Fisherman/", Model = Folder + "Fisherman_Atlas_TPose.fbx", Atlas = Folder + "Fisherman_Atlas.png";
		private const string Soldier = "Assets/Model/SoldierUCP/Animations/";
		private const string ControllerPath = "Assets/_Animations/Npc/Fisherman.controller", FallPath = "Assets/_Animations/Npc/Fisherman_Fall.anim";
		public const string PrefabPath = "Assets/_Prefabs/Npc/Fisherman.prefab";
		private const float Height = 1.78f, JogRate = 1.8f; // the clip is nearly a walk, he is in a hurry

		[MenuItem("Tools/Crowds/Content/Build Fisherman NPC")]
		public static void Build()
		{
			MobModelPipeline.SetupModel(Model, SkinMaterial());
			var jog = MobModelPipeline.SetupClip(Folder + "Injured Jog.fbx", "Fisherman_Jog", true, false, Model);
			var idle = MobModelPipeline.SetupClip(Folder + "Injured Idle.fbx", "Fisherman_Idle", true, false, Model);
			var wave = MobModelPipeline.SetupClip(Folder + "Waving.fbx", "Fisherman_Wave", true, false, Model);
			if (jog == null || idle == null || wave == null)
				return;
			if (!AssetDatabase.IsValidFolder("Assets/_Animations/Npc"))
				AssetDatabase.CreateFolder("Assets/_Animations", "Npc");
			var fall = MobClipRetargeter.Retarget(Soldier + "SoldierUCP.fbx", Soldier + "SoldierUCP@Death From Front Headshot.fbx", Model, FallPath);
			if (fall == null)
				return;

			var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
			if (controller == null)
				controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
			var machine = controller.layers[0].stateMachine;
			foreach (var s in machine.states)
				machine.RemoveState(s.state);
			foreach (var (name, clip) in new[] { ("idle", idle), ("jog", jog), ("wave", wave), ("fall", fall) })
				{
				var state = machine.AddState(name);
				state.motion = clip;
				state.speed = name == "jog" ? JogRate : 1f;
			}
			EditorUtility.SetDirty(controller);

			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
			try
			{
				go.name = "Fisherman";
				var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
				go.transform.localScale = Vector3.one * (Height / skin.bounds.size.y);
				skin.updateWhenOffscreen = true; // he ends up on the ground, far from the bind pose
				var animator = go.TryGetComponent<Animator>(out var a) ? a : go.AddComponent<Animator>();
				animator.runtimeAnimatorController = controller;
				animator.applyRootMotion = false;
				animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
				PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
				Debug.Log($"[Fisherman] {PrefabPath}: scale {go.transform.localScale.x:0.000}, {skin.sharedMesh.triangles.Length / 3} tris; " +
				          $"jog {jog.length:0.00} s; idle {idle.length:0.00}, wave {wave.length:0.00}, fall {fall.length:0.00} s.");
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
			AssetDatabase.SaveAssets();
		}

		/// <summary>The ground speed of the jog state (the clip is made in place): how fast the planted, i.e. the lower foot goes back under the prefab, m/s.</summary>
		internal static float JogSpeed()
		{
			var clip = AssetDatabase.LoadAllAssetsAtPath(Folder + "Injured Jog.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
			var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
			try
			{
				var bones = go.GetComponentsInChildren<Transform>();
				var toes = new[] { "LeftToeBase", "RightToeBase" }.Select(n => bones.First(t => t.name.EndsWith(n))).ToArray();
				const float step = 1f / 60f;
				var speeds = new System.Collections.Generic.List<float>();
				for (float t = 0f; t + step < clip.length; t += step)
				{
					clip.SampleAnimation(go, t);
					var before = toes.Select(x => x.position).ToArray();
					clip.SampleAnimation(go, t + step);
					int low = before[0].y < before[1].y ? 0 : 1;
					speeds.Add(-Vector3.Dot(toes[low].position - before[low], go.transform.forward) / step);
				}
				speeds.Sort();
				float speed = speeds[speeds.Count / 2];
				Debug.Log($"[Fisherman] Jog: {speed:0.00} m/s ({speeds[speeds.Count / 4]:0.00}..{speeds[speeds.Count * 3 / 4]:0.00}).");
				return speed * JogRate;
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
		}

		private static Material SkinMaterial()
		{
			var texture = (TextureImporter)AssetImporter.GetAtPath(Atlas);
			if (texture.maxTextureSize != 1024)
			{
				texture.maxTextureSize = 1024; // a small figure seen from above
				texture.SaveAndReimport();
			}
			const string path = Folder + "Fisherman.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
				AssetDatabase.CreateAsset(m, path);
			}
			m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas));
			m.SetColor("_BaseColor", Color.white);
			m.SetFloat("_Smoothness", 0.1f);
			EditorUtility.SetDirty(m);
			return m;
		}
	}
}
