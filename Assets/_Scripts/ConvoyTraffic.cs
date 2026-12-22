using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Everything on the "Колонна" level that isn't a mob: the column passing on the highway (a loop, until the last stage lets its tail
/// go by), the soldiers who walk both shoulders along with it, the story beat at the road block (the bitten fisherman limps up to
/// them, waves, one stops, shoots him and walks on), and Jody, who
/// then waits on the roof of the pickup and has a remark for whoever comes near in the middle of a fight. Scenery without navigation
/// and collisions; the stages come from MissionSystem. See Docs/RoadChapter.md.
/// </summary>
public sealed class ConvoyTraffic : MonoBehaviour
{
	private static readonly int Jog = Animator.StringToHash("jog"), Idle = Animator.StringToHash("idle"), Wave = Animator.StringToHash("wave"),
		Fall = Animator.StringToHash("fall"), Walk = Animator.StringToHash("walk"), Aim = Animator.StringToHash("aim"), Fire = Animator.StringToHash("fire"),
		Run = Animator.StringToHash("run"), Sit = Animator.StringToHash("sit"),
		Climb = Animator.StringToHash("climb"), ClimbDown = Animator.StringToHash("climbdown");

	[Header("Column")]
	[SerializeField] private Transform[] _vehicles;
	[SerializeField, Tooltip("x of the two lanes.")] private Vector2 _lanes = new(-12.6f, -18.4f);
	[SerializeField, Min(1f)] private float _loop = 196f, _speed = 8f;
	[SerializeField, Tooltip("The body of each vehicle without its wheels: it rides on the springs.")] private Transform[] _bodies;
	[SerializeField, Tooltip("How low each body sits on the springs, m.")] private float[] _sags;
	[SerializeField, Tooltip("Two for each vehicle, front and rear: they roll and climb the bumps.")] private Transform[] _axles;
	[SerializeField, Tooltip("Of the wheels, m.")] private float[] _radii;
	[SerializeField, Tooltip("How much of the road gets through the springs: 1 = as it is.")] private float _bounce = 1.3f;
	[SerializeField, Tooltip("How far a vehicle falls back or catches up, m.")] private float _drift = 1.8f;
	[SerializeField] private ParticleSystem _smoke;
	[SerializeField, Tooltip("End of the exhaust pipe of each vehicle, in the frame of its body.")] private Vector3[] _pipes;
	[SerializeField, Tooltip("How much each one smokes: 1 = an old truck.")] private float[] _fumes;

	[Header("Fisherman")]
	[SerializeField] private Animator _witness;
	[SerializeField] private Vector3 _from = new(-6.4f, -0.5f, 17f), _to = new(-6.4f, -0.5f, 5f);
	[SerializeField, Tooltip("Ground speed of the jog clip, m/s: the feet must not slide.")] private float _jogSpeed = 2f;

	[Header("Soldiers")]
	[SerializeField, Tooltip("The one who shoots the fisherman is the last on the near shoulder. They walk the shoulders the way the column goes, in a loop; their parents are what moves.")] private PlayerAnimator[] _soldiers;
	[SerializeField] private GunConfig _gun;
	[SerializeField] private float _walkSpeed = 1.5f;
	[SerializeField, Min(1f)] private float _walkLoop = 130f;
	[SerializeField] private AudioSource _shot;
	[SerializeField] private GameObject _flash;

	[Header("Jody")]
	[SerializeField, Tooltip("Its parent is what moves.")] private Animator _jody;
	[SerializeField] private float _runSpeed = 4.2f;
	[SerializeField, Min(0.1f), Tooltip("Length of the climb clip, s.")] private float _climbTime = 0.7f;
	[SerializeField, Tooltip("From the motorhome to the road block.")] private Vector3[] _wayOut;
	[SerializeField, Tooltip("From the road block to the pickup: near its tail, at its tail, up into the bed, to the cab, up onto the roof.")] private Vector3[] _wayUp;
	[SerializeField, Tooltip("From the tail of the pickup back to the motorhome.")] private Vector3[] _wayHome;
	[SerializeField] private Transform _seat;
	[SerializeField] private DialogueConfig[] _remarks;
	[SerializeField, Min(1f)] private float _remarkDistance = 4.5f;

