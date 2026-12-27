using System.Collections.Generic;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	// A technology travels as its index in Technologies.Values (packed Int32).
	[ExecuteAlways]
	public class TechnologySerialization : MonoBehaviour
	{
		public Technologies technologies;

		private Dictionary<Technology, int> indexes;

		protected void Awake()
		{
			indexes = new Dictionary<Technology, int>();
			Technology[] values = technologies != null ? technologies.Values : null;
			if (values == null)
			{
				return;
			}
			for (int i = 0; i < values.Length; i++)
			{
				indexes[values[i]] = i;
			}
		}

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers<Technology>(SerializeTechnology, DeserializeTechnology);
			SerializationManager.RegisterSerializationHandlers<AddRollTechnology>(SerializeTechnology, DeserializeTechnologyAs<AddRollTechnology>);
			SerializationManager.RegisterSerializationHandlers<DoubleCleanTileTechnology>(SerializeTechnology, DeserializeTechnologyAs<DoubleCleanTileTechnology>);
			SerializationManager.RegisterSerializationHandlers<ReplaceSoldiers>(SerializeTechnology, DeserializeTechnologyAs<ReplaceSoldiers>);
			SerializationManager.RegisterSerializationHandlers<ReplaceBuildings>(SerializeTechnology, DeserializeTechnologyAs<ReplaceBuildings>);
		}

		private void OnDisable()
		{
			// The original only removed Technology and left the four subclass handlers bound to a disabled instance.
			SerializationManager.RemoveSerializationHandlers<Technology>();
			SerializationManager.RemoveSerializationHandlers<AddRollTechnology>();
			SerializationManager.RemoveSerializationHandlers<DoubleCleanTileTechnology>();
			SerializationManager.RemoveSerializationHandlers<ReplaceSoldiers>();
			SerializationManager.RemoveSerializationHandlers<ReplaceBuildings>();
		}

		public void WriteTechnology(BitWriter writer, Technology technology)
		{
			writer.WriteInt32Packed(indexes[technology]);
		}

		public Technology ReadTechnology(BitReader reader)
		{
			return technologies.Values[reader.ReadInt32Packed()];
		}

		// Shared by all five registrations (contravariant delegate parameter).
		private void SerializeTechnology(Stream stream, Technology instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteTechnology(writer, instance);
			}
		}

		private Technology DeserializeTechnology(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadTechnology(reader);
			}
		}

		private T DeserializeTechnologyAs<T>(Stream stream) where T : Technology
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return (T)ReadTechnology(reader);
			}
		}
	}
}
