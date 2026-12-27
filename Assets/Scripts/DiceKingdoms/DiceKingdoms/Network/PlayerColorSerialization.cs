using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class PlayerColorSerialization : MonoBehaviour
	{
		[SerializeField]
		private PlayerColors playerColors;

		private SerializationManager.CustomSerializationDelegate<PlayerColor> onSerializeColor;

		private SerializationManager.CustomDeserializationDelegate<PlayerColor> onDeserializeColor;

		private SerializationManager.CustomSerializationDelegate<Team> onSerializeTeam;

		private SerializationManager.CustomDeserializationDelegate<Team> onDeserializeTeam;

		// PlayerColor.Index as Int32Packed; read back from playerColors.Colors.
		public void WritePlayerColor(BitWriter writer, PlayerColor playerColor)
		{
			writer.WriteInt32Packed(playerColor.Index);
		}

		public PlayerColor ReadPlayerColor(BitReader reader)
		{
			PlayerColor[] colors = playerColors.Colors;
			return colors[reader.ReadInt32Packed()];
		}

		// Team.Index as Int32Packed; read back from playerColors.Teams.
		public void WriteTeam(BitWriter writer, Team team)
		{
			writer.WriteInt32Packed(team.Index);
		}

		public Team ReadTeam(BitReader reader)
		{
			Team[] teams = playerColors.Teams;
			return teams[reader.ReadInt32Packed()];
		}

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeColor ??= SerializeColor,
				onDeserializeColor ??= DeserializeColor);
			SerializationManager.RegisterSerializationHandlers(
				onSerializeTeam ??= SerializeTeam,
				onDeserializeTeam ??= DeserializeTeam);
		}

		// The original only removes the PlayerColor handler.
		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<PlayerColor>();
		}

		private void SerializeColor(Stream stream, PlayerColor instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WritePlayerColor(writer, instance);
		}

		private PlayerColor DeserializeColor(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadPlayerColor(reader);
		}

		private void SerializeTeam(Stream stream, Team instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteTeam(writer, instance);
		}

		private Team DeserializeTeam(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadTeam(reader);
		}
	}
}