	private const float SoldierBlob = 0.62f, VehicleBlob = 1.3f; // radius, m; share of the body (the edge of the oval is soft)
	private readonly List<Matrix4x4> _blobs = new();
	private Rect[] _footprints; // of the vehicles, x and z of their own space

	private const float HopTime = 0.45f, HopHeight = 0.3f, RemarkPause = 10f;

	// A vehicle on its springs: where its body is and how fast it moves, all relative to rest.
	private struct Ride
	{
		public float Heave, Pitch, Roll, HeaveSpeed, PitchSpeed, RollSpeed;
		public float Drift, Speed, Pull, Spin, Puffs; // Pull = smoothed acceleration, m/s²
		public bool Moving;
	}
	private Ride[] _rides;
	private float _time;

	private DifficultyLevel _stage;
	private float _distance;

	private const float HaltAt = 9f, SeenFrom = 14f, PastBy = 6f; // m from the shooter to the fisherman; from him to the soldier before

	private PlayerAnimator _shooter; // the one who has stopped
	private PlayerAnimator _last;    // he again: from then on nobody new comes along the near shoulder
	private int _witnessState, _shooterState;
	private bool _running;
	private float _stood, _waited, _aimed, _sinceShot = -1f;

	private enum Place { Van, Lookout, Roof, Gone }
	private Place _place, _next;
	private enum Gait { Run, Climb, Down, Hop, Step }
	private readonly List<(Vector3 to, Gait how)> _route = new(); // empty = she stays where she is
	private int _leg, _jodyState;
	private Vector3 _legFrom;
	private float _done; // share of a climb or a jump

	private int _said;
	private float _quiet = RemarkPause;
	private bool _near;

	private void Start()
	{
		for (int i = 0; i < _soldiers.Length; i++)
		{
			_soldiers[i].SetWeapon(_gun);
			_soldiers[i].Animator.Play(Walk, 0, i * 0.37f % 1f); // not in step
			BlobShadows.DisableRealShadows(_soldiers[i].transform.parent.gameObject); // after SetWeapon: the gun too
		}
		_footprints = new Rect[_vehicles.Length];
		for (int i = 0; i < _vehicles.Length; i++)
		{
			_footprints[i] = Footprint(_vehicles[i]);
			BlobShadows.DisableRealShadows(_vehicles[i].gameObject);
		}
	}

	// Blobs instead of real shadows: the column and the infantry cost the phone 5 ms in the shadow map (Docs/MobilePerf.md).
	// Not in Tick: they must stay while the game is paused.
	private void LateUpdate()
	{
		_blobs.Clear();
		foreach (var soldier in _soldiers)
			if (soldier.transform.parent.gameObject.activeInHierarchy)
				BlobShadows.Add(_blobs, soldier.transform.parent.position, SoldierBlob);
		for (int i = 0; i < _vehicles.Length; i++)
		{
			var car = _vehicles[i];
			if (!car.gameObject.activeInHierarchy)
				continue;
			var at = _footprints[i].center;
			BlobShadows.Add(_blobs, car.TransformPoint(new Vector3(at.x, 0f, at.y)), car.rotation, _footprints[i].size * VehicleBlob);
		}
		BlobShadows.Draw(_blobs);
	}

	private static Rect Footprint(Transform car)
	{
		Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
		foreach (var part in car.GetComponentsInChildren<MeshRenderer>())
		{
			var toCar = car.worldToLocalMatrix * part.localToWorldMatrix;
			var box = part.localBounds;
			for (int i = 0; i < 8; i++)
			{
				var corner = toCar.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
				min = Vector2.Min(min, new Vector2(corner.x, corner.z));
				max = Vector2.Max(max, new Vector2(corner.x, corner.z));
			}
		}
		return min.x <= max.x ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : default;
	}

