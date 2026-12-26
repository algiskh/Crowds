using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Builds the liquidators of the T-013 probe — Tools ▸ Crowds ▸ Content ▸ Build Liquidator (after Build Ally Soldier).
	/// Source: Assets/Model/Liquidator (M-01 in Docs/ModelOrders.html: Liquidator.fbx rigged by Mixamo, its clip packs, textures
	/// of ArtSource/make_liquidator_textures.py).
	///  1. Liquidator.mat / Liquidator_Night.mat (the visor of the emission map, brighter on dark levels), Humanoid model and clips.
	///  2. Assets/_Animations/Npc/Liquidator.controller — a copy of AllySoldier.controller with its own legs: walk and run in
	///     eight directions (Pro Rifle Pack), Crouch, six deaths; the arms (aim, fire, reload, hit) stay the soldier's + Throw.
	///  3. Assets/_Data/Weapons/LiquidatorAR.asset — a copy of AllyAR, weaker and slower bullets (made once, then yours).
	///     + Sprint, a flight for the scenes.
	///  4. Assets/_Prefabs/Npc/Liquidator.prefab — the soldier's parts (AllySoldierBuilder.Assemble) without AllySoldier/indicator
	///     + Mob (capsule collider on the gunner's layer, the gunner's health bar) + Liquidator view.
	///     Body, accessories and gun are baked into one skinned mesh (LiquidatorBaker).
	///  5. Assets/_Data/Mobs/Liquidator.asset — LiquidatorConfig (health, loot of the gunner, keep the body).
	/// The gunner and the sniper (T-024) are the same body with their own gun, prefab, config and MobConfig.Tint until the
	/// accessories (M-02) are made: LiquidatorGunner (LiquidatorMG), LiquidatorSniper (LiquidatorRifle, laser = a LineRenderer).
	/// Safe to re-run. See Docs/LiquidatorFeature.md.
	/// </summary>
	public static class LiquidatorBuilder
	{
		private const string Log = "[LiquidatorBuilder]";
		private const string AllyControllerPath = "Assets/_Animations/Npc/AllySoldier.controller";
		internal const string ControllerPath = "Assets/_Animations/Npc/Liquidator.controller";
		private const string TossPath = "Assets/Model/Survivor/Common/Toss Grenade.fbx";
		private const string GunnerPrefabPath = "Assets/_Prefabs/Mobs/Gunner.prefab";
		private const string GunnerConfigPath = "Assets/_Data/Mobs/GunnerMob.asset";
		private const string GrenadierConfigPath = "Assets/_Data/Mobs/GrenadierMobConfig.asset";
		private const string AllyGunPath = "Assets/_Data/Weapons/AllyAR.asset";
		internal const string GunPath = "Assets/_Data/Weapons/LiquidatorAR.asset";
		internal const string PrefabPath = "Assets/_Prefabs/Npc/Liquidator.prefab";
		internal const string ConfigPath = "Assets/_Data/Mobs/Liquidator.asset";

		private const string ModelFolder = "Assets/Model/Liquidator";
		private const string ModelPath = ModelFolder + "/Liquidator.fbx";
		private const string RiflePack = ModelFolder + "/Pro Rifle Pack/";
		private const string LaserMatPath = ModelFolder + "/Liquidator_Laser.mat";
		private const string ReloadPath = "Assets/Model/SoldierUCP/Animations/reloading.fbx";
		private const float NightVisor = 3f; // × the emission map; the phones have no bloom, the colour alone must read
		private const string MachineGunPath = "Assets/_Data/Weapons/MachineGunConfig.asset";
		private const string RiflePath = "Assets/_Data/Weapons/RifleConfig.asset";
		private const string GunnerGunPath = "Assets/_Data/Weapons/LiquidatorMG.asset";
		private const string SniperGunPath = "Assets/_Data/Weapons/LiquidatorRifle.asset";
		private const string GunnerLiquidatorPrefabPath = "Assets/_Prefabs/Npc/LiquidatorGunner.prefab";
		private const string SniperPrefabPath = "Assets/_Prefabs/Npc/LiquidatorSniper.prefab";
		internal const string GunnerLiquidatorConfigPath = "Assets/_Data/Mobs/LiquidatorGunner.asset";
		internal const string SniperConfigPath = "Assets/_Data/Mobs/LiquidatorSniper.asset";

		private enum Kind { Loop, Once, Fall }

		// Metres per second of the pack's clips on the 1.8 m model; the body is scaled to 2 m.
		private const float WalkSpeed = 2.03f * 2f / 1.8f, RunSpeed = 5.07f * 2f / 1.8f;
		private static readonly (string name, float x, float y)[] Directions =
		{
			("forward", 0f, 1f), ("forward right", 1f, 1f), ("right", 1f, 0f), ("backward right", 1f, -1f),
			("backward", 0f, -1f), ("backward left", -1f, -1f), ("left", -1f, 0f), ("forward left", -1f, 1f),
		};
		private const float CrouchSpeed = 2.15f;
		private const float SprintSpeed = 7.25f * 2f / 1.8f; // "sprint forward", the same measure as RunSpeed
		private const string CrouchClip = RiflePack + "idle crouching.fbx";
		// In the order of Liquidator's death variants.
		private static readonly string[] Deaths =
		{
			"death from front headshot", "death from the back", "death from the front", "death from right",
			"death from back headshot", "death crouching headshot front",
		};
		// Not used by the fighters yet: imported on this skeleton for the cutscenes.
		private static readonly (string file, Kind kind)[] CutsceneClips =
		{
			("Liquidator@Button Pushing", Kind.Once), ("Liquidator@Working On Device", Kind.Loop),
			("Liquidator@Run And Throw Grenade", Kind.Once), ("Driving", Kind.Loop), ("Shooter Pack/walking", Kind.Loop),
			("Shooter Pack/start walking", Kind.Once), ("Shooter Pack/stop walking", Kind.Once), ("Shooter Pack/walking to dying", Kind.Fall),
		};

		[MenuItem("Tools/Crowds/Content/Build Liquidator")]
		public static void Build()
		{
			var avatar = PlayerModelPipeline.SetupModel(ModelPath, SkinMaterial("Liquidator", 1f));
			if (avatar == null)
				return;
			foreach (var (file, kind) in CutsceneClips)
				Import($"{ModelFolder}/{file}.fbx", kind, avatar);
			var controller = BuildController(avatar);
			if (controller == null)
				return;
			// 7 damage: the player has 100, a whole burst hurts, one shot doesn't. 22 m/s: visible tracers, a step aside dodges them.
			var gun = SetupGun(AllyGunPath, GunPath, "LiquidatorAR", 7f, 22f, 0.13f, 0.9f, 1.5f);
			var mg = SetupGun(MachineGunPath, GunnerGunPath, "LiquidatorMG", 6f, 24f, 0.1f, 0.93f, 1.4f);
			// After every hit the player is untouchable for 0.4 s (a rule for crowds of zombies): it would swallow most of a burst.
			foreach (var one in new[] { gun, mg, AssetDatabase.LoadAssetAtPath<GunConfig>(SniperGunPath) })
			{
				if (one == null)
					continue;
				var oneSo = new SerializedObject(one);
				oneSo.FindProperty("_ignoresInvulnerability").boolValue = true;
				oneSo.FindProperty("_bulletColor").colorValue = new Color(1f, 0.1f, 0.1f, 1f); // red tracers like the zombie gunner's: whatever is red flies at the player
				oneSo.ApplyModifiedPropertiesWithoutUndo();
			}
			if (mg != null)
			{
				var mgSo = new SerializedObject(mg);
				mgSo.FindProperty("_fireSoundId").stringValue = CombatSoundSetup.MachineGunShot;
				mgSo.ApplyModifiedPropertiesWithoutUndo();
			}
			// The damage is LiquidatorConfig.DamageShare of the player's health, not the gun's.
			var rifle = SetupGun(RiflePath, SniperGunPath, "LiquidatorRifle", 80f, 80f, 0.7f, 1f, 1f);
			if (gun == null || mg == null || rifle == null)
				return;
			// The body, the role's gear and the gun become one mesh, one atlas serves all three.
			var baker = new LiquidatorBaker(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh,
				SkinMaterial("Liquidator", 1f), LiquidatorGearBuilder.Material(), new[] { gun, mg, rifle }, NightVisor);
			var prefab = BuildPrefab(controller, avatar, PrefabPath, "Liquidator", LiquidatorRole.Rifleman, gun, baker);
			var gunner = BuildPrefab(controller, avatar, GunnerLiquidatorPrefabPath, "LiquidatorGunner", LiquidatorRole.Gunner, mg, baker);
			var sniper = BuildPrefab(controller, avatar, SniperPrefabPath, "LiquidatorSniper", LiquidatorRole.Sniper, rifle, baker);
			if (prefab == null || gunner == null || sniper == null)
				return;
			BuildConfig(ConfigPath, "Liquidator", prefab, gun, LiquidatorRole.Rifleman, 420f, 1f, true, Color.white); // six AR hits (70)
			SetupGunner(BuildConfig(GunnerLiquidatorConfigPath, "LiquidatorGunner", gunner, mg, LiquidatorRole.Gunner, 1200f, 1.12f, false, Color.white));
			SetupSniper(BuildConfig(SniperConfigPath, "LiquidatorSniper", sniper, rifle, LiquidatorRole.Sniper, 280f, 1f, false, Color.white));
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Done: {ConfigPath}, {GunnerLiquidatorConfigPath}, {SniperConfigPath}.");
		}

		/// <summary>The clips on the model, four moments from the front and the side → Temp/Previews/Cutscene_Actors_Liquidator.png.</summary>
		[MenuItem("Tools/Crowds/Debug/Render Liquidator Sheet")]
		public static void RenderSheet() => CutsceneCharacters.Sheet(ModelPath,
			new[] { CrouchClip, RiflePack + "walk crouching backward.fbx", RiflePack + "walk forward.fbx", RiflePack + "run forward.fbx", RiflePack + "run left.fbx" }
				.Concat(Deaths.Select(d => $"{RiflePack}{d}.fbx"))
				.Concat(CutsceneClips.Select(c => $"{ModelFolder}/{c.file}.fbx")).Select(Clip).Where(c => c != null).ToArray());

		/// <summary>The three roles in their accessories, crouched, walking, running and falling → Temp/Previews/LiquidatorGear.png.</summary>
		[MenuItem("Tools/Crowds/Debug/Render Liquidator Gear")]
		public static void RenderGear() => LiquidatorGearBuilder.Sheet(new[] { PrefabPath, GunnerLiquidatorPrefabPath, SniperPrefabPath },
			new[] { RiflePack + "walk forward.fbx", CrouchClip, $"{RiflePack}{Deaths[1]}.fbx" }.Select(Clip).Where(c => c != null).ToArray(),
			"Temp/Previews/LiquidatorGear.png");

		// ------------------------------------------------------------------ controller

		private static AnimationClip Clip(string path)
		{
			var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
				.FirstOrDefault(c => !c.name.StartsWith("__preview__"));
			if (clip == null)
				Debug.LogError($"{Log} No clip in {path}.");
			return clip;
		}

		// Same import as the soldier's clips (AllySoldierBuilder.SetupClip): the code moves the body, only a fall moves by itself.
		private static AnimationClip Import(string path, Kind kind, Avatar avatar)
		{
			if (AssetImporter.GetAtPath(path) is not ModelImporter imp)
			{
				Debug.LogError($"{Log} {path} not found.");
				return null;
			}
			imp.animationType = ModelImporterAnimationType.Human;
			imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
			imp.sourceAvatar = avatar;
			imp.materialImportMode = ModelImporterMaterialImportMode.None;
			imp.importAnimation = true;
			var take = imp.defaultClipAnimations.FirstOrDefault();
			if (take == null)
			{
				Debug.LogError($"{Log} No animation take in {path}.");
				return null;
			}
			imp.clipAnimations = new[]
			{
				new ModelImporterClipAnimation
				{
					name = "Liq_" + System.IO.Path.GetFileNameWithoutExtension(path).Replace("Liquidator@", ""),
					takeName = take.takeName, firstFrame = take.firstFrame, lastFrame = take.lastFrame,
					loopTime = kind == Kind.Loop, loopPose = kind == Kind.Loop,
					lockRootRotation = true, keepOriginalOrientation = true,
					lockRootHeightY = true, keepOriginalPositionY = true,
					lockRootPositionXZ = kind == Kind.Fall, keepOriginalPositionXZ = true,
				},
			};
			imp.SaveAndReimport();
			return Clip(path);
		}

		private static AnimatorState Find(AnimatorStateMachine machine, string name) =>
			machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);

		private static AnimatorController BuildController(Avatar avatar)
		{
			var kneel = Import(CrouchClip, Kind.Loop, avatar);
			var toss = Clip(TossPath);
			if (kneel == null || toss == null)
				return null;
			if (AssetDatabase.LoadAssetAtPath<AnimatorController>(AllyControllerPath) == null)
			{
				Debug.LogError($"{Log} {AllyControllerPath} not found: run Tools ▸ Crowds ▸ Content ▸ Build Ally Soldier first.");
				return null;
			}
			// Over the old file: the guid stays, the actors standing in the levels (Roll Call, "Пит-стоп") keep their controller.
			AssetDatabase.SaveAssets();
			System.IO.File.Copy(AllyControllerPath, ControllerPath, true);
			AssetDatabase.ImportAsset(ControllerPath, ImportAssetOptions.ForceUpdate);
			var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
			if (c.parameters.All(p => p.name != Liquidator.CrouchParam))
				c.AddParameter(Liquidator.CrouchParam, AnimatorControllerParameterType.Bool);
			if (c.parameters.All(p => p.name != Liquidator.SprintParam))
				c.AddParameter(Liquidator.SprintParam, AnimatorControllerParameterType.Bool);
			if (c.parameters.All(p => p.name != PlayerAnimator.ThrowParam))
				c.AddParameter(PlayerAnimator.ThrowParam, AnimatorControllerParameterType.Trigger);

			var layers = c.layers;
			var baseMachine = layers[0].stateMachine;
			var rifle = Find(baseMachine, "Locomotion_Rifle");
			var low = Find(baseMachine, "Locomotion_Low");
			if (rifle == null)
			{
				Debug.LogError($"{Log} Locomotion_Rifle not found in {ControllerPath}.");
				return null;
			}
			var crouch = baseMachine.AddState("Crouch");
			foreach (var from in new[] { rifle, low })
			{
				if (from == null)
					continue;
				var down = from.AddTransition(crouch);
				down.hasExitTime = false;
				down.duration = 0.2f;
				down.AddCondition(AnimatorConditionMode.If, 0f, Liquidator.CrouchParam);
			}
			var up = crouch.AddTransition(rifle);
			up.hasExitTime = false;
			up.duration = 0.2f;
			up.AddCondition(AnimatorConditionMode.IfNot, 0f, Liquidator.CrouchParam);
			// Legs: the soldier's aim pose in the middle, a ring of walks and a ring of runs around it, in m/s.
			var tree = (BlendTree)rifle.motion;
			var idle = tree.children[0].motion;
			tree.children = System.Array.Empty<ChildMotion>();
			tree.AddChild(idle, Vector2.zero);
			foreach (var (gait, speed) in new[] { ("walk", WalkSpeed), ("run", RunSpeed) })
				foreach (var (name, x, y) in Directions)
				{
					var clip = Import($"{RiflePack}{gait} {name}.fbx", Kind.Loop, avatar);
					if (clip == null)
						return null;
					tree.AddChild(clip, new Vector2(x, y).normalized * speed);
				}
			rifle.speedParameterActive = false;

			// Crouched: the same directions on bent knees (the short way back into cover).
			var low2 = new BlendTree
			{
				name = "Crouch", hideFlags = HideFlags.HideInHierarchy, blendType = tree.blendType,
				blendParameter = tree.blendParameter, blendParameterY = tree.blendParameterY,
			};
			AssetDatabase.AddObjectToAsset(low2, c);
			low2.AddChild(kneel, Vector2.zero);
			foreach (var (name, x, y) in Directions)
			{
				var clip = Import($"{RiflePack}walk crouching {name}.fbx", Kind.Loop, avatar);
				if (clip == null)
					return null;
				low2.AddChild(clip, new Vector2(x, y).normalized * CrouchSpeed);
			}
			crouch.motion = low2;

			// Flight in a scene: the whole body from one clip (Liquidator.SetSprint fades the arms' layer out).
			var flight = Import(RiflePack + "sprint forward.fbx", Kind.Loop, avatar);
			if (flight == null)
				return null;
			var sprint = baseMachine.AddState("Sprint");
			sprint.motion = flight;
			sprint.speed = AllySoldierBuilder.RunClipSpeed / SprintSpeed; // MoveSpeed = m/s ÷ RunClipSpeed
			sprint.speedParameter = PlayerAnimator.MoveSpeedParam;
			sprint.speedParameterActive = true;
			foreach (var from in new[] { rifle, low })
			{
				if (from == null)
					continue;
				var go = from.AddTransition(sprint);
				go.hasExitTime = false;
				go.duration = 0.15f;
				go.AddCondition(AnimatorConditionMode.If, 0f, Liquidator.SprintParam);
			}
			var stop = sprint.AddTransition(low != null ? low : rifle);
			stop.hasExitTime = false;
			stop.duration = 0.2f;
			stop.AddCondition(AnimatorConditionMode.IfNot, 0f, Liquidator.SprintParam);

			for (int i = 0; i < Deaths.Length; i++)
			{
				var clip = Import($"{RiflePack}{Deaths[i]}.fbx", Kind.Fall, avatar);
				if (clip == null)
					return null;
				var death = Find(baseMachine, $"Death_{i}");
				if (death == null)
				{
					death = baseMachine.AddState($"Death_{i}");
					var fall = baseMachine.AddAnyStateTransition(death);
					fall.canTransitionToSelf = false;
					fall.hasExitTime = false;
					fall.duration = 0.1f;
					fall.AddCondition(AnimatorConditionMode.If, 0f, PlayerAnimator.IsDeadParam);
					fall.AddCondition(AnimatorConditionMode.Equals, i, Liquidator.DeathVariantParam);
				}
				death.motion = clip;
			}

			var upper = layers.FirstOrDefault(l => l.name == PlayerAnimator.UpperBodyLayer);
			if (upper != null)
			{
				var aim = Find(upper.stateMachine, "Aim_Rifle") ?? upper.stateMachine.defaultState;
				var toss2 = upper.stateMachine.AddState("Throw");
				toss2.motion = toss;
				var any = upper.stateMachine.AddAnyStateTransition(toss2);
				any.hasExitTime = false;
				any.duration = 0.1f;
				any.canTransitionToSelf = false;
				any.AddCondition(AnimatorConditionMode.If, 0f, PlayerAnimator.ThrowParam);
				var back = toss2.AddTransition(aim);
				back.hasExitTime = true;
				back.exitTime = 0.85f;
				back.duration = 0.15f;
			}
			EditorUtility.SetDirty(c);
			AssetDatabase.SaveAssets();
			return c;
		}

		// ------------------------------------------------------------------ art, gun

		// The suit; the visor glows by the emission map (its border runs across triangles, so it is no second material).
		private static Material SkinMaterial(string name, float visor)
		{
			string path = $"{ModelFolder}/{name}.mat";
			var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (mat == null)
			{
				mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
				AssetDatabase.CreateAsset(mat, path);
			}
			mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{ModelFolder}/Liquidator_BaseColor.jpg"));
			mat.SetColor("_BaseColor", Color.white);
			mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{ModelFolder}/Liquidator_Emission.png"));
			mat.SetColor("_EmissionColor", new Color(visor, visor, visor, 1f));
			mat.EnableKeyword("_EMISSION");
			mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
			mat.SetFloat("_Smoothness", 0.2f);
			mat.SetFloat("_Metallic", 0f);
			EditorUtility.SetDirty(mat);
			return mat;
		}

		// Opaque unlit red, brighter than 1 for the bloom.
		private static Material LaserMaterial()
		{
			var mat = AssetDatabase.LoadAssetAtPath<Material>(LaserMatPath);
			if (mat == null)
			{
				mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
				AssetDatabase.CreateAsset(mat, LaserMatPath);
			}
			mat.SetColor("_BaseColor", new Color(3f, 0.08f, 0.05f));
			EditorUtility.SetDirty(mat);
			return mat;
		}

		// A weaker copy of an existing gun, made once: tune the asset afterwards.
		private static GunConfig SetupGun(string from, string path, string id, float damage, float speed, float rate, float accuracy, float life)
		{
			var gun = AssetDatabase.LoadAssetAtPath<GunConfig>(path);
			if (gun != null)
				return gun;
			if (!AssetDatabase.CopyAsset(from, path))
			{
				Debug.LogError($"{Log} Can't copy {from} (Build Ally Soldier makes AllyAR).");
				return null;
			}
			gun = AssetDatabase.LoadAssetAtPath<GunConfig>(path);
			var so = new SerializedObject(gun);
			so.FindProperty("_id").stringValue = id;
			so.FindProperty("_bulletDamage").floatValue = damage;
			so.FindProperty("_bulletSpeed").floatValue = speed;
			so.FindProperty("_fireRate").floatValue = rate;
			so.FindProperty("_accuracy").floatValue = accuracy;
			so.FindProperty("_bulletLifeTime").floatValue = life;
			so.FindProperty("_pierceCount").intValue = 0;
			so.FindProperty("_pierceBloodTrail").boolValue = false;
			so.ApplyModifiedPropertiesWithoutUndo();
			return gun;
		}

		// ------------------------------------------------------------------ prefab, config

		private static GameObject BuildPrefab(AnimatorController controller, Avatar avatar, string path, string name, LiquidatorRole role,
			GunConfig gun, LiquidatorBaker baker)
		{
			var gunner = AssetDatabase.LoadAssetAtPath<GameObject>(GunnerPrefabPath);
			var gunnerMob = gunner != null ? gunner.GetComponent<Mob>() : null;
			var reload = Clip(ReloadPath);
			if (gunnerMob == null || reload == null)
			{
				Debug.LogError($"{Log} Needs {GunnerPrefabPath} and {ReloadPath}.");
				return null;
			}
			var root = new GameObject(name);
			try
			{
				AllySoldierBuilder.Assemble(root, ModelPath, controller, avatar, null, reload.length);
				Object.DestroyImmediate(root.GetComponent<AllySoldier>());
				var indicator = root.GetComponentInChildren<AllyIndicator>(true);
				if (indicator != null)
					Object.DestroyImmediate(indicator.gameObject);

				var body = root.GetComponentInChildren<PlayerAnimator>();
				LiquidatorGearBuilder.Dress(body.transform, ModelPath, role);

				var agent = root.GetComponent<NavMeshAgent>();
				agent.enabled = false;

				// Mob parts: the gunner's collider layer (bullets find mobs by it) and its health bar.
				root.layer = gunnerMob.Collider != null ? gunnerMob.Collider.gameObject.layer : gunner.layer;
				if (!root.TryGetComponent<CapsuleCollider>(out var capsule))
					capsule = root.AddComponent<CapsuleCollider>();
				capsule.direction = 1;
				capsule.radius = 0.4f;
				capsule.height = 2f;
				capsule.center = new Vector3(0f, 1f, 0f);
				capsule.isTrigger = gunnerMob.Collider != null && gunnerMob.Collider.isTrigger;

				var barSource = gunnerMob.ValueBar as Component;
				Component bar = null;
				if (barSource != null)
				{
					var barGo = Object.Instantiate(barSource.gameObject, root.transform);
					barGo.name = barSource.gameObject.name;
					barGo.transform.localPosition = gunner.transform.InverseTransformPoint(barSource.transform.position);
					barGo.transform.localRotation = Quaternion.Inverse(gunner.transform.rotation) * barSource.transform.rotation;
					bar = barGo.GetComponent(barSource.GetType());
				}
				else
					Debug.LogWarning($"{Log} The gunner has no health bar: the liquidator has none either.");

				var mob = root.AddComponent<Mob>();
				var so = new SerializedObject(mob);
				so.FindProperty("_valueBar").objectReferenceValue = bar;
				so.FindProperty("_collider").objectReferenceValue = capsule;
				so.ApplyModifiedPropertiesWithoutUndo();

				var view = root.AddComponent<Liquidator>();
				so = new SerializedObject(view);
				so.FindProperty("_body").objectReferenceValue = body;
				so.FindProperty("_agent").objectReferenceValue = agent;
				so.FindProperty("_collider").objectReferenceValue = capsule;
				so.FindProperty("_skin").objectReferenceValue = body.GetComponentInChildren<SkinnedMeshRenderer>();
				so.FindProperty("_nightMaterial").objectReferenceValue = baker.Night;
				so.FindProperty("_visorGlow").objectReferenceValue = LiquidatorGearBuilder.Visor(body.transform, ModelPath, GlowMaterial(), role == LiquidatorRole.Sniper);
				if (role == LiquidatorRole.Sniper)
					so.FindProperty("_laser").objectReferenceValue = AddLaser(root.transform);
				so.ApplyModifiedPropertiesWithoutUndo();
				baker.Bake(body, gun, name);

				var saved = PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
				if (!ok)
					Debug.LogError($"{Log} Failed to save {path}.");
				return saved;
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		private static Material GlowMaterial()
		{
			const string path = ModelFolder + "/Liquidator_VisorGlow.mat";
			var shader = Shader.Find("Crowds/Visor Glow");
			var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (mat != null && mat.shader == shader)
				return mat; // tuned by hand
			if (mat != null)
				AssetDatabase.DeleteAsset(path);
			mat = new Material(shader);
			AssetDatabase.CreateAsset(mat, path);
			return mat;
		}

		private static LineRenderer AddLaser(Transform root)
		{
			var go = new GameObject("Laser");
			go.transform.SetParent(root, false);
			var line = go.AddComponent<LineRenderer>();
			line.sharedMaterial = LaserMaterial();
			line.useWorldSpace = true;
			line.positionCount = 2;
			line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			line.receiveShadows = false;
			line.enabled = false;
			return line;
		}

		private static LiquidatorConfig BuildConfig(string path, string id, GameObject prefab, GunConfig gun, LiquidatorRole role,
			float health, float scale, bool grenades, Color tint)
		{
			var config = KeyLevelBuilder.LoadOrCreate<LiquidatorConfig>(path);
			var so = new SerializedObject(config);
			var gunner = AssetDatabase.LoadAssetAtPath<MobConfig>(GunnerConfigPath);
			var grenadier = AssetDatabase.LoadAssetAtPath<GrenadierMobConfig>(GrenadierConfigPath);
			so.FindProperty("_id").stringValue = id;
			so.FindProperty("_role").enumValueIndex = (int)role;
			so.FindProperty("_health").floatValue = health;
			so.FindProperty("_speed").floatValue = 4.2f;
			so.FindProperty("_damage").floatValue = 0f;
			so.FindProperty("_collisionRadius").floatValue = 0.5f;
			so.FindProperty("_hitCooldown").floatValue = 1f;
			so.FindProperty("_rushRange").floatValue = 16f;
			so.FindProperty("_prefab").objectReferenceValue = prefab.GetComponent<Mob>();
			so.FindProperty("_deathEffectId").stringValue = "blood";
			so.FindProperty("_tint").colorValue = tint;
			so.FindProperty("_scale").floatValue = scale;
			so.FindProperty("_deathAnimationTime").floatValue = 3f;
			so.FindProperty("_keepBody").boolValue = true;
			if (gunner != null)
			{
				var from = new SerializedObject(gunner);
				so.CopyFromSerializedProperty(from.FindProperty("_possibleLoots"));
				so.FindProperty("_targetType").intValue = from.FindProperty("_targetType").intValue;
			}
			so.FindProperty("_gun").objectReferenceValue = gun;
			if (!grenades)
				so.FindProperty("_grenade").objectReferenceValue = null;
			else if (grenadier != null)
				so.FindProperty("_grenade").objectReferenceValue = new SerializedObject(grenadier).FindProperty("_grenadeConfig").objectReferenceValue;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			return config;
		}

		private static void SetupGunner(LiquidatorConfig config)
		{
			var so = new SerializedObject(config);
			so.FindProperty("_speed").floatValue = 2.2f;
			so.FindProperty("_runSpeed").floatValue = 2.2f;
			so.FindProperty("_peekSpeed").floatValue = 1.6f;
			so.FindProperty("_preferredRange").floatValue = 13f;
			so.FindProperty("_fireRange").floatValue = 22f;
			so.FindProperty("_minRange").floatValue = 4f;
			so.FindProperty("_coverWait").vector2Value = new Vector2(0.4f, 0.9f);
			so.FindProperty("_burst").vector2IntValue = new Vector2Int(12, 15);
			so.FindProperty("_burstPause").floatValue = 1f;
			so.FindProperty("_suppressTime").floatValue = 5f;
			so.FindProperty("_rushRange").floatValue = 20f;
			so.FindProperty("_rushAimTime").floatValue = 0.45f;
			so.FindProperty("_edgeBursts").intValue = 2;
			so.FindProperty("_aimTime").floatValue = 0.8f;
			so.FindProperty("_extraSpread").floatValue = 2f;
			so.FindProperty("_turnSpeed").floatValue = 110f; // running sideways close to him outruns the burst
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		private static void SetupSniper(LiquidatorConfig config)
		{
			var so = new SerializedObject(config);
			so.FindProperty("_fireRange").floatValue = 34f;
			so.FindProperty("_preferredRange").floatValue = 34f;
			// Auto-aim reaches 14 m: he runs away only closer than that, so a phone player gets to shoot him first.
			so.FindProperty("_minRange").floatValue = 9f;
			so.FindProperty("_coverWait").vector2Value = new Vector2(0.6f, 1.2f);
			so.FindProperty("_aimTime").floatValue = 1.1f;
			so.FindProperty("_extraSpread").floatValue = 0f;
			so.FindProperty("_rushRange").floatValue = 18f;
			so.FindProperty("_rushAimTime").floatValue = 0.6f;
			so.ApplyModifiedPropertiesWithoutUndo();
		}
	}
}
