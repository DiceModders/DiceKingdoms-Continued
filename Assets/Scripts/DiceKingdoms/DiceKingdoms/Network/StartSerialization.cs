using System;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class StartSerialization : MonoBehaviour
	{
		private BuildingSerialization buildingSerialization;

		// Cached delegates (the original allocated these on every call).
		private Action<BitWriter, BuildingType> writeBuildingType;
		private Func<BitReader, BuildingType> readBuildingType;
		private Action<BitWriter, Building> writeBuilding;
		private Func<BitReader, Building> readBuilding;

		protected void Awake()
		{
			buildingSerialization = GetComponent<BuildingSerialization>();
		}

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers<StartIslandState>(SerializeState, DeserializeState);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<StartIslandState>();
		}

		// BuildingsToPlace list (building type index), PlacedBuildings list (buildings).
		public void WriteState(BitWriter writer, StartIslandState state)
		{
			SerializationHelper.WriteList(writer, state.BuildingsToPlace, writeBuildingType ??= buildingSerialization.WriteBuildingType);
			SerializationHelper.WriteList(writer, state.PlacedBuildings, writeBuilding ??= buildingSerialization.WriteBuilding);
		}

		public StartIslandState ReadState(BitReader reader)
		{
			var state = new StartIslandState();
			SerializationHelper.ReadList(reader, state.BuildingsToPlace, readBuildingType ??= buildingSerialization.ReadBuildingType);
			SerializationHelper.ReadList(reader, state.PlacedBuildings, readBuilding ??= buildingSerialization.ReadBuilding);
			return state;
		}

		private void SerializeState(Stream stream, StartIslandState instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteState(writer, instance);
			}
		}

		private StartIslandState DeserializeState(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadState(reader);
			}
		}
	}
}
