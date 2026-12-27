using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class WinSerialization : MonoBehaviour
	{
		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers<WinIslandState>(SerializeState, DeserializeState);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<WinIslandState>();
		}

		// WinIslandState has no data: nothing is written.
		public void WriteState(BitWriter writer, WinIslandState state)
		{
		}

		public WinIslandState ReadState(BitReader reader)
		{
			return new WinIslandState();
		}

		// No bytes and no reader needed (the original only fetched and released a pooled writer/reader).
		private static void SerializeState(Stream stream, WinIslandState instance)
		{
		}

		private static WinIslandState DeserializeState(Stream stream)
		{
			return new WinIslandState();
		}
	}
}
