using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class ResourceAmountSerialization : MonoBehaviour
	{
		private SerializationManager.CustomSerializationDelegate<ResourceAmount> onSerializeResourceAmount;

		private SerializationManager.CustomDeserializationDelegate<ResourceAmount> onDeserializeResourceAmount;

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeResourceAmount ??= SerializeResourceAmount,
				onDeserializeResourceAmount ??= DeserializeResourceAmount);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<ResourceAmount>();
		}

		// One raw byte.
		public void WriteResource(BitWriter writer, Resource resource)
		{
			writer.WriteByte((byte)resource);
		}

		// Stream byte as int (-1 at end of stream, as in the original).
		public Resource ReadResource(BitReader reader)
		{
			return (Resource)reader.ReadByte();
		}

		// food, wood, stone, gold, hammer, culture, military, disaster - Int32Packed each.
		public void WriteResourceAmount(BitWriter writer, ResourceAmount resourceAmount)
		{
			writer.WriteInt32Packed(resourceAmount.food);
			writer.WriteInt32Packed(resourceAmount.wood);
			writer.WriteInt32Packed(resourceAmount.stone);
			writer.WriteInt32Packed(resourceAmount.gold);
			writer.WriteInt32Packed(resourceAmount.hammer);
			writer.WriteInt32Packed(resourceAmount.culture);
			writer.WriteInt32Packed(resourceAmount.military);
			writer.WriteInt32Packed(resourceAmount.disaster);
		}

		public ResourceAmount ReadResourceAmount(BitReader reader)
		{
			ResourceAmount amount = default;
			amount.food = reader.ReadInt32Packed();
			amount.wood = reader.ReadInt32Packed();
			amount.stone = reader.ReadInt32Packed();
			amount.gold = reader.ReadInt32Packed();
			amount.hammer = reader.ReadInt32Packed();
			amount.culture = reader.ReadInt32Packed();
			amount.military = reader.ReadInt32Packed();
			amount.disaster = reader.ReadInt32Packed();
			return amount;
		}

		private void SerializeResourceAmount(Stream stream, ResourceAmount instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteResourceAmount(writer, instance);
		}

		private ResourceAmount DeserializeResourceAmount(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadResourceAmount(reader);
		}
	}
}
