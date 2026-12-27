using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class WaterRockInstanceSerialization : MonoBehaviour
	{
		private SerializationManager.CustomSerializationDelegate<WaterRocks.Instance> onSerializeInstance;

		private SerializationManager.CustomDeserializationDelegate<WaterRocks.Instance> onDeserializeInstance;

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeInstance ??= SerializeInstance,
				onDeserializeInstance ??= DeserializeInstance);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<WaterRocks.Instance>();
		}

		// prefabIndex (Int32Packed), position (3x Single), rotation (4x Single x,y,z,w).
		public void WriteWaterRockInstance(BitWriter writer, WaterRocks.Instance value)
		{
			writer.WriteInt32Packed(value.prefabIndex);
			writer.WriteVector3(value.position);
			writer.WriteRotation(value.rotation);
		}

		public WaterRocks.Instance ReadWaterRockInstance(BitReader reader)
		{
			WaterRocks.Instance value = default;
			value.prefabIndex = reader.ReadInt32Packed();
			value.position = reader.ReadVector3();
			value.rotation = reader.ReadRotation();
			return value;
		}

		private void SerializeInstance(Stream stream, WaterRocks.Instance instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteWaterRockInstance(writer, instance);
		}

		private WaterRocks.Instance DeserializeInstance(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadWaterRockInstance(reader);
		}
	}
}
