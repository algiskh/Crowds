using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// The player without a gun (intro level): idle + walk — Tools ▸ Crowds ▸ Content ▸ Build Player Unarmed Animations.
	/// The walk is the Universal Animation Library's (Humanoid, so it retargets to any player body). Its idle is a fighting
	/// stance, so the idle is the soldiers' Rifle Idle with the arms hanging as they do on average in the walk. Saves both
	/// as .anim and adds a Locomotion_Unarmed state to Player.controller in place (no clip of it is lost).
	/// Driven by <see cref="PlayerAnimator.SetUnarmed"/>. See Docs/PlayerAnimation.md.
	/// </summary>
	public static class PlayerUnarmedBuilder
	{
		private const string Source = "Assets/Model/UAL/Unity/UAL1_Standard.fbx";
		private const string IdleSource = "Assets/Model/SoldierUCP/Animations/SoldierUCP@Rifle Idle.fbx"; // Build Ally Soldier
		private const string Folder = "Assets/_Animations/Player";
		private const string ControllerPath = Folder + "/Player.controller";
		private const string State = "Locomotion_Unarmed";

		[MenuItem("Tools/Crowds/Content/Build Player Unarmed Animations")]
		public static void Build()
		{
			var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
			var walk = Save(Find(Source, "Walk_Loop"), "Unarmed_Walk");
			var idle = BuildIdle(walk);
			if (c == null || idle == null || walk == null)
			{
				Debug.LogError($"[PlayerUnarmed] {ControllerPath} or a clip of {Source} is missing.");
				return;
			}
			Param(c, PlayerAnimator.UnarmedParam, AnimatorControllerParameterType.Bool);
			Param(c, PlayerAnimator.WalkParam, AnimatorControllerParameterType.Float);

			var sm = c.layers[0].stateMachine;
			foreach (var old in sm.states.Where(s => s.state.name == State).ToArray())
				sm.RemoveState(old.state); // its transitions go with it
			var state = c.CreateBlendTreeInController(State, out var tree, 0);
			tree.name = State;
			tree.blendType = BlendTreeType.Simple1D;
			tree.blendParameter = PlayerAnimator.WalkParam;
			tree.useAutomaticThresholds = false;
			tree.AddChild(idle, 0f);
			tree.AddChild(walk, 1f);
			foreach (var s in sm.states.Where(s => s.state.name is "Locomotion_Rifle" or "Locomotion_Pistol"))
			{
				var set = s.state.name == "Locomotion_Rifle" ? WeaponAnimationSet.Rifle : WeaponAnimationSet.Pistol;
				foreach (var t in s.state.transitions.Where(t => t.destinationState == null || t.destinationState == state).ToArray())
					s.state.RemoveTransition(t);
				var to = s.state.AddTransition(state);
				var back = state.AddTransition(s.state);
				to.hasExitTime = back.hasExitTime = false;
				to.duration = back.duration = 0.25f;
				to.AddCondition(AnimatorConditionMode.If, 0, PlayerAnimator.UnarmedParam);
				back.AddCondition(AnimatorConditionMode.IfNot, 0, PlayerAnimator.UnarmedParam);
				back.AddCondition(AnimatorConditionMode.Equals, (int)set, PlayerAnimator.WeaponSetParam);
			}
			EditorUtility.SetDirty(c);
			AssetDatabase.SaveAssets();
			Debug.Log($"[PlayerUnarmed] {State} is in {ControllerPath}; walk {walk.length:0.00} s, root speed {walk.averageSpeed}.");
		}

		private static AnimationClip Find(string path, string take) =>
			AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
				.FirstOrDefault(x => !x.name.StartsWith("__preview__") && x.name.Split('|').Last() == take);

		private static AnimationClip BuildIdle(AnimationClip walk)
		{
			var source = Find(IdleSource, "Ally_Rifle Idle");
			if (source == null || walk == null)
				return null;
			var clip = Object.Instantiate(source);
			foreach (var binding in AnimationUtility.GetCurveBindings(clip))
			{
				string muscle = binding.propertyName;
				if (!muscle.Contains("Arm") && !muscle.Contains("Forearm") && !muscle.Contains("Shoulder") && !muscle.Contains("Hand"))
					continue;
				var curve = AnimationUtility.GetEditorCurve(walk, binding);
				float mean = curve == null || curve.length == 0 ? 0f
					: Enumerable.Range(0, 32).Average(i => curve.Evaluate(walk.length * i / 32f));
				AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, clip.length, mean));
			}
			var saved = Save(clip, "Unarmed_Idle");
			Object.DestroyImmediate(clip);
			return saved;
		}

		private static AnimationClip Save(AnimationClip source, string name)
		{
			if (source == null)
				return null;
			string path = $"{Folder}/{name}.anim";
			var copy = Object.Instantiate(source);
			copy.name = name;
			var settings = AnimationUtility.GetAnimationClipSettings(copy);
			settings.loopTime = true;
			// The code moves the body: rotation and height stay in the pose, horizontal motion is dropped.
			settings.loopBlendOrientation = settings.keepOriginalOrientation = true;
			settings.loopBlendPositionY = settings.keepOriginalPositionY = true;
			settings.loopBlendPositionXZ = false;
			AnimationUtility.SetAnimationClipSettings(copy, settings);
			var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
			if (saved == null)
			{
				AssetDatabase.CreateAsset(copy, path);
				return copy;
			}
			EditorUtility.CopySerialized(copy, saved); // keeps the guid
			Object.DestroyImmediate(copy);
			return saved;
		}

		private static void Param(AnimatorController c, string name, AnimatorControllerParameterType type)
		{
			if (c.parameters.All(p => p.name != name))
				c.AddParameter(name, type);
		}
	}
}
