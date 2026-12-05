using System.Collections.Generic;
using Leopotam.EcsLite;
using Scene.Animation;
using UnityEngine;
using UnityEngine.Rendering;

namespace ECS
{
	/// <summary>
	/// Draws crowd mobs (those with a <see cref="CrowdInstanceComponent"/>) as GPU-instanced Vertex
	/// Animation Textures instead of SkinnedMeshRenderers. Each frame it reconciles the mob's requested
	/// <see cref="AnimationStateComponent"/> into a baked clip, advances playback time, computes the VAT
	/// frame, and batches instances per <see cref="CrowdAnimationLibrary"/> into DrawMeshInstanced calls.
	///
	/// Runs after MoveSystem/AnimationSystem so mob transforms are up to date for this frame.
	/// </summary>
	public class CrowdRenderSystem : IEcsRunSystem
	{
		private const int BatchSize = 1023; // Graphics.DrawMeshInstanced hard limit per call

		private static readonly int FrameId = Shader.PropertyToID("_Frame");
		private static readonly int ColorId = Shader.PropertyToID("_InstColor");
		private static readonly int VatWId = Shader.PropertyToID("_VatWidth");
		private static readonly int VatHId = Shader.PropertyToID("_VatHeight");
		private static readonly int VatVcId = Shader.PropertyToID("_VatVertexCount");

		private readonly Dictionary<CrowdAnimationLibrary, Batch> _batches = new();
		private readonly Matrix4x4[] _drawMatrices = new Matrix4x4[BatchSize];
		private readonly float[] _drawFrames = new float[BatchSize];
		private readonly Vector4[] _drawColors = new Vector4[BatchSize];
		private MaterialPropertyBlock _mpb;

		// CPU frustum culling: instanced draws have no per-instance culling, so every crowd mob (most of a wave
		// walks in from off screen, the spawn ring) went through the vertex shader. A mob is skipped when its body sphere
		// lies CullMargin beyond any frustum plane. Crowd mobs cast no real shadows (blob shadows, BlobShadowSystem), so
		// the margin only covers the body itself.
		private const float BodyCentreHeight = 0.9f;
		private const float CullMargin = 1.5f;
		private readonly Plane[] _frustum = new Plane[6];

		public CrowdRenderSystem()
		{
			// _InstColor defaults to 0 (=> black) if never set. Each frame we overwrite [0..n) from the
			// batch's per-instance tints (MobConfig.Tint); this white seed just keeps any untouched tail
			// slots harmless.
			for (int i = 0; i < _drawColors.Length; i++)
				_drawColors[i] = Vector4.one;
		}

		private sealed class Batch
		{
			public readonly List<Matrix4x4> Matrices = new();
			public readonly List<float> Frames = new();
			public readonly List<Vector4> Colors = new();

			public void Clear()
			{
				Matrices.Clear();
				Frames.Clear();
				Colors.Clear();
			}
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var mobPool = world.GetPool<MobComponent>();
			var crowdPool = world.GetPool<CrowdInstanceComponent>();
			var animPool = world.GetPool<AnimationStateComponent>();
			var wadePool = world.GetPool<WadeComponent>();

			foreach (var batch in _batches.Values)
				batch.Clear();

			float dt = world.GameDeltaTime();

			bool cull = world.TryGetAsSingleton<CameraComponent>(out var cameraSingleton) && cameraSingleton.Value != null;
			if (cull)
				GeometryUtility.CalculateFrustumPlanes(cameraSingleton.Value, _frustum);

			foreach (var entity in world.Filter<MobComponent>().Inc<CrowdInstanceComponent>().End())
			{
				ref var mob = ref mobPool.Get(entity);
				if (mob.Value == null || !mob.Value.gameObject.activeSelf)
					continue;

				ref var crowd = ref crowdPool.Get(entity);
				var library = crowd.Library;
				if (library == null || library.RenderMesh == null || library.Material == null)
					continue;

				// Reconcile requested animation -> current clip; reset playback time when the clip changes.
				AnimationType requested = animPool.Has(entity) ? animPool.Get(entity).Effective : AnimationType.Run;
				if (!crowd.Initialized || crowd.CurrentClip != requested)
				{
					crowd.CurrentClip = requested;
					crowd.ClipTime = 0f;
					crowd.Initialized = true;
				}
				else
				{
					// Per-config Skid playback speed (MobConfig.SkidAnimationSpeed), e.g. the Slow zombie slips faster.
					float speed = crowd.CurrentClip == AnimationType.Skid && crowd.SkidSpeed > 0f ? crowd.SkidSpeed : 1f;
					crowd.ClipTime += dt * speed;
				}

				// A state the library didn't bake (preset VatSkipStates, e.g. walk/victory) plays the run loop instead
				// of dropping the mob from the draw.
				if (!library.TryGetClip(crowd.CurrentClip, out var clip) && !library.TryGetClip(AnimationType.Run, out clip))
					continue;

				float duration = Mathf.Max(0.01f, clip.FrameCount / Mathf.Max(1f, library.BakeFps));
				float frame = library.GetFrame(clip, crowd.ClipTime / duration);

				if (!_batches.TryGetValue(library, out var b))
				{
					b = new Batch();
					_batches[library] = b;
				}

				var matrix = mob.Value.transform.localToWorldMatrix;
				// Animation time above keeps running for culled mobs, so they don't pop back in sync.
				if (cull && !InView(new Vector3(matrix.m03, matrix.m13 + BodyCentreHeight, matrix.m23)))
					continue;
				// Wading in a pool (WadeSystem): the instanced body sinks like the skinned one would.
				if (wadePool.Has(entity))
				{
					float depth = wadePool.Get(entity).Depth;
					if (depth > 0f)
						matrix = Matrix4x4.Translate(new Vector3(0f, -depth, 0f)) * matrix;
				}
				b.Matrices.Add(matrix);
				b.Frames.Add(frame);
				// Per-config tint (MobConfig.Tint). White => unchanged. Zero (unset) would be black,
				// but MobSpawnSystem always seeds Tint from the config, which defaults to white.
				b.Colors.Add(crowd.Tint);
			}

			_mpb ??= new MaterialPropertyBlock();
			DrawBatches();
		}

		private bool InView(Vector3 centre)
		{
			for (int i = 0; i < _frustum.Length; i++)
				if (_frustum[i].GetDistanceToPoint(centre) < -CullMargin)
					return false;
			return true;
		}

		private void DrawBatches()
		{

			foreach (var kv in _batches)
			{
				var library = kv.Key;
				var b = kv.Value;
				int count = b.Matrices.Count;

				for (int start = 0; start < count; start += BatchSize)
				{
					int n = Mathf.Min(BatchSize, count - start);
					b.Matrices.CopyTo(start, _drawMatrices, 0, n);
					b.Frames.CopyTo(start, _drawFrames, 0, n);
					b.Colors.CopyTo(start, _drawColors, 0, n);

					_mpb.Clear();
					_mpb.SetFloat(VatWId, library.TextureWidth);
					_mpb.SetFloat(VatHId, library.TextureHeight);
					_mpb.SetFloat(VatVcId, library.VertexCount);
					_mpb.SetFloatArray(FrameId, _drawFrames);
					_mpb.SetVectorArray(ColorId, _drawColors);

					Graphics.DrawMeshInstanced(
						library.RenderMesh, 0, library.Material,
						_drawMatrices, n, _mpb,
						ShadowCastingMode.Off, true); // blob shadows instead (BlobShadowSystem)
				}
			}
		}
	}
}
