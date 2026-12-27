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
	[RequireComponent(typeof(BuildingSerialization))]
	public class CombatSerialization : MonoBehaviour
	{
		private static readonly Action<BitWriter, int> WriteIntAction = SerializationHelper.WriteInt;
		private static readonly Func<BitReader, int> ReadIntFunc = SerializationHelper.ReadInt;
		private static readonly Action<BitWriter, int2> WriteInt2Action = SerializationHelper.WriteInt2;
		private static readonly Func<BitReader, int2> ReadInt2Func = SerializationHelper.ReadInt2;

		private BuildingSerialization buildingSerialization;

		// Cached delegates (the original allocated these on every call).
		private Action<BitWriter, (Unit.Family unitFamily, int count)> writeUnitCount;
		private Func<BitReader, (Unit.Family unitFamily, int count)> readUnitCount;
		private Action<BitWriter, Unit.Type> writeUnitType;
		private Func<BitReader, Unit.Type> readUnitType;
		private Action<BitWriter, Building.Id> writeBuildingId;
		private Func<BitReader, Building.Id> readBuildingId;
		private Action<BitWriter, CombatData.AttackPlan> writeAttackPlan;
		private Func<BitReader, CombatData.AttackPlan> readAttackPlan;
		private Action<BitWriter, Deployment> writeDeployment;
		private Func<BitReader, Deployment> readDeployment;

		protected void Awake()
		{
			buildingSerialization = GetComponent<BuildingSerialization>();
		}

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers<CombatData.AttackPlan>(SerializeAttackPlan, DeserializeAttackPlan);
			SerializationManager.RegisterSerializationHandlers<Deployment>(SerializeDeployment, DeserializeDeployment);
			SerializationManager.RegisterSerializationHandlers<CombatIslandState>(SerializeState, DeserializeState);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<CombatData.AttackPlan>();
			SerializationManager.RemoveSerializationHandlers<Deployment>();
			SerializationManager.RemoveSerializationHandlers<CombatIslandState>();
		}

		// island (packed object ref), shipPosition.x/y (packed), target id (Int32),
		// unitCounts array of (family packed, count packed), sourceDock id (Int32).
		public void WriteAttackPlan(BitWriter writer, CombatData.AttackPlan attackPlan)
		{
			writer.WriteObjectPacked(attackPlan.island);
			writer.WriteInt32Packed(attackPlan.shipPosition.x);
			writer.WriteInt32Packed(attackPlan.shipPosition.y);
			buildingSerialization.WriteBuildingId(writer, attackPlan.target);
			SerializationHelper.WriteArray(writer, attackPlan.unitCounts, writeUnitCount ??= WriteUnitCount);
			buildingSerialization.WriteBuildingId(writer, attackPlan.sourceDock);
		}

		public CombatData.AttackPlan ReadAttackPlan(BitReader reader)
		{
			var island = (Island)reader.ReadObjectPacked(typeof(Island));
			int x = reader.ReadInt32Packed();
			int y = reader.ReadInt32Packed();
			Building.Id target = buildingSerialization.ReadBuildingId(reader);
			var unitCounts = SerializationHelper.ReadArray(reader, readUnitCount ??= ReadUnitCount);
			Building.Id sourceDock = buildingSerialization.ReadBuildingId(reader);
			return new CombatData.AttackPlan(island, new int2(x, y), target, unitCounts, sourceDock);
		}

		public void WriteUnitType(BitWriter writer, Unit.Type unitType)
		{
			writer.WriteInt32Packed((int)unitType);
		}

		public Unit.Type ReadUnitType(BitReader reader)
		{
			return (Unit.Type)reader.ReadInt32Packed();
		}

		public void WriteUnitFamily(BitWriter writer, Unit.Family unitFamily)
		{
			writer.WriteInt32Packed((int)unitFamily);
		}

		public Unit.Family ReadUnitFamily(BitReader reader)
		{
			return (Unit.Family)reader.ReadInt32Packed();
		}

		// owner (packed object ref), UnitTypes, Counts, Deploy, Target, Walkable, Exit arrays, SourceBuilding id (Int32).
		public void WriteDeployment(BitWriter writer, Deployment deployment)
		{
			writer.WriteObjectPacked(deployment.Owner);
			SerializationHelper.WriteArray(writer, deployment.UnitTypes, writeUnitType ??= WriteUnitType);
			SerializationHelper.WriteArray(writer, deployment.Counts, WriteIntAction);
			SerializationHelper.WriteArray(writer, deployment.Deploy, WriteInt2Action);
			SerializationHelper.WriteArray(writer, deployment.Target, WriteInt2Action);
			SerializationHelper.WriteArray(writer, deployment.Walkable, WriteInt2Action);
			SerializationHelper.WriteArray(writer, deployment.Exit, WriteInt2Action);
			buildingSerialization.WriteBuildingId(writer, deployment.SourceBuilding);
		}

		public Deployment ReadDeployment(BitReader reader)
		{
			var owner = (Player)reader.ReadObjectPacked(typeof(Player));
			Unit.Type[] unitTypes = SerializationHelper.ReadArray(reader, readUnitType ??= ReadUnitType);
			int[] counts = SerializationHelper.ReadArray(reader, ReadIntFunc);
			int2[] deploy = SerializationHelper.ReadArray(reader, ReadInt2Func);
			int2[] target = SerializationHelper.ReadArray(reader, ReadInt2Func);
			int2[] walkable = SerializationHelper.ReadArray(reader, ReadInt2Func);
			int2[] exit = SerializationHelper.ReadArray(reader, ReadInt2Func);
			Building.Id sourceBuilding = buildingSerialization.ReadBuildingId(reader);
			return new Deployment(owner, unitTypes, counts, deploy, target, walkable, exit, sourceBuilding);
		}

		// AvailableDocks list, DeployedUnits (packed), PlannedAttacks list, Deployments list.
		public void WriteState(BitWriter writer, CombatIslandState state)
		{
			SerializationHelper.WriteList(writer, state.AvailableDocks, writeBuildingId ??= buildingSerialization.WriteBuildingId);
			writer.WriteInt32Packed(state.DeployedUnits);
			SerializationHelper.WriteList(writer, state.PlannedAttacks, writeAttackPlan ??= WriteAttackPlan);
			SerializationHelper.WriteList(writer, state.Deployments, writeDeployment ??= WriteDeployment);
		}

		public CombatIslandState ReadState(BitReader reader)
		{
			var state = new CombatIslandState();
			SerializationHelper.ReadList(reader, state.AvailableDocks, readBuildingId ??= buildingSerialization.ReadBuildingId);
			state.DeployedUnits = reader.ReadInt32Packed();
			SerializationHelper.ReadList(reader, state.PlannedAttacks, readAttackPlan ??= ReadAttackPlan);
			SerializationHelper.ReadList(reader, state.Deployments, readDeployment ??= ReadDeployment);
			return state;
		}

		private void WriteUnitCount(BitWriter writer, (Unit.Family unitFamily, int count) unitCount)
		{
			WriteUnitFamily(writer, unitCount.unitFamily);
			writer.WriteInt32Packed(unitCount.count);
		}

		private (Unit.Family unitFamily, int count) ReadUnitCount(BitReader reader)
		{
			Unit.Family family = ReadUnitFamily(reader);
			return (family, reader.ReadInt32Packed());
		}

		private void SerializeAttackPlan(Stream stream, CombatData.AttackPlan instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteAttackPlan(writer, instance);
			}
		}

		private CombatData.AttackPlan DeserializeAttackPlan(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadAttackPlan(reader);
			}
		}

		private void SerializeDeployment(Stream stream, Deployment instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteDeployment(writer, instance);
			}
		}

		private Deployment DeserializeDeployment(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadDeployment(reader);
			}
		}

		private void SerializeState(Stream stream, CombatIslandState instance)
		{
			using (PooledBitWriter writer = PooledBitWriter.Get(stream))
			{
				WriteState(writer, instance);
			}
		}

		private CombatIslandState DeserializeState(Stream stream)
		{
			using (PooledBitReader reader = PooledBitReader.Get(stream))
			{
				return ReadState(reader);
			}
		}
	}
}