	/// <summary>A stage has begun (MissionSystem). The first call after a checkpoint respawn may be any of them.</summary>
	public void Stage(DifficultyLevel level)
	{
		_stage = level;
		if (level == DifficultyLevel.level1)
			_running = true;
		else if (level > DifficultyLevel.level1 && !_running)
		{
			// Respawned after the scene: he already lies there, she is on the roof.
			_running = true;
			_sinceShot = 1000f;
			_witness.gameObject.SetActive(true);
			_witness.transform.SetLocalPositionAndRotation(_to, Quaternion.Euler(0f, 180f, 0f));
			_witness.Play(Fall, 0, 1f);
			_witnessState = Fall;
			foreach (var soldier in _soldiers)
				if (IsNear(soldier) || level >= DifficultyLevel.level6)
					soldier.transform.parent.gameObject.SetActive(false);
			_place = level > DifficultyLevel.level2 ? Place.Roof : Place.Lookout;
			if (_place == Place.Roof)
			{
				_jody.transform.parent.SetPositionAndRotation(_seat.position, _seat.rotation);
				_jody.Play(Sit);
			}
			else
				_jody.transform.parent.localPosition = _wayOut[^1];
		}
		_near = false;
	}

	/// <summary>A line for the player who has just walked up to her perch, or null. <paramref name="free"/> = nobody talks now.</summary>
	public DialogueConfig Remark(Vector3 player, bool free)
	{
		_quiet += Time.deltaTime; // called every frame of the game, like Tick
		if (_place != Place.Roof || _route.Count > 0 || _stage <= DifficultyLevel.level2 || _stage >= DifficultyLevel.level7)
			return null;
		var to = _seat.position - player;
		to.y = 0f;
		float reach = _near ? _remarkDistance + 2f : _remarkDistance;
		bool near = to.sqrMagnitude < reach * reach;
		if (!near)
			_near = false;
		if (!near || _near || !free || _quiet < RemarkPause || _remarks.Length == 0)
			return null;
		_near = true;
		_quiet = 0f;
		return _remarks[_said++ % _remarks.Length];
	}

	/// <summary>Called every frame: she sets off once the talk is over.</summary>
	public void Talking(bool talking)
	{
		if (talking || _route.Count > 0)
			return;
		if (_place == Place.Van)
			Go(Place.Lookout, _wayOut);
		else if (_place == Place.Lookout && _stage >= DifficultyLevel.level2)
		{
			_route.Add((_wayUp[0], Gait.Run));
			_route.Add((_wayUp[1], Gait.Run));
			_route.Add((_wayUp[2], Gait.Climb));
			_route.Add((_wayUp[3], Gait.Run));
			_route.Add((_wayUp[4], Gait.Climb));
			Go(Place.Roof);
		}
		else if (_place == Place.Roof && _stage >= DifficultyLevel.level7)
		{
			_route.Add((_wayUp[4], Gait.Step)); // down the same way, backwards off the roof
			_route.Add((_wayUp[3], Gait.Down));
			_route.Add((_wayUp[2], Gait.Run));
			_route.Add((_wayUp[0], Gait.Hop));
			Go(Place.Gone, _wayHome);
		}
	}

	/// <summary>WorldFreezeSystem stops every other animator; a PlayerAnimator has to be told.</summary>
	public void SetPaused(bool paused)
	{
		foreach (var soldier in _soldiers)
			soldier.SetPaused(paused);
	}

	/// <summary>Not Unity's Update: MissionSystem doesn't call it while the game is paused (the menu, a perk card).</summary>
	public void Tick(float dt)
	{
		Column(dt);
		March(dt);
		if (_running)
			Scene(dt);
		Jody(dt);
	}

