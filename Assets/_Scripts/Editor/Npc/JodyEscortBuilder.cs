using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Jody as a companion in the game (<see cref="EscortNpc"/>, ECS.EscortSystem) — Tools ▸ Crowds ▸ Content ▸ Build Jody Escort:
	/// the cutscene Jody (CutsceneCharacters.BuildJody) at the size of the game's player, a controller of four states, the
	/// soldiers' health bar. → _Prefabs/Npc/JodyEscort.prefab. Docs/KeyLevelFeature.md.
	/// </summary>
	public static class JodyEscortBuilder
	{
		internal const string PrefabPath = "Assets/_Prefabs/Npc/JodyEscort.prefab";
		private const string ControllerPath = "Assets/_Animations/Npc/JodyEscort.controller";
		internal const string DeathClip = "Assets/Model/SoldierUCP/Animations/SoldierUCP@Death From The Back.fbx";
		private const float PlayerScale = 2f / 1.72f; // the player is 2 m tall in the game, 1.72 m in the cutscenes

		[MenuItem("Tools/Crowds/Content/Build Jody Escort")]
		public static GameObject Build()
		{
			if (AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.JodyPrefab) == null)
				CutsceneCharacters.BuildJody();
			var root = new GameObject("JodyEscort");
			try
			{
				var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.JodyPrefab), root.transform);
				PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
				body.name = "Body";
				Object.DestroyImmediate(body.GetComponent<CutsceneActor>());
				body.transform.localScale *= PlayerScale;
				body.transform.localPosition *= PlayerScale;
				var walk = CutsceneCharacters.Jody("Jody_Walk");
				float walkSpeed = CutsceneCharacters.Stride(body, walk, new List<float>());
				CutsceneCharacters.Jody("Jody_Idle").SampleAnimation(body, 0f);

				if (!body.TryGetComponent<Animator>(out var animator))
					animator = body.AddComponent<Animator>();
				animator.avatar = AssetDatabase.LoadAllAssetsAtPath(CutsceneCharacters.JodyModel).OfType<Avatar>().First();
				animator.runtimeAnimatorController = Controller(walk);
				animator.applyRootMotion = false;
				animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

				var agent = root.AddComponent<NavMeshAgent>();
				agent.radius = 0.35f;
				agent.height = 1.9f;
				agent.acceleration = 10f;
				agent.angularSpeed = 0f;
				agent.stoppingDistance = 0.1f;
				agent.avoidancePriority = 40; // at the lock the crowd goes round her
				agent.enabled = false;

				var npc = root.AddComponent<EscortNpc>();
				var so = new SerializedObject(npc);
				so.FindProperty("_animator").objectReferenceValue = animator;
				so.FindProperty("_agent").objectReferenceValue = agent;
				so.FindProperty("_indicator").objectReferenceValue = AllySoldierBuilder.BuildIndicator(root.transform);
				so.FindProperty("_walkClipSpeed").floatValue = walkSpeed;
				so.ApplyModifiedPropertiesWithoutUndo();
				var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
				Debug.Log($"[JodyEscort] {PrefabPath}: {(ok ? "saved" : "FAILED")}, walk {walkSpeed:0.00} m/s.");
				return saved;
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		private static AnimatorController Controller(AnimationClip walk)
		{
			AssetDatabase.DeleteAsset(ControllerPath);
			var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
			controller.AddParameter(new AnimatorControllerParameter { name = "WalkRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
			var machine = controller.layers[0].stateMachine;
			AnimatorState State(string name, AnimationClip clip)
			{
				var state = machine.AddState(name);
				state.motion = clip;
				state.writeDefaultValues = true;
				return state;
			}
			machine.defaultState = State(EscortNpc.IdleState, CutsceneCharacters.Jody("Jody_Idle"));
			State(EscortNpc.WorkState, CutsceneCharacters.Jody("Jody_Rummage"));
			var walking = State(EscortNpc.WalkState, walk);
			walking.speedParameter = "WalkRate";
			walking.speedParameterActive = true;
			State(EscortNpc.DeathState, AssetDatabase.LoadAllAssetsAtPath(DeathClip).OfType<AnimationClip>().First(c => !c.name.StartsWith("__")));
			return controller;
		}
	}
}
