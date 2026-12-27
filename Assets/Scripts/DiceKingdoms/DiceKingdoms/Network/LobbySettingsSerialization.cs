using System.IO;
using DiceKingdoms.Game;
using DiceKingdoms.Meta;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class LobbySettingsSerialization : MonoBehaviour
	{
		private SerializationManager.CustomSerializationDelegate<LobbySettings> onSerializeSettings;

		private SerializationManager.CustomDeserializationDelegate<LobbySettings> onDeserializeSettings;

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeSettings ??= SerializeSettings,
				onDeserializeSettings ??= DeserializeSettings);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<LobbySettings>();
		}

		// SettingSet.Export() bytes via WriteByteArray (UInt64Packed length + raw bytes).
		public void WriteLobbySettings(BitWriter writer, LobbySettings lobbySettings)
		{
			writer.WriteByteArray(lobbySettings.Export());
		}

		public LobbySettings ReadLobbySettings(BitReader reader)
		{
			return SettingSet.Import<LobbySettings>(reader.ReadByteArray());
		}

		private void SerializeSettings(Stream stream, LobbySettings instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteLobbySettings(writer, instance);
		}

		private LobbySettings DeserializeSettings(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadLobbySettings(reader);
		}
	}
}
