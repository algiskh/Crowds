using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Content ▸ Setup Player Crouch: adds the "Crouch" parameter and state to the existing Player.controller (its clips are
	/// assigned by hand and by PlayerModelPipeline, so it is only added to, never made anew). The legs kneel by the liquidators' clip, the
	/// upper-body layer keeps the gun. Safe to re-run. See Docs/CrouchFeature.md.
	/// </summary>
	public static class PlayerCrouchSetup
	{
		private const string ControllerPath = "Assets/_Animations/Player/Player.controller";
		private const string ClipPath = "Assets/Model/Liquidator/Pro Rifle Pack/idle crouching.fbx";
		private const float Blend = 0.15f;

		[MenuItem("Tools/Crowds/Content/Setup Player Crouch")]
		public static void Setup()
		{
			var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
			var clip = AssetDatabase.LoadAllAssetsAtPath(ClipPath).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
			if (controller == null || clip == null || !clip.isHumanMotion)
			{
				Debug.LogError($"[PlayerCrouch] Needs {ControllerPath} and the humanoid clip {ClipPath} (Build Liquidator imports it).");
				return;
			}
			if (controller.parameters.All(p => p.name != PlayerAnimator.CrouchParam))
				controller.AddParameter(PlayerAnimator.CrouchParam, AnimatorControllerParameterType.Bool);
			var machine = controller.layers[0].stateMachine;
			AnimatorState Find(string name) => machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
			var crouch = Find("Crouch");
			if (crouch == null)
			{
				crouch = machine.AddState("Crouch");
				foreach (var (name, set) in new[] { ("Locomotion_Rifle", WeaponAnimationSet.Rifle), ("Locomotion_Pistol", WeaponAnimationSet.Pistol) })
				{
					var stand = Find(name);
					if (stand == null)
					{
						Debug.LogWarning($"[PlayerCrouch] No state {name}.");
						continue;
					}
					var down = stand.AddTransition(crouch);
					down.hasExitTime = false;
					down.duration = Blend;
					down.AddCondition(AnimatorConditionMode.If, 0f, PlayerAnimator.CrouchParam);
					var up = crouch.AddTransition(stand);
					up.hasExitTime = false;
					up.duration = Blend;
					up.AddCondition(AnimatorConditionMode.IfNot, 0f, PlayerAnimator.CrouchParam);
					up.AddCondition(AnimatorConditionMode.Equals, (int)set, PlayerAnimator.WeaponSetParam);
				}
			}
			crouch.motion = clip;
			EditorUtility.SetDirty(controller);
			AssetDatabase.SaveAssets();
			Debug.Log("[PlayerCrouch] Player.controller: Crouch is ready.");
		}
	}
}
