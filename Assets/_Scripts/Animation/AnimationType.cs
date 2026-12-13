using UnityEngine;

namespace Scene.Animation
{
	public enum AnimationType
	{
		Idle,
		Walk,
		Run,
		Attack,
		Die,
		Throw,
		ThrowCooldown,
		Aim,   // ranged windup: weapon raised, telegraph before the shot
		Shoot, // ranged shot: recoil, played when the bullet leaves the muzzle
		Skid,  // ice skid: off-balance wobble while gliding (MobSkidSystem); falls back to Idle if the view lacks it
		Victory, // celebration loop (Fatman); optional, not played by gameplay systems yet
		Charge,  // cutscene charge (Fatman); optional, not played by gameplay systems
		Jump,    // tick leap (TickSystem): crouch → push → tucked flight → landing
		Fallen,  // tick on its back, legs kicking (missed leap / knocked off a wall / shaken off)
		Parasite, // tick latched on the player, sucking
		Eat,     // zombie eating a fallen human (CorpseEatingSystem); optional
		RunAttack, // Attack's arms over the running legs (MobSwingSystem); composed by MobModelPipeline (LegsFromState)
		Sprint   // flat-out run of a charging mob (BossChargeSystem); optional, falls back to Run
	}

	/// <summary>
	/// Maps <see cref="AnimationType"/> to Animator state names and their precomputed hashes.
	/// Names MUST match the state names in the mob Animator controllers. Hashes are built once
	/// so the per-frame reconciliation loop never calls Animator.StringToHash.
	/// </summary>
	public static class AnimationTypes
	{
		private static readonly string[] _names =
		{
			"idle",            // Idle
			"walk",            // Walk
			"run",             // Run
			"attack",          // Attack
			"die",             // Die
			"throw",           // Throw
			"throw_cooldown",  // ThrowCooldown
			"aim",             // Aim
			"shoot",           // Shoot
			"skid",            // Skid
			"victory",         // Victory
			"charge",          // Charge
			"jump",            // Jump
			"fallen",          // Fallen
			"parasite",        // Parasite
			"eat",             // Eat
			"run_attack",      // RunAttack
			"sprint"           // Sprint
		};

		private static readonly int[] _hashes = BuildHashes();

		private static int[] BuildHashes()
		{
			var hashes = new int[_names.Length];
			for (int i = 0; i < _names.Length; i++)
				hashes[i] = Animator.StringToHash(_names[i]);
			return hashes;
		}

		public static int ToHash(this AnimationType type) => _hashes[(int)type];
		public static string ToStateName(this AnimationType type) => _names[(int)type];

		/// <summary>
		/// Maps an Animator state name (e.g. "run", "throw_cooldown") back to its <see cref="AnimationType"/>.
		/// Case-insensitive. Used by the VAT baker to label baked clips by animation type.
		/// </summary>
		public static bool TryFromStateName(string stateName, out AnimationType type)
		{
			for (int i = 0; i < _names.Length; i++)
			{
				if (string.Equals(_names[i], stateName, System.StringComparison.OrdinalIgnoreCase))
				{
					type = (AnimationType)i;
					return true;
				}
			}

			type = default;
			return false;
		}
	}
}
