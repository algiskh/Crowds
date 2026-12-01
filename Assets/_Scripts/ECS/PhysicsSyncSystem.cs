using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// The game uses physics only for queries (bullet / explosion / breakable overlaps): there is no Rigidbody, no
	/// trigger or collision callback anywhere. So PhysX does not simulate (<see cref="Init"/> switches
	/// Physics.simulationMode to Script). It used to step at 50 Hz and re-sync every moved mob collider, which is a
	/// static collider moved through its transform, on each step. Instead the collider transforms are synced once
	/// per frame, right before the first query (registered before BulletOverlapSystem, after every movement
	/// system). Queries now also see this frame's positions instead of the last FixedUpdate's.
	/// </summary>
	public sealed class PhysicsSyncSystem : IEcsInitSystem, IEcsRunSystem, IEcsDestroySystem
	{
		private SimulationMode _previousMode;

		public void Init(IEcsSystems systems)
		{
			_previousMode = Physics.simulationMode;
			Physics.simulationMode = SimulationMode.Script;
		}

		public void Run(IEcsSystems systems) => Physics.SyncTransforms();

		public void Destroy(IEcsSystems systems) => Physics.simulationMode = _previousMode;
	}
}
