using System.IO;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class PlayerSkinsSerialization : MonoBehaviour
	{
		[SerializeField]
		private SkinRegistry skinRegistry;

		private SerializationManager.CustomSerializationDelegate<PlayerSkins> onSerializeSkins;

		private SerializationManager.CustomDeserializationDelegate<PlayerSkins> onDeserializeSkins;

		// One raw byte.
		public void WriteCivilization(BitWriter writer, Civilization civilization)
		{
			writer.WriteByte((byte)civilization);
		}

		public Civilization ReadCivilization(BitReader reader)
		{
			return (Civilization)reader.ReadByte();
		}

		// Only the civilization byte is sent; the receiver rebuilds skins with its own registry.
		// Built-in mods (ModCore protocol): a mod civilization number is translated through the host's table
		// (local -> host number when sending, host -> local when receiving). Built-in civilizations and lobbies without a
		// table are untouched, so the bytes are the original's.
		public void WritePlayerSkins(BitWriter writer, PlayerSkins playerSkins)
		{
			writer.WriteByte((byte)DiceKingdoms.Mods.CivilizationTable.ToWire((int)playerSkins.Civilization));
		}

		// An unknown number becomes Europe instead of the original's exception; a mod civilization is built with its look-alike.
		public PlayerSkins ReadPlayerSkins(BitReader reader)
		{
			int wire = reader.ReadByte();
			if (wire <= (int)Civilization.MAYA)
				return new PlayerSkins((Civilization)wire, skinRegistry);
			return DiceKingdoms.Mods.ModCivilizations.CreateSkins(DiceKingdoms.Mods.CivilizationTable.FromWire(wire), skinRegistry);
		}

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeSkins ??= SerializeSkins,
				onDeserializeSkins ??= DeserializeSkins);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<PlayerSkins>();
		}

		private void SerializeSkins(Stream stream, PlayerSkins instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WritePlayerSkins(writer, instance);
		}

		private PlayerSkins DeserializeSkins(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadPlayerSkins(reader);
		}
	}
}
