using System;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class DisasterSerialization : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Disasters disasters;

		private Action<BitWriter, DisasterOccurrence> writeOccurrence;

		private Func<BitReader, DisasterOccurrence> readOccurrence;

		private SerializationManager.CustomSerializationDelegate<Disaster> onSerializeDisaster;

		private SerializationManager.CustomDeserializationDelegate<Disaster> onDeserializeDisaster;

		private SerializationManager.CustomSerializationDelegate<DisasterOccurrence> onSerializeOccurrence;

		private SerializationManager.CustomDeserializationDelegate<DisasterOccurrence> onDeserializeOccurrence;

		private SerializationManager.CustomSerializationDelegate<DisasterOccurrence[]> onSerializeOccurrences;

		private SerializationManager.CustomDeserializationDelegate<DisasterOccurrence[]> onDeserializeOccurrences;

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeDisaster ??= SerializeDisaster,
				onDeserializeDisaster ??= DeserializeDisaster);
			SerializationManager.RegisterSerializationHandlers(
				onSerializeOccurrence ??= SerializeOccurrence,
				onDeserializeOccurrence ??= DeserializeOccurrence);
			SerializationManager.RegisterSerializationHandlers(
				onSerializeOccurrences ??= SerializeOccurrences,
				onDeserializeOccurrences ??= DeserializeOccurrences);
		}

		// The original does not remove the DisasterOccurrence[] handler.
		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<Disaster>();
			SerializationManager.RemoveSerializationHandlers<DisasterOccurrence>();
		}

		// Index in disasters.Values (Int32Packed); -1 when not found.
		public void WriteDisaster(BitWriter writer, Disaster disaster)
		{
			writer.WriteInt32Packed(Array.IndexOf(disasters.Values, disaster));
		}

		public Disaster ReadDisaster(BitReader reader)
		{
			Disaster[] values = disasters.Values;
			return values[reader.ReadInt32Packed()];
		}

		// disaster index, source (ObjectPacked), target (ObjectPacked), seed (UInt32).
		public void WriteDisasterOccurrence(BitWriter writer, DisasterOccurrence occurrence)
		{
			Disaster disaster = occurrence.Disaster;
			writer.WriteInt32Packed(Array.IndexOf(disasters.Values, disaster));
			writer.WriteObjectPacked(occurrence.Source);
			writer.WriteObjectPacked(occurrence.Target);
			writer.WriteUInt32(occurrence.Seed);
		}

		public DisasterOccurrence ReadDisasterOccurrence(BitReader reader)
		{
			Disaster disaster = ReadDisaster(reader);
			Player source = (Player)reader.ReadObjectPacked(typeof(Player));
			Player target = (Player)reader.ReadObjectPacked(typeof(Player));
			uint seed = reader.ReadUInt32();
			return new DisasterOccurrence(disaster, source, target, seed);
		}

		private void SerializeDisaster(Stream stream, Disaster instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteDisaster(writer, instance);
		}

		private Disaster DeserializeDisaster(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadDisaster(reader);
		}

		private void SerializeOccurrence(Stream stream, DisasterOccurrence instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteDisasterOccurrence(writer, instance);
		}

		private DisasterOccurrence DeserializeOccurrence(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadDisasterOccurrence(reader);
		}

		private void SerializeOccurrences(Stream stream, DisasterOccurrence[] instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			SerializationHelper.WriteArray(writer, instance, writeOccurrence ??= WriteDisasterOccurrence);
		}

		private DisasterOccurrence[] DeserializeOccurrences(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return SerializationHelper.ReadArray(reader, readOccurrence ??= ReadDisasterOccurrence);
		}
	}
}
