using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	// One establishing shot per campaign map. The menu supplies the frame, title and lock.
	public static class CampaignShots
	{
		[MenuItem("Tools/Crowds/Levels/Render Campaign Icons")]
		public static void Render()
		{
			Shot("Winter", 0, 0, 10, 32, -112);
			Shot("Tunnel", 3, 0, 15, 24, -97);
			Highway();
			Diner();
			Shot("Tutorial", -32, -2, 4, 19, -122);
			Shot("Tutorial2", -20, 0, 4, 22, -110);
			Shot("TrailerPark", -27, -10, 11, 30, -123);
			Shot("Key", 14, 0, 8, 22, -76);
			Shot("Baseball", 18, 0, 39, 58, -90);
			Shot("Mall", -29, -14, 12);
			Shot("Hockey", -27, 0, 10, 22, -115);
			Shot("CulDeSac", -22, 0, 20, 28, -126);
			Shot("Backyards", -25, 0, 24);
			Shot("MainStreet", -21, 1, 16, 30, -121);
			Shot("Curfew", -26, -6, 11, 26, -76);
			TownLevelBuilder.RollCallIcon();
			LiquidatorLevelBuilder.Icon();
			Shot("ColdStorage", -240, 14, 9, 29, -128);
			Shot("LevelDefinition", -10, -20, 11, 29, -112);
			AssetDatabase.Refresh();
			CampaignSetup.Apply();
		}

		internal static void Highway() => Shot("Highway", -37, 7, 9.5f, 37, -45);

		internal static void Diner() => Shot("Diner", 12, 0, 15, 24, -112);

		static void Grade(Texture2D frame)
		{
			// Cool shadows, warm highlights and a soft vignette for the small square menu tiles.
			var pixels = frame.GetPixels();
			for (int i = 0; i < pixels.Length; i++)
			{
				float u = (i % frame.width + .5f) / frame.width - .5f;
				float v = (i / frame.width + .5f) / frame.height - .5f;
				var c = pixels[i];
				float lum = c.grayscale;
				c = Color.LerpUnclamped(new Color(lum, lum, lum), c, 1.26f);
				c = (c - Color.gray) * 1.13f + Color.gray;
				c += new Color(.025f, .055f, .1f) * (1 - lum);
				pixels[i] = c * (1.05f - .95f * (u * u + v * v));
			}
			frame.SetPixels(pixels);
		}

		// The actors of the level's scenes in their first pose instead of the T-pose, guns in hands.
		private static void PoseActors(LevelScenes level)
		{
			foreach (var scene in level.Scenes)
			{
				foreach (var trace in scene.Traces)
					trace.SetActive(false);
				foreach (var who in scene.Victims)
				{
					who.Play("idle", 0, 0f);
					who.Update(0.4f);
				}
				foreach (var who in scene.Shooters)
				{
					who.Setup(level.Gun);
					who.SetPose(Vector3.zero, false, false, false, level.Gun);
					for (int i = 0; i < 10; i++)
						who.Body.Animator.Update(0.1f);
				}
			}
		}

		internal static void Shot(string id, float x, float z, float distance, float pitch = 43, float yaw = -123)
		{
			string name = id == "LevelDefinition" ? id : "Level_" + id;
			var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{VenueKit.DefinitionFolder}/{name}.asset");
			if (!level || !level.LevelPrefab) return;
			var preview = PrefabPreviewRenderer.NewUtility(140);
			var frame = new Texture2D(512, 512, TextureFormat.RGB24, false);
			try
			{
				var go = preview.InstantiatePrefabInScene(level.LevelPrefab);
				foreach (var arrow in go.GetComponentsInChildren<TutorialArrow>()) arrow.gameObject.SetActive(false);
				foreach (var collapse in go.GetComponentsInChildren<TunnelCollapse>())
					collapse.gameObject.SetActive(false);
				foreach (var fx in go.GetComponentsInChildren<ParticleSystem>())
					if (fx.main.loop && fx.main.playOnAwake) fx.Simulate(1.3f, false, true);
				if (id is "Tutorial" or "Tutorial2")
				{
					var mob = AssetDatabase.LoadAssetAtPath<MobConfig>("Assets/_Data/Mobs/" + (id == "Tutorial" ? "Slow" : "Fast") + ".asset");
					var actor = preview.InstantiatePrefabInScene(mob.Prefab.gameObject);
					actor.transform.SetPositionAndRotation(new Vector3(x, -.5f, z), Quaternion.Euler(0, yaw + 165, 0));
					var animator = actor.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController);
					if (animator && animator.runtimeAnimatorController is UnityEditor.Animations.AnimatorController controller)
					{
						var state = controller.layers[0].stateMachine.states.First(s => s.state.name == "run").state;
						if (state.motion is AnimationClip clip)
							clip.SampleAnimation(animator.gameObject, clip.length * .28f);
					}
				}
				foreach (var scenes in go.GetComponentsInChildren<LevelScenes>())
					PoseActors(scenes);
				preview.lights[0].color = new Color(1, .83f, .64f);
				preview.lights[0].intensity = 1.2f;
				preview.ambientColor = new Color(.22f, .28f, .42f);
				preview.lights[1].color = new Color(.53f, .78f, 1);
				var cam = preview.camera;
				cam.backgroundColor = new Color(.06f, .11f, .16f);
				cam.fieldOfView = 49;
				var rot = Quaternion.Euler(pitch, yaw, -5);
				cam.transform.SetPositionAndRotation(new Vector3(x, .45f, z) - rot * Vector3.forward * distance, rot);
				PrefabPreviewRenderer.Blit(preview, frame, 0, 0, 512, 512);
				Grade(frame);
				File.WriteAllBytes($"{CampaignSetup.IconFolder}/{name}.png", frame.EncodeToPNG());
			}
			finally
			{
				Object.DestroyImmediate(frame);
				preview.Cleanup();
			}
		}
	}
}
