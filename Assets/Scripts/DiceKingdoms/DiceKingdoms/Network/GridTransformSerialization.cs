using DiceKingdoms.Game;
using MLAPI.Serialization;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Network
{
	// No handler registration in the original; used directly by other serializers.
	[ExecuteAlways]
	public class GridTransformSerialization : MonoBehaviour
	{
		// position.x, position.y, orientation, mirroring - all Int32Packed.
		public void WriteGridTransform(BitWriter writer, GridTransform transform)
		{
			writer.WriteInt32Packed(transform.position.x);
			writer.WriteInt32Packed(transform.position.y);
			writer.WriteInt32Packed((int)transform.orientation.value);
			writer.WriteInt32Packed((int)transform.mirroring.value);
		}

		// Orientation/mirroring are looked up in VALUES (out of range throws).
		public GridTransform ReadGridTransform(BitReader reader)
		{
			GridTransform transform = default;
			int x = reader.ReadInt32Packed();
			int y = reader.ReadInt32Packed();
			transform.position = new int2(x, y);
			transform.orientation = GridTransform.Orientation.VALUES[reader.ReadInt32Packed()];
			transform.mirroring = GridTransform.Mirroring.VALUES[reader.ReadInt32Packed()];
			return transform;
		}
	}
}
