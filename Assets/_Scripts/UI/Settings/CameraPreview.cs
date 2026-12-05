using System.Collections.Generic;
using Scene.Animation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Game.Settings
{
	/// <summary>
	/// Main-menu camera settings preview (Docs/CameraSettingsFeature.md): a <see cref="RawImage"/> showing a standing
	/// zombie through the gameplay camera framing with the current options (<see cref="CameraView"/>,
	/// <see cref="GameSettings"/>), so − / + on Дистанция / Наклон can be judged before playing.
	/// While enabled it builds a small stage far below the menu diorama (y = <see cref="StageY"/>, out of every other
	/// camera's view): a grid floor (1 m cells) lit by a point light, a copy of a standing mob from
	/// <see cref="MenuBackdrop.PreviewMobTemplate"/> playing Idle with its blob shadow, and a preview camera rendering
	/// into a RenderTexture sized to the image. Fog is switched off for that camera only. Everything is destroyed on
	/// disable, so the menu pays nothing while another tab is open.
	/// </summary>
	[RequireComponent(typeof(RawImage))]
	public sealed class CameraPreview : MonoBehaviour
	{
		private const float StageY = -400f;
		private const float FloorSize = 40f;

		private RawImage _image;
		private GameObject _stage;
		private Camera _camera;
		private Transform _mob;
		private RenderTexture _texture;
		private Vector2Int _size;
		private int _appliedVersion = -1;
		private bool _fogWas;
		private readonly List<Matrix4x4> _blob = new(1);

		private static Vector3 StageCenter => new(0f, StageY, 0f);

		private void Awake()
		{
			_image = GetComponent<RawImage>();
			_image.color = Color.white;
			_image.raycastTarget = false;
		}

		private void OnEnable()
		{
			BuildStage();
			RenderPipelineManager.beginCameraRendering += OnBeginCamera;
			RenderPipelineManager.endCameraRendering += OnEndCamera;
			_appliedVersion = -1;
		}

		private void OnDisable()
		{
			RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
			RenderPipelineManager.endCameraRendering -= OnEndCamera;
			if (_stage != null)
				Destroy(_stage);
			_stage = null;
			_camera = null;
			_mob = null;
			_image.texture = null;
			if (_texture != null)
			{
				_texture.Release();
				Destroy(_texture);
				_texture = null;
			}
			_size = Vector2Int.zero;
		}

		private void LateUpdate()
		{
			if (_camera == null)
				return;
			ResizeTexture();
			if (_appliedVersion != GameSettings.Version)
			{
				_appliedVersion = GameSettings.Version;
				CameraView.Compute(CameraView.DefaultOffset, CameraView.DefaultRotation, out var offset, out var rotation);
				_camera.transform.SetPositionAndRotation(StageCenter + offset, rotation);
				if (_mob != null)
				{
					var toCamera = new Vector3(offset.x, 0f, offset.z);
					if (toCamera.sqrMagnitude > 0.01f)
						_mob.rotation = Quaternion.LookRotation(toCamera.normalized, Vector3.up) * Quaternion.Euler(0f, -25f, 0f);
				}
			}

			if (_mob != null)
			{
				_blob.Clear();
				BlobShadows.Add(_blob, _mob.position, 0.6f);
				BlobShadows.Draw(_blob);
			}
		}

		private void ResizeTexture()
		{
			var rect = ((RectTransform)transform).rect;
			var canvas = _image.canvas;
			float scale = canvas != null ? canvas.scaleFactor : 1f;
			var size = new Vector2Int(Mathf.Clamp(Mathf.RoundToInt(rect.width * scale), 16, 2048),
				Mathf.Clamp(Mathf.RoundToInt(rect.height * scale), 16, 2048));
			if (size == _size && _texture != null)
				return;
			_size = size;
			if (_texture != null)
			{
				_camera.targetTexture = null;
				_texture.Release();
				Destroy(_texture);
			}
			_texture = new RenderTexture(size.x, size.y, 24) { name = "CameraPreview", antiAliasing = 1 };
			_camera.targetTexture = _texture;
			_camera.aspect = size.x / (float)size.y;
			_image.texture = _texture;
		}

		private void BuildStage()
		{
			_stage = new GameObject("CameraPreviewStage");
			_stage.transform.position = StageCenter;

			// Floor: a big quad with a dark 1 m grid, so distance and tilt read at a glance.
			var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
			floor.name = "Floor";
			Destroy(floor.GetComponent<Collider>());
			floor.transform.SetParent(_stage.transform, false);
			floor.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
			floor.transform.localScale = new Vector3(FloorSize, FloorSize, 1f);
			var floorRenderer = floor.GetComponent<MeshRenderer>();
			floorRenderer.sharedMaterial = FloorMaterial();
			floorRenderer.shadowCastingMode = ShadowCastingMode.Off;

			var lightGo = new GameObject("Light");
			lightGo.transform.SetParent(_stage.transform, false);
			lightGo.transform.localPosition = new Vector3(3f, 7f, 2f);
			var light = lightGo.AddComponent<Light>();
			light.type = LightType.Point;
			light.range = 24f;
			light.intensity = 6f;
			light.color = new Color(1f, 0.93f, 0.86f);
			light.shadows = LightShadows.None;

			var template = MenuBackdrop.PreviewMobTemplate();
			if (template != null)
			{
				var mob = Instantiate(template, _stage.transform);
				mob.name = "PreviewMob";
				_mob = mob.transform;
				_mob.position = StageCenter;
				BlobShadows.DisableRealShadows(mob);
				var animator = MenuBackdrop.FindMobAnimator(_mob);
				if (animator != null)
				{
					animator.applyRootMotion = false;
					animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
					int idle = AnimationType.Idle.ToHash();
					if (animator.HasState(0, idle))
						animator.Play(idle, 0, 0f);
				}
			}

			var cameraGo = new GameObject("PreviewCamera");
			cameraGo.transform.SetParent(_stage.transform, false);
			_camera = cameraGo.AddComponent<Camera>();
			_camera.fieldOfView = CameraView.DefaultFieldOfView;
			_camera.nearClipPlane = 0.3f;
			_camera.farClipPlane = 120f;
			_camera.clearFlags = CameraClearFlags.SolidColor;
			_camera.backgroundColor = NeonPalette.Background;
			_camera.depth = -50f;
			var data = _camera.GetUniversalAdditionalCameraData();
			data.renderPostProcessing = false;
			data.renderShadows = false;
		}

		// Fog belongs to the menu street (night haze); the preview stage is lit on its own and stays clear.
		private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
		{
			if (camera != _camera)
				return;
			_fogWas = RenderSettings.fog;
			RenderSettings.fog = false;
		}

		private void OnEndCamera(ScriptableRenderContext context, Camera camera)
		{
			if (camera == _camera)
				RenderSettings.fog = _fogWas;
		}

		private static Material s_floorMaterial;

		private static Material FloorMaterial()
		{
			if (s_floorMaterial != null)
				return s_floorMaterial;
			const int cell = 32;
			var texture = new Texture2D(cell, cell, TextureFormat.RGBA32, true)
			{
				name = "PreviewGrid", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
			};
			var fill = new Color(0.16f, 0.15f, 0.2f);
			var line = new Color(0.33f, 0.31f, 0.42f);
			var pixels = new Color[cell * cell];
			for (int y = 0; y < cell; y++)
				for (int x = 0; x < cell; x++)
					pixels[y * cell + x] = x == 0 || y == 0 ? line : fill;
			texture.SetPixels(pixels);
			texture.Apply(true, true);

			var shader = Shader.Find("Universal Render Pipeline/Lit");
			s_floorMaterial = new Material(shader) { name = "PreviewFloor", hideFlags = HideFlags.DontSave };
			s_floorMaterial.SetTexture("_BaseMap", texture);
			s_floorMaterial.SetTextureScale("_BaseMap", new Vector2(FloorSize, FloorSize)); // 1 m cells
			s_floorMaterial.SetColor("_BaseColor", Color.white);
			s_floorMaterial.SetFloat("_Smoothness", 0.15f);
			return s_floorMaterial;
		}
	}
}
