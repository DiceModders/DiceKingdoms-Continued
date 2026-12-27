using System;
using System.IO;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;
using Utility.Inspector;

namespace DiceKingdoms.Network
{
	[RequireComponent(typeof(BuildingSerialization))]
	[ExecuteAlways]
	public class AISerialization : MonoBehaviour
	{
		private TechnologySerialization technologySerialization;

		private BuildingSerialization buildingSerialization;

		private Action<BitWriter, Technology> writeTechnology;

		private Func<BitReader, Technology> readTechnology;

		private Action<BitWriter, BuildingType> writeBuildingType;

		private Func<BitReader, BuildingType> readBuildingType;

		private Action<BitWriter, Player.AIState> writeAIState;

		private Func<BitReader, Player.AIState> readAIState;

		private SerializationManager.CustomSerializationDelegate<Player.AIState> onSerializeState;

		private SerializationManager.CustomDeserializationDelegate<Player.AIState> onDeserializeState;

		private SerializationManager.CustomSerializationDelegate<Opt<Player.AIState>> onSerializeOptState;

		private SerializationManager.CustomDeserializationDelegate<Opt<Player.AIState>> onDeserializeOptState;

		protected void Awake()
		{
			technologySerialization = GetComponent<TechnologySerialization>();
			buildingSerialization = GetComponent<BuildingSerialization>();
		}

		protected void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeState ??= SerializeState,
				onDeserializeState ??= DeserializeState);
			SerializationManager.RegisterSerializationHandlers(
				onSerializeOptState ??= SerializeOptState,
				onDeserializeOptState ??= DeserializeOptState);
		}

		protected void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<Player.AIState>();
			SerializationManager.RemoveSerializationHandlers<Opt<Player.AIState>>();
		}

		public void WriteDifficultyLevel(BitWriter writer, Player.AIState.DifficultyLevel difficultyLevel)
		{
			writer.WriteInt32Packed((int)difficultyLevel);
		}

		public void WriteStrategy(BitWriter writer, Player.AIState.AIStrategy strategy)
		{
			writer.WriteInt32Packed((int)strategy);
		}

		public Player.AIState.DifficultyLevel ReadDifficultyLevel(BitReader reader)
		{
			return (Player.AIState.DifficultyLevel)reader.ReadInt32Packed();
		}

		public Player.AIState.AIStrategy ReadStrategy(BitReader reader)
		{
			return (Player.AIState.AIStrategy)reader.ReadInt32Packed();
		}

		// Difficulty, Strategy (Int32Packed), TechnologiesToResearch[], BuildingToPlace[].
		public void WriteAIState(BitWriter writer, Player.AIState aiState)
		{
			WriteDifficultyLevel(writer, aiState.Difficulty);
			WriteStrategy(writer, aiState.Strategy);
			SerializationHelper.WriteArray(writer, aiState.TechnologiesToResearch, writeTechnology ??= technologySerialization.WriteTechnology);
			SerializationHelper.WriteArray(writer, aiState.BuildingToPlace, writeBuildingType ??= buildingSerialization.WriteBuildingType);
		}

		public Player.AIState ReadAIState(BitReader reader)
		{
			Player.AIState.DifficultyLevel difficulty = ReadDifficultyLevel(reader);
			Player.AIState.AIStrategy strategy = ReadStrategy(reader);
			Technology[] technologies = SerializationHelper.ReadArray(reader, readTechnology ??= technologySerialization.ReadTechnology);
			BuildingType[] buildings = SerializationHelper.ReadArray(reader, readBuildingType ??= buildingSerialization.ReadBuildingType);
			return new Player.AIState(difficulty, strategy, technologies, buildings);
		}

		private void SerializeState(Stream stream, Player.AIState instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteAIState(writer, instance);
		}

		private Player.AIState DeserializeState(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadAIState(reader);
		}

		// Bool presence flag, then the state.
		private void SerializeOptState(Stream stream, Opt<Player.AIState> instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			SerializationHelper.WriteNullableStruct(writer, instance, writeAIState ??= WriteAIState);
		}

		private Opt<Player.AIState> DeserializeOptState(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return SerializationHelper.ReadNullableStruct(reader, readAIState ??= ReadAIState);
		}
	}
}
