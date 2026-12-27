using System.IO;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class MathSerialization : MonoBehaviour
	{
		private SerializationManager.CustomSerializationDelegate<int2> onSerializeInt2;

		private SerializationManager.CustomDeserializationDelegate<int2> onDeserializeInt2;

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeInt2 ??= SerializeInt2,
				onDeserializeInt2 ??= DeserializeInt2);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<int2>();
		}

		// x, y as Int32Packed.
		public void WriteInt2(BitWriter writer, int2 value)
		{
			writer.WriteInt32Packed(value.x);
			writer.WriteInt32Packed(value.y);
		}

		public int2 ReadInt2(BitReader reader)
		{
			int x = reader.ReadInt32Packed();
			int y = reader.ReadInt32Packed();
			return new int2(x, y);
		}

		private void SerializeInt2(Stream stream, int2 instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteInt2(writer, instance);
		}

		private int2 DeserializeInt2(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadInt2(reader);
		}
	}
}
