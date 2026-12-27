using System;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	public class BuildSerialization : MonoBehaviour
	{
		private BuildingSerialization buildingSerialization;

		private ResourceAmountSerialization resourceAmountSerialization;

		private TechnologySerialization technologySerialization;

		// Cached delegates (the original allocated these on every call).
		private Action<BitWriter, Building> writeBuilding;
		private Func<BitReader, Building> readBuilding;
		private Action<BitWriter, BuildData.Action> writeAction;
		private Func<BitReader, BuildData.Action> readAction;

		protected void Awake()
		{
			buildingSerialization = GetComponent<BuildingSerialization>();
			resourceAmountSerialization = GetComponent<ResourceAmountSerialization>();
			technologySerialization = GetComponent<TechnologySerialization>();
		}

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers<BuildIslandState>(SerializeState, DeserializeState);
			SerializationManager.RegisterSerializationHandlers<BuildData.Action>(SerializeAction, DeserializeAction);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<BuildIslandState>();
			SerializationManager.RemoveSerializationHandlers<BuildData.Action>();
		}

		// Actions list.
		public void WriteState(BitWriter writer, BuildIslandState state)
		{
			SerializationHelper.WriteList(writer, state.Actions, writeAction ??= WriteAction);
		}

		public BuildIslandState ReadState(BitReader reader)
		{
			var state = new BuildIslandState();
			SerializationHelper.ReadList(reader, state.Actions, readAction ??= ReadAction);
			return state;
		}

		// type (packed), then a payload that depends on the type.
		public void WriteAction(BitWriter writer, BuildData.Action action)
		{
			WriteActionType(writer, action.type);
			switch (action.type)
			{
				case BuildData.Action.Type.REPAIR_BUILDING:
				case BuildData.Action.Type.BURN_BUILDING:
					buildingSerialization.WriteBuildingId(writer, action.buildingId);
					break;
				case BuildData.Action.Type.CLEAN_TILE:
					writer.WriteInt32Packed(action.position.x);
					writer.WriteInt32Packed(action.position.y);
					break;
				case BuildData.Action.Type.PLACE_BUILDING:
					buildingSerialization.WriteBuilding(writer, action.building);
					break;
				case BuildData.Action.Type.PLACE_BUILDING_BULK:
					SerializationHelper.WriteArray(writer, action.buildings, writeBuilding ??= buildingSerialization.WriteBuilding);
					break;
				case BuildData.Action.Type.BUY_RESOURCE:
					buildingSerialization.WriteBuildingId(writer, action.buildingId);
					resourceAmountSerialization.WriteResource(writer, action.resource);
					break;
				case BuildData.Action.Type.LEARN_TECHNOLOGY:
					buildingSerialization.WriteBuildingId(writer, action.buildingId);
					technologySerialization.WriteTechnology(writer, action.technology);
					break;
				case BuildData.Action.Type.SEND_RESOURCES:
				case BuildData.Action.Type.RECEIVE_RESOURCES:
					resourceAmountSerialization.WriteResourceAmount(writer, action.resourceAmount);
					writer.WriteObjectPacked(action.player);
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		public BuildData.Action ReadAction(BitReader reader)
		{
			var action = new BuildData.Action { type = ReadActionType(reader) };
			switch (action.type)
			{
				case BuildData.Action.Type.REPAIR_BUILDING:
				case BuildData.Action.Type.BURN_BUILDING:
					action.buildingId = buildingSerialization.ReadBuildingId(reader);
					break;
				case BuildData.Action.Type.CLEAN_TILE:
					int x = reader.ReadInt32Packed();
					action.position = new int2(x, reader.ReadInt32Packed());
					break;
				case BuildData.Action.Type.PLACE_BUILDING:
					action.building = buildingSerialization.ReadBuilding(reader);
					break;
				case BuildData.Action.Type.PLACE_BUILDING_BULK:
					action.buildings = SerializationHelper.ReadArray(reader, readBuilding ??= buildingSerialization.ReadBuilding);
					break;
				case BuildData.Action.Type.BUY_RESOURCE:
					action.buildingId = buildingSerialization.ReadBuildingId(reader);
					action.resource = resourceAmountSerialization.ReadResource(reader);
					break;
				case BuildData.Action.Type.LEARN_TECHNOLOGY:
					action.buildingId = buildingSerialization.ReadBuildingId(reader);
					action.technology = technologySerialization.ReadTechnology(reader);
					break;
				case BuildData.Action.Type.SEND_RESOURCES:
				case BuildData.Action.Type.RECEIVE_RESOURCES:
					action.resourceAmount = resourceAmountSerialization.ReadResourceAmount(reader);
					action.player = (Player)reader.ReadObjectPacked(typeof(Player));
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			return action;
		}

		public void WriteActionType(BitWriter writer, BuildData.Action.Type type)
		{
			writer.WriteInt32Packed((int)type);
		}

		public BuildData.Action.Type ReadActionType(BitReader reader)
		{
			return (BuildData.Action.Type)reader.ReadInt32Packed();
		}

		private void SerializeState(Stream stream, BuildIslandState instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteState(writer, instance);
			}
		}

		private BuildIslandState DeserializeState(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadState(reader);
			}
		}

		private void SerializeAction(Stream stream, BuildData.Action instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteAction(writer, instance);
			}
		}

		private BuildData.Action DeserializeAction(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadAction(reader);
			}
		}
	}
}
