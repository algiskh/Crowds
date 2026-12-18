using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;
using static Crowds.EditorTools.TunnelLevelBuilder;

namespace Crowds.EditorTools
{
	// The cassette recorder on the hood of the red sedan (TapeRecorder): a voice that knows the way and remembers nobody.
	public static partial class HighwayLevelBuilder
	{
		static DialogueConfig TapeLines()
		{
			var tape = WinterLevelBuilder.Speaker($"{DialogueFolder}/Speaker_Tape.asset", "Голос на плёнке", new Color(1f, .62f, .3f), false);
			return WinterLevelBuilder.Dialogue($"{DialogueFolder}/Highway_Tape.asset",
				(tape, "Если ты меня слышишь, значит, плёнка цела. Уже неплохо."),
				(tape, "Я тебя не знаю. И тех, кто был до тебя, не помню: лента каждый раз начинается сначала."),
				(tape, "Но дорогу подскажу. Впереди затор. Справа сорвано ограждение, за ним тропа к складу. Там тоже не пусто, врать не буду."),
				(tape, "Кто я? Просто голос. Меня попросили помочь тому, кто окажется рядом. Рядом оказался ты."),
				(tape, "Перемотай меня, ладно? Вдруг за тобой ещё кто-то идёт."),
				(WinterLevelBuilder.Hero(), "Перемотал. Береги себя, магнитофон."));
		}

		static void Tape(Level l, GameObject car)
		{
			// On the hood: the highest point of the car's mesh under the middle of its front.
			var box = car.GetComponent<UnityEngine.AI.NavMeshObstacle>();
			var local = box.center + Vector3.forward * (box.size.z * .5f - .75f);
			var at = car.transform.TransformPoint(local);
			at.y = TopAt(car, at.x, at.z) + .005f;
			var root = Child(l.Mission, "TapeRecorder");
			root.SetPositionAndRotation(at, Quaternion.Euler(0, 20, 0)); // its face to the road and the camera

			Material body = Mat("Tape_Body", new Color(.17f, .18f, .2f), .1f, .4f), metal = Mat("Tape_Metal", new Color(.62f, .62f, .6f), .6f, .5f),
				dark = Mat("Tape_Dark", new Color(.03f, .03f, .035f), 0, .3f), label = Mat("Tape_Label", new Color(.93f, .86f, .68f), 0, .15f),
				red = Mat("Tape_Lamp", new Color(1f, .1f, .06f), 0, .4f, new Color(4.5f, .25f, .12f));
			void Part(PrimitiveType type, string name, Material material, Vector3 position, Vector3 size, Vector3 euler = default) =>
				Primitive(type, name, root, material, position, Quaternion.Euler(euler), size);
			Part(PrimitiveType.Cube, "Body", body, new Vector3(0, .13f, 0), new Vector3(.5f, .26f, .13f));
			Part(PrimitiveType.Cube, "Panel", metal, new Vector3(0, .13f, .066f), new Vector3(.47f, .22f, .006f));
			foreach (float s in new[] { -1f, 1f })
			{
				Part(PrimitiveType.Cylinder, "Speaker", dark, new Vector3(s * .155f, .125f, .07f), new Vector3(.135f, .004f, .135f), new Vector3(90, 0, 0));
				Part(PrimitiveType.Cylinder, "Reel", dark, new Vector3(s * .03f, .12f, .078f), new Vector3(.024f, .003f, .024f), new Vector3(90, 0, 0));
				Part(PrimitiveType.Cube, "HandlePost", metal, new Vector3(s * .2f, .285f, 0), new Vector3(.02f, .06f, .02f));
			}
			Part(PrimitiveType.Cube, "Cassette", label, new Vector3(0, .12f, .071f), new Vector3(.115f, .07f, .008f));
			Part(PrimitiveType.Cube, "Handle", metal, new Vector3(0, .32f, 0), new Vector3(.42f, .02f, .025f));
			for (int i = 0; i < 5; i++)
				Part(PrimitiveType.Cube, "Key", dark, new Vector3(-.06f + i * .03f, .267f, .03f), new Vector3(.024f, .016f, .035f));

			var lamp = Child(root, "Lamp");
			Primitive(PrimitiveType.Sphere, "Led", lamp, red, new Vector3(.19f, .275f, .03f), Quaternion.identity, Vector3.one * .035f);
			PointLight(lamp, "LampLight", root.TransformPoint(new Vector3(.1f, .55f, .35f)), new Color(1, .22f, .12f), 2.2f, 3.2f);

			var source = root.gameObject.AddComponent<AudioSource>();
			source.playOnAwake = false;
			source.spatialBlend = .85f;
			source.minDistance = 11; // the listener is up at the camera
			source.maxDistance = 26;
			source.rolloffMode = AudioRolloffMode.Linear;
			var recorder = root.gameObject.AddComponent<TapeRecorder>();
			AudioClip Sound(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/" + path);
			SetField(recorder, "_dialogue", TapeLines());
			SetField(recorder, "_source", source);
			SetField(recorder, "_hiss", Sound("Level/tape_hiss.wav"));
			SetField(recorder, "_voice", Sound("Level/tape_voice.wav"));
			SetField(recorder, "_click", Sound("Cutscene/phone_click.ogg"));
			SetField(recorder, "_lamp", lamp.gameObject);
			SetField(recorder, "_radius", 4.2f); // the car itself keeps the player away from its hood
		}

		// Height of the meshes of go at a point seen from above.
		static float TopAt(GameObject go, float x, float z)
		{
			float top = float.MinValue;
			foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
			{
				var v = filter.sharedMesh.vertices;
				var t = filter.sharedMesh.triangles;
				for (int i = 0; i < v.Length; i++)
					v[i] = filter.transform.TransformPoint(v[i]);
				for (int i = 0; i < t.Length; i += 3)
				{
					Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
					float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
					if (Mathf.Abs(d) < 1e-7f)
						continue;
					float p = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d, q = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
					if (p >= 0 && q >= 0 && p + q <= 1)
						top = Mathf.Max(top, p * a.y + q * b.y + (1 - p - q) * c.y);
				}
			}
			return top;
		}
	}
}