	private void Column(float dt)
	{
		if (dt < 0.0001f)
			return;
		_rides ??= new Ride[_vehicles.Length];
		_distance += dt * _speed;
		_time += dt;
		bool tail = _stage >= DifficultyLevel.level6;
		float step = _loop / _vehicles.Length;
		for (int i = 0; i < _vehicles.Length; i++)
		{
			var car = _vehicles[i];
			if (!car.gameObject.activeSelf)
				continue;
			ref var ride = ref _rides[i];
			// Nobody keeps the distance exactly: each one falls back and catches up, and wanders a little in its lane.
			float drift = Noise(_time * 0.22f + i * 7.7f, 1.5f) * _drift;
			var before = car.localPosition;
			float z = Mathf.Repeat(_distance + i * step + drift, _loop) - _loop * 0.5f;
			float x = (i % 3 == 0 ? _lanes.y : _lanes.x) + Noise(_distance * 0.03f + i * 5.1f, 4.5f) * 0.3f;
			if (tail && before.z - z > _loop * 0.5f) // that was the last time it went by
			{
				car.gameObject.SetActive(false);
				continue;
			}
			float speed = ride.Moving ? _speed + (drift - ride.Drift) / dt : _speed;
			if (ride.Moving)
				ride.Pull = Mathf.Lerp(ride.Pull, (speed - ride.Speed) / dt, 1f - Mathf.Exp(-6f * dt));
			ride.Drift = drift;
			ride.Speed = speed;
			float yaw = ride.Moving ? Mathf.Atan2(x - before.x, speed * dt) * Mathf.Rad2Deg : 0f;
			ride.Moving = true;
			car.localPosition = new Vector3(x, -0.46f, z);
			car.localRotation = Quaternion.Slerp(car.localRotation, Quaternion.Euler(0f, yaw, 0f), 1f - Mathf.Exp(-5f * dt));
			Spring(i, ref ride, z, dt);
			Smoke(i, ref ride, z, dt);
		}
	}

	private static float Noise(float at, float row) => (Mathf.PerlinNoise(at, row) - 0.5f) * 2f;

	// Height of the road under a wheel: gentle waves and a patch every 23 m. Both axles meet the same bump, one after the other.
	private static float Road(float z, float row)
	{
		float patch = Mathf.Repeat(z + row * 7f, 23f);
		return Mathf.PerlinNoise(z * 0.45f + 100f, row) * 0.05f + (patch < 0.9f ? Mathf.Sin(patch / 0.9f * Mathf.PI) * 0.045f : 0f) - 0.02f;
	}

