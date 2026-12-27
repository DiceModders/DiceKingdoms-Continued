using System;
using System.Collections.Generic;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	[RequireComponent(typeof(DisasterSerialization))]
	[RequireComponent(typeof(GridTransformSerialization))]
	public class BuildingSerialization : MonoBehaviour
	{
		public BuildingTypes buildingTypes;

		private GridTransformSerialization gridTransformSerialization;

		private DisasterSerialization disasterSerialization;

		// BuildingType -> index in buildingTypes.Types (wire id).
		private Dictionary<BuildingType, int> indexes;

		private Action<BitWriter, Disaster> writeDisaster;

		private Func<BitReader, Disaster> readDisaster;

		private SerializationManager.CustomSerializationDelegate<Building> onSerializeBuilding;

		private SerializationManager.CustomDeserializationDelegate<Building> onDeserializeBuilding;

		private SerializationManager.CustomSerializationDelegate<Building.Id> onSerializeBuildingId;

		private SerializationManager.CustomDeserializationDelegate<Building.Id> onDeserializeBuildingId;

		protected void Awake()
		{
			BuildingType[] types = buildingTypes.Types;
			indexes = new Dictionary<BuildingType, int>(types.Length);
			for (int i = 0; i < types.Length; i++)
			{
				indexes[types[i]] = i;
			}
			gridTransformSerialization = GetComponent<GridTransformSerialization>();
			disasterSerialization = GetComponent<DisasterSerialization>();
		}

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeBuilding ??= SerializeBuilding,
				onDeserializeBuilding ??= DeserializeBuilding);
			SerializationManager.RegisterSerializationHandlers(
				onSerializeBuildingId ??= SerializeBuildingId,
				onDeserializeBuildingId ??= DeserializeBuildingId);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<Building>();
			SerializationManager.RemoveSerializationHandlers<Building.Id>();
		}

		public void WriteBuildingType(BitWriter writer, BuildingType buildingType)
		{
			writer.WriteInt32Packed(indexes[buildingType]);
		}

		public BuildingType ReadBuildingType(BitReader reader)
		{
			BuildingType[] types = buildingTypes.Types;
			return types[reader.ReadInt32Packed()];
		}

		// type, transform (4x Int32Packed), health, nullable disaster, turnBuilt.
		public void WriteBuilding(BitWriter writer, Building building)
		{
			WriteBuildingType(writer, building.type);
			gridTransformSerialization.WriteGridTransform(writer, building.transform);
			writer.WriteInt32Packed(building.health);
			SerializationHelper.WriteNullableObject(writer, building.affectedByDisaster, writeDisaster ??= disasterSerialization.WriteDisaster);
			writer.WriteInt32Packed(building.turnBuilt);
		}

		public Building ReadBuilding(BitReader reader)
		{
			Building building = default;
			building.type = ReadBuildingType(reader);
			building.transform = gridTransformSerialization.ReadGridTransform(reader);
			building.health = reader.ReadInt32Packed();
			building.affectedByDisaster = SerializationHelper.ReadNullableObject(reader, readDisaster ??= disasterSerialization.ReadDisaster);
			building.turnBuilt = reader.ReadInt32Packed();
			return building;
		}

		// Unpacked Int32 (4 bytes).
		public void WriteBuildingId(BitWriter writer, Building.Id id)
		{
			writer.WriteInt32(id.value);
		}

		public Building.Id ReadBuildingId(BitReader reader)
		{
			return new Building.Id(reader.ReadInt32());
		}

		private void SerializeBuilding(Stream stream, Building instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteBuilding(writer, instance);
		}

		private Building DeserializeBuilding(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadBuilding(reader);
		}

		private void SerializeBuildingId(Stream stream, Building.Id instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteBuildingId(writer, instance);
		}

		private Building.Id DeserializeBuildingId(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadBuildingId(reader);
		}
	}
}
