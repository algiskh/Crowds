using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ECS
{
	/// <summary>
	/// Dialogues (<see cref="DialogueConfig"/>, started with <c>world.StartDialogue</c>): lines at the bottom of the screen
	/// (<see cref="DialogueView"/>) over the live world, the camera doesn't change. The player can't move, shoot or turn
	/// (<see cref="InputLockComponent"/>), only go on: click / tap / Space / Enter / gamepad A = next line, the button /
	/// Esc / gamepad B or Start = skip it all. The player's death ends it. A bark (<c>world.StartBark</c>) is the same panel,
	/// smaller, over the running game: no lock, no input, gone after a few seconds. See Docs/DialogueFeature.md.
	/// </summary>
	public sealed class DialogueSystem : IEcsRunSystem
	{
		private const float InputDelay = 0.25f;  // a fresh line ignores the press that brought it
		private const float UnlockDelay = 0.2f;  // the last press isn't a shot or a pause

		private DialogueView _view;
		private DialogueConfig _config;
		private int _shown;
		private float _timer;
		private bool _locking, _wasLocked;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			bool active = world.IsDialogueActive();
			if (!active && !_locking)
			{
				RunBark(world);
				return;
			}
			if (active)
				world.DeleteAllWith<BarkComponent>();
			_timer += Time.unscaledDeltaTime;

			if (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
			{
				world.DeleteAllWith<DialogueComponent>();
				_locking = false; // the lock is the fail sequence's now
				Close();
				return;
			}

			if (!active)
			{
				Close();
				if (_timer < UnlockDelay)
					return;
				_locking = false;
				if (!_wasLocked)
					world.GetAsSingleton<InputLockComponent>().Locked = false;
				return;
			}

			ref var inputLock = ref world.GetAsSingleton<InputLockComponent>();
			if (!_locking)
			{
				_locking = true;
				_wasLocked = inputLock.Locked;
			}
			inputLock.Locked = true;

			ref var dialogue = ref world.GetAsSingleton<DialogueComponent>();
			if (_view == null)
				_view = DialogueView.Create();
			Cursor.visible = true;
			if (dialogue.Config != _config || dialogue.Line != _shown)
				ShowLine(dialogue);

			ReadInput(out bool next, out bool skip);
			if (_timer < InputDelay)
				return;
			if (next)
				dialogue.Line++;
			if (skip || dialogue.Line >= dialogue.Config.Lines.Count)
			{
				world.DeleteAllWith<DialogueComponent>();
				Close();
				_timer = 0f;
			}
			else if (next)
			{
				ShowLine(dialogue);
			}
		}

		private void RunBark(EcsWorld world)
		{
			if (!world.TryGetAsSingleton<BarkComponent>(out _))
				return;
			ref var bark = ref world.GetAsSingleton<BarkComponent>();
			if (bark.Timer > 0f)
			{
				bark.Timer -= Time.deltaTime;
				if (bark.Timer <= 0f)
					bark.Line++;
			}
			bool failing = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
			if (failing || bark.Line >= bark.Config.Lines.Count)
			{
				world.DeleteAllWith<BarkComponent>();
				Close();
				return;
			}
			if (bark.Timer > 0f)
				return;
			var line = bark.Config.Lines[bark.Line];
			bark.Timer = Mathf.Clamp(1.5f + line.Text.Length * 0.05f, 2.5f, 6f); // time to read it
			if (_view == null)
				_view = DialogueView.Create();
			_view.Show(line, bark: true);
		}

		private void ShowLine(in DialogueComponent dialogue)
		{
			_config = dialogue.Config;
			_shown = dialogue.Line;
			_timer = 0f;
			_view.Show(dialogue.Config.Lines[dialogue.Line]);
		}

		private void Close()
		{
			_config = null;
			if (_view != null)
				_view.Hide();
		}

		private void ReadInput(out bool next, out bool skip)
		{
			_view.ConsumeClicks(out next, out skip);
			var keys = Keyboard.current;
			if (keys != null)
			{
				next |= keys.spaceKey.wasPressedThisFrame || keys.enterKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame;
				skip |= keys.escapeKey.wasPressedThisFrame; // also the Android back button
			}
			var pad = Gamepad.current;
			if (pad != null)
			{
				next |= pad.buttonSouth.wasPressedThisFrame;
				skip |= pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame;
			}
		}
	}

	public static class DialogueExtensions
	{
		/// <summary>Starts a dialogue instead of the current one, if any. Empty or null = nothing happens.</summary>
		public static void StartDialogue(this EcsWorld world, DialogueConfig config)
		{
			if (config == null || config.Lines.Count == 0)
				return;
			world.DeleteAllWith<DialogueComponent>();
			ref var dialogue = ref world.CreateSimpleEntity<DialogueComponent>();
			dialogue.Config = config;
			dialogue.Line = 0;
		}

		/// <summary>Shows the lines over the running game, one after the other; a dialogue replaces them.</summary>
		public static void StartBark(this EcsWorld world, DialogueConfig config)
		{
			if (config == null || config.Lines.Count == 0 || world.IsDialogueActive())
				return;
			world.DeleteAllWith<BarkComponent>();
			ref var bark = ref world.CreateSimpleEntity<BarkComponent>();
			bark.Config = config;
			bark.Line = 0;
			bark.Timer = 0f;
		}

		public static bool IsDialogueActive(this EcsWorld world) => world.TryGetAsSingleton<DialogueComponent>(out _);
	}
}
