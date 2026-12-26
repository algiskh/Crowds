using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Characters of the cutscenes — Tools ▸ Crowds ▸ Content ▸ Build Cutscene Characters: import settings of their models
	/// and clips + <c>_Prefabs/Npc/Ray.prefab</c> (the detailed cutscene model Assets/Model/Ray_Cutscene, Humanoid; his clips in Survivor/Cutscene
	/// are made on the player's model and retargeted),
	/// <c>_Prefabs/Npc/RayHome.prefab</c> (Ray at home, his own model: ArtSource/Mixamo/SurvivorHome.fbx, plays Ray's clips) and
	/// <c>_Prefabs/Npc/Bob.prefab</c> (the living Bob, Generic, Assets/Model/BigBob), <c>_Prefabs/Npc/Jody.prefab</c> (Humanoid, Assets/Model/Jody) and
	/// <c>_Prefabs/Npc/Hale.prefab</c> (Humanoid, Assets/Model/Hale). Safe to re-run. Docs/CutsceneFeature.md.
	/// </summary>
	public static class CutsceneCharacters
	{
		internal const string RayPrefab = "Assets/_Prefabs/Npc/Ray.prefab", RayHomePrefab = "Assets/_Prefabs/Npc/RayHome.prefab",
			BobPrefab = "Assets/_Prefabs/Npc/Bob.prefab", JodyPrefab = "Assets/_Prefabs/Npc/Jody.prefab", HalePrefab = "Assets/_Prefabs/Npc/Hale.prefab";
		private const string RayModel = "Assets/Model/Survivor/survivor_boy_5k.fbx", RayClips = "Assets/Model/Survivor/Cutscene/";
		// The detailed cutscene Ray (T-023): own Humanoid avatar, his clips stay on the game model's avatar and are retargeted.
		private const string RayCutsceneFolder = "Assets/Model/Ray_Cutscene/", RayCutsceneModel = RayCutsceneFolder + "Ray_Cutscene.fbx";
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
			ImportPerson(RayCutsceneFolder, RayCutsceneModel, 2048); // close-ups: 2048², not the 1024 of the others
			ImportRayWalks();
			SavePrefab(RayCutsceneModel, RayPrefab, RayHeight, sit);
			CalmStand(Ray("Ray_Argue"));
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
			ImportPerson(folder, model, 1024);
			var avatar = AssetDatabase.LoadAllAssetsAtPath(model).OfType<Avatar>().First();
			foreach (var (file, name, loop) in clips.Where(c => System.IO.File.Exists($"{folder}{person}@{c.file}.fbx")))
				HumanClip($"{folder}{person}@{file}.fbx", name, avatar, loop, model);
			var first = clips.First(c => c.name == rest);
			SavePrefab(model, prefab, height, Clip($"{folder}{person}@{first.file}.fbx", rest));
		}

		// The model of a person: its embedded textures unpacked (at most maxSize²), Humanoid with its own avatar, no clips of its own.
		private static void ImportPerson(string folder, string model, int maxSize)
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
				if (t.maxTextureSize <= maxSize && normal == (t.textureType == TextureImporterType.NormalMap))
					continue;
				t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
				t.maxTextureSize = maxSize;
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
			// For the convoy: her run, up onto the pickup, down from it, her seat on its roof.
			("Running", "Jody_Jog", true), ("Braced Hang To Crouch", "Jody_ClimbUp", false), ("Climbing", "Jody_Climbing", false), ("Jump Away", "Jody_JumpAway", false),
			("Sitting Idle", "Jody_SitIdle", true),
		};

		/// <summary>Sets up the clips of the list that were added after the prefab was built; the prefab stays as it is.</summary>
		internal static void ImportJodyClips()
		{
			var avatar = AssetDatabase.LoadAllAssetsAtPath(JodyModel).OfType<Avatar>().First();
			foreach (var (file, name, loop) in JodyClips)
				if (System.IO.File.Exists($"{JodyFolder}Jody@{file}.fbx") && Jody(name) == null)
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

		// Two walks from Mixamo made on the cutscene model itself. The first is the calmer one: the shoulders turn 13°, in the second 27°.
		private const string WalkFile = "Walking.fbx", WalkName = "Ray_Walk1", OtherWalkFile = "Walking_v2.fbx", OtherWalkName = "Ray_Walk2";

		/// <summary>Ray's walk in place in all the cutscenes, 1.44 m/s; <see cref="CalmWalk"/> slows it down.</summary>
		internal static AnimationClip RayWalk => Clip(RayCutsceneFolder + WalkFile, WalkName);

		/// <summary>The second walk, not used in the cutscenes: for comparison (<see cref="RayWalkSheet"/>).</summary>
		internal static AnimationClip RayOtherWalk => Clip(RayCutsceneFolder + OtherWalkFile, OtherWalkName);

		/// <summary>Speed of <see cref="RayWalk"/> where he doesn't hurry (the diner, K2): about 1 m/s.</summary>
		internal const float CalmWalk = 0.7f;

		private static void ImportRayWalks()
		{
			var avatar = AssetDatabase.LoadAllAssetsAtPath(RayCutsceneModel).OfType<Avatar>().First();
			HumanClip(RayCutsceneFolder + WalkFile, WalkName, avatar, true, RayCutsceneModel);
			HumanClip(RayCutsceneFolder + OtherWalkFile, OtherWalkName, avatar, true, RayCutsceneModel);
		}

		/// <summary>Ray at rest: the calm end of his argument clip (<see cref="StandFrom"/>, <see cref="StandSpan"/>), the palms turned to the thighs.</summary>
		internal static AnimationClip RayStand => AssetDatabase.LoadAssetAtPath<AnimationClip>(StandPath);

		internal const float StandFrom = 18.8f, StandSpan = 1.9f;
		private const string StandPath = "Assets/_Animations/Cutscene/Ray_Stand.anim";

		// In the clip his palms look forward and away from him. The twist of each forearm is shifted until the palm looks at the thigh and a little back.
		private static void CalmStand(AnimationClip argue)
		{
			const float back = 0.35f; // how far back the palm looks, the sine of it
			var clip = Object.Instantiate(argue);
			clip.name = "Ray_Stand";
			var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RayPrefab));
			go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			foreach (string side in new[] { "Left", "Right" })
			{
				var hand = Bone(go, side + "Hand");
				Vector3 palm = Quaternion.Inverse(Bone(AssetDatabase.LoadAssetAtPath<GameObject>(RayPrefab), side + "Hand").rotation) * Vector3.down; // T-pose
				var binding = AnimationUtility.GetCurveBindings(clip).First(b => b.propertyName == side + " Forearm Twist In-Out");
				var keys = AnimationUtility.GetEditorCurve(clip, binding).keys;
				float best = 0f, least = float.MaxValue;
				for (float shift = -1.2f; shift <= 1.2f; shift += 0.05f)
				{
					Set(shift);
					clip.SampleAnimation(go, StandFrom + StandSpan * 0.5f);
					var way = Quaternion.Inverse(go.transform.rotation) * hand.rotation * palm;
					float off = (way - new Vector3(side == "Left" ? 0.93f : -0.93f, 0f, -back)).sqrMagnitude;
					if (off < least)
						(least, best) = (off, shift);
				}
				Set(best);
				Debug.Log($"[CutsceneCharacters] Ray_Stand: {side} forearm twist {best:+0.00;-0.00}, off by {Mathf.Sqrt(least):0.00}.");

				void Set(float shift)
				{
					var moved = keys.Select(k => { k.value += shift; return k; }).ToArray();
					AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(moved));
				}
			}
			Object.DestroyImmediate(go);
			var existing = RayStand;
			if (existing == null)
				AssetDatabase.CreateAsset(clip, StandPath);
			else
				EditorUtility.CopySerialized(clip, existing);
		}

		/// <summary>
		/// Ray standing straight: <see cref="RayStand"/> has the hips pushed out, the weight on one leg and bent knees. Here the legs and the hips are
		/// those of the T-pose, the back nearly so, left and right are evened out; a little of the difference and half of the movement stay.
		/// The same moments of the clip as in RayStand (StandFrom, StandSpan). Made anew at every call.
		/// </summary>
		internal static AnimationClip RayStandEven()
		{
			const string path = "Assets/_Animations/Cutscene/Ray_StandEven.anim";
			const float uneven = 0.2f, movement = 0.5f, back = 0.3f, legs = 0.5f, step = 0.1f; // shares of what is in RayStand; s between the keys
			var source = RayStand;
			var clip = Object.Instantiate(source);
			clip.name = "Ray_StandEven";
			var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RayPrefab));
			try
			{
				go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				Transform left = Bone(go, "LeftFoot"), right = Bone(go, "RightFoot");
				float ground = (left.position.y + right.position.y) * 0.5f;
				var rest = new HumanPose();
				using (var handler = new HumanPoseHandler(go.GetComponent<Animator>().avatar, go.transform))
					handler.GetHumanPose(ref rest);

				int n = Mathf.RoundToInt(StandSpan / step) + 1;
				float At(int i) => StandFrom + StandSpan * i / (n - 1);
				var bindings = AnimationUtility.GetCurveBindings(source).Where(b => b.type == typeof(Animator)).ToDictionary(b => b.propertyName);
				var now = bindings.ToDictionary(b => b.Key, b =>
				{
					var curve = AnimationUtility.GetEditorCurve(source, b.Value);
					return Enumerable.Range(0, n).Select(i => curve.Evaluate(At(i))).ToArray();
				});
				void Put(string name, System.Func<int, float> value) =>
					AnimationUtility.SetEditorCurve(clip, bindings[name], new AnimationCurve(Enumerable.Range(0, n).Select(i => new Keyframe(At(i), value(i))).ToArray()));

				for (int m = 0; m < HumanTrait.MuscleCount; m++)
				{
					string name = HumanTrait.MuscleName[m];
					if (!now.TryGetValue(name, out var values))
						continue; // the fingers have other names and stay as they are
					float mean = values.Average(), t = rest.muscles[m];
					string other = name.StartsWith("Left ") ? "Right " + name[5..] : name.StartsWith("Right ") ? "Left " + name[6..] : null;
					if (other != null && now.TryGetValue(other, out var mirrored))
					{
						float both = (mean + mirrored.Average()) * 0.5f, side = (mean - both) * uneven;
						bool leg = name.Contains("Leg") || name.Contains("Foot") || name.Contains("Toes");
						if (leg) // straight legs; only how far apart they stand and how far the toes look out comes from the clip
						{
							bool aside = name.Contains("In-Out");
							float still = aside ? Mathf.Lerp(t, both, legs) + side : t;
							Put(name, _ => still);
						}
						else
							Put(name, i => both + side + (values[i] - mean) * movement);
					}
					else if (name.Contains("Left-Right"))
						Put(name, i => mean * uneven * 0.5f + (values[i] - mean) * movement);
					else
						Put(name, i => Mathf.Lerp(t, mean, back) + (values[i] - mean) * movement);
				}
				var turn = rest.bodyRotation;
				for (int k = 0; k < 4; k++)
				{
					float part = turn[k];
					Put("RootQ." + "xyzw"[k], _ => part);
				}
				Put("RootT.x", _ => 0f);
				Put("RootT.z", _ => 0f);
				// The height at which the soles are on the ground: found by trying.
				float height = now["RootT.y"].Average();
				float Off(float y)
				{
					Put("RootT.y", _ => y);
					clip.SampleAnimation(go, StandFrom + StandSpan * 0.5f);
					return (left.position.y + right.position.y) * 0.5f - ground;
				}
				float a = Off(height), b = Off(height + 0.1f);
				height -= a * 0.1f / (b - a);
				float off = Off(height);
				Vector3 middle = go.transform.InverseTransformPoint((left.position + right.position) * 0.5f);
				Debug.Log($"[CutsceneCharacters] Ray_StandEven: soles off the ground by {off * 1000f:0.0} mm, feet {Vector3.Distance(left.position, right.position):0.00} m apart, " +
				          $"their middle at {middle.x:0.00}, {middle.z:0.00}, hips at {Bone(go, "Hips").position:0.00}, head at {Bone(go, "Head").position:0.00}.");
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
			var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
			if (existing == null)
			{
				AssetDatabase.CreateAsset(clip, path);
				return clip;
			}
			EditorUtility.CopySerialized(clip, existing);
			Object.DestroyImmediate(clip);
			return existing;
		}

		/// <summary>Metres per second at which the feet of a walk in place don't slide, and when they land, s from its start; both at this speed of the clip.</summary>
		internal static float Stride(GameObject go, AnimationClip clip, List<float> landings, float rate = 1f)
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
				landings.Add(clip.length / rate * Enumerable.Range(0, n).OrderByDescending(i => z[f, i]).First() / n);
			landings.Sort();
			return way / clip.length * rate;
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
		internal static CutsceneActor.LongGun LongGun(GameObject owner, WeaponModel gun, Hold hold, AnimationClip aim, AnimationClip idle, float until, params CutsceneActor.Aim[] aims)
		{
			Transform support = Bone(owner, "LeftHand"), grip = gun.transform;
			var held = new CutsceneActor.LongGun
			{
				Gun = gun.transform, Muzzle = gun.Muzzle, Left = support, To = until, Aims = aims,
				Aimed = gun.transform.localRotation, AimedAt = gun.transform.localPosition, Pump = gun.transform.Find("Pump"),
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
			held.LoweredAt = held.AimedAt + grip.parent.InverseTransformVector(grip.rotation * hold.LowShift);
			if (hold.LowBarrel != Vector3.zero)
			{
				var chest = CutsceneActor.Shoulders(Bone(owner, "LeftArm"), Bone(owner, "RightArm"));
				grip.SetPositionAndRotation(Bone(owner, "RightArm").position + chest * hold.LowGrip, chest * Quaternion.LookRotation(hold.LowBarrel, Quaternion.AngleAxis(hold.LowRoll, hold.LowBarrel) * Vector3.up));
				(held.Lowered, held.LoweredAt) = (grip.localRotation, grip.localPosition);
				grip.localPosition = held.AimedAt;
			}
			grip.localRotation = held.Aimed;
			Pose(aim);
			held.At = root.InverseTransformPoint(gun.transform.position);
			held.Along = root.InverseTransformDirection(gun.transform.forward);
			Grasp(owner, held, hold);
			return held;
		}

		/// <summary>The right hand on the small of the stock, behind the trigger guard. Metres and directions in the axes of the gun (right, up, forward).</summary>
		internal struct Hold
		{
			internal Vector3 Knuckle, Along, Palm; // the middle knuckle; from the wrist to the knuckles; where the palm looks
			internal Vector3 LowGrip, LowBarrel; // or: the lowered gun from the right shoulder and where its barrel points, in the axes of the shoulders
			internal float LowRoll;
			internal Vector3 LowShift; // the lowered gun against the place the clip gives it, so that the stock goes inside the arm
			internal Vector3 AimElbow, LowElbow; // where the elbow points, in the axes of the character / of the shoulders
			internal Vector3 Thumb, Index, Middle, Others; // bends of the joints, degrees
			internal Vector3 LeftKnuckle, LeftAlong, LeftPalm, LeftThumb, LeftOthers; // the same of the left hand, under the forend
			internal bool Posed; // the thumbs bend round the axes of the hand itself (HandPoser), for a model whose thumbs lie along the fingers
			internal float ThumbUnder; // Posed: the right thumb goes over to the palm side, degrees
		}

		internal static void Grasp(GameObject owner, CutsceneActor.LongGun held, Hold hold)
		{
			// From the T-pose of the prefab: the arms along X, the palms down.
			var rest = PrefabUtility.GetCorrespondingObjectFromOriginalSource(owner);
			var body = rest.transform;
			var fingers = new List<CutsceneActor.Finger>();
			foreach (bool left in new[] { false, true })
				foreach (var (finger, bend) in new[] { ("Thumb", hold.Thumb), ("Index", hold.Index), ("Middle", hold.Middle), ("Ring", hold.Others), ("Pinky", hold.Others) })
					for (int i = 0; i < 3; i++)
					{
						string name = $"{(left ? "Left" : "Right")}Hand{finger}{i + 1}";
						var bone = Bone(owner, name);
						if (bone == null)
							continue;
						var flat = Bone(rest, name);
						float angle = left ? (finger == "Thumb" ? hold.LeftThumb : hold.LeftOthers)[i] : bend[i];
						var axis = finger == "Thumb" ? body.right : body.forward * (left ? 1f : -1f);
						fingers.Add(new CutsceneActor.Finger { Bone = bone, Turn = Quaternion.Inverse(flat.parent.rotation) * (Quaternion.AngleAxis(angle, axis) * flat.rotation) });
					}
			if (hold.Posed)
			{
				fingers.Clear();
				string model = AssetDatabase.GetAssetPath(rest);
				var actor = owner.GetComponent<CutsceneActor>();
				using (var right = new HandPoser(model, true))
					fingers.AddRange(right.Curl(hold.Thumb, hold.Index, hold.Middle, hold.Others).Thumb(hold.ThumbUnder).For(actor));
				using (var left = new HandPoser(model, false))
					fingers.AddRange(left.Curl(hold.LeftThumb, hold.LeftOthers, hold.LeftOthers, hold.LeftOthers).For(actor));
			}
			if (fingers.Count == 0)
				Debug.LogError($"[CutsceneCharacters] {owner.name} has no fingers.");
			held.Fingers = fingers.ToArray();
			held.Right = Bone(owner, "RightHand");
			float size = owner.transform.lossyScale.x / body.lossyScale.x;
			(held.RightAt, held.RightTurn) = Wrist("Right", body.right, hold.Knuckle, hold.Along, hold.Palm);
			(held.LeftAt, held.LeftTurn) = Wrist("Left", -body.right, hold.LeftKnuckle, hold.LeftAlong, hold.LeftPalm);
			(Vector3, Quaternion) Wrist(string side, Vector3 flat, Vector3 at, Vector3 along, Vector3 palm)
			{
				Transform hand = Bone(rest, side + "Hand"), knuckle = Bone(rest, side + "HandMiddle1") ?? Bone(rest, side + "HandIndex1");
				var turn = Quaternion.LookRotation(along, -palm) * Quaternion.Inverse(Quaternion.LookRotation(flat, body.up)) * hand.rotation;
				return (at - turn * (Quaternion.Inverse(hand.rotation) * (knuckle.position - hand.position)) * size, turn);
			}
			held.AimedElbow = hold.AimElbow;
			held.LoweredElbow = hold.LowElbow;
		}

		internal static readonly Hold RayHold = new()
		{
			// The cutscene model has all the fingers: a fist round the small of the stock, the thumb over it.
			Posed = true, Knuckle = new Vector3(0.032f, -0.02f, -0.06f), Along = new Vector3(-0.15f, 0.55f, 0.82f), Palm = new Vector3(-0.98f, 0f, -0.18f),
			LowShift = new Vector3(-0.04f, 0f, 0.08f), AimElbow = new Vector3(0.5f, -1f, -0.2f), LowElbow = new Vector3(0.22f, -0.95f, -0.25f),
			Thumb = new Vector3(20f, 20f, 20f), ThumbUnder = 20f, Index = new Vector3(40f, 35f, 20f), Middle = new Vector3(62f, 62f, 45f), Others = new Vector3(62f, 62f, 45f),
			LeftKnuckle = new Vector3(-0.0053f, -0.021f, 0.2957f), LeftAlong = new Vector3(0.587f, 0.107f, 0.836f), LeftPalm = new Vector3(-0.097f, 1.192f, -0.079f),
			LeftThumb = new Vector3(12f, 14f, 10f), LeftOthers = new Vector3(23f, 50f, 15f),
		};

		internal static readonly Hold JodyHold = new()
		{
			Knuckle = new Vector3(0.0253f, -0.0108f, -0.0736f), Along = new Vector3(-0.353f, 0.21f, 0.881f), Palm = new Vector3(-0.866f, 0.303f, -0.439f),
			LowGrip = new Vector3(-0.249f, -0.105f, 0.225f), LowBarrel = new Vector3(-0.8f, -0.432f, 0.416f), AimElbow = new Vector3(0.8f, -0.8f, 0f), LowElbow = new Vector3(0.66f, -0.75f, -0.02f),
			Thumb = new Vector3(35f, 11f, 5f), Index = new Vector3(10f, 8f, 0f), Middle = new Vector3(52f, 32f, 70f), Others = new Vector3(48f, 46f, 53f),
			LeftKnuckle = new Vector3(0.0062f, -0.0324f, 0.2318f), LeftAlong = new Vector3(0.642f, 0.027f, 0.826f), LeftPalm = new Vector3(-0.637f, 1.548f, -0.528f),
			LeftThumb = new Vector3(27f, 32f, 6f), LeftOthers = new Vector3(49f, 59f, 13f),
		};

		/// <summary>
		/// Jody without her work apron: the T-shirt with the heart and the belt under it are modelled in full. The name tag and the pins
		/// are stuck on the bib, so they go too. A mesh of its own with fewer submeshes = fewer draw calls.
		/// </summary>
		internal static void TakeApronOff(GameObject jody)
		{
			const string path = JodyFolder + "Jody_NoApron.asset";
			int[] apron = { 3, 4, 5, 6, 7 }; // the apron, its piping, the tag's print, the pins, the tag
			var skin = jody.GetComponentInChildren<SkinnedMeshRenderer>();
			var full = AssetDatabase.LoadAllAssetsAtPath(JodyModel).OfType<Mesh>().OrderByDescending(m => m.subMeshCount).First();
			var left = Enumerable.Range(0, full.subMeshCount).Except(apron).ToArray();
			var mesh = Object.Instantiate(full);
			mesh.name = "Jody_NoApron";
			for (int i = 0; i < left.Length; i++)
				mesh.SetTriangles(full.GetTriangles(left[i]), i);
			mesh.subMeshCount = left.Length;
			var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
			if (existing == null)
				AssetDatabase.CreateAsset(existing = mesh, path);
			else
				EditorUtility.CopySerialized(mesh, existing);
			var materials = skin.sharedMaterials;
			skin.sharedMesh = existing;
			skin.sharedMaterials = left.Select(i => materials[i]).ToArray();
			PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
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
			Sheet(JodyPrefab, JodyClips.Select(c => Jody(c.name)).Where(c => c != null).ToArray());
		}

		/// <summary>All of Hale's clips → Temp/Previews/Cutscene_Actors_Hale.png.</summary>
		[MenuItem("Tools/Crowds/Debug/Render Hale Sheet")]
		public static void RenderHale()
		{
			System.IO.Directory.CreateDirectory(OutDir);
			Sheet(HalePrefab, HaleClips.Select(c => Hale(c.name)).ToArray());
		}

		internal static void Sheet(string path, AnimationClip[] clips)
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
