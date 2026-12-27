using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class WinStateSerialization : MonoBehaviour
	{
		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers<WinPhase.WinState>(SerializeWinState, DeserializeWinState);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<WinPhase.WinState>();
		}

		public void WriteWinStateReason(BitWriter writer, WinPhase.WinState.Reason reason)
		{
			writer.WriteInt32Packed((int)reason);
		}

		public WinPhase.WinState.Reason ReadWinStateReason(BitReader reader)
		{
			return (WinPhase.WinState.Reason)reader.ReadInt32Packed();
		}

		// winner (packed object ref, may be null), reason (packed). turn is not sent.
		public void WriteWinState(BitWriter writer, WinPhase.WinState winState)
		{
			writer.WriteObjectPacked(winState.winner);
			WriteWinStateReason(writer, winState.reason);
		}

		public WinPhase.WinState ReadWinState(BitReader reader)
		{
			var winState = new WinPhase.WinState();
			winState.winner = (Player)reader.ReadObjectPacked(typeof(Player));
			winState.reason = ReadWinStateReason(reader);
			return winState;
		}

		private void SerializeWinState(Stream stream, WinPhase.WinState instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteWinState(writer, instance);
			}
		}

		private WinPhase.WinState DeserializeWinState(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadWinState(reader);
			}
		}
	}
}
