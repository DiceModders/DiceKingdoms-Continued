using System.IO;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class SnapshotSerialization : MonoBehaviour
	{
		private SerializationManager.CustomSerializationDelegate<SnapshotStore.Key> onSerializeKey;

		private SerializationManager.CustomDeserializationDelegate<SnapshotStore.Key> onDeserializeKey;

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeKey ??= SerializeKey,
				onDeserializeKey ??= DeserializeKey);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<SnapshotStore.Key>();
		}

		// Player, Turn, Phase as Int32Packed.
		public void WriteSnapshotKey(BitWriter writer, SnapshotStore.Key key)
		{
			writer.WriteInt32Packed(key.Player);
			writer.WriteInt32Packed(key.Turn);
			writer.WriteInt32Packed(key.Phase);
		}

		// The original reads Int16Packed (same varint bytes, truncated to short).
		public SnapshotStore.Key ReadSnapshotKey(BitReader reader)
		{
			int player = reader.ReadInt16Packed();
			int turn = reader.ReadInt16Packed();
			int phase = reader.ReadInt16Packed();
			return new SnapshotStore.Key(player, turn, phase);
		}

		private void SerializeKey(Stream stream, SnapshotStore.Key instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteSnapshotKey(writer, instance);
		}

		private SnapshotStore.Key DeserializeKey(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadSnapshotKey(reader);
		}
	}
}
