using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;

namespace ECS
{
	/// <summary>
	/// Plays this frame's queued one-shots, clustered (<see cref="SfxPlayer.Flush"/>).
	/// Registered after EffectsSystem — the last system that queues sounds. Docs/SfxClusteringFeature.md.
	/// </summary>
	public class SfxSystem : IEcsRunSystem
	{
		private readonly EcsCustomInject<SfxPlayer> _sfx = default;

		public void Run(IEcsSystems systems)
		{
			_sfx.Value?.Flush();
		}
	}
}
