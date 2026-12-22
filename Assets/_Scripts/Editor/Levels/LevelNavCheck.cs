using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Level Tools ▸ Check Level Navigation — offline navmesh sanity check of a level prefab (no Play mode): bakes the
	/// prefab like the gameplay surface (render meshes, NavMeshModifiers; gates left out = open), stamps every carving
	/// NavMeshObstacle in as a not-walkable box (≈ runtime carving), then checks
	/// <list type="bullet">
	/// <item>every SpawnPoint → PlayerStart path (all areas: mobs may use MobOnly), and</item>
	/// <item>PlayerStart → every LevelZone centre (player areas only: MobOnly excluded).</item>
	/// </list>
	/// Level path: first line of Temp/AgentBridge/navcheck.txt, else the Main Street level; "path|x0,x1,z0,z1" also draws the navmesh
	/// of that piece in characters (a row per 0.5 m of X, '#' = no navmesh). Report: Temp/AgentBridge/navcheck_result.txt
	/// and the console.
	/// </summary>
	public static class LevelNavCheck
	{
		private const string JobFile = "Temp/AgentBridge/navcheck.txt";
		private static Rect _map;

		private const string ResultFile = "Temp/AgentBridge/navcheck_result.txt";

		[MenuItem("Tools/Crowds/Level Tools/Check Level Navigation")]
		public static void Run()
		{
			var job = File.Exists(JobFile) ? File.ReadAllText(JobFile).Trim().Split('|') : new[] { TownLevelBuilder.PrefabPath };
			string path = job[0];
			_map = default;
			if (job.Length > 1)
			{
				var r = System.Array.ConvertAll(job[1].Split(','), v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
				_map = Rect.MinMaxRect(r[0], r[2], r[1], r[3]);
			}
			var report = Check(path, gatesClosed: false) + "\n--- gates closed ---\n" + Check(path, gatesClosed: true);
			Directory.CreateDirectory(Path.GetDirectoryName(ResultFile));
			File.WriteAllText(ResultFile, report);
			Debug.Log($"[LevelNavCheck]\n{report}");
		}

		internal static string Check(string prefabPath, bool gatesClosed)
		{
			var sb = new StringBuilder();
			sb.AppendLine($"level={prefabPath}");
			var root = PrefabUtility.LoadPrefabContents(prefabPath);
			root.transform.position = Vector3.up * 500f; // away from the open scene: its obstacles would carve this navmesh too
			NavMeshDataInstance instance = default;
			NavMeshData data = null;
			try
			{
				var excluded = new HashSet<Transform>();
				if (!gatesClosed)
					MinimapBaker.AddRoots<LevelGate>(root, excluded);
				else
					foreach (var gate in root.GetComponentsInChildren<LevelGate>(true))
						foreach (var r in gate.GetComponentsInChildren<Renderer>(true))
							excluded.Add(r.transform); // panels out of the bake, their obstacle stamped below
				MinimapBaker.AddRoots<LevelKeyPickup>(root, excluded);
				MinimapBaker.AddRoots<TunnelCollapse>(root, excluded); // open until it falls behind the player
				MinimapBaker.AddRoots<TutorialArrow>(root, excluded);
				MinimapBaker.AddRoots<Loot>(root, excluded);

				var sources = new List<NavMeshBuildSource>();
				var bounds = new Bounds();
				bool any = false;
				foreach (var mf in root.GetComponentsInChildren<MeshFilter>(false))
				{
					var renderer = mf.GetComponent<MeshRenderer>();
					if (mf.sharedMesh == null || renderer == null || !renderer.enabled ||
					    (MinimapBaker.LayerMask & (1 << mf.gameObject.layer)) == 0 ||
					    mf.GetComponent<NavMeshAgent>() != null || mf.GetComponent<NavMeshObstacle>() != null ||
					    MinimapBaker.UnderAny(mf.transform, excluded) || !MinimapBaker.AreaOf(mf.transform, out int area))
						continue;
					sources.Add(new NavMeshBuildSource
					{
						shape = NavMeshBuildSourceShape.Mesh, sourceObject = mf.sharedMesh, transform = mf.transform.localToWorldMatrix,
						area = area, component = mf,
					});
					var b = renderer.bounds;
					if (!any) { bounds = b; any = true; }
					else bounds.Encapsulate(b);
				}
				int obstacles = 0;
				foreach (var o in root.GetComponentsInChildren<NavMeshObstacle>(gatesClosed))
				{
					// Open run = the end state: breakables that can close a passage are broken by then.
					if (!o.carving || MinimapBaker.UnderAny(o.transform, excluded) ||
					    !gatesClosed && o.GetComponentInParent<Breakable>(true) != null)
						continue;
					var t = o.transform;
					sources.Add(new NavMeshBuildSource
					{
						shape = NavMeshBuildSourceShape.ModifierBox,
						transform = Matrix4x4.TRS(t.TransformPoint(o.center), t.rotation, Vector3.one),
						size = Vector3.Scale(o.size, t.lossyScale) + new Vector3(0f, 2f, 0f),
						area = 1, // Not Walkable
					});
					obstacles++;
				}
				bounds.Expand(4f);
				var settings = NavMesh.GetSettingsByID(0);
				data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
				if (data == null)
					return sb.AppendLine("status=fail (no navmesh)").ToString();
				instance = NavMesh.AddNavMeshData(data);
				sb.AppendLine($"sources={sources.Count} obstacles={obstacles}");

				var levelRoot = root.GetComponent<LevelRoot>();
				var start = levelRoot.PlayerStart != null ? levelRoot.PlayerStart.position : root.transform.position;
				if (!NavMesh.SamplePosition(start, out var startHit, 2f, NavMesh.AllAreas))
					return sb.AppendLine("status=fail (player start off the navmesh)").ToString();
				int mobOnly = NavMesh.GetAreaFromName("MobOnly");
				int playerMask = mobOnly >= 0 ? NavMesh.AllAreas & ~(1 << mobOnly) : NavMesh.AllAreas;

				foreach (var s in _map.width > 0f ? sources : new List<NavMeshBuildSource>()) // what stands on the piece (the map below)
					if (s.component != null && s.component.TryGetComponent<MeshRenderer>(out var mr) &&
					    mr.bounds.max.x > _map.xMin && mr.bounds.min.x < _map.xMax)
						sb.AppendLine($"mesh {s.component.name} {mr.bounds.min} … {mr.bounds.max}");
					else if (s.shape == NavMeshBuildSourceShape.ModifierBox && _map.Contains(new Vector2(s.transform.m03, s.transform.m23)))
						sb.AppendLine($"box at ({s.transform.m03:0.0},{s.transform.m23:0.0}) yaw {s.transform.rotation.eulerAngles.y:0} size {s.size}");
				if (_map.width > 0f)
					for (float x = _map.xMin; x < _map.xMax; x += 0.5f)
					{
						sb.Append($"{x,7:0.0} ");
						for (float z = _map.yMin; z < _map.yMax; z += 0.25f)
							sb.Append(NavMesh.SamplePosition(new Vector3(x, start.y, z), out var h, 0.5f, NavMesh.AllAreas) &&
							          new Vector2(h.position.x - x, h.position.z - z).sqrMagnitude < 0.001f ? '.' : '#');
						sb.AppendLine();
					}

				int bad = 0;
				var path = new NavMeshPath();
				if (gatesClosed)
				{
					// Every gate closed: the start platform must be sealed — list the spawns that still reach it.
					foreach (var sp in root.GetComponentsInChildren<SpawnPoint>(true))
					{
						var p = sp.transform.position;
						if (NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) &&
						    NavMesh.CalculatePath(hit.position, startHit.position, NavMesh.AllAreas, path) &&
						    path.status == NavMeshPathStatus.PathComplete)
						{
							var corners = path.corners;
							sb.Append($"reaches start: {sp.name} ({p.x:0.#},{p.z:0.#}) via");
							foreach (var c in corners)
								sb.Append($" ({c.x:0.#},{c.y:0.##},{c.z:0.#})");
							sb.AppendLine();
						}
					}
					return sb.AppendLine("done").ToString();
				}
				foreach (var sp in root.GetComponentsInChildren<SpawnPoint>(true))
				{
					var p = sp.transform.position;
					string res;
					if (!NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas))
						res = "OFF-NAVMESH";
					else if (!NavMesh.CalculatePath(hit.position, startHit.position, NavMesh.AllAreas, path))
						res = "NO-PATH";
					else
						res = path.status == NavMeshPathStatus.PathComplete ? "ok" : path.status.ToString();
					if (res != "ok")
					{
						bad++;
						sb.AppendLine($"spawn {sp.name} ({p.x:0.#},{p.z:0.#}): {res}");
					}
				}
				foreach (var z in root.GetComponentsInChildren<LevelZone>(true))
				{
					var p = z.transform.position;
					string res;
					if (!NavMesh.SamplePosition(p, out var hit, 10f, playerMask))
						res = "OFF-NAVMESH";
					else if (!NavMesh.CalculatePath(startHit.position, hit.position, playerMask, path))
						res = "NO-PATH";
					else
						res = path.status == NavMeshPathStatus.PathComplete ? "ok" : $"{path.status}, stuck at {path.corners[^1]}";
					if (res != "ok")
						bad++;
					sb.AppendLine($"zone {z.Id} ({p.x:0.#},{p.z:0.#}): {res}");
				}
				// The player must not reach any spawn point (MobOnly aprons / vestibules).
				foreach (var sp in root.GetComponentsInChildren<SpawnPoint>(true))
				{
					var p = sp.transform.position;
					if (NavMesh.SamplePosition(p, out var hit, 0.6f, playerMask) &&
					    NavMesh.CalculatePath(startHit.position, hit.position, playerMask, path) &&
					    path.status == NavMeshPathStatus.PathComplete)
						sb.AppendLine($"note: player can walk to spawn {sp.name} ({p.x:0.#},{p.z:0.#})");
				}
				sb.AppendLine(bad == 0 ? "status=ok" : $"status=fail ({bad} problems)");
			}
			finally
			{
				if (instance.valid)
					instance.Remove();
				if (data != null)
					Object.DestroyImmediate(data);
				PrefabUtility.UnloadPrefabContents(root);
			}
			return sb.ToString();
		}
	}
}
