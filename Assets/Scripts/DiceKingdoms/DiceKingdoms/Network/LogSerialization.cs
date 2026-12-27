using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	[RequireComponent(typeof(StructuredTextSerialization))]
	public class LogSerialization : MonoBehaviour
	{
		private StructuredTextSerialization structuredTextSerialization;

		private SerializationManager.CustomSerializationDelegate<Log.Entry> onSerializeEntry;

		private SerializationManager.CustomDeserializationDelegate<Log.Entry> onDeserializeEntry;

		protected void Awake()
		{
			structuredTextSerialization = GetComponent<StructuredTextSerialization>();
		}

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeEntry ??= SerializeEntry,
				onDeserializeEntry ??= DeserializeEntry);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<Log.Entry>();
		}

		// Age (Single), then the message as StructuredText.
		public void WriteLogEntry(BitWriter writer, Log.Entry entry)
		{
			writer.WriteSingle(entry.Age);
			structuredTextSerialization.WriteStructuredText(writer, entry.Message);
		}

		public Log.Entry ReadLogEntry(BitReader reader)
		{
			Log.Entry entry = default;
			entry.Age = reader.ReadSingle();
			entry.Message = structuredTextSerialization.ReadStructuredText(reader);
			return entry;
		}

		private void SerializeEntry(Stream stream, Log.Entry instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteLogEntry(writer, instance);
		}

		private Log.Entry DeserializeEntry(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadLogEntry(reader);
		}
	}
}