	// The wheels follow the road; the body hangs over them on soft springs, nods when it speeds up or slows down and swings on a while.
	private void Spring(int i, ref Ride ride, float z, float dt)
	{
		Transform front = _axles[i * 2], rear = _axles[i * 2 + 1];
		float zf = front.localPosition.z, zr = rear.localPosition.z, row = i % 3 == 0 ? 11.3f : 2.3f;
		float fl = Road(z + zf, row), fr = Road(z + zf, row + 3.1f), rl = Road(z + zr, row), rr = Road(z + zr, row + 3.1f);
		float radius = _radii[i];
		ride.Spin = Mathf.Repeat(ride.Spin + ride.Speed * dt / radius * Mathf.Rad2Deg, 360f);
		const float track = 2.4f;
		float spin = ride.Spin;
		Roll(front, fl, fr);
		Roll(rear, rl, rr);

		bool heavy = _sags[i] > 0.1f;
		float rate = heavy ? 7.5f : 11f, damp = heavy ? 0.24f : 0.42f; // 1/s; share of the critical damping
		float gain = heavy ? _bounce : _bounce * 0.7f, nod = heavy ? 2.4f : 1.2f;
		float wheelbase = Mathf.Max(1f, zf - zr);
		Swing(ref ride.Heave, ref ride.HeaveSpeed, ((fl + fr + rl + rr) * 0.25f + Noise(z * 0.16f, row + 20.7f) * 0.05f) * gain); // long waves the wheels don't show
		Swing(ref ride.Pitch, ref ride.PitchSpeed, (rl + rr - fl - fr) * 0.5f / wheelbase * Mathf.Rad2Deg * gain - Mathf.Clamp(ride.Pull, -1.5f, 1.5f) * nod);
		Swing(ref ride.Roll, ref ride.RollSpeed, ((fr + rr - fl - rl) * 0.5f / track * Mathf.Rad2Deg + Noise(z * 0.12f, row + 31.7f) * 1.3f) * gain);
		_bodies[i].SetLocalPositionAndRotation(Vector3.up * (ride.Heave - _sags[i]), Quaternion.Euler(ride.Pitch, 0f, ride.Roll));
		return;

		void Roll(Transform axle, float left, float right)
		{
			var at = axle.localPosition;
			at.y = radius + (left + right) * 0.5f;
			axle.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, 0f, (right - left) / track * Mathf.Rad2Deg) * Quaternion.Euler(spin, 0f, 0f));
		}

		void Swing(ref float value, ref float speed, float to)
		{
			for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.02f)
			{
				float t = Mathf.Min(left, 0.02f);
				speed += ((to - value) * rate * rate - 2f * damp * rate * speed) * t;
				value += speed * t;
			}
		}
	}

	// All the exhausts are one particle system: one draw call.
	private void Smoke(int i, ref Ride ride, float z, float dt)
	{
		float fumes = _fumes[i], push = Mathf.Clamp01(ride.Pull * 1.5f); // on the gas = thicker
		if (_smoke == null || Mathf.Abs(z) > 45f)
			return;
		ride.Puffs += dt * fumes * (10f + 6f * push);
		if (ride.Puffs < 1f)
			return;
		ride.Puffs -= Mathf.Floor(ride.Puffs);
		var pipe = _pipes[i];
		var car = _vehicles[i];
		var blow = pipe.y > 1.5f ? new Vector3(Random.Range(-0.3f, 0.3f), 2.6f, 0f) : new Vector3(Random.Range(-0.2f, 0.4f), 0.9f, -0.9f);
		_smoke.Emit(new ParticleSystem.EmitParams
		{
			position = _bodies[i].TransformPoint(pipe),
			velocity = car.rotation * (blow + Vector3.forward * (ride.Speed * 0.35f)),
			startSize = Random.Range(0.38f, 0.6f) * (0.4f + 0.6f * fumes),
			startLifetime = Random.Range(1.2f, 1.7f) * (0.4f + 0.7f * fumes),
			startColor = new Color(0.07f, 0.068f, 0.066f, Mathf.Clamp01(fumes * (0.5f + 0.2f * push))),
			rotation = Random.Range(0f, 360f),
			angularVelocity = Random.Range(-40f, 40f),
		}, 1);
	}

	// The near shoulder empties once the one who will shoot the fisherman is chosen: the others walk on out of sight and don't come
	// back, he follows after the shot, so nobody strolls there among the zombies. The far one empties in the last wave but one.
	private void March(float dt)
	{
		bool over = _stage >= DifficultyLevel.level5;
		var eye = Camera.main;
		foreach (var soldier in _soldiers)
		{
			var body = soldier.transform.parent;
			LowerGun(soldier, soldier != _shooter, dt);
			if (soldier == _shooter || !body.gameObject.activeSelf)
				continue;
			Turn(body, Vector3.forward, 160f * dt);
			var at = body.localPosition + Vector3.forward * (_walkSpeed * dt);
			bool leaves = IsNear(soldier) ? _last != null && (soldier != _last || _sinceShot >= 0f) : over;
			bool gone = at.z > _walkLoop * 0.5f;
			if (gone && !leaves)
				at.z -= _walkLoop;
			body.localPosition = at;
			if (leaves && (gone || eye != null && !Sees(eye, body.position + Vector3.up)))
				body.gameObject.SetActive(false);
		}
	}

	// The arms of the idle over the walking legs; off for the one who aims.
	private static void LowerGun(PlayerAnimator soldier, bool low, float dt)
	{
		var animator = soldier.Animator;
		if (animator.layerCount < 2 || !animator.isActiveAndEnabled)
			return;
		float weight = animator.GetLayerWeight(1), to = low ? 1f : 0f;
		if (weight != to)
			animator.SetLayerWeight(1, Mathf.MoveTowards(weight, to, 4f * dt));
	}

	private bool IsNear(PlayerAnimator soldier) => soldier.transform.parent.localPosition.x >= _lanes.x;

	private static bool Sees(Camera eye, Vector3 point)
	{
		var p = eye.WorldToViewportPoint(point);
		return p.z > 0f && p.x is > -0.1f and < 1.1f && p.y is > -0.15f and < 1.15f;
	}

	// ------------------------------------------------------------------ the fisherman

	private void Scene(float dt)
	{
		var body = _witness.transform;
		if (_witnessState == 0)
		{
			_witness.gameObject.SetActive(true);
			body.localPosition = _from;
			Enter(_witness, ref _witnessState, Jog, 0f);
		}
		if (_witnessState == Jog)
		{
			body.localRotation = Quaternion.LookRotation(_to - _from);
			body.localPosition = Vector3.MoveTowards(body.localPosition, _to, _jogSpeed * dt);
			// Who will shoot is known early (once the camera has settled), so that nobody comes after him.
			if (_last == null && (body.localPosition - _from).magnitude > _jogSpeed && Camera.main is { } early)
				_last = Shooter(early, _walkSpeed * ((_to - body.localPosition).magnitude / _jogSpeed + 2.9f) - PastBy);
			if ((body.localPosition - _to).sqrMagnitude < 0.001f)
				Enter(_witness, ref _witnessState, Idle, 0.35f);
		}
		else if (_witnessState == Idle)
		{
			if ((_stood += dt) > 1.3f)
				Enter(_witness, ref _witnessState, Wave, 0.3f);
		}

		if (_sinceShot < 0f)
		{
			// Halts at a distance and takes aim while the other still runs; from farther away if he isn't that near when the other waves.
			float left = _last != null ? _to.z - _last.transform.parent.localPosition.z : float.MaxValue;
			if (_shooter == null && (left < HaltAt || _witnessState == Wave && ((_waited += dt) > 3f || left < SeenFrom)))
			{
				_shooter = _last != null ? _last : _last = Shooter(Camera.main, 0f);
				if (_shooter != null)
					Enter(_shooter.Animator, ref _shooterState, Aim, 0.3f);
			}
			if (_shooter == null)
				return;
			var at = _shooter.transform.parent;
			Turn(at, body.localPosition - at.localPosition, 160f * dt);
			if (_witnessState != Wave)
				return;
			_aimed += dt;
			if (_aimed > 1.6f && _witness.GetCurrentAnimatorStateInfo(0).normalizedTime > 0.35f)
			{
				_sinceShot = 0f;
				_shot.Play();
				Enter(_shooter.Animator, ref _shooterState, Fire, 0.05f);
				Enter(_witness, ref _witnessState, Fall, 0.08f);
				_flash.transform.position = at.position + at.forward * 1.15f + Vector3.up * 1.5f;
			}
			return;
		}
		if (_shooter == null)
			return;
		_sinceShot += dt;
		_flash.SetActive(_sinceShot < 0.1f);
		if (_sinceShot > 0.6f && _shooterState == Fire)
			Enter(_shooter.Animator, ref _shooterState, Aim, 0.2f);
		if (_sinceShot < 2.2f)
			return;
		Enter(_shooter.Animator, ref _shooterState, Walk, 0.35f);
		_shooter = null; // past the body and out of sight, as if nothing had happened
	}

	// Of the soldiers of this shoulder who are still behind the fisherman after so many metres more: the last one in sight, or else
	// the first one.
	private PlayerAnimator Shooter(Camera eye, float ahead)
	{
		PlayerAnimator nearest = null, lastSeen = null;
		float best = float.MinValue, tail = float.MaxValue;
		foreach (var soldier in _soldiers)
		{
			float z = soldier.transform.parent.localPosition.z + ahead;
			if (!IsNear(soldier) || z > _to.z)
				continue;
			if (z < tail && eye != null && Sees(eye, soldier.transform.parent.position + Vector3.up))
				(tail, lastSeen) = (z, soldier);
			if (z > best)
				(best, nearest) = (z, soldier);
		}
		return lastSeen != null ? lastSeen : nearest;
	}

	// ------------------------------------------------------------------ Jody

	// Adds a run over the points to what is in the route already.
	private void Go(Place next, Vector3[] run = null)
	{
		_next = next;
		if (run != null)
			foreach (var point in run)
				_route.Add((point, Gait.Run));
		_leg = 0;
		_jodyState = 0;
		_legFrom = _jody.transform.parent.localPosition;
		Step();
	}

	// Begins the leg.
	private void Step()
	{
		_done = 0f;
		int state = _route[_leg].how switch { Gait.Climb => Climb, Gait.Down => ClimbDown, Gait.Step => Idle, _ => Run };
		if (state == _jodyState && state == Run)
			return;
		Enter(_jody, ref _jodyState, state, state == Run ? 0.18f : 0.1f);
	}

	private void Jody(float dt)
	{
		var body = _jody.transform.parent;
		if (_route.Count == 0)
		{
			if (_place == Place.Roof) // sits down
				body.SetPositionAndRotation(Vector3.Lerp(body.position, _seat.position, 1f - Mathf.Exp(-9f * dt)),
					Quaternion.Slerp(body.rotation, _seat.rotation, 1f - Mathf.Exp(-9f * dt)));
			return;
		}

		var (to, how) = _route[_leg];
		if (how != Gait.Step)
			Turn(body, how == Gait.Down ? _legFrom - to : to - _legFrom, 540f * dt);
		if (how is Gait.Climb or Gait.Down or Gait.Hop)
		{
			// The climb clip has her feet at the origin at both ends; the way between them is this line.
			_done = Mathf.Min(1f, _done + dt / (how == Gait.Hop ? HopTime : _climbTime));
			body.localPosition = Vector3.Lerp(_legFrom, to, _done) + Vector3.up * (how == Gait.Hop ? 4f * HopHeight * _done * (1f - _done) : 0f);
			if (_done < 1f)
				return;
		}
		else
		{
			body.localPosition = Vector3.MoveTowards(body.localPosition, to, (how == Gait.Step ? 2f : _runSpeed) * dt);
			if ((body.localPosition - to).sqrMagnitude > 0.0001f)
				return;
		}
		_legFrom = to;
		if (++_leg < _route.Count)
		{
			Step();
			return;
		}
		_route.Clear();
		_place = _next;
		if (_place == Place.Gone)
			body.gameObject.SetActive(false); // inside, at the wheel
		else
			_jody.CrossFadeInFixedTime(_place == Place.Roof ? Sit : Idle, 0.25f);
	}

	// ------------------------------------------------------------------ helpers

	private static void Enter(Animator animator, ref int current, int state, float fade)
	{
		current = state;
		animator.CrossFadeInFixedTime(state, fade, 0, 0f);
	}

	private static void Turn(Transform body, Vector3 to, float degrees)
	{
		to.y = 0f;
		if (to.sqrMagnitude > 0.0001f)
			body.localRotation = Quaternion.RotateTowards(body.localRotation, Quaternion.LookRotation(to), degrees);
	}
}
