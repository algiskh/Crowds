using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Crowds.Bench
{
	/// <summary>
	/// A benchmark run requested from outside (Docs/BenchmarkFeature.md): <c>persistentDataPath/bench.txt</c> (on Android
	/// <c>/sdcard/Android/data/&lt;package&gt;/files/bench.txt</c>, pushed by <c>Tools/Android/bench.sh</c>). The main menu
	/// consumes the file on start (it is deleted, so the next normal launch is a normal game) and loads the level;
	/// <see cref="BenchRunner"/> then runs the stages and writes <c>files/bench/</c>. Format, one <c>key=value</c> per line,
	/// <c>#</c> comments:
	/// <code>
	/// level=Level_Tunnel        # LevelDefinition asset name (campaign or survival library), or "menu"
	/// warmup=8                  # s after the level is ready, before the first stage
	/// settle=3                  # s after each stage's changes, before measuring
	/// measure=10                # s measured per stage
	/// repeat=1                  # run the stage list this many times (2 = A B A B: shows thermal drift)
	/// shots=1                   # JPG screenshot after each stage (first pass only)
	/// god=1                     # the player can't die
	/// pin=1                     # hold the player at the stage's start spot every frame (crowds can't push the camera)
	/// spawns=0                  # 0 = the level's own spawn points are switched off (repeatable scene)
	/// quality=low               # graphics quality for this run: low | medium | high (default: the phone's setting)
	/// mob=Slow                  # crowd mob id(s), '+'-separated; default = the first id of the level's spawn points
	/// radius=9                  # crowd spawn ring radius around the player, m
	/// base=post=0,hdr=0         # perf keys applied under every stage
	/// quit=1                    # Application.Quit() when done
	/// stage=baseline            # stage = name|comma-separated keys:
	/// stage=lite|post=0,shadows=0,decals=0
	/// stage=rage|hurt=0.4        #   hurt=share: every mob down to this share of its health when the measure starts (a boss's second phase)
	/// stage=crowd40|crowd=40    #   crowd=N keep N mobs (spawned on a ring, they walk to the player; never removed —
	///                           #   put crowd stages last), at=x:z teleport the player, mob=Fast,
	///                           #   settle=s / measure=s for this stage only,
	///                           #   intro=fight|storm|ending (story intro only: the fight begins / at its blizzard's
	///                           #   worst / the player dies and the camera leaves; god mode ends there),
	///                           #   anything else = DevPerfOverrides keys (scale, upscale, hdr, shadows, shadowres, post,
	///                           #   decals, fps, fx.NAME=0|1 volume component, e.g. fx.Bloom=0 — the header lists them)
	/// </code>
	/// </summary>
	public sealed class BenchConfig
	{
		public const string MenuLevel = "menu";

		public string Level = MenuLevel;
		public float Warmup = 8f;
		public float Settle = 3f;
		public float Measure = 10f;
		public int Repeat = 1;
		public bool Shots = true;
		public float Film;              // pictures per second during the measures (slows the frames: not for numbers)
		public bool God = true;
		public bool Pin;
		public bool NaturalSpawns;
		public bool Quit = true;
		public GraphicsLevel? Quality;
		public string Mob;
		public float Radius = 9f;
		public readonly List<string> BaseLines = new();
		public readonly List<BenchStage> Stages = new();
		public string Source = string.Empty;
		/// <summary>The menu already loaded the level for this run (don't again on a later menu visit).</summary>
		public bool Launched;
		/// <summary>A BenchRunner already ran it (don't again on a scene reload).</summary>
		public bool Ran;

		/// <summary>Ends a run that can't start: "[Bench] FAIL" + done.txt with the reason (the host script stops).</summary>
		public static void Fail(string reason)
		{
			Debug.LogError("[Bench] FAIL " + reason);
			try
			{
				Directory.CreateDirectory(OutputDir);
				File.WriteAllText(Path.Combine(OutputDir, "done.txt"), "fail: " + reason + Environment.NewLine);
			}
			catch (Exception e)
			{
				Debug.LogException(e);
			}
		}

		/// <summary>The run consumed from bench.txt in this app session; survives scene loads.</summary>
		public static BenchConfig Pending { get; private set; }

		public static string RequestPath => Path.Combine(Application.persistentDataPath, "bench.txt");
		public static string OutputDir => Path.Combine(Application.persistentDataPath, "bench");

		/// <summary>Reads and deletes bench.txt once per app session. True when a run is pending.</summary>
		public static bool TryConsume()
		{
			if (Pending != null)
				return true;
			string path = RequestPath;
			if (!File.Exists(path))
				return false;
			try
			{
				string text = File.ReadAllText(path);
				File.Delete(path);
				Pending = Parse(text);
				Debug.Log($"[Bench] request: level {Pending.Level}, {Pending.Stages.Count} stage(s) x{Pending.Repeat}");
				return true;
			}
			catch (Exception e)
			{
				Debug.LogError($"[Bench] FAIL reading {path}: {e.Message}");
				return false;
			}
		}

		public static BenchConfig Parse(string text)
		{
			var config = new BenchConfig { Source = text };
			foreach (var raw in text.Split('\n'))
			{
				string line = raw.Trim();
				int hash = line.IndexOf('#');
				if (hash >= 0)
					line = line.Substring(0, hash).Trim();
				int eq = line.IndexOf('=');
				if (eq <= 0)
					continue;
				string key = line.Substring(0, eq).Trim().ToLowerInvariant();
				string value = line.Substring(eq + 1).Trim();
				switch (key)
				{
					case "level": config.Level = value; break;
					case "warmup": config.Warmup = F(value); break;
					case "settle": config.Settle = F(value); break;
					case "measure": config.Measure = F(value); break;
					case "repeat": config.Repeat = Mathf.Max(1, (int)F(value)); break;
					case "shots": config.Shots = B(value); break;
					case "film": config.Film = F(value); break;
					case "god": config.God = B(value); break;
					case "pin": config.Pin = B(value); break;
					case "spawns": config.NaturalSpawns = B(value); break;
					case "quit": config.Quit = B(value); break;
					case "quality": config.Quality = Enum.Parse<GraphicsLevel>(value, true); break;
					case "mob": config.Mob = value; break;
					case "radius": config.Radius = F(value); break;
					case "base": config.BaseLines.AddRange(SplitKeys(value)); break;
					case "stage": config.Stages.Add(BenchStage.Parse(value)); break;
					default: Debug.LogWarning($"[Bench] unknown key '{key}'"); break;
				}
			}
			if (config.Stages.Count == 0)
				config.Stages.Add(BenchStage.Parse("baseline"));
			return config;
		}

		internal static IEnumerable<string> SplitKeys(string value)
		{
			foreach (var part in value.Split(','))
				if (part.Trim().Length > 0)
					yield return part.Trim();
		}

		internal static float F(string s) => float.Parse(s.Trim(), CultureInfo.InvariantCulture);
		internal static bool B(string s) => s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "on";
	}

	public sealed class BenchStage
	{
		public string Name;
		public int Crowd = -1;          // -1 = leave the mobs as they are
		public string Mob;              // overrides BenchConfig.Mob for this stage's spawns
		public Vector2? At;             // player teleport (x, z)
		public float Settle = -1f;      // < 0 = BenchConfig's
		public float Measure = -1f;
		public string Intro;            // fight | storm | ending
		public string Wave;             // jump to this DifficultyLevel of the level's stages (with spawns=1)
		public float Kill = -1f;        // from this second of the measure on every mob dies (the end of a wave / a boss)
		public float Hurt = -1f;        // at the start of the measure every mob is down to this share of its health
		public readonly List<string> PerfLines = new();

		public static BenchStage Parse(string value)
		{
			int bar = value.IndexOf('|');
			var stage = new BenchStage { Name = (bar < 0 ? value : value.Substring(0, bar)).Trim() };
			if (bar < 0)
				return stage;
			foreach (var key in BenchConfig.SplitKeys(value.Substring(bar + 1)))
			{
				int eq = key.IndexOf('=');
				string k = eq > 0 ? key.Substring(0, eq).Trim().ToLowerInvariant() : key;
				string v = eq > 0 ? key.Substring(eq + 1).Trim() : string.Empty;
				switch (k)
				{
					case "crowd": stage.Crowd = (int)BenchConfig.F(v); break;
					case "mob": stage.Mob = v; break;
					case "settle": stage.Settle = BenchConfig.F(v); break;
					case "measure": stage.Measure = BenchConfig.F(v); break;
					case "intro": stage.Intro = v.ToLowerInvariant(); break;
					case "wave": stage.Wave = v; break;
					case "kill": stage.Kill = BenchConfig.F(v); break;
					case "hurt": stage.Hurt = BenchConfig.F(v); break;
					case "at":
						var xz = v.Split(':');
						stage.At = new Vector2(BenchConfig.F(xz[0]), BenchConfig.F(xz[1]));
						break;
					default: stage.PerfLines.Add(key); break;
				}
			}
			return stage;
		}
	}
}
