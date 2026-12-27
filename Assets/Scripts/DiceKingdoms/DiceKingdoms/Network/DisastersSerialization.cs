using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	// DisastersIslandState carries no data on the wire (zero bytes).
	[ExecuteAlways]
	public class DisastersSerialization : MonoBehaviour
	{
		private SerializationManager.CustomSerializationDelegate<DisastersIslandState> onSerializeState;

		private SerializationManager.CustomDeserializationDelegate<DisastersIslandState> onDeserializeState;

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeState ??= SerializeState,
				onDeserializeState ??= DeserializeState);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<DisastersIslandState>();
		}

		public void WriteState(BitWriter writer, DisastersIslandState state)
		{
		}

		public DisastersIslandState ReadState(BitReader reader)
		{
			return new DisastersIslandState();
		}

		private void SerializeState(Stream stream, DisastersIslandState instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteState(writer, instance);
		}

		private DisastersIslandState DeserializeState(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadState(reader);
		}
	}
}
