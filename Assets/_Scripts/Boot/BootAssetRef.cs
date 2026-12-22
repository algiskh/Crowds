using UnityEngine;

/// <summary>
/// One reference kept in Resources/Boot, so that code without a scene reference can load the asset on demand
/// (<see cref="BootAssets"/>). Built by PreloaderBuilder. One asset per reference: loading it loads everything behind it.
/// </summary>
public sealed class BootAssetRef : ScriptableObject
{
	[SerializeField] private Object _target;

	public Object Target => _target;

#if UNITY_EDITOR
	public void EditorAssign(Object target) => _target = target;
#endif
}
