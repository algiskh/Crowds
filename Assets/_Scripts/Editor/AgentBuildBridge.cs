using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Lets an agent (Claude Code, the /adb skill, Docs/BenchmarkFeature.md) compile and build through the Editor that
	/// is already open on the project — batch mode can't run while the Editor holds the project lock. The agent writes
	/// <c>Temp/AgentBridge/request.txt</c> with one word:
	/// <list type="bullet">
	/// <item><c>compile</c> — AssetDatabase.Refresh (imports changed files, recompiles scripts), report errors.</item>
	/// <item><c>build-dev</c> / <c>build-release</c> — the same, then <see cref="AndroidBuild.Build"/> (APK).</item>
	/// <item><c>menu:Tools/Crowds/Content/Build Weapon Models</c> — compile, then run that Editor menu item (builders).</item>
	/// <item>a <c>-gles3</c> suffix (<c>build-dev-gles3</c>) — that build with OpenGL ES 3 instead of Vulkan, setting restored after.</item>
	/// </list>
	/// and polls <c>Temp/AgentBridge/result.txt</c> (<c>status=ok|fail</c>, <c>apk=</c>, <c>errors=</c>, then the
	/// compiler errors). <c>status.txt</c> shows the current step. Works with the Editor in the background; skipped while
	/// in Play mode (status says so). Off switch: <b>Tools ▸ Crowds ▸ Debug ▸ Agent Bridge Enabled</b> (EditorPrefs).
	/// </summary>
	[InitializeOnLoad]
	internal static class AgentBuildBridge
	{
		private const string Dir = "Temp/AgentBridge";
		private const string RequestPath = Dir + "/request.txt";
		private const string ResultPath = Dir + "/result.txt";
		private const string StatusPath = Dir + "/status.txt";
		private const string PrefKey = "Crowds.AgentBridge.Enabled";
		private const string MenuPath = "Tools/Crowds/Debug/Agent Bridge Enabled";

		// SessionState survives the domain reload that the refresh causes.
		private const string StepKey = "Crowds.AgentBridge.Step";      // "" | "refreshing"
		private const string ErrorsKey = "Crowds.AgentBridge.Errors";
		private const string CompiledKey = "Crowds.AgentBridge.Compiled"; // a compilation finished after the refresh
		private const string StartedKey = "Crowds.AgentBridge.Started";
		private const double CompileTimeout = 300.0;

		private static double _nextTick;

		static AgentBuildBridge()
		{
			EditorApplication.update += Tick;
			CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
			CompilationPipeline.compilationFinished += _ =>
			{
				if (SessionState.GetString(StepKey, "") == "refreshing")
					SessionState.SetBool(CompiledKey, true);
			};
		}

		private static bool Enabled => EditorPrefs.GetBool(PrefKey, true);

		[MenuItem(MenuPath, priority = 200)]
		private static void Toggle() => EditorPrefs.SetBool(PrefKey, !Enabled);

		[MenuItem(MenuPath, true)]
		private static bool ToggleValidate()
		{
			Menu.SetChecked(MenuPath, Enabled);
			return true;
		}

		private static void OnAssemblyCompiled(string assembly, CompilerMessage[] messages)
		{
			if (SessionState.GetString(StepKey, "") != "refreshing")
				return;
			var sb = new StringBuilder(SessionState.GetString(ErrorsKey, ""));
			foreach (var m in messages)
				if (m.type == CompilerMessageType.Error)
					sb.Append(m.file).Append('(').Append(m.line).Append("): ").Append(m.message).Append('\n');
			SessionState.SetString(ErrorsKey, sb.ToString());
		}

		private static void Tick()
		{
			if (EditorApplication.timeSinceStartup < _nextTick)
				return;
			_nextTick = EditorApplication.timeSinceStartup + 1.0;
			if (!Enabled || !File.Exists(RequestPath))
				return;

			if (EditorApplication.isPlayingOrWillChangePlaymode)
			{
				Status("waiting: the Editor is in Play mode");
				return;
			}
			if (EditorApplication.isCompiling || EditorApplication.isUpdating)
			{
				Status("compiling");
				return;
			}

			string request = File.ReadAllText(RequestPath).Trim();
			if (!request.StartsWith("menu:", StringComparison.Ordinal))
				request = request.ToLowerInvariant(); // menu paths are case-sensitive
			if (SessionState.GetString(StepKey, "") != "refreshing")
			{
				// Step 1: import + recompile whatever changed on disk; the result is read on a later tick (often after a
				// domain reload).
				File.Delete(ResultPath);
				SessionState.SetString(StepKey, "refreshing");
				SessionState.SetString(ErrorsKey, "");
				SessionState.SetBool(CompiledKey, false);
				SessionState.SetFloat(StartedKey, (float)EditorApplication.timeSinceStartup);
				Status("refreshing");
				AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
				CompilationPipeline.RequestScriptCompilation(); // a no-op build when nothing changed, still reports
				return;
			}

			// Step 2: wait for the compilation the refresh requested to finish (it may not have started yet).
			if (!SessionState.GetBool(CompiledKey, false) &&
			    EditorApplication.timeSinceStartup - SessionState.GetFloat(StartedKey, 0f) < CompileTimeout)
			{
				Status("waiting for compilation");
				return;
			}
			SessionState.SetString(StepKey, "");
			File.Delete(RequestPath);
			string errors = SessionState.GetString(ErrorsKey, "");
			bool failed = EditorUtility.scriptCompilationFailed || errors.Length > 0;
			var result = new StringBuilder();
			if (failed)
			{
				result.Append("status=fail\nstep=compile\n").Append("errors=\n").Append(errors);
				Finish(result);
				return;
			}
			if (request.StartsWith("menu:", StringComparison.Ordinal))
			{
				string item = request.Substring("menu:".Length).Trim();
				Status("menu " + item);
				bool ran = false;
				string failure = null;
				try
				{
					ran = EditorApplication.ExecuteMenuItem(item);
				}
				catch (Exception e)
				{
					failure = e.ToString();
					Debug.LogException(e);
				}
				result.Append(ran && failure == null ? "status=ok\nstep=menu\n" : "status=fail\nstep=menu\nerrors=\n")
					.Append(failure ?? (ran ? "" : "menu item not found or disabled: " + item + "\n"));
				Finish(result);
				return;
			}
			if (request == "compile")
			{
				result.Append("status=ok\nstep=compile\n");
				Finish(result);
				return;
			}

			// "-gles3" suffix: OpenGL ES 3 first in the Android graphics API list for this build only (A/B against
			// Vulkan on old Mali drivers); the project setting is restored right after.
			bool gles3 = request.EndsWith("-gles3", StringComparison.Ordinal);
			if (gles3)
				request = request.Substring(0, request.Length - "-gles3".Length);
			bool release = request == "build-release";
			if (!release && request != "build-dev")
			{
				result.Append("status=fail\nstep=request\nerrors=unknown request '").Append(request).Append("'\n");
				Finish(result);
				return;
			}

			Status((release ? "building release" : "building dev") + (gles3 ? " (GLES3)" : ""));
			BuildReport report = null;
			string exception = null;
			var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
			bool autoApis = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android);
			try
			{
				if (gles3)
				{
					PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
					PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
				}
				report = AndroidBuild.Build(release, appBundle: false);
			}
			catch (Exception e)
			{
				exception = e.ToString();
				Debug.LogException(e);
			}
			finally
			{
				if (gles3)
				{
					PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, apis);
					PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, autoApis);
					AssetDatabase.SaveAssets(); // the build saved ProjectSettings with GLES3: write the restored list too
				}
			}
			if (report != null && report.summary.result == BuildResult.Succeeded)
			{
				result.Append("status=ok\nstep=build\napk=").Append(report.summary.outputPath.Replace('\\', '/'))
					.Append("\nseconds=").Append((int)report.summary.totalTime.TotalSeconds)
					.Append("\nmb=").Append((report.summary.totalSize / (1024.0 * 1024.0)).ToString("0.0")).Append('\n');
			}
			else
			{
				result.Append("status=fail\nstep=build\nerrors=\n");
				if (exception != null)
					result.Append(exception).Append('\n');
				if (report != null)
					foreach (var step in report.steps)
						foreach (var message in step.messages)
							if (message.type == LogType.Error || message.type == LogType.Exception)
								result.Append(message.content).Append('\n');
			}
			Finish(result);
		}

		private static void Finish(StringBuilder result)
		{
			Directory.CreateDirectory(Dir);
			File.WriteAllText(ResultPath, result.ToString());
			Status("idle");
			Debug.Log("[AgentBridge] " + result.ToString().Split('\n')[0] + " — " + ResultPath);
		}

		private static void Status(string text)
		{
			Directory.CreateDirectory(Dir);
			File.WriteAllText(StatusPath, text + " @ " + DateTime.Now.ToString("HH:mm:ss") + "\n");
		}
	}
}
