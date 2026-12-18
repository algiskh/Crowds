using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Characters of the cutscenes — Tools ▸ Crowds ▸ Content ▸ Build Cutscene Characters: import settings of their models
	/// and clips + <c>_Prefabs/Npc/Ray.prefab</c> (the player's model, Humanoid, clips in Survivor/Cutscene),
	/// <c>_Prefabs/Npc/RayHome.prefab</c> (Ray at home, his own model: ArtSource/Mixamo/SurvivorHome.fbx, plays Ray's clips) and
	/// <c>_Prefabs/Npc/Bob.prefab</c> (the living Bob, Generic, Assets/Model/BigBob), <c>_Prefabs/Npc/Jody.prefab</c> (Humanoid, Assets/Model/Jody) and
	/// <c>_Prefabs/Npc/Hale.prefab</c> (Humanoid, Assets/Model/Hale). Safe to re-run. Docs/CutsceneFeature.md.
	/// </summary>
	public static class CutsceneCharacters
	{
		internal const string RayPrefab = "Assets/_Prefabs/Npc/Ray.prefab", RayHomePrefab = "Assets/_Prefabs/Npc/RayHome.prefab",
			BobPrefab = "Assets/_Prefabs/Npc/Bob.prefab", JodyPrefab = "Assets/_Prefabs/Npc/Jody.prefab", HalePrefab = "Assets/_Prefabs/Npc/Hale.prefab";
		private const string RayModel = "Assets/Model/Survivor/survivor_boy_5k.fbx", RayClips = "Assets/Model/Survivor/Cutscene/";
		private const string RayHomeFolder = "Assets/Model/SurvivorHome/", RayHomeModel = RayHomeFolder + "SurvivorHome.fbx";
		private const string BobFolder = "Assets/Model/BigBob/", BobModel = BobFolder + "BigBob.fbx";
		private const float RayHeight = 1.72f, BobHeight = 1.9f, JodyHeight = 1.68f, HaleHeight = 1.86f;
		internal const string JodyFolder = "Assets/Model/Jody/", JodyModel = JodyFolder + "Jody.fbx";
		internal const string HaleFolder = "Assets/Model/Hale/", HaleModel = HaleFolder + "Hale.fbx";

		/// <summary>Where the checks write: Unity empties Temp on quit, so a batch run passes another folder in CROWDS_OUT.</summary>
		internal static string OutDir => System.Environment.GetEnvironmentVariable("CROWDS_OUT") ?? "Temp/Previews";

		[MenuItem("Tools/Crowds/Content/Build Cutscene Characters")]
		public static void Build()
		{
			var avatar = AssetDatabase.LoadAllAssetsAtPath(RayModel).OfType<Avatar>().First();
			var sit = HumanClip(RayClips + "Male Sitting Pose.fbx", "Ray_Sit", avatar, false);
			HumanClip(RayClips + "Male Sitting Pose facepalm.fbx", "Ray_SitFacepalm", avatar, false);
			HumanClip(RayClips + "Talking On A Cell Phone.fbx", "Ray_Phone", avatar, true);
			HumanClip(RayClips + "Standing Arguing.fbx", "Ray_Argue", avatar, true);
			HumanClip(RayClips + "Standing Talking.fbx", "Ray_Talk", null, false); // exported for Bob: his proportions
			RelaxedWalk(HumanClip(RayClips + "Strut Walking.fbx", "Ray_Strut", null, true));
			SavePrefab(RayModel, RayPrefab, RayHeight, sit);
			ImportRayHome();
			var homeSkin = SkinMaterial(RayHomeFolder + "SurvivorHomeMaterial.mat",
				"Assets/Model/Survivor/survivor_boy_5kMaterial.mat", RayHomeFolder + "SurvivorHome_BaseColor.jpg", RayHomeFolder + "SurvivorHome_Normal.png");
			homeSkin.SetFloat("_EnvironmentReflections", 0f); // the sky would tint his shadow side green in the dark room
			homeSkin.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
			SavePrefab(RayHomeModel, RayHomePrefab, RayHeight, sit, homeSkin);

			MobModelPipeline.SetupModel(BobModel, BobMaterial());
			var idle = MobModelPipeline.SetupClip(BobFolder + "BigBob@Idle.fbx", "Bob_Idle", true, false, BobModel);
			MobModelPipeline.SetupClip(BobFolder + "BigBob@Talking.fbx", "Bob_Talking", true, false, BobModel);
			MobModelPipeline.SetupClip(BobFolder + "BigBob@Pointing.fbx", "Bob_Pointing", false, false, BobModel);
			MobModelPipeline.SetupClip(BobFolder + "BigBob@Angry Point.fbx", "Bob_AngryPoint", false, false, BobModel);
			MobModelPipeline.SetupClip(BobFolder + "BigBob@Kneeling Inspecting.fbx", "Bob_Inspecting", true, false, BobModel);
			SavePrefab(BobModel, BobPrefab, BobHeight, idle);
			BuildJody();
			BuildHale();
			AssetDatabase.SaveAssets();
			Debug.Log("[CutsceneCharacters] Ray (two outfits), Bob, Jody and Hale built.");
		}

		/// <summary>Jody alone: the model's embedded textures unpacked, Humanoid, her own clips, the prefab.</summary>
		[MenuItem("Tools/Crowds/Content/Build Jody")]
		public static void BuildJody() => BuildPerson(JodyFolder, JodyModel, JodyPrefab, JodyHeight, "Jody", JodyClips, "Jody_Idle");

		/// <summary>Hale (Assets/Model/Hale, rigged in Mixamo) the same way: K2 "Ночная смена".</summary>
		[MenuItem("Tools/Crowds/Content/Build Hale")]
		public static void BuildHale() => BuildPerson(HaleFolder, HaleModel, HalePrefab, HaleHeight, "Hale", HaleClips, "Hale_Sit");

		// A Humanoid person of its own model: its textures unpacked from the FBX, the clips "<Name>@<file>.fbx" next to it.
		private static void BuildPerson(string folder, string model, string prefab, float height, string person, (string file, string name, bool loop)[] clips, string rest)
		{
			var imp = (ModelImporter)AssetImporter.GetAtPath(model);
			string textures = folder + "Textures";
			if (!AssetDatabase.IsValidFolder(textures))
			{
				AssetDatabase.CreateFolder(folder.TrimEnd('/'), "Textures");
				imp.ExtractTextures(textures);
				// Inside the FBX they have no extension, and Unity doesn't take such files for pictures.
				foreach (string file in System.IO.Directory.GetFiles(textures).Where(f => System.IO.Path.GetExtension(f).Length == 0))
					System.IO.File.Move(file, file + ".png");
				AssetDatabase.Refresh();
			}
			foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { textures }))
			{
				var t = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
				bool normal = t.assetPath.ToUpperInvariant().Contains("NORMAL");
				imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Texture2D), System.IO.Path.GetFileNameWithoutExtension(t.assetPath)),
					AssetDatabase.LoadAssetAtPath<Texture2D>(t.assetPath));
				if (t.maxTextureSize <= 1024 && normal == (t.textureType == TextureImporterType.NormalMap))
					continue;
				t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
				t.maxTextureSize = 1024;
				t.SaveAndReimport();
			}
			if (imp.animationType != ModelImporterAnimationType.Human || imp.importAnimation)
			{
				imp.animationType = ModelImporterAnimationType.Human;
				imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
				imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
				imp.importAnimation = false;
			}
			imp.SaveAndReimport();
			var avatar = AssetDatabase.LoadAllAssetsAtPath(model).OfType<Avatar>().First();
			foreach (var (file, name, loop) in clips)
				HumanClip($"{folder}{person}@{file}.fbx", name, avatar, loop, model);
			var first = clips.First(c => c.name == rest);
			SavePrefab(model, prefab, height, Clip($"{folder}{person}@{first.file}.fbx", rest));
		}

		private static readonly (string file, string name, bool loop)[] HaleClips =
		{
			("Male Sitting Pose", "Hale_Sit", false), ("Male Sitting Pose (1)", "Hale_SitBack", false), ("Walking", "Hale_Walk", true),
			("Injured Walking", "Hale_InjuredWalk", true),
		};

		internal static AnimationClip Hale(string name) => Clip($"{HaleFolder}Hale@{HaleClips.First(c => c.name == name).file}.fbx", name);

		private static readonly (string file, string name, bool loop)[] JodyClips =
		{
			("Idle", "Jody_Idle", true), ("Rifle Aiming Idle", "Jody_Aim", true), ("Walk", "Jody_Walk", true), ("Kiss", "Jody_Kiss", false),
			("Dwarf Idle", "Jody_IdleTough", true), ("Yawn", "Jody_Yawn", false), ("Rummaging", "Jody_Rummage", true), ("Running Tired", "Jody_Run", true),
			("Kneeling Idle", "Jody_Kneel", true), ("Female Sitting Pose", "Jody_Sit", false), ("Start Walking Backwards", "Jody_StepBack", false),
			("Crawl Backwards", "Jody_Crawl", true), ("Praying", "Jody_Pray", true), ("Rifle Idle", "Jody_RifleIdle", true),
			("Standing Using Touchscreen Tablet", "Jody_Tablet", true),
		};

		/// <summary>Sets up the clips of the list that were added after the prefab was built; the prefab stays as it is.</summary>
		internal static void ImportJodyClips()
		{
			var avatar = AssetDatabase.LoadAllAssetsAtPath(JodyModel).OfType<Avatar>().First();
			foreach (var (file, name, loop) in JodyClips)
				if (Jody(name) == null)
					HumanClip($"{JodyFolder}Jody@{file}.fbx", name, avatar, loop, JodyModel);
		}

		internal static AnimationClip Jody(string name) => Clip($"{JodyFolder}Jody@{JodyClips.First(c => c.name == name).file}.fbx", name);

		internal static AnimationClip Clip(string fbx, string name) =>
			AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);

		internal static AnimationClip Ray(string name) => Clip(RayClips + name switch
		{
			"Ray_Sit" => "Male Sitting Pose.fbx",
			"Ray_SitFacepalm" => "Male Sitting Pose facepalm.fbx",
			"Ray_Phone" => "Talking On A Cell Phone.fbx",
			"Ray_Talk" => "Standing Talking.fbx",
			_ => "Standing Arguing.fbx",
		}, name);

		private const string WalkPath = "Assets/_Animations/Cutscene/Ray_Walk.anim";

		/// <summary>A loose walk in place (<see cref="RelaxedWalk"/>); the game's own walk without a weapon is stiff in a close-up.</summary>
		internal static AnimationClip RayWalk => AssetDatabase.LoadAssetAtPath<AnimationClip>(WalkPath);

		/// <summary>Ray's walk with the shotgun in the diner cutscenes: his walk of the winter intro (PlayerUnarmedBuilder).</summary>
		internal static AnimationClip GunWalk => AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/_Animations/Player/Unarmed_Walk.anim");

		// The fatman's strut on Ray: a real person's walk, its arms held off a big belly. Brought down to the sides.
		private static void RelaxedWalk(AnimationClip strut)
		{
			const float armsDown = -0.6f, armsSwing = 0.5f; // muscle values: how low on average, share of the swing sideways
			const float armsStride = 0.72f; // share of the swing back and forth, of the elbow and of the shoulder's twist
			var clip = new AnimationClip { name = "Ray_Walk", frameRate = strut.frameRate };
			foreach (var binding in AnimationUtility.GetCurveBindings(strut))
			{
				var curve = AnimationUtility.GetEditorCurve(strut, binding);
				string name = binding.propertyName;
				bool down = name is "Left Arm Down-Up" or "Right Arm Down-Up";
				if (down || name is "Left Arm Front-Back" or "Right Arm Front-Back" or "Left Arm Twist In-Out" or "Right Arm Twist In-Out"
					    or "Left Forearm Stretch" or "Right Forearm Stretch")
				{
					var keys = curve.keys;
					float mean = keys.Average(k => k.value), share = down ? armsSwing : armsStride;
					for (int i = 0; i < keys.Length; i++)
					{
						keys[i].value = (down ? armsDown : mean) + (keys[i].value - mean) * share;
						keys[i].inTangent *= share;
						keys[i].outTangent *= share;
					}
					curve.keys = keys;
				}
				AnimationUtility.SetEditorCurve(clip, binding, curve);
			}
			AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(strut));
			var existing = RayWalk;
			if (existing == null)
				AssetDatabase.CreateAsset(clip, WalkPath);
			else
				EditorUtility.CopySerialized(clip, existing);
		}

		/// <summary>Metres per second at which the feet of a walk in place don't slide, and when they land, s of the clip.</summary>
		internal static float Stride(GameObject go, AnimationClip clip, List<float> landings)
		{
			const int n = 60;
			var place = (go.transform.position, go.transform.rotation);
			Transform hips = Bone(go, "Hips"), left = Bone(go, "LeftFoot"), right = Bone(go, "RightFoot");
			var z = new float[2, n];
			var y = new float[2, n];
			Vector3 forward = go.transform.forward;
			for (int i = 0; i < n; i++)
			{
				clip.SampleAnimation(go, clip.length * i / n);
				for (int f = 0; f < 2; f++)
				{
					var foot = f == 0 ? left : right;
					z[f, i] = Vector3.Dot(foot.position - hips.position, forward);
					y[f, i] = foot.position.y - hips.position.y;
				}
			}
			go.transform.SetPositionAndRotation(place.position, place.rotation);
			float way = 0f;
			for (int i = 0; i < n; i++)
			{
				int f = y[0, i] < y[1, i] ? 0 : 1;
				way += Mathf.Max(0f, z[f, i] - z[f, (i + 1) % n]); // the standing foot goes back
			}
			for (int f = 0; f < 2; f++)
				landings.Add(clip.length * Enumerable.Range(0, n).OrderByDescending(i => z[f, i]).First() / n);
			landings.Sort();
			return way / clip.length;
		}

		internal static AnimationClip Bob(string name) => Clip(BobFolder + "BigBob@" + name switch
		{
			"Bob_Idle" => "Idle",
			"Bob_Talking" => "Talking",
			"Bob_Pointing" => "Pointing",
			"Bob_Inspecting" => "Kneeling Inspecting",
			_ => "Angry Point",
		} + ".fbx", name);

		/// <param name="avatar">Null: the clip's own skeleton makes the avatar.</param>
		private static AnimationClip HumanClip(string path, string name, Avatar avatar, bool loop, string like = RayModel)
		{
			var model = (ModelImporter)AssetImporter.GetAtPath(like);
			var imp = (ModelImporter)AssetImporter.GetAtPath(path);
			imp.animationType = ModelImporterAnimationType.Human;
			imp.avatarSetup = avatar != null ? ModelImporterAvatarSetup.CopyFromOther : ModelImporterAvatarSetup.CreateFromThisModel;
			if (avatar != null)
				imp.sourceAvatar = avatar;
			imp.materialImportMode = ModelImporterMaterialImportMode.None;
			imp.useFileScale = model.useFileScale;
			imp.globalScale = model.globalScale;
			var take = imp.defaultClipAnimations[0];
			take.name = name;
			take.loopTime = loop;
			// The whole motion stays in the pose: the actor stands where the scene puts it.
			take.lockRootRotation = take.lockRootHeightY = take.lockRootPositionXZ = true;
			take.keepOriginalOrientation = take.keepOriginalPositionY = take.keepOriginalPositionXZ = true;
			imp.clipAnimations = new[] { take };
			imp.SaveAndReimport();
			var clip = Clip(path, name);
			Debug.Log($"[CutsceneCharacters] {name}: {clip.length:0.00} s, humanoid {clip.isHumanMotion}.");
			return clip;
		}

		// Humanoid with an avatar of its own: the shared clips are retargeted onto it.
		private static void ImportRayHome()
		{
			var imp = (ModelImporter)AssetImporter.GetAtPath(RayHomeModel);
			if (imp.animationType == ModelImporterAnimationType.Human && !imp.importAnimation)
				return;
			imp.animationType = ModelImporterAnimationType.Human;
			imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
			imp.materialImportMode = ModelImporterMaterialImportMode.None;
			imp.importAnimation = false;
			imp.SaveAndReimport();
		}

		private static Material BobMaterial() => SkinMaterial(BobFolder + "BigBobMaterial.mat", "Assets/Model/BigBobZombie/BigBobZombieMaterial.mat",
			BobFolder + "BigBob_BaseColor.jpg", BobFolder + "BigBob_Normal.png");

		private static Material SkinMaterial(string path, string like, string colorPath, string normalPath)
		{
			var normal = (TextureImporter)AssetImporter.GetAtPath(normalPath);
			if (normal.textureType != TextureImporterType.NormalMap)
			{
				normal.textureType = TextureImporterType.NormalMap;
				normal.SaveAndReimport();
			}
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(AssetDatabase.LoadAssetAtPath<Material>(like));
				AssetDatabase.CreateAsset(m, path);
			}
			var color = AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath);
			m.SetTexture("_BaseMap", color);
			m.SetTexture("_MainTex", color);
			m.SetColor("_BaseColor", Color.white);
			m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
			EditorUtility.SetDirty(m);
			return m;
		}

		private static void SavePrefab(string model, string path, float height, AnimationClip clip, Material material = null)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model));
			try
			{
				go.name = System.IO.Path.GetFileNameWithoutExtension(path);
				var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
				if (material != null)
					skin.sharedMaterial = material;
				skin.updateWhenOffscreen = true; // sitting poses leave the bounds of the bind pose
				var mesh = new Mesh();
				skin.BakeMesh(mesh, true);
				float min = float.MaxValue, max = float.MinValue;
				foreach (var v in mesh.vertices)
				{
					float y = skin.transform.TransformPoint(v).y;
					min = Mathf.Min(min, y);
					max = Mathf.Max(max, y);
				}
				Object.DestroyImmediate(mesh);
				go.transform.localScale = Vector3.one * (height / (max - min));
				var animator = go.TryGetComponent<Animator>(out var a) ? a : go.AddComponent<Animator>();
				animator.applyRootMotion = false;
				animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
				var actor = go.AddComponent<CutsceneActor>();
				var so = new SerializedObject(actor);
				so.FindProperty("_chest").objectReferenceValue = Bone(go, "Spine2");
				so.FindProperty("_head").objectReferenceValue = Bone(go, "Head");
				so.FindProperty("_hand").objectReferenceValue = Bone(go, "RightHand");
				so.ApplyModifiedPropertiesWithoutUndo();
				actor.Cues = new[] { new CutsceneActor.Cue { Clip = clip } };
				PrefabUtility.SaveAsPrefabAsset(go, path);
				Debug.Log($"[CutsceneCharacters] {path}: bind height {max - min:0.000}, scale {go.transform.localScale.x:0.000}.");
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
		}

		/// <summary>
		/// A gun carried in the right hand by its forend (WeaponModel.LeftHandTarget): nearly level, the muzzle a little down to the
		/// front, the stock behind the hip, its top outward. Fitted to the hand in <paramref name="pose"/> at <paramref name="time"/>, then rides on it.
		/// </summary>
		internal static GameObject CarryByForend(GameObject owner, GunConfig gun, AnimationClip pose, float time)
		{
			var root = owner.transform;
			Vector3 at = root.position;
			Quaternion turn = root.rotation;
			pose.SampleAnimation(owner, time);
			root.SetPositionAndRotation(at, turn);
			pose.SampleAnimation(owner, time); // the pose again with the root where it stands
			var animator = owner.GetComponentInChildren<Animator>();
			var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
			var finger = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
			Vector3 palm = finger != null ? Vector3.Lerp(hand.position, finger.position, 0.8f) : hand.position + Vector3.down * 0.07f;

			var model = (GameObject)PrefabUtility.InstantiatePrefab(CutsceneWeapons.Model(gun));
			model.transform.localScale = Vector3.one;
			var weapon = model.GetComponent<WeaponModel>();
			Vector3 forend = weapon.LeftHandTarget != null ? model.transform.InverseTransformPoint(weapon.LeftHandTarget.position)
				: new Vector3(0f, 0f, weapon.Muzzle.localPosition.z * 0.6f);
			var barrel = (root.forward * 0.96f - Vector3.up * 0.27f).normalized; // a low carry: nearly level, the stock behind the hip
			var gunTurn = Quaternion.LookRotation(barrel, Vector3.ProjectOnPlane(root.right, barrel));
			model.transform.SetPositionAndRotation(palm - gunTurn * (forend + Vector3.up * 0.02f), gunTurn); // the forend in the fist, a bit under the palm
			model.transform.SetParent(hand, true);
			return model;
		}

		/// <summary>A gun across the back, flat on it: the stock behind the left shoulder, the muzzle down, not past the hip: somebody may walk beside. Call it in the bind pose.</summary>
		internal static GameObject SlingOnBack(GameObject owner, GunConfig gun)
		{
			var root = owner.transform;
			var spine = Bone(owner, "Spine2");
			var model = (GameObject)PrefabUtility.InstantiatePrefab(CutsceneWeapons.Model(gun));
			var bounds = new Bounds();
			foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
			{
				var b = filter.sharedMesh.bounds;
				for (int i = 0; i < 8; i++)
				{
					var at = filter.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
					bounds.Encapsulate(model.transform.InverseTransformPoint(at));
				}
			}
			// How far back the jacket reaches under the gun.
			Vector3 middle = spine.position - root.up * 0.15f - root.right * 0.05f;
			var skin = owner.GetComponentInChildren<SkinnedMeshRenderer>();
			var mesh = new Mesh();
			skin.BakeMesh(mesh, true);
			float back = 0f;
			foreach (var v in mesh.vertices)
			{
				Vector3 from = skin.transform.TransformPoint(v) - middle;
				if (Mathf.Abs(Vector3.Dot(from, root.right)) < 0.15f && Mathf.Abs(Vector3.Dot(from, root.up)) < 0.25f)
					back = Mathf.Max(back, -Vector3.Dot(from, root.forward));
			}
			Object.DestroyImmediate(mesh);
			var turn = Quaternion.LookRotation(root.right * 0.3f - root.up * 0.954f, root.right * 0.954f + root.up * 0.3f);
			model.transform.SetPositionAndRotation(middle - root.forward * (back + bounds.extents.x - 0.03f) - turn * bounds.center, turn);
			model.transform.SetParent(spine, true);
			return model;
		}

		/// <summary>
		/// How <paramref name="owner"/> holds <paramref name="gun"/>, already in the right hand as in the game: a fist round the grip, the left hand
		/// on the forend. Lowered it lies between the hands of <paramref name="idle"/>, aimed (in <paramref name="aim"/>) the chest turns it onto the target.
		/// </summary>
		internal static CutsceneActor.LongGun LongGun(GameObject owner, WeaponModel gun, AnimationClip aim, AnimationClip idle, float until, params CutsceneActor.Aim[] aims)
		{
			// Fingers: from the T-pose (arms along X, palms down), each joint bent toward the palm.
			var fingers = new List<CutsceneActor.Finger>();
			foreach (bool left in new[] { false, true })
				foreach (var (finger, a, b, c) in new[] { ("Thumb", 30f, 35f, 35f), ("Index", 40f, 50f, 30f), ("Middle", 60f, 75f, 45f), ("Ring", 62f, 75f, 45f), ("Pinky", 65f, 75f, 45f) })
					for (int i = 0; i < 3; i++)
					{
						var bone = Bone(owner, $"{(left ? "Left" : "Right")}Hand{finger}{i + 1}");
						if (bone == null)
							continue;
						float angle = (i == 0 ? a : i == 1 ? b : c) * (left ? 0.6f : 1f);
						var axis = finger == "Thumb" ? owner.transform.right : owner.transform.forward * (left ? 1f : -1f);
						fingers.Add(new CutsceneActor.Finger { Bone = bone, Turn = Quaternion.Inverse(bone.parent.rotation) * (Quaternion.AngleAxis(angle, axis) * bone.rotation) });
					}
			if (fingers.Count == 0)
				Debug.LogError($"[CutsceneCharacters] {owner.name} has no fingers.");

			Transform support = Bone(owner, "LeftHand"), grip = gun.transform;
			var held = new CutsceneActor.LongGun
			{
				Gun = gun.transform, Muzzle = gun.Muzzle, Forend = gun.LeftHandTarget, Left = support, To = until, Aims = aims,
				Fingers = fingers.ToArray(), Aimed = gun.transform.localRotation,
			};

			var root = owner.transform;
			Vector3 at = root.position;
			Quaternion turn = root.rotation;
			void Pose(AnimationClip clip)
			{
				clip.SampleAnimation(owner, 0f);
				root.SetPositionAndRotation(at, turn);
				clip.SampleAnimation(owner, 0f); // the pose again with the root where it stands
			}
			Pose(idle);
			grip.rotation = Quaternion.FromToRotation(gun.LeftHandTarget.position - grip.position, support.position - grip.position) * grip.rotation;
			held.Lowered = grip.localRotation;
			grip.localRotation = held.Aimed;
			Pose(aim);
			held.At = root.InverseTransformPoint(gun.transform.position);
			held.Along = root.InverseTransformDirection(gun.transform.forward);
			return held;
		}

		internal static Transform Bone(GameObject go, string name) =>
			go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith(":" + name));

		/// <summary>Batch check: every clip at four moments, from the front and the side, with the positions of the main bones →
		/// Cutscene_Actors_*.png in <see cref="OutDir"/>.</summary>
		public static void RenderSheets()
		{
			System.IO.Directory.CreateDirectory(OutDir);
			Sheet(RayPrefab, new[] { Ray("Ray_Sit"), Ray("Ray_SitFacepalm"), Ray("Ray_Phone"), Ray("Ray_Argue") });
			Sheet(RayHomePrefab, new[] { Ray("Ray_Sit"), Ray("Ray_SitFacepalm"), Ray("Ray_Phone"), Ray("Ray_Argue") });
			Sheet(BobPrefab, new[] { Bob("Bob_Idle"), Bob("Bob_Talking"), Bob("Bob_Pointing"), Bob("Bob_AngryPoint") });
		}

		/// <summary>All of Jody's clips → Temp/Previews/Cutscene_Actors_Jody.png.</summary>
		[MenuItem("Tools/Crowds/Debug/Render Jody Sheet")]
		public static void RenderJody()
		{
			System.IO.Directory.CreateDirectory(OutDir);
			Sheet(JodyPrefab, JodyClips.Select(c => Jody(c.name)).ToArray());
		}

		/// <summary>All of Hale's clips → Temp/Previews/Cutscene_Actors_Hale.png.</summary>
		[MenuItem("Tools/Crowds/Debug/Render Hale Sheet")]
		public static void RenderHale()
		{
			System.IO.Directory.CreateDirectory(OutDir);
			Sheet(HalePrefab, HaleClips.Select(c => Hale(c.name)).ToArray());
		}

		private static void Sheet(string path, AnimationClip[] clips)
		{
			const int w = 300, h = 400;
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			var sheet = new Texture2D(w * 8, h * clips.Length, TextureFormat.RGB24, false);
			var rt = new RenderTexture(w, h, 24);
			var holder = new GameObject("Cam");
			var cam = holder.AddComponent<Camera>();
			cam.clearFlags = CameraClearFlags.SolidColor;
			cam.backgroundColor = new Color(0.4f, 0.42f, 0.45f);
			cam.orthographic = true;
			cam.orthographicSize = 1.15f;
			cam.targetTexture = rt;
			// Post on: without it there is no intermediate texture and the decal pass throws.
			var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
			data.renderPostProcessing = true;
			// Any scene may be open: neither its things nor its focus get into the picture.
			const int layer = 31;
			cam.cullingMask = 1 << layer;
			data.volumeLayerMask = 0;
			var sun = new GameObject("Sun").AddComponent<Light>();
			sun.type = LightType.Directional;
			sun.cullingMask = 1 << layer;
			sun.transform.rotation = Quaternion.Euler(35f, 215f, 0f);
			for (int row = 0; row < clips.Length; row++)
				for (int i = 0; i < 4; i++)
				{
					// A baked copy per moment: one skin isn't re-skinned twice in a frame.
					var go = Object.Instantiate(prefab);
					float t = clips[row].length * i / 4f;
					clips[row].SampleAnimation(go, t);
					if (i == 0)
						Debug.Log($"[CutsceneCharacters] {clips[row].name} bones: " + string.Join(" ", new[] { "Hips", "Head", "LeftHand", "RightHand", "LeftFoot", "RightFoot", "LeftLeg" }
							.Select(b => b + Bone(go, b).position.ToString("F2"))));
					var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
					var mesh = new Mesh();
					skin.BakeMesh(mesh, true);
					var copy = new GameObject("Baked", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
					copy.GetComponent<MeshFilter>().sharedMesh = mesh;
					copy.GetComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
					copy.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
					copy.transform.localScale = skin.transform.lossyScale;
					go.SetActive(false);
					for (int side = 0; side < 2; side++)
					{
						var rot = Quaternion.Euler(8f, side == 0 ? 180f : 90f, 0f);
						holder.transform.SetPositionAndRotation(new Vector3(0f, 0.95f, 0f) - rot * Vector3.forward * 6f, rot);
						cam.Render();
						RenderTexture.active = rt;
						sheet.ReadPixels(new Rect(0, 0, w, h), (i * 2 + side) * w, (clips.Length - 1 - row) * h);
						RenderTexture.active = null;
					}
					Object.DestroyImmediate(copy);
					Object.DestroyImmediate(go);
				}
			System.IO.File.WriteAllBytes($"{OutDir}/Cutscene_Actors_{prefab.name}.png", sheet.EncodeToPNG());
			cam.targetTexture = null;
			Object.DestroyImmediate(holder);
			Object.DestroyImmediate(sun.gameObject);
		}

		/// <summary>-executeMethod entry.</summary>
		public static void BuildFromCommandLine()
		{
			Build();
			UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects);
			RenderSheets();
		}
	}
}
