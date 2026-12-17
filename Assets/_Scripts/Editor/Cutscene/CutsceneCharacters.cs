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
	/// <c>_Prefabs/Npc/Bob.prefab</c> (the living Bob, Generic, Assets/Model/BigBob) and <c>_Prefabs/Npc/Jody.prefab</c> (Humanoid, Assets/Model/Jody). Safe to re-run. Docs/CutsceneFeature.md.
	/// </summary>
	public static class CutsceneCharacters
	{
		internal const string RayPrefab = "Assets/_Prefabs/Npc/Ray.prefab", RayHomePrefab = "Assets/_Prefabs/Npc/RayHome.prefab",
			BobPrefab = "Assets/_Prefabs/Npc/Bob.prefab", JodyPrefab = "Assets/_Prefabs/Npc/Jody.prefab";
		private const string RayModel = "Assets/Model/Survivor/survivor_boy_5k.fbx", RayClips = "Assets/Model/Survivor/Cutscene/";
		private const string RayHomeFolder = "Assets/Model/SurvivorHome/", RayHomeModel = RayHomeFolder + "SurvivorHome.fbx";
		private const string BobFolder = "Assets/Model/BigBob/", BobModel = BobFolder + "BigBob.fbx";
		private const float RayHeight = 1.72f, BobHeight = 1.9f, JodyHeight = 1.68f;
		internal const string JodyFolder = "Assets/Model/Jody/", JodyModel = JodyFolder + "Jody.fbx";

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
			AssetDatabase.SaveAssets();
			Debug.Log("[CutsceneCharacters] Ray (two outfits), Bob and Jody built.");
		}

		/// <summary>Jody alone: the model's embedded textures unpacked, Humanoid, her own clips, the prefab.</summary>
		[MenuItem("Tools/Crowds/Content/Build Jody")]
		public static void BuildJody()
		{
			var imp = (ModelImporter)AssetImporter.GetAtPath(JodyModel);
			const string textures = JodyFolder + "Textures";
			if (!AssetDatabase.IsValidFolder(textures))
			{
				AssetDatabase.CreateFolder(JodyFolder.TrimEnd('/'), "Textures");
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
			var avatar = AssetDatabase.LoadAllAssetsAtPath(JodyModel).OfType<Avatar>().First();
			foreach (var (file, name, loop) in JodyClips)
				HumanClip($"{JodyFolder}Jody@{file}.fbx", name, avatar, loop, JodyModel);
			SavePrefab(JodyModel, JodyPrefab, JodyHeight, Jody("Jody_Idle"));
		}

		private static readonly (string file, string name, bool loop)[] JodyClips =
		{
			("Idle", "Jody_Idle", true), ("Rifle Aiming Idle", "Jody_Aim", true), ("Walk", "Jody_Walk", true), ("Kiss", "Jody_Kiss", false),
			("Dwarf Idle", "Jody_IdleTough", true), ("Yawn", "Jody_Yawn", false), ("Rummaging", "Jody_Rummage", true), ("Running Tired", "Jody_Run", true),
			("Kneeling Idle", "Jody_Kneel", true), ("Female Sitting Pose", "Jody_Sit", false), ("Start Walking Backwards", "Jody_StepBack", false),
			("Crawl Backwards", "Jody_Crawl", true), ("Praying", "Jody_Pray", true),
		};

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
