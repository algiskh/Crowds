using UnityEngine;

/// <summary>
/// A vehicle model cut into pieces (wheels + chunks of the body), made by Crowds.EditorTools.VehicleDebrisBuilder from the
/// baked vehicle mesh; thrown around by ECS.VehicleWreckSystem when a boss smashes the car. See Docs/BossFeature.md ▸ Charge.
/// </summary>
public sealed class VehicleDebris : ScriptableObject
{
	[SerializeField] private Mesh[] _pieces;    // vertices relative to the piece's centre
	[SerializeField] private Vector3[] _centers; // in the vehicle's space

	public int Count => _pieces != null ? _pieces.Length : 0;
	public Mesh Piece(int i) => _pieces[i];
	public Vector3 Center(int i) => _centers[i];

#if UNITY_EDITOR
	public void Set(Mesh[] pieces, Vector3[] centers)
	{
		_pieces = pieces;
		_centers = centers;
	}
#endif
}
