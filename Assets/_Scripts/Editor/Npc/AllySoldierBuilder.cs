using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Builds the allied soldier NPC — Tools ▸ Crowds ▸ Content ▸ Build Ally Soldier. Safe to re-run. Source: Assets/Model/SoldierUCP
	/// (Mixamo FBX with skin + animation FBXs in Animations/).
	///  1. URP Lit material from SoldierUCP_BaseColor / _Normal; the model as Humanoid; every used clip as Humanoid.
	///  2. Assets/_Animations/Npc/AllySoldier.controller. Base layer: Locomotion_Rifle (aim + strafe, like the player) ⇄
	///     Locomotion_Low (calm: Rifle Idle / Rifle Idle 2 standing), two deaths. UpperBody layer (the player's mask):
	///     Aim / Fire / Reload / Hit + Low (the idle's arms: gun lowered — the pack has no lowered-gun run).
	///  3. Assets/_Data/Weapons/AllyAR.asset — the soldiers' own copy of ARConfig (created once, then yours to tune).
	///  4. Assets/_Prefabs/Npc/AllySoldier.prefab + AllySoldier_Survivor / AllySoldier_NoHelmet.prefab (the skins).
	/// See Docs/AllySoldierFeature.md.
	/// </summary>
	public static class AllySoldierBuilder
	{
		private const string Log = "[AllySoldier]";
		private const string ModelFolder = "Assets/Model/SoldierUCP";
		private const string ClipFolder = ModelFolder + "/Animations";
		private const string ModelPath = ClipFolder + "/SoldierUCP.fbx";
		private const string ControllerPath = "Assets/_Animations/Npc/AllySoldier.controller";
		private const string MaskPath = "Assets/_Animations/Player/PlayerUpperBody.mask";
		private const string ArPath = "Assets/_Data/Weapons/ARConfig.asset";
		private const string GunPath = "Assets/_Data/Weapons/AllyAR.asset";
		internal const string PrefabPath = "Assets/_Prefabs/Npc/AllySoldier.prefab";

		// Skins without the helmet (ArtSource/Models/SoldierNoHelmet/build.py), same rig and clips:
		// the player's Survivor head and the SurvivorUCP head.
		private static readonly (string model, string prefab)[] Skins =
		{
			("SoldierUCP_Survivor", "Assets/_Prefabs/Npc/AllySoldier_Survivor.prefab"),
			("SoldierUCP_NoHelmet", "Assets/_Prefabs/Npc/AllySoldier_NoHelmet.prefab"),
		};

		private const float TargetHeight = 2f;      // = the player's body
		internal const float RunClipSpeed = 3.45f;   // m/s of "rifle run" at that height
		private const string RightHandBone = "mixamorig:RightHand";

		private enum Kind { Loop, Once, Fall }

		/// <summary>A clip set up by Build Ally Soldier, by its file name; null = not built.</summary>
		internal static AnimationClip ReadyClip(string file) => AssetDatabase.LoadAllAssetsAtPath($"{ClipFolder}/{file}.fbx").OfType<AnimationClip>()
			.FirstOrDefault(c => c.name == "Ally_" + file.Replace("SoldierUCP@", ""));

		// File (without .fbx) → how it is imported.
		private static readonly (string file, Kind kind)[] Files =
		{
			("SoldierUCP@Rifle Idle", Kind.Loop), ("SoldierUCP@Rifle Idle2", Kind.Loop), ("rifle aiming idle", Kind.Loop),
			("rifle run", Kind.Loop), ("run backwards", Kind.Loop), ("strafe (2)", Kind.Loop), ("strafe", Kind.Loop),
			("firing rifle", Kind.Once), ("hit reaction", Kind.Once), ("reloading", Kind.Once),
			("SoldierUCP@Death From Front Headshot", Kind.Fall), ("SoldierUCP@Death From The Back", Kind.Fall),
		};

		[MenuItem("Tools/Crowds/Content/Build Ally Soldier")]
		public static void Build()
		{
			if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
			{
				Debug.LogError($"{Log} {ModelPath} not found.");
				return;
			}
			var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
			if (mask == null)
			{
				Debug.LogError($"{Log} {MaskPath} not found (Create Player Animator Controller).");
				return;
			}
			try
			{
				EditorUtility.DisplayProgressBar("Ally soldier", "Model", 0.1f);
				var avatar = PlayerModelPipeline.SetupModel(ModelPath, SetupMaterial(ModelFolder, "SoldierUCP"));
				if (avatar == null)
					return;
				var clips = new Dictionary<string, AnimationClip>();
				for (int i = 0; i < Files.Length; i++)
				{
					EditorUtility.DisplayProgressBar("Ally soldier", Files[i].file, 0.2f + 0.6f * i / Files.Length);
					var clip = SetupClip(Files[i].file, Files[i].kind, avatar);
					if (clip == null)
						return;
					clips[Files[i].file] = clip;
				}
				EditorUtility.DisplayProgressBar("Ally soldier", "Prefab", 0.9f);
				var controller = BuildController(clips, mask);
				var gun = SetupGun();
				float reload = clips["reloading"].length;
				BuildPrefab(ModelPath, PrefabPath, controller, avatar, gun, reload);
				foreach (var (model, prefab) in Skins)
				{
					string folder = $"Assets/Model/{model}", path = $"{folder}/{model}.fbx";
					if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
						continue;
					var skinAvatar = PlayerModelPipeline.SetupModel(path, SetupMaterial(folder, model));
					if (skinAvatar != null)
						BuildPrefab(path, prefab, controller, skinAvatar, gun, reload);
				}
				AssetDatabase.SaveAssets();
				Debug.Log($"{Log} Done: {PrefabPath} and {Skins.Length} skins.");
			}
			finally
			{
				EditorUtility.ClearProgressBar();
			}
		}

		// ------------------------------------------------------------------ art

		internal static Material SetupMaterial(string folder, string name)
		{
			string basePath = $"{folder}/{name}_BaseColor.jpg", normalPath = $"{folder}/{name}_Normal.png";
			if (AssetImporter.GetAtPath(normalPath) is TextureImporter ni && ni.textureType != TextureImporterType.NormalMap)
			{
				ni.textureType = TextureImporterType.NormalMap;
				ni.SaveAndReimport();
			}
			string path = $"{folder}/{name}.mat";
			var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (mat == null)
			{
				mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
				AssetDatabase.CreateAsset(mat, path);
			}
			var color = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath);
			if (color == null)
				Debug.LogWarning($"{Log} {basePath} not found.");
			mat.SetTexture("_BaseMap", color);
			mat.SetColor("_BaseColor", Color.white);
			var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
			if (normal != null)
			{
				mat.SetTexture("_BumpMap", normal);
				mat.EnableKeyword("_NORMALMAP");
			}
			mat.SetFloat("_Smoothness", 0.2f);
			mat.SetFloat("_Metallic", 0f);
			EditorUtility.SetDirty(mat);
			return mat;
		}

		/// <summary>The upper body of a calm soldier, also on the move (state Low): the gun lowered in both hands, and its mask. For Ray in the diner intro.</summary>
		internal static (AnimationClip clip, AvatarMask mask) LowReady() => (
			AssetDatabase.LoadAllAssetsAtPath($"{ClipFolder}/SoldierUCP@Rifle Idle.fbx").OfType<AnimationClip>().First(c => c.name == "Ally_Rifle Idle"),
			AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath));

		// Same import as the player's clips (PlayerModelPipeline.SetupClips): the code moves the body, so horizontal motion
		// is extracted and discarded — except a death, whose fall stays in the pose.
		private static AnimationClip SetupClip(string file, Kind kind, Avatar avatar)
		{
			string path = $"{ClipFolder}/{file}.fbx";
			if (AssetImporter.GetAtPath(path) is not ModelImporter imp)
			{
				Debug.LogError($"{Log} {path} not found.");
				return null;
			}
			var modelImp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
			imp.animationType = ModelImporterAnimationType.Human;
			imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
			imp.sourceAvatar = avatar;
			imp.materialImportMode = ModelImporterMaterialImportMode.None;
			imp.useFileScale = modelImp.useFileScale;
			imp.globalScale = modelImp.globalScale;
			imp.importAnimation = true;
			var take = imp.defaultClipAnimations.FirstOrDefault();
			if (take == null)
			{
				Debug.LogError($"{Log} No animation take in {path}.");
				return null;
			}
			string name = "Ally_" + file.Replace("SoldierUCP@", "");
			imp.clipAnimations = new[]
			{
				new ModelImporterClipAnimation
				{
					name = name, takeName = take.takeName, firstFrame = take.firstFrame, lastFrame = take.lastFrame,
					loopTime = kind == Kind.Loop, loopPose = kind == Kind.Loop,
					lockRootRotation = true, keepOriginalOrientation = true,
					lockRootHeightY = true, keepOriginalPositionY = true,
					lockRootPositionXZ = kind == Kind.Fall, keepOriginalPositionXZ = true,
				},
			};
			imp.SaveAndReimport();
			var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
			if (clip == null)
				Debug.LogError($"{Log} Clip '{name}' not found in {path} after import.");
			return clip;
		}

		private static GunConfig SetupGun()
		{
			var gun = AssetDatabase.LoadAssetAtPath<GunConfig>(GunPath);
			if (gun != null)
				return gun;
			if (!AssetDatabase.CopyAsset(ArPath, GunPath))
			{
				Debug.LogError($"{Log} Can't copy {ArPath}.");
				return null;
			}
			gun = AssetDatabase.LoadAssetAtPath<GunConfig>(GunPath);
			var so = new SerializedObject(gun);
			so.FindProperty("_id").stringValue = "AllyAR";
			so.FindProperty("_bulletDamage").floatValue = 30f; // two rounds per fast zombie: the player stays the main gun
			so.FindProperty("_fireRate").floatValue = 0.12f;
			so.FindProperty("_accuracy").floatValue = 0.95f;
			so.ApplyModifiedPropertiesWithoutUndo();
			return gun;
		}

		// ------------------------------------------------------------------ a soldier of the scenery

		internal const string PatrolPath = "Assets/_Prefabs/Npc/PatrolSoldier.prefab";
		private const float PatrolRate = 1.6f; // the clip is a stroll
		private const string PatrolController = "Assets/_Animations/Npc/PatrolSoldier.controller";

		/// <summary>
		/// The same soldier without the companion (AllySystem, navigation, health bar): four plain states (idle, walk, aim, fire)
		/// and a layer with the idle's arms over them, the gun lowered, for whoever moves him (ConvoyTraffic turns it off for the shot). Returns the ground speed of his walk, m/s.
		/// </summary>
		internal static float BuildPatrol()
		{
			var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().First();
			var walk = SetupClip("walking", Kind.Loop, avatar);
			AnimationClip Ready(string file) => AssetDatabase.LoadAllAssetsAtPath($"{ClipFolder}/{file}.fbx").OfType<AnimationClip>()
				.First(c => c.name == "Ally_" + file.Replace("SoldierUCP@", ""));
			var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(PatrolController);
			if (c == null)
				c = AnimatorController.CreateAnimatorControllerAtPath(PatrolController);
			var machine = c.layers[0].stateMachine;
			foreach (var s in machine.states)
				machine.RemoveState(s.state);
			foreach (var (name, clip) in new[] { ("idle", Ready("SoldierUCP@Rifle Idle")), ("walk", walk), ("aim", Ready("rifle aiming idle")), ("fire", Ready("firing rifle")) })
			{
				var state = machine.AddState(name);
				state.motion = clip;
				state.speed = name == "walk" ? PatrolRate : 1f;
			}
			if (c.layers.Length < 2)
				c.AddLayer("LowArms");
			var layers = c.layers;
			layers[1].avatarMask = LowReady().mask;
			layers[1].defaultWeight = 1f;
			c.layers = layers;
			var arms = c.layers[1].stateMachine;
			foreach (var s in arms.states)
				arms.RemoveState(s.state);
			arms.AddState("low").motion = LowReady().clip;
			EditorUtility.SetDirty(c);

			var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
			try
			{
				PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
				root.name = "PatrolSoldier";
				Object.DestroyImmediate(root.GetComponent<AllySoldier>());
				Object.DestroyImmediate(root.GetComponent<NavMeshAgent>());
				Object.DestroyImmediate(root.GetComponentInChildren<AllyIndicator>(true).gameObject);
				var view = root.GetComponentInChildren<PlayerAnimator>();
				view.Animator.runtimeAnimatorController = c;
				var so = new SerializedObject(view);
				Strings(so.FindProperty("_freeBarrelStates"), "idle", "walk");
				so.ApplyModifiedPropertiesWithoutUndo();
				so = new SerializedObject(root.GetComponentInChildren<WeaponHandIK>());
				so.FindProperty("_stateLayer").stringValue = "";
				so.ApplyModifiedPropertiesWithoutUndo();
				float speed = PatrolRate * CutsceneCharacters.Stride(view.gameObject, walk, new List<float>());
				Ready("SoldierUCP@Rifle Idle").SampleAnimation(view.gameObject, 0f);
				PrefabUtility.SaveAsPrefabAsset(root, PatrolPath);
				Debug.Log($"{Log} {PatrolPath}: walk {speed:0.00} m/s.");
				return speed;
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		// ------------------------------------------------------------------ controller

		private static AnimatorController BuildController(Dictionary<string, AnimationClip> clips, AvatarMask mask)
		{
			// Rebuilt in place: deleting the asset nulls the live references to it, and that null then gets saved into
			// level prefabs as an override (soldiers in T-pose).
			var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
			if (c == null)
				c = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
			else
			{
				c.layers = System.Array.Empty<AnimatorControllerLayer>();
				c.parameters = System.Array.Empty<AnimatorControllerParameter>();
				foreach (var part in AssetDatabase.LoadAllAssetsAtPath(ControllerPath))
					if (part != null && part != c)
						Object.DestroyImmediate(part, true);
				c.AddLayer("Base Layer");
			}
			void Param(string name, AnimatorControllerParameterType type, float value = 0f) =>
				c.AddParameter(new AnimatorControllerParameter { name = name, type = type, defaultFloat = value });
			Param(PlayerAnimator.MoveXParam, AnimatorControllerParameterType.Float);
			Param(PlayerAnimator.MoveYParam, AnimatorControllerParameterType.Float);
			Param(PlayerAnimator.MoveSpeedParam, AnimatorControllerParameterType.Float, 1f);
			Param(PlayerAnimator.FireParam, AnimatorControllerParameterType.Trigger);
			Param(PlayerAnimator.IsReloadingParam, AnimatorControllerParameterType.Bool);
			Param(PlayerAnimator.ReloadSpeedParam, AnimatorControllerParameterType.Float, 1f);
			Param(PlayerAnimator.HitParam, AnimatorControllerParameterType.Trigger);
			Param(PlayerAnimator.IsDeadParam, AnimatorControllerParameterType.Bool);
			// On by default: calm before AllySystem starts too (the loading screen).
			c.AddParameter(new AnimatorControllerParameter { name = AllySoldier.LowReadyParam, type = AnimatorControllerParameterType.Bool, defaultBool = true });
			Param(AllySoldier.IdleVariantParam, AnimatorControllerParameterType.Float);
			Param(AllySoldier.DeathVariantParam, AnimatorControllerParameterType.Int);

			// --- base layer
			var sm = c.layers[0].stateMachine;
			var rifle = Locomotion(c, "Locomotion_Rifle", clips, calm: false);
			var low = Locomotion(c, "Locomotion_Low", clips, calm: true);
			sm.defaultState = low;
			On(low.AddTransition(rifle), 0.2f, AnimatorConditionMode.IfNot, AllySoldier.LowReadyParam);
			On(rifle.AddTransition(low), 0.3f, AnimatorConditionMode.If, AllySoldier.LowReadyParam);
			var deaths = new[] { "SoldierUCP@Death From Front Headshot", "SoldierUCP@Death From The Back" };
			for (int i = 0; i < deaths.Length; i++)
			{
				var death = sm.AddState($"Death_{i}", new Vector3(650, 60 + i * 80));
				death.motion = clips[deaths[i]];
				var t = sm.AddAnyStateTransition(death);
				t.canTransitionToSelf = false;
				On(t, 0.1f, AnimatorConditionMode.If, PlayerAnimator.IsDeadParam);
				t.AddCondition(AnimatorConditionMode.Equals, i, AllySoldier.DeathVariantParam);
			}

			// --- upper body
			c.AddLayer(PlayerAnimator.UpperBodyLayer);
			var layers = c.layers;
			layers[1].avatarMask = mask;
			layers[1].defaultWeight = 1f;
			c.layers = layers;
			var up = c.layers[1].stateMachine;
			AnimatorState State(string name, string clip, int x, int y)
			{
				var s = up.AddState(name, new Vector3(x, y));
				s.motion = clips[clip];
				return s;
			}
			var lowArms = State("Low", "SoldierUCP@Rifle Idle", 300, 0);
			var aim = State("Aim_Rifle", "rifle aiming idle", 300, 100);
			var fire = State("Fire_Rifle", "firing rifle", 600, 60);
			var reload = State("Reload_Rifle", "reloading", 600, 140);
			var hit = State("Hit_Rifle", "hit reaction", 600, 220);
			reload.speedParameter = PlayerAnimator.ReloadSpeedParam;
			reload.speedParameterActive = true;
			up.defaultState = lowArms;

			On(lowArms.AddTransition(aim), 0.2f, AnimatorConditionMode.IfNot, AllySoldier.LowReadyParam);
			On(aim.AddTransition(fire), 0.05f, AnimatorConditionMode.If, PlayerAnimator.FireParam);
			On(fire.AddTransition(fire), 0.02f, AnimatorConditionMode.If, PlayerAnimator.FireParam);
			foreach (var from in new[] { aim, fire, lowArms })
				On(from.AddTransition(reload), 0.1f, AnimatorConditionMode.If, PlayerAnimator.IsReloadingParam);
			On(reload.AddTransition(aim), 0.15f, AnimatorConditionMode.IfNot, PlayerAnimator.IsReloadingParam);
			On(aim.AddTransition(hit), 0.05f, AnimatorConditionMode.If, PlayerAnimator.HitParam);
			On(aim.AddTransition(lowArms), 0.3f, AnimatorConditionMode.If, AllySoldier.LowReadyParam);
			foreach (var from in new[] { fire, hit })
			{
				var back = from.AddTransition(aim);
				back.hasExitTime = true;
				back.exitTime = 0.9f;
				back.duration = 0.1f;
			}
			EditorUtility.SetDirty(c);
			return c;
		}

		// 2D strafe tree: standing in the centre (aim pose, or the calm idles), running around it.
		private static AnimatorState Locomotion(AnimatorController c, string name, Dictionary<string, AnimationClip> clips, bool calm)
		{
			var state = c.CreateBlendTreeInController(name, out var tree, 0);
			tree.blendType = BlendTreeType.FreeformDirectional2D;
			tree.blendParameter = PlayerAnimator.MoveXParam;
			tree.blendParameterY = PlayerAnimator.MoveYParam;
			if (calm)
			{
				var idles = tree.CreateBlendTreeChild(Vector2.zero);
				idles.name = "Idles";
				idles.blendType = BlendTreeType.Simple1D;
				idles.blendParameter = AllySoldier.IdleVariantParam;
				idles.useAutomaticThresholds = false;
				idles.AddChild(clips["SoldierUCP@Rifle Idle"], 0f);
				idles.AddChild(clips["SoldierUCP@Rifle Idle2"], 1f);
			}
			else
				tree.AddChild(clips["rifle aiming idle"], Vector2.zero);
			tree.AddChild(clips["rifle run"], new Vector2(0, 1));
			tree.AddChild(clips["run backwards"], new Vector2(0, -1));
			tree.AddChild(clips["strafe (2)"], new Vector2(-1, 0));
			tree.AddChild(clips["strafe"], new Vector2(1, 0));
			state.speedParameter = PlayerAnimator.MoveSpeedParam;
			state.speedParameterActive = true;
			return state;
		}

		private static void On(AnimatorStateTransition t, float duration, AnimatorConditionMode mode, string param)
		{
			t.hasExitTime = false;
			t.duration = duration;
			t.AddCondition(mode, 0, param);
		}

		// ------------------------------------------------------------------ prefab

		private static void BuildPrefab(string modelPath, string prefabPath, AnimatorController controller, Avatar avatar, GunConfig gun, float reloadLength)
		{
			var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
			try
			{
				Assemble(root, modelPath, controller, avatar, gun, reloadLength);
				PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool ok);
				if (!ok)
					Debug.LogError($"{Log} Failed to save {prefabPath}");
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		/// <summary>The soldier's parts on an empty root: body with the gun hand and IK, agent, AllySoldier, indicator. Also the base of the liquidators.</summary>
		internal static void Assemble(GameObject root, string modelPath, AnimatorController controller, Avatar avatar, GunConfig gun, float reloadLength)
		{
			var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath), root.transform);
			body.name = "Body";
			var bounds = Bounds(body);
			body.transform.localScale = Vector3.one * (TargetHeight / Mathf.Max(0.01f, bounds.size.y));
			bounds = Bounds(body);
			body.transform.position += Vector3.up * -bounds.min.y;

			var animator = body.GetComponent<Animator>();
			if (animator == null)
				animator = body.AddComponent<Animator>();
			animator.runtimeAnimatorController = controller;
			animator.avatar = avatar;
			animator.applyRootMotion = false;
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // the muzzle must be right off screen too

			var view = body.AddComponent<PlayerAnimator>();
			var ik = body.AddComponent<WeaponHandIK>();
			var hand = body.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == RightHandBone);
			if (hand == null)
				Debug.LogError($"{Log} Bone '{RightHandBone}' not found — no gun.");

			var so = new SerializedObject(ik);
			so.FindProperty("_animator").objectReferenceValue = animator;
			so.FindProperty("_stateLayer").stringValue = PlayerAnimator.UpperBodyLayer;
			Strings(so.FindProperty("_disabledStates"), "Reload_Rifle", "Death_0", "Death_1");
			so.ApplyModifiedPropertiesWithoutUndo();

			so = new SerializedObject(view);
			so.FindProperty("_animator").objectReferenceValue = animator;
			so.FindProperty("_weaponBone").objectReferenceValue = hand;
			so.FindProperty("_leftHandIK").objectReferenceValue = ik;
			so.FindProperty("_runClipSpeed").floatValue = RunClipSpeed;
			so.FindProperty("_rifleReloadClipLength").floatValue = reloadLength;
			// The gun's pose in a Mixamo right hand, as tuned on the player.
			so.FindProperty("_weaponLocalPosition").vector3Value = new Vector3(-0.0035f, 0.05f, -0.0025f);
			so.FindProperty("_weaponLocalEuler").vector3Value = new Vector3(274.91122f, 234.86006f, 224.41472f);
			Strings(so.FindProperty("_freeBarrelStates"), "Low", "Reload_Rifle", "Death_0", "Death_1");
			so.ApplyModifiedPropertiesWithoutUndo();

			var agent = root.AddComponent<NavMeshAgent>();
			agent.radius = 0.4f;
			agent.height = TargetHeight;
			agent.acceleration = 14f;
			agent.angularSpeed = 0f;
			agent.stoppingDistance = 0.1f;
			agent.autoBraking = false;
			agent.avoidancePriority = 60; // gives way to the player and the mobs (50)
			agent.enabled = false;        // AllySystem enables it on the baked navmesh

			var soldier = root.AddComponent<AllySoldier>();
			so = new SerializedObject(soldier);
			so.FindProperty("_body").objectReferenceValue = view;
			so.FindProperty("_agent").objectReferenceValue = agent;
			so.FindProperty("_gun").objectReferenceValue = gun;
			so.FindProperty("_indicator").objectReferenceValue = BuildIndicator(root.transform);
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		// The arrow and the health bar over the head (AllyIndicator).
		internal static AllyIndicator BuildIndicator(Transform parent)
		{
			const string barPath = "Assets/_Prefabs/HealthBarMesh.prefab", arrowPath = "Assets/_Materials/Fx/AllyArrow.mat";
			var material = AssetDatabase.LoadAssetAtPath<Material>(arrowPath);
			if (material == null)
			{
				material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
				AssetDatabase.CreateAsset(material, arrowPath);
			}
			material.SetColor("_BaseColor", NeonPalette.Cyan);
			EditorUtility.SetDirty(material);

			var indicator = new GameObject("Indicator").AddComponent<AllyIndicator>();
			indicator.transform.SetParent(parent, false);
			indicator.transform.localPosition = Vector3.up * (TargetHeight + 0.4f);

			var barObject = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(barPath), indicator.transform);
			var bar = barObject.GetComponent<Scene.UI.MeshHealthBar>();
			var so = new SerializedObject(bar);
			so.FindProperty("_hideWhenFull").boolValue = false;
			so.FindProperty("_referenceHealth").floatValue = 300f; // the soldier's: 1 m wide
			so.FindProperty("_gradient").gradientValue = new Gradient
			{
				colorKeys = new[] { new GradientColorKey(NeonPalette.Pink, 0f), new GradientColorKey(NeonPalette.Pink, 0.25f),
					new GradientColorKey(NeonPalette.Cyan, 0.45f), new GradientColorKey(NeonPalette.Cyan, 1f) },
				alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) },
			};
			so.ApplyModifiedPropertiesWithoutUndo();

			var arrow = new GameObject("Arrow");
			arrow.transform.SetParent(indicator.transform, false);
			arrow.transform.localPosition = Vector3.up * 0.35f;
			arrow.transform.localScale = new Vector3(0.38f, 0.28f, 1f);
			var filter = arrow.AddComponent<MeshFilter>();
			var renderer = arrow.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = material;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;

			so = new SerializedObject(indicator);
			so.FindProperty("_bar").objectReferenceValue = bar;
			so.FindProperty("_arrow").objectReferenceValue = filter;
			so.ApplyModifiedPropertiesWithoutUndo();
			return indicator;
		}

		private static void Strings(SerializedProperty list, params string[] values)
		{
			list.arraySize = values.Length;
			for (int i = 0; i < values.Length; i++)
				list.GetArrayElementAtIndex(i).stringValue = values[i];
		}

		private static Bounds Bounds(GameObject go)
		{
			var renderers = go.GetComponentsInChildren<Renderer>(true);
			if (renderers.Length == 0)
				return new Bounds(go.transform.position, Vector3.one);
			var b = renderers[0].bounds;
			foreach (var r in renderers)
				b.Encapsulate(r.bounds);
			return b;
		}
	}
}
