using System;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[RequireComponent(typeof(ResourceAmountSerialization))]
	[RequireComponent(typeof(TechnologySerialization))]
	[ExecuteAlways]
	public class StatisticsSerialization : MonoBehaviour
	{
		private ResourceAmountSerialization resourceAmountSerialization;

		private TechnologySerialization technologySerialization;

		// Cached delegates (the original allocated these on every call).
		private Action<BitWriter, Technology> writeTechnology;
		private Func<BitReader, Technology> readTechnology;

		private void OnEnable()
		{
			// The original resolves its references here (there is no Awake).
			resourceAmountSerialization = GetComponent<ResourceAmountSerialization>();
			technologySerialization = GetComponent<TechnologySerialization>();
			SerializationManager.RegisterSerializationHandlers<Statistics.SyncData>(SerializeSyncData, DeserializeSyncData);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<Statistics.SyncData>();
		}

		// stored amount, then capacity amount.
		public void WriteResourceStorage(BitWriter writer, ResourceStorage storage)
		{
			resourceAmountSerialization.WriteResourceAmount(writer, storage.stored);
			resourceAmountSerialization.WriteResourceAmount(writer, storage.capacity);
		}

		public ResourceStorage ReadResourceStorage(BitReader reader)
		{
			ResourceAmount stored = resourceAmountSerialization.ReadResourceAmount(reader);
			ResourceAmount capacity = resourceAmountSerialization.ReadResourceAmount(reader);
			return new ResourceStorage(stored, capacity);
		}

		// storage, then technologies array (technology index, packed).
		public void WriteStatisticsSyncData(BitWriter writer, Statistics.SyncData syncData)
		{
			WriteResourceStorage(writer, syncData.storage);
			SerializationHelper.WriteArray(writer, syncData.technologies, writeTechnology ??= technologySerialization.WriteTechnology);
		}

		public Statistics.SyncData ReadStatisticsSyncData(BitReader reader)
		{
			Statistics.SyncData syncData;
			syncData.storage = ReadResourceStorage(reader);
			syncData.technologies = SerializationHelper.ReadArray(reader, readTechnology ??= technologySerialization.ReadTechnology);
			return syncData;
		}

		private void SerializeSyncData(Stream stream, Statistics.SyncData instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteStatisticsSyncData(writer, instance);
			}
		}

		private Statistics.SyncData DeserializeSyncData(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadStatisticsSyncData(reader);
			}
		}
	}
}
