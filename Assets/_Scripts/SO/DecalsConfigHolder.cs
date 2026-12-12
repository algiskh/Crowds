using System;
using UnityEngine;

[Serializable]
public class DecalConfig
{
    public string _id;
    public float _size = 1f;
	[SerializeField] private float _lifetime = 60f;

    [Header("Legacy: one material per variation (random pick)")]
    [SerializeField] private Material[] _materials;

    [Header("Atlas: single material, variation selected by UV cell")]
    [SerializeField] private Material _atlasMaterial;
    [SerializeField, Min(1)] private int _atlasColumns = 1;
    [SerializeField, Min(1)] private int _atlasRows = 1;

    [Header("Per-spawn randomization")]
    [SerializeField] private bool _randomRoll = true;
    [Tooltip("Random scale multiplier (min, max). (1,1) = no jitter.")]
    [SerializeField] private Vector2 _scaleJitter = Vector2.one;
    [SerializeField] private bool _randomMirror;

    public string Id => _id;
    public float Size => _size;
    public float LifeTime => _lifetime;
    public bool RandomRoll => _randomRoll;

    private bool UseAtlas => _atlasMaterial != null;

	public Material GetMaterial()
    {
        if (UseAtlas)
            return _atlasMaterial;
        return _materials != null && _materials.Length > 0
            ? _materials.GetRandomElement()
            : null;
    }

    /// <summary>
    /// Picks a random atlas cell. Returns false if the atlas isn't
    /// used — then the projector UV doesn't need touching.
    /// </summary>
    public bool TryGetRandomCell(out Vector2 uvScale, out Vector2 uvBias)
    {
        if (!UseAtlas)
        {
            uvScale = Vector2.one;
            uvBias = Vector2.zero;
            return false;
        }

        int cols = Mathf.Max(1, _atlasColumns);
        int rows = Mathf.Max(1, _atlasRows);
        int cx = UnityEngine.Random.Range(0, cols);
        int cy = UnityEngine.Random.Range(0, rows);

        float w = 1f / cols;
        float h = 1f / rows;
        float bx = cx * w;
        float by = cy * h;

        if (_randomMirror && UnityEngine.Random.value < 0.5f)
        {
            w = -w;       // mirror the cell horizontally
            bx += 1f / cols;
        }

        uvScale = new Vector2(w, h);
        uvBias = new Vector2(bx, by);
        return true;
    }

    /// <summary>Random scale multiplier from the _scaleJitter range.</summary>
    public float GetScaleJitter()
    {
        if (_scaleJitter.x <= 0f && _scaleJitter.y <= 0f)
            return 1f;
        return UnityEngine.Random.Range(_scaleJitter.x, _scaleJitter.y);
    }
}

[CreateAssetMenu(fileName = "DecalsConfigHolder", menuName = "Scriptable Objects/DecalsConfigHolder")]
public class DecalsConfigHolder : ScriptableObject
{
    [SerializeField] private DecalConfig[] _configs;
    [SerializeField] private Decal _prefab;
    [Tooltip("Decals fade out (DecalProjector.fadeFactor) over the last seconds of their lifetime. 0 = pop out.")]
    [SerializeField, Min(0f)] private float _fadeOutTime = 0.5f;
    [Tooltip("Blood pools: a crowd of blood decals merges into one big slippery pool. See Docs/BloodPoolFeature.md.")]
    [SerializeField] private BloodPoolSettings _bloodPool = new();

    [Header("Budget")]
    [Tooltip("Most decals on screen at once (not counting ones already fading or being sucked into a blood pool). " +
        "Over it the oldest start fading out. Each is a URP DecalProjector: 1 400 of them cost ~60 ms on a Moto G31. 0 = no cap.")]
    [SerializeField, Min(0)] private int _maxActive = 400;
    [Tooltip("The cap below high graphics quality (GraphicsQuality.FullDecalBudget).")]
    [SerializeField, Min(0)] private int _mobileMaxActive = 150;
    [Tooltip("Decal lifetimes × this below high graphics quality (60 s × 0.35 ≈ 21 s).")]
    [SerializeField, Range(0.05f, 1f)] private float _mobileLifetimeScale = 0.35f;

    public Decal Prefab => _prefab;
    public float FadeOutTime => _fadeOutTime;
    /// <summary>Active decal cap at this graphics quality (0 = none).</summary>
    public int MaxActive => GraphicsQuality.FullDecalBudget ? _maxActive : _mobileMaxActive;
    /// <summary>Lifetime multiplier at this graphics quality.</summary>
    public float LifetimeScale => GraphicsQuality.FullDecalBudget ? 1f : _mobileLifetimeScale;
    public BloodPoolSettings BloodPool => _bloodPool;
    public System.Collections.Generic.IReadOnlyList<DecalConfig> Configs => _configs;

    public DecalConfig GetConfig(string id)
    {
        foreach (var config in _configs)
        {
            if (config.Id.Equals(id))
            {
                return config;
            }
        }
        return null;
    }
}
