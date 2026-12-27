using System;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class HarvestSerialization : MonoBehaviour
	{
		private BuildingSerialization buildingSerialization;

		private ResourceAmountSerialization resourceAmountSerialization;

		// Cached delegates (the original allocated these on every call).
		private Action<BitWriter, Building.Id> writeBuildingId;
		private Func<BitReader, Building.Id> readBuildingId;
		private Action<BitWriter, ResourceAmount> writeResourceAmount;
		private Func<BitReader, ResourceAmount> readResourceAmount;
		private Action<BitWriter, (Building.Id building, ResourceAmount result)> writeRollResult;
		private Func<BitReader, (Building.Id building, ResourceAmount result)> readRollResult;

		protected void Awake()
		{
			buildingSerialization = GetComponent<BuildingSerialization>();
			resourceAmountSerialization = GetComponent<ResourceAmountSerialization>();
		}

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers<HarvestIslandState>(SerializeState, DeserializeState);
			SerializationManager.RegisterSerializationHandlers<(Building.Id building, ResourceAmount result)[]>(SerializeRollResults, DeserializeRollResults);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<HarvestIslandState>();
			SerializationManager.RemoveSerializationHandlers<(Building.Id building, ResourceAmount result)[]>();
		}

		// ReRollsRemaining (packed), TotalReRolls (packed), Yields dictionary (id Int32 -> amount).
		public void WriteState(BitWriter writer, HarvestIslandState state)
		{
			writer.WriteInt32Packed(state.ReRollsRemaining);
			writer.WriteInt32Packed(state.TotalReRolls);
			SerializationHelper.WriteDictionary(writer, state.Yields,
				writeBuildingId ??= buildingSerialization.WriteBuildingId,
				writeResourceAmount ??= resourceAmountSerialization.WriteResourceAmount);
		}

		public HarvestIslandState ReadState(BitReader reader)
		{
			var state = new HarvestIslandState();
			state.ReRollsRemaining = reader.ReadInt32Packed();
			state.TotalReRolls = reader.ReadInt32Packed();
			SerializationHelper.ReadDictionary(reader, state.Yields,
				readBuildingId ??= buildingSerialization.ReadBuildingId,
				readResourceAmount ??= resourceAmountSerialization.ReadResourceAmount);
			return state;
		}

		// Array of (building id Int32, resource amount).
		public void WriteRollResults(BitWriter writer, (Building.Id building, ResourceAmount result)[] results)
		{
			SerializationHelper.WriteArray(writer, results, writeRollResult ??= WriteRollResult);
		}

		public (Building.Id, ResourceAmount)[] ReadRollResults(BitReader reader)
		{
			return SerializationHelper.ReadArray(reader, readRollResult ??= ReadRollResult);
		}

		private void WriteRollResult(BitWriter writer, (Building.Id building, ResourceAmount result) rollResult)
		{
			buildingSerialization.WriteBuildingId(writer, rollResult.building);
			resourceAmountSerialization.WriteResourceAmount(writer, rollResult.result);
		}

		private (Building.Id building, ResourceAmount result) ReadRollResult(BitReader reader)
		{
			Building.Id building = buildingSerialization.ReadBuildingId(reader);
			return (building, resourceAmountSerialization.ReadResourceAmount(reader));
		}

		private void SerializeState(Stream stream, HarvestIslandState instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteState(writer, instance);
			}
		}

		private HarvestIslandState DeserializeState(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadState(reader);
			}
		}

		private void SerializeRollResults(Stream stream, (Building.Id building, ResourceAmount result)[] instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteRollResults(writer, instance);
			}
		}

		private (Building.Id building, ResourceAmount result)[] DeserializeRollResults(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadRollResults(reader);
			}
		}
	}
}
