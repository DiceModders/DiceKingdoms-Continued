using System;
using System.IO;
using System.IO.Compression;
using DiceKingdoms.Game;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[ExecuteAlways]
	[RequireComponent(typeof(GridTransformSerialization))]
	[RequireComponent(typeof(BuildingSerialization))]
	public class IslandGridSerialization : MonoBehaviour
	{
		private BuildingSerialization buildingSerialization;

		private GridTransformSerialization gridTransformSerialization;

		// Cached delegates (the original allocated these on every call).
		private Action<BitWriter, Building> writeBuilding;
		private Func<BitReader, Building> readBuilding;
		private Action<BitWriter, GroundTile> writeGroundTile;
		private Func<BitReader, GroundTile> readGroundTile;
		private Action<BitWriter, NatureTile?> writeNatureTile;
		private Func<BitReader, NatureTile?> readNatureTile;
		private Action<BitWriter, InnerCliff> writeInnerCliff;
		private Func<BitReader, InnerCliff> readInnerCliff;

		private void OnEnable()
		{
			// The original resolves its references here (there is no Awake).
			buildingSerialization = GetComponent<BuildingSerialization>();
			gridTransformSerialization = GetComponent<GridTransformSerialization>();
			SerializationManager.RegisterSerializationHandlers<IslandGrid.SyncData>(SerializeSyncData, DeserializeSyncData);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<IslandGrid.SyncData>();
		}

		public void WriteGroundTile(BitWriter writer, GroundTile groundTile)
		{
			writer.WriteInt32Packed((int)groundTile);
		}

		public GroundTile ReadGroundTile(BitReader reader)
		{
			return (GroundTile)reader.ReadInt32Packed();
		}

		// Packed Int32, -1 for no nature.
		public void WriteNatureTile(BitWriter writer, NatureTile? natureTile)
		{
			writer.WriteInt32Packed(natureTile.HasValue ? (int)natureTile.GetValueOrDefault() : -1);
		}

		public NatureTile? ReadNatureTile(BitReader reader)
		{
			int value = reader.ReadInt32Packed();
			return value >= 0 ? (NatureTile)value : (NatureTile?)null;
		}

		// key.kind, key.size.x, key.size.y (packed), then the grid transform.
		public void WriteInnerCliff(BitWriter writer, InnerCliff innerCliff)
		{
			writer.WriteInt32Packed((int)innerCliff.key.kind);
			writer.WriteInt32Packed(innerCliff.key.size.x);
			writer.WriteInt32Packed(innerCliff.key.size.y);
			gridTransformSerialization.WriteGridTransform(writer, innerCliff.transform);
		}

		public InnerCliff ReadInnerCliff(BitReader reader)
		{
			InnerCliff innerCliff = default;
			innerCliff.key.kind = (InnerCliff.Kind)reader.ReadInt32Packed();
			int x = reader.ReadInt32Packed();
			innerCliff.key.size = new int2(x, reader.ReadInt32Packed());
			innerCliff.transform = gridTransformSerialization.ReadGridTransform(reader);
			return innerCliff;
		}

		// buildings, remains, groundTiles (compressed), natureTiles (compressed), innerCliffs.
		public void WriteIslandGridSyncData(BitWriter writer, IslandGrid.SyncData syncData)
		{
			Action<BitWriter, Building> building = writeBuilding ??= buildingSerialization.WriteBuilding;
			SerializationHelper.WriteArray(writer, syncData.buildings, building);
			SerializationHelper.WriteArray(writer, syncData.remains, building);
			SerializationHelper.WriteArrayCompressed(writer, syncData.groundTiles, writeGroundTile ??= WriteGroundTile);
			SerializationHelper.WriteArrayCompressed(writer, syncData.natureTiles, writeNatureTile ??= WriteNatureTile);
			SerializationHelper.WriteArray(writer, syncData.innerCliffs, writeInnerCliff ??= WriteInnerCliff);
		}

		public IslandGrid.SyncData ReadIslandGridSyncData(BitReader reader)
		{
			Func<BitReader, Building> building = readBuilding ??= buildingSerialization.ReadBuilding;
			IslandGrid.SyncData syncData = default;
			syncData.buildings = SerializationHelper.ReadArray(reader, building);
			syncData.remains = SerializationHelper.ReadArray(reader, building);
			syncData.groundTiles = SerializationHelper.ReadArrayCompressed(reader, readGroundTile ??= ReadGroundTile);
			syncData.natureTiles = SerializationHelper.ReadArrayCompressed(reader, readNatureTile ??= ReadNatureTile);
			syncData.innerCliffs = SerializationHelper.ReadArray(reader, readInnerCliff ??= ReadInnerCliff);
			return syncData;
		}

		// WIRE: the whole SyncData payload is raw DEFLATE (System.IO.Compression.DeflateStream, no zlib header) around
		// the packed fields. This is also why island codes
		// (Base64 of ExportIsland) are DEFLATE data. The original's 2-argument constructor closes the MLAPI stream on
		// dispose (a no-op for BitStream's buffer); leaveOpen keeps the rebuild independent of that detail.
		private void SerializeSyncData(Stream stream, IslandGrid.SyncData instance)
		{
			using (DeflateStream deflate = new DeflateStream(stream, CompressionMode.Compress, true))
			using (PooledBitWriter writer = PooledBitWriter.Get(deflate))
			{
				WriteIslandGridSyncData(writer, instance);
			}
		}

		private IslandGrid.SyncData DeserializeSyncData(Stream stream)
		{
			using (DeflateStream inflate = new DeflateStream(stream, CompressionMode.Decompress, true))
			using (PooledBitReader reader = PooledBitReader.Get(inflate))
			{
				return ReadIslandGridSyncData(reader);
			}
		}
	}
}
