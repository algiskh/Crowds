using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ECS
{
	/// <summary>
	/// Feeds the "Crowds/Lit See-Through" shader: every frame writes the player's screen position, eye depth and feet
	/// height into shader globals (<see cref="SeeThroughShader"/>), so environment materials cut a soft dithered round
	/// hole where they cover the player. Cost: four SetGlobalVector calls per frame, plus <see cref="SeeThroughCulling"/>:
	/// a bounds test per see-through renderer, giving the ones the hole can't reach a cut-free (non-discarding) material.
	/// Settings: PlayerConfig.SeeThrough. Registered last — after the final CameraShakeSystem — so it sees the
	/// camera exactly where it renders. On destroy (scene change) the effect is switched off, so other scenes
	/// (main menu) draw the same materials as plain Lit.
	/// </summary>
	public sealed class SeeThroughSystem : IEcsRunSystem, IEcsDestroySystem
	{
		private float _strength;
		private readonly SeeThroughCulling _culling = new();

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var settings = world.GetAsSingleton<MainHolderComponent>().Value.PlayerConfig?.SeeThrough;
			Camera cam = world.TryGetAsSingleton<CameraComponent>(out var camComponent) ? camComponent.Value : null;
			Transform player = world.TryGetAsSingleton<PlayerComponent>(out var playerComponent) && playerComponent.Value != null
				? playerComponent.Value.transform
				: null;

			if (settings == null || cam == null || player == null)
			{
				_strength = 0f;
				SeeThroughShader.Disable();
				return;
			}

			Vector3 focus = player.position + Vector3.up * settings.FocusHeight;
			Vector3 viewport = cam.WorldToViewportPoint(focus);
			bool visible = viewport.z > 0f;

			float target = settings.Enabled && visible && player.gameObject.activeInHierarchy ? 1f : 0f;
			_strength = Mathf.MoveTowards(_strength, target, settings.FadeSpeed * Time.unscaledDeltaTime);

			// viewport.z = distance along the camera forward = the shader's linear eye depth.
			Shader.SetGlobalVector(SeeThroughShader.CenterId,
				new Vector4(viewport.x, viewport.y, settings.Radius, viewport.z));
			Shader.SetGlobalVector(SeeThroughShader.ParamsId,
				new Vector4(settings.EdgeSoftness, settings.DepthMargin, settings.DepthFade, _strength));
			Shader.SetGlobalVector(SeeThroughShader.HeightId,
				new Vector4(player.position.y + settings.HeightOffset, settings.HeightFade, settings.GhostRadius, settings.GhostCut));

			// Frame-varying dither only when TAA is there to accumulate it; without TAA it would just shimmer.
			bool taa = cam.TryGetComponent<UniversalAdditionalCameraData>(out var camData)
			           && camData.antialiasing == AntialiasingMode.TemporalAntiAliasing;
			float noiseOffset = taa ? 5.588238f * (Time.frameCount % 64) : 0f;
			float occluderMinTop = player.position.y + settings.PlayerHeight * settings.MinOccluderHeightShare;
			Shader.SetGlobalVector(SeeThroughShader.OccluderId,
				new Vector4(occluderMinTop, settings.OccluderHeightFade, noiseOffset,
					player.position.y + settings.GhostMinOccluderHeight));

			// Renderers the cut can't reach now draw with the cut-free (non-discarding) material copy.
			float cutTopY = Mathf.Max(occluderMinTop, player.position.y + settings.HeightOffset);
			float reachRadius = settings.GhostCut > 0f ? Mathf.Max(settings.Radius, settings.GhostRadius) : settings.Radius;
			_culling.Update(cam, _strength, viewport, reachRadius, settings.DepthMargin, cutTopY);
		}

		public void Destroy(IEcsSystems systems)
		{
			_culling.Release();
			SeeThroughShader.Disable();
		}
	}
}
