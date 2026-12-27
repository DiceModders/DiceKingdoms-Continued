using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DiceKingdoms.Interface;
using DiceKingdoms.Network;
using JetBrains.Annotations;
using MLAPI.Serialization.Pooled;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
using Utility;
using Utility.Collections;
using Utility.Generation;
using Utility.Inspector;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Game
{
	// Island data model: ground, nature, buildings, building remains and inner cliffs on a size.x * size.y grid.
	// Lock-step: placement, neighbours, counts and disaster helpers give the same result on every machine.
	// WIRE/COMPAT: Data / ApplySync are the IslandGrid.SyncData island state (also the island code).
	// Visual side: building/nature/inner cliff models are pooled instances updated from here; the island mesh is
	// built by IslandGeneration.BuildMesh jobs started on ground changes (LateUpdate) and collected in Update.
	public class IslandGrid : IslandSyncedBehaviour<IslandGrid.SyncData>
	{
		public struct SyncData
		{
			public Building[] buildings;

			public Building[] remains;

			public GroundTile[] groundTiles;

			public NatureTile?[] natureTiles;

			public InnerCliff[] innerCliffs;
		}

		// Row-major tile array (index y * size.x + x). Out-of-grid reads give default, writes are ignored.
		// Every write marks the layer modified (also when the value does not change); Load only marks real changes.
		public class Layer<T>
		{
			private readonly T[] contents;

			private readonly int2 size;

			private bool modified;

			public int2 Size => size;

			public float2 Center => new float2(size.x * 0.5f, size.y * 0.5f);

			// Direct access for readers that loop over the whole layer (job copies, mesh building).
			internal T[] Contents => contents;

			public T this[int2 position]
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get => IsWithin(position) ? contents[position.y * size.x + position.x] : default;
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				set
				{
					if (IsWithin(position))
					{
						contents[position.y * size.x + position.x] = value;
						modified = true;
					}
				}
			}

			public Layer(int2 size)
			{
				this.size = size;
				contents = new T[size.x * size.y];
			}

			public CombatGrid.UnsafeLayer<int>.PositionsEnumerable Positions()
			{
				return new CombatGrid.UnsafeLayer<int>.PositionsEnumerable(int2.zero, size);
			}

			public CombatGrid.UnsafeLayer<int>.PositionsEnumerable PositionsWithBorder()
			{
				return new CombatGrid.UnsafeLayer<int>.PositionsEnumerable(new int2(-1, -1), size + 1);
			}

			public void Fill(T value)
			{
				Array.Fill(contents, value);
				modified = true;
			}

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public bool IsWithin(int2 position)
			{
				return (uint)position.x < (uint)size.x && (uint)position.y < (uint)size.y;
			}

			// The live array, not a copy (the original shares it with SyncData and snapshots).
			public T[] Dump()
			{
				return contents;
			}

			// Copies element-wise over this layer's length (a shorter source throws, as in the original).
			public void Load(T[] contents)
			{
				EqualityComparer<T> comparer = EqualityComparer<T>.Default;
				T[] mine = this.contents;
				for (int i = 0; i < mine.Length; i++)
				{
					T value = contents[i];
					if (!comparer.Equals(mine[i], value))
					{
						mine[i] = value;
						modified = true;
					}
				}
			}

			public bool AcknowledgeModifications()
			{
				if (modified)
				{
					modified = false;
					return true;
				}
				return false;
			}
		}

		// (BuildingType, GridTransform) set key for ApplySync, compared without boxing.
		private readonly struct TypeAndTransform : IEquatable<TypeAndTransform>
		{
			private readonly BuildingType type;

			private readonly GridTransform transform;

			public TypeAndTransform(in Building building)
			{
				type = building.type;
				transform = building.transform;
			}

			public bool Equals(TypeAndTransform other) => (object)type == other.type && transform.Equals(other.transform);

			public override bool Equals(object obj) => obj is TypeAndTransform other && Equals(other);

			public override int GetHashCode() => RuntimeHelpers.GetHashCode(type) * 397 ^ transform.GetHashCode();
		}

		// What a placement search has to know about a tile, one bit each (ReadPlacementTiles; AIPlay adds RESERVED and SERVES).
		public static class PlacementTile
		{
			// A building stands here.
			public const byte TAKEN = 1;

			// The ground does not carry a building / a building's water part.
			public const byte BLOCKS_LAND = 2;

			public const byte BLOCKS_WATER = 4;

			// INNER_CLIFF or WATER_ROCK: a wall ring leaves the tile out.
			public const byte NO_WALL = 8;

			// Nature that blocks building, or remains.
			public const byte TO_CLEAN = 16;

			// Nature that blocks building and cannot be cleaned.
			public const byte UNCLEANABLE = 32;

			public const byte RESERVED = 64;

			public const byte SERVES = 128;
		}

		// The other buildings on the 4 sides of every footprint tile, in footprint then EAST/NORTH/WEST/SOUTH order. A struct,
		// so that the many nested loops of the disease rules make no garbage; it reads the grid as it goes.
		public readonly struct NeighborCollection
		{
			public struct Enumerator
			{
				private readonly IslandGrid grid;

				private readonly int2[] local;

				private readonly GridTransform transform;

				private readonly Building.Id self;

				private int index;

				private int side;

				private int2 position;

				private Building current;

				public readonly Building Current => current;

				public Enumerator(IslandGrid grid, in Building building)
				{
					this.grid = grid;
					local = building.type.localPositions;
					transform = building.transform;
					self = building.id;
					index = -1;
					side = GridTransform.Orientation.VALUES.Length;
					position = default;
					current = default;
				}

				public bool MoveNext()
				{
					GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
					while (true)
					{
						if (side == orientations.Length)
						{
							if (++index >= local.Length)
							{
								return false;
							}
							position = transform.Transform(local[index]);
							side = 0;
						}
						Building.Id? id = grid.buildingsLayer[position + orientations[side++].Direction];
						if (id.HasValue && id.GetValueOrDefault() != self)
						{
							current = grid.buildings[id.GetValueOrDefault()];
							return true;
						}
					}
				}
			}

			private readonly IslandGrid grid;

			private readonly Building building;

			public NeighborCollection(IslandGrid grid, in Building building)
			{
				this.grid = grid;
				this.building = building;
			}

			public Enumerator GetEnumerator()
			{
				return new Enumerator(grid, building);
			}
		}

		// Original constants.
		private const float DEFAULT_HEIGHT = -1.2f;

		private const float BURN_DELAY_STEP = 0.1f;

		private const float INNER_CLIFF_ROTATION_OFFSET = 180f;

		[Header("References")]
		[SerializeField]
		private MeshFilter groundMeshFilter;

		[SerializeField]
		private MeshCollider shipObstacleCollider;

		public Island island;

		// Rebuild: raised after a building is added, changed or removed (HUD counters); not part of the original.
		[NonSerialized]
		public Action onBuildingsChanged;

		// Rebuild: incremented on every building, remains, nature or pier change (indicators recompute only then).
		[NonSerialized]
		public int changeVersion;

		// Rebuild: incremented whenever a building is added, changed or removed (answers about the buildings are kept until then).
		public int BuildingsVersion { get; private set; }

		private int wonderCount;

		private int wonderCountVersion = -1;

		[SerializeField]
		private Transform buildingsParent;

		[SerializeField]
		private Transform natureParent;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private DefaultPrefabs defaultPrefabs;

		[SerializeField]
		private Mesh lavaTileMesh;

		[SerializeField]
		private Mesh pierTileMesh;

		[Header("Constants")]
		public int2 size;

		public int heightMapSubdivide;

		[HideInInspector]
		public Unity.Mathematics.Random random;

		private SortedDictionary<Building.Id, Building> buildings;

		private Layer<Building.Id?> buildingsLayer;

		private SortedDictionary<Building.Id, Building> buildingRemains;

		private Layer<Building.Id?> buildingRemainsLayer;

		private Dictionary<Building.Id, BuildingVisual> buildingVisuals;

		private Layer<NatureTile?> natureLayer;

		private Layer<NatureVisual> natureVisuals;

		private Layer<GroundTile> groundLayer;

		private List<InnerCliff> innerCliffs;

		private List<Transform> innerCliffVisuals;

		private int meshJobLastStartedVersion = -1;

		private int meshJobLastCompletedVersion = -1;

		private List<(IslandGeneration.MeshOutput output, int version)> meshJobs = new List<(IslandGeneration.MeshOutput output, int version)>();

		private IslandGeneration.HeightMap heightMap;

		private PolygonMesh lavaTilePolygonMesh;

		private PolygonMesh pierTilePolygonMesh;

		private Mesh islandMesh;

		[Header("Generation")]
		[SerializeField]
		private Opt<uint> preGeneratedSeed;

		[SerializeField]
		public IslandGeneration.Parameters generationParameters;

		[SerializeField]
		[Header("Saved")]
		private byte[] savedIsland;

		[Header("Test")]
		[SerializeField]
		private int snapshotIslandSize;

		[SerializeField]
		private int meteorRadius;

		[SerializeField]
		private SkinRegistry testSkinRegistry;

		[SerializeField]
		private Civilization testCivilization;

		[SerializeField]
		private int arraySize;

		[SerializeField]
		private int arrayOversample;

		[SerializeField]
		private bool arrayMedianOnly;

		private readonly HashSet<Unit.Family> unlockedSoldierFamilies = new HashSet<Unit.Family>();

		// Reused by ApplySync (no per-sync collection allocations).
		private readonly HashSet<TypeAndTransform> syncKeys = new HashSet<TypeAndTransform>();

		private readonly List<Building.Id> syncRemoved = new List<Building.Id>();

		private static readonly Unit.Family[] SoldierFamilies = (Unit.Family[])Enum.GetValues(typeof(Unit.Family));

		public SortedDictionary<Building.Id, Building>.ValueCollection Buildings => buildings.Values;

		public SortedDictionary<Building.Id, Building>.ValueCollection BuildingRemains => buildingRemains.Values;

		public float3 Center
		{
			get
			{
				float2 center = groundLayer.Center;
				return transform.TransformPoint(new Vector3(center.x, 0f, center.y));
			}
		}

		public CombatGrid.UnsafeLayer<int>.PositionsEnumerable Positions => groundLayer.Positions();

		// True once the first island mesh job has delivered its height map (GameState.UpdateInit waits for it).
		public bool IsMeshGenerated => heightMap.IsCreated;

		// Housing buildings (each houses one inhabitant family).
		public int Population
		{
			get
			{
				int count = 0;
				foreach (Building building in buildings.Values)
				{
					if (building.type is BuildingTypeHousing)
					{
						count++;
					}
				}
				return count;
			}
		}

		// Wonders on the island (the win check asks for every island, the computer players before every building they place).
		public int WonderCount
		{
			get
			{
				if (wonderCountVersion != BuildingsVersion)
				{
					int count = 0;
					foreach (Building building in buildings.Values)
					{
						if (building.type is BuildingTypeWonder)
						{
							count++;
						}
					}
					wonderCount = count;
					wonderCountVersion = BuildingsVersion;
				}
				return wonderCount;
			}
		}

		public int ActivePopulation
		{
			get
			{
				int count = 0;
				foreach (Building building in buildings.Values)
				{
					if (building.type is BuildingTypeHousing && building.Active)
					{
						count++;
					}
				}
				return count;
			}
		}

		// Ground and nature arrays are the live layer arrays (as in the original); buildings, remains and cliffs are copies.
		protected override SyncData Data
		{
			get
			{
				SyncData data;
				data.buildings = ToArray(buildings);
				data.remains = ToArray(buildingRemains);
				data.groundTiles = groundLayer.Dump();
				data.natureTiles = natureLayer.Dump();
				data.innerCliffs = innerCliffs.ToArray();
				return data;
			}
		}

		private PlayerSkins Skins => island.Skins;

		private static Building[] ToArray(SortedDictionary<Building.Id, Building> dictionary)
		{
			Building[] array = new Building[dictionary.Count];
			dictionary.Values.CopyTo(array, 0);
			return array;
		}

		// Top of the island mesh, raised to a building's height override (0 without one) on building/remains tiles.
		public float Height(float2 position)
		{
			int2 tile = new int2((int)position.x, (int)position.y);
			float height = DEFAULT_HEIGHT;
			Building building = default;
			bool found = false;
			Building.Id? id = buildingsLayer[tile];
			if (id.HasValue && buildings.TryGetValue(id.GetValueOrDefault(), out building))
			{
				found = true;
			}
			else
			{
				id = buildingRemainsLayer[tile];
				if (id.HasValue && buildingRemains.TryGetValue(id.GetValueOrDefault(), out building))
				{
					found = true;
				}
			}
			if (found)
			{
				height = building.type.GetHeightOverride(building.transform.InverseTransform(tile)).GetValueOrDefault();
			}
			return math.max(heightMap.IsCreated ? heightMap[position] : 0f, height);
		}

		public float3 WithHeight(float2 position)
		{
			return position.X0Y() + new float3(0f, Height(position), 0f);
		}

		protected void Awake()
		{
			// Built-in mods: on a client the first island arriving fixes the lobby rules (ModCore's IslandGrid.Awake prefix).
			DiceKingdoms.Mods.ModMatch.IslandAwake();
			// Built-in mods (LobbyRules): a match island gets the match's grid size and parameters before its layers are made (every computer).
			DiceKingdoms.Mods.IslandRules.OnIslandAwake(this);
			groundLayer = new Layer<GroundTile>(size);
			natureLayer = new Layer<NatureTile?>(size);
			buildingsLayer = new Layer<Building.Id?>(size);
			buildingRemainsLayer = new Layer<Building.Id?>(size);
			buildings = new SortedDictionary<Building.Id, Building>();
			BuildingsVersion++;
			buildingRemains = new SortedDictionary<Building.Id, Building>();
			buildingVisuals = new Dictionary<Building.Id, BuildingVisual>();
			natureVisuals = new Layer<NatureVisual>(size);
			innerCliffs = new List<InnerCliff>();
			innerCliffVisuals = new List<Transform>();
			// Local per-machine generator: only visual variant picks use it on clients.
			random = new Unity.Mathematics.Random((uint)UnityEngine.Random.Range(1, int.MaxValue));
		}

		// Menu/test islands: generate from a pre-set seed, or load the saved island code.
		protected void Start()
		{
			if (savedIsland.Length == 0)
			{
				if (preGeneratedSeed.hasValue)
				{
					island.skinsOverride = new PlayerSkins(testCivilization, testSkinRegistry);
					Generate(preGeneratedSeed.value);
				}
			}
			else
			{
				ImportIsland(savedIsland);
			}
		}

		// Collects finished island mesh jobs (only while some are pending).
		protected override void Update()
		{
			base.Update();
			for (int i = 0; i < meshJobs.Count; i++)
			{
				(IslandGeneration.MeshOutput output, int version) = meshJobs[i];
				if (!output.IsCompleted)
				{
					continue;
				}
				output.Complete();
				if (version > meshJobLastCompletedVersion)
				{
					GetMeshFromJob(output);
					// Not in the original (which never updated it): a late older job can no longer replace a newer mesh.
					meshJobLastCompletedVersion = version;
				}
				output.Dispose();
				int last = meshJobs.Count - 1;
				meshJobs[i] = meshJobs[last];
				meshJobs.RemoveAt(last);
				i--;
			}
		}

		// Ground changed this frame (sync, disaster, pier, cliff removal...): rebuild the island mesh once.
		protected void LateUpdate()
		{
			if (groundLayer.AcknowledgeModifications())
			{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
				using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Island.Auto();
#endif
				BuildMesh();
			}
		}

		private void SetIslandMesh(Mesh mesh)
		{
			if (islandMesh != null)
			{
				DestroyImmediate(islandMesh);
			}
			islandMesh = mesh;
			groundMeshFilter.sharedMesh = islandMesh;
			shipObstacleCollider.sharedMesh = islandMesh;
			// Built-in mods: a mod civilization's ground colours (looks only).
			DiceKingdoms.Mods.ModIslandColours.Apply(this, groundMeshFilter, "g");
		}

		protected void OnDestroy()
		{
			// Not in the original: jobs still running when the island is destroyed are completed and freed.
			for (int i = 0; i < meshJobs.Count; i++)
			{
				IslandGeneration.MeshOutput output = meshJobs[i].output;
				output.Complete();
				output.Dispose();
			}
			meshJobs.Clear();
			if (heightMap.IsCreated)
			{
				heightMap.Dispose();
			}
			if (lavaTilePolygonMesh.IsCreated)
			{
				lavaTilePolygonMesh.Dispose();
			}
			if (pierTilePolygonMesh.IsCreated)
			{
				pierTilePolygonMesh.Dispose();
			}
		}

		public bool IsWithin(int2 position)
		{
			return groundLayer.IsWithin(position);
		}

		public NatureTile? GetNature(int2 position)
		{
			return natureLayer[position];
		}

		public Building? GetBuilding(Building.Id id)
		{
			return buildings.TryGetValue(id, out Building building) ? building : (Building?)null;
		}

		public Building.Id? BuildingAt(int2 position)
		{
			return buildingsLayer[position];
		}

		public Building? GetRemains(Building.Id id)
		{
			return buildingRemains.TryGetValue(id, out Building remains) ? remains : (Building?)null;
		}

		public Building.Id? RemainsAt(int2 position)
		{
			return buildingRemainsLayer[position];
		}

		[CanBeNull]
		public BuildingVisual GetBuildingVisual(Building.Id id)
		{
			return buildingVisuals.TryGetValue(id, out BuildingVisual visual) ? visual : null;
		}

		// Clamped to [0, type.health].
		public void SetBuildingHealth(Building.Id id, int health)
		{
			if (buildings.TryGetValue(id, out Building building))
			{
				building.health = math.max(math.min(health, building.type.health), 0);
				UpdateBuilding(building);
			}
		}

		// Adds the piece and its model; the ground under it is not changed (INNER_CLIFF comes with the ground layer).
		public void AddInnerCliff(InnerCliff innerCliff)
		{
			innerCliffs.Add(innerCliff);
			InnerCliffVisualHub hub = Skins.GetInnerCliffVisualHubPrefab(innerCliff.key);
			Transform prefab = hub.SampleVisual(ref random);
			Transform visual = Pool.Allocate(prefab, natureParent);
			GridTransform t = innerCliff.transform;
			visual.name = string.Format("{0} {1} {2}", innerCliff.key, t.position, t.orientation);
			GridTransform.Orientation next = t.orientation.Increment;
			int2 offset = math.min(new int2(t.orientation.Cos + next.Cos, t.orientation.Sin + next.Sin), 0);
			int2 local = t.position - offset;
			visual.localPosition = new Vector3(local.x, 0f, local.y);
			visual.localRotation = Quaternion.AngleAxis((int)t.orientation.value * 90 + INNER_CLIFF_ROTATION_OFFSET, Vector3.down);
			innerCliffVisuals.Add(visual);
			DiceKingdoms.Mods.ModIslandColours.Apply(this, visual, "h");
		}

		// Its tiles become GRASS; list order changes by swap-back (as in the original).
		public void RemoveInnerCliff(int index)
		{
			foreach (int2 position in innerCliffs[index].Positions())
			{
				groundLayer[position] = GroundTile.GRASS;
			}
			RemoveAtSwapBack(innerCliffs, index);
			Pool.Free(innerCliffVisuals[index]);
			RemoveAtSwapBack(innerCliffVisuals, index);
		}

		// Same list (same order): nothing. Otherwise everything is removed (tiles to GRASS) and re-added.
		public void SetInnerCliffs(InnerCliff[] innerCliffs)
		{
			if (this.innerCliffs.Count == innerCliffs.Length)
			{
				bool same = true;
				for (int i = 0; i < innerCliffs.Length; i++)
				{
					if (!innerCliffs[i].Equals(this.innerCliffs[i]))
					{
						same = false;
						break;
					}
				}
				if (same)
				{
					return;
				}
			}
			while (this.innerCliffs.Count > 0)
			{
				RemoveInnerCliff(0);
			}
			for (int i = 0; i < innerCliffs.Length; i++)
			{
				AddInnerCliff(innerCliffs[i]);
			}
		}

		public void WaterRockObstruct(int2 position)
		{
			groundLayer[position] = GroundTile.WATER_ROCK;
		}

		// Host-only island generation (GameState.SpawnIslands); clients receive the result by sync.
		public IslandGeneration.GenerateOutput GenerateJob(uint seed)
		{
			return IslandGeneration.Generate(generationParameters, defaultPrefabs.InnerCliffKeys, size, seed);
		}

		// Built-in mods (LobbyRules): the host generates a match's islands with the match size and parameters (the prefab stays unchanged).
		public IslandGeneration.GenerateOutput GenerateJob(uint seed, in IslandGeneration.Parameters parameters, int2 gridSize)
		{
			return IslandGeneration.Generate(parameters, defaultPrefabs.InnerCliffKeys, gridSize, seed);
		}

		public void Generate(uint seed)
		{
			IslandGeneration.GenerateOutput output = GenerateJob(seed);
			output.Complete();
			ApplyGenerateOutput(ref output);
			output.Dispose();
		}

		// Called by GameState.SpawnIslands with a completed job; the caller disposes it.
		public void SetGenerateOutput(IslandGeneration.GenerateOutput generateOutput)
		{
			ApplyGenerateOutput(ref generateOutput);
		}

		private void ApplyGenerateOutput(ref IslandGeneration.GenerateOutput output)
		{
			output.GetGround(groundLayer);
			output.GetNature(natureLayer);
			SetInnerCliffs(output.InnerCliffs);
			BuildMesh();
			// Built-in mods (LobbyRules, host while spawning bigger land): fish thinned evenly before they are drawn and synced.
			DiceKingdoms.Mods.IslandRules.ThinFish(natureLayer);
			UpdateNatureVisuals();
		}

		private PolygonMesh GetLavaTilePolygonMesh()
		{
			if (!lavaTilePolygonMesh.IsCreated)
			{
				lavaTilePolygonMesh = PolygonMesh.FromMesh(lavaTileMesh, Allocator.Persistent);
			}
			return lavaTilePolygonMesh;
		}

		private PolygonMesh GetPierTileMesh()
		{
			if (!pierTilePolygonMesh.IsCreated)
			{
				pierTilePolygonMesh = PolygonMesh.FromMesh(pierTileMesh, Allocator.Persistent);
			}
			return pierTilePolygonMesh;
		}

		// Starts a mesh job for the current ground; the result is applied in Update when it completes.
		private void BuildMesh()
		{
			Biome biome = Skins.Biome;
			IslandGeneration.MeshOutput output = IslandGeneration.BuildMesh(groundLayer, biome, heightMapSubdivide, GetLavaTilePolygonMesh(), GetPierTileMesh());
			meshJobLastStartedVersion++;
			meshJobs.Add((output, meshJobLastStartedVersion));
		}

		private void GetMeshFromJob(IslandGeneration.MeshOutput meshOutput)
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Island.Auto();
#endif
			SetIslandMesh(meshOutput.Mesh.ToMesh());
			if (heightMap.IsCreated)
			{
				heightMap.Dispose();
			}
			heightMap = meshOutput.HeightMap.Copy(Allocator.Persistent);
		}

		// Swaps the tile's nature model when the tile's nature changed. Random draws: variant, quarter turn, X flip.
		private void UpdateNatureVisual(int2 position)
		{
			NatureVisual current = natureVisuals[position];
			NatureTile? shown = (object)current != null ? current.natureTile : (NatureTile?)null;
			NatureTile? wanted = natureLayer[position];
			if (shown.HasValue == wanted.HasValue && shown.GetValueOrDefault() == wanted.GetValueOrDefault())
			{
				return;
			}
			if ((object)current != null)
			{
				Pool.Free(natureVisuals[position]);
				natureVisuals[position] = null;
			}
			if (!wanted.HasValue)
			{
				return;
			}
			NatureTile tile = wanted.GetValueOrDefault();
			NatureVisualHub hub = Skins.GetNatureVisualHubPrefab(tile);
			NatureVisual prefab = hub.SampleVisual(ref random);
			NatureVisual visual = Pool.Allocate(prefab, natureParent);
			visual.natureTile = tile;
			Transform t = visual.transform;
			t.localPosition = new Vector3(position.x + 0.5f, 0f, position.y + 0.5f);
			int quarterTurns = (int)((ulong)NextState(ref random) * 4ul >> 32);
			t.localRotation = Quaternion.AngleAxis(quarterTurns * 90, Vector3.up);
			int scaleX = (int)(NextState(ref random) & 1u) * 2 - 1;
			t.localScale = new Vector3(scaleX, 1f, 1f);
			natureVisuals[position] = visual;
			DiceKingdoms.Mods.ModIslandColours.Apply(this, visual, "n");
		}

		private void UpdateNatureVisuals()
		{
			foreach (int2 position in natureLayer.Positions())
			{
				UpdateNatureVisual(position);
			}
		}

		// Stores a changed building (same id and transform) and refreshes its model and wall neighbours.
		private void UpdateBuilding(Building building)
		{
			Building.Id id = building.id;
			Assert.IsTrue(buildings.ContainsKey(id), "building exists");
			Building previous = buildings[id];
			Assert.IsTrue(previous.transform.Equals(building.transform), "transform is unchanged");
			buildings[id] = building;
			BuildingsVersion++;
			UpdateBuildingVisualAndFortificationNeighbors(building);
			changeVersion++;
			onBuildingsChanged?.Invoke();
		}

		// Walls connect visually to neighbouring walls, so those are refreshed too.
		private void UpdateBuildingVisualAndFortificationNeighbors(Building building)
		{
			GetBuildingVisual(building.id)?.Apply(building, this);
			if (!building.type.fortification)
			{
				return;
			}
			foreach (Building neighbor in Neighbors(building))
			{
				if (neighbor.type.fortification)
				{
					UpdateBuildingVisual(neighbor);
				}
			}
		}

		private void UpdateBuildingVisual(Building building)
		{
			GetBuildingVisual(building.id)?.Apply(building, this);
		}

		private void UpdateBuildingVisualLater(Building building, float delay)
		{
			BuildingVisual visual = GetBuildingVisual(building.id);
			if ((object)visual == null)
			{
				return;
			}
			if (delay > 0f)
			{
				visual.ApplyLater(building, this, delay);
			}
			else
			{
				visual.Apply(building, this);
			}
		}

		public void UpdateBuildingRemainsVisuals()
		{
			foreach (Building remains in buildingRemains.Values)
			{
				GetBuildingVisual(remains.id)?.Apply(remains, this);
			}
		}

		// health = min(health + repairAmount, type.health), then clamped at 0.
		public void RepairBuilding(Building.Id buildingId, int repairAmount)
		{
			if (buildings.TryGetValue(buildingId, out Building building))
			{
				SetBuildingHealth(buildingId, math.min(building.health + repairAmount, building.type.health));
			}
		}

		// Clearing lava also turns METEORITE ground back to GRASS.
		public void RemoveNature(int2 position)
		{
			changeVersion++;
			natureLayer[position] = null;
			if (groundLayer[position] == GroundTile.METEORITE)
			{
				groundLayer[position] = GroundTile.GRASS;
			}
			UpdateNatureVisual(position);
		}

		public void AddNature(int2 position, NatureTile nature)
		{
			changeVersion++;
			natureLayer[position] = nature;
			UpdateNatureVisual(position);
		}

		// Every footprint tile: inside the grid, no building, ground WATER for the type's water tiles else GRASS or PIER,
		// no nature but FLOWER, no remains.
		public bool CanPlaceBuilding(Building building)
		{
			BuildingType type = building.type;
			int2[] local = type.localPositions;
			int2[] water = type.localPositionsInWater;
			GridTransform t = building.transform;
			int width = size.x;
			for (int i = 0; i < local.Length; i++)
			{
				int2 position = t.Transform(local[i]);
				if (!buildingsLayer.IsWithin(position))
				{
					return false;
				}
				int index = position.y * width + position.x;
				if (buildingsLayer.Contents[index].HasValue)
				{
					return false;
				}
				GroundTile ground = groundLayer.Contents[index];
				// The transform is one-to-one, so "transformed water tile == position" is "local water tile == local tile".
				if (Contains(water, local[i]) ? ground != GroundTile.WATER : ground != GroundTile.GRASS && ground != GroundTile.PIER)
				{
					return false;
				}
				NatureTile? nature = natureLayer.Contents[index];
				if (nature.HasValue && nature.GetValueOrDefault() != NatureTile.FLOWER)
				{
					return false;
				}
				if (buildingRemainsLayer.Contents[index].HasValue)
				{
					return false;
				}
			}
			return true;
		}

		// Writes the PlacementTile bits of every tile (index y * size.x + x) and returns those of a tile outside the grid
		// (open water, as out-of-grid reads give).
		public byte ReadPlacementTiles(ref byte[] tiles)
		{
			Building.Id?[] buildingIds = buildingsLayer.Contents;
			Building.Id?[] remainsIds = buildingRemainsLayer.Contents;
			GroundTile[] grounds = groundLayer.Contents;
			NatureTile?[] natures = natureLayer.Contents;
			if (tiles == null || tiles.Length != grounds.Length)
			{
				tiles = new byte[grounds.Length];
			}
			for (int i = 0; i < grounds.Length; i++)
			{
				int bits = GroundBits(grounds[i]);
				if (buildingIds[i].HasValue)
				{
					bits |= PlacementTile.TAKEN;
				}
				if (remainsIds[i].HasValue)
				{
					bits |= PlacementTile.TO_CLEAN;
				}
				NatureTile? nature = natures[i];
				if (nature.HasValue && nature.GetValueOrDefault().BlocksBuilding())
				{
					bits |= nature.GetValueOrDefault().Cleanable() ? PlacementTile.TO_CLEAN : PlacementTile.TO_CLEAN | PlacementTile.UNCLEANABLE;
				}
				tiles[i] = (byte)bits;
			}
			return (byte)GroundBits(default);
		}

		private static int GroundBits(GroundTile ground)
		{
			int bits = 0;
			if (ground.BlocksBuilding())
			{
				bits |= PlacementTile.BLOCKS_LAND;
			}
			if (ground.BlocksWaterBuilding())
			{
				bits |= PlacementTile.BLOCKS_WATER;
			}
			if (ground == GroundTile.INNER_CLIFF || ground == GroundTile.WATER_ROCK)
			{
				bits |= PlacementTile.NO_WALL;
			}
			return bits;
		}

		// Adds a bit to every tile with this nature; MarkWater: to every tile of open water or water rock.
		public void MarkNature(byte[] tiles, NatureTile nature, byte bit)
		{
			NatureTile?[] natures = natureLayer.Contents;
			for (int i = 0; i < natures.Length; i++)
			{
				if (natures[i].HasValue && natures[i].GetValueOrDefault() == nature)
				{
					tiles[i] |= bit;
				}
			}
		}

		public void MarkWater(byte[] tiles, byte bit)
		{
			GroundTile[] grounds = groundLayer.Contents;
			for (int i = 0; i < grounds.Length; i++)
			{
				if (grounds[i].IsWater())
				{
					tiles[i] |= bit;
				}
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static bool Contains(int2[] array, int2 value)
		{
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i].x == value.x && array[i].y == value.y)
				{
					return true;
				}
			}
			return false;
		}

		// Start-phase auto placement: spiral from the centre, EAST/NORTH/WEST/SOUTH unmirrored, first spot that fits and
		// does not raise the disease risk. Full health, turnBuilt 0.
		public Building? PlaceableBuilding(BuildingType buildingType)
		{
			int spiralSize = math.min(size.x, size.y);
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			foreach (int2 position in AIPlay.SpiralGrid(spiralSize))
			{
				for (int i = 0; i < orientations.Length; i++)
				{
					Building building = new Building
					{
						type = buildingType,
						transform = new GridTransform(position, orientations[i]),
						health = buildingType.health
					};
					if (CanPlaceBuilding(building) && !Disease.DoesRiskMoreDisease(building, island))
					{
						return building;
					}
				}
			}
			return null;
		}

		// Placement is only asserted here (callers check CanPlaceBuilding); tiles get the id, nature under it is removed.
		public void AddBuilding(Building building)
		{
			Assert.IsTrue(CanPlaceBuilding(building), "CanPlaceBuilding(building)");
			Building.Id id = building.id;
			int2[] local = building.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				int2 position = building.transform.Transform(local[i]);
				buildingsLayer[position] = id;
				if (natureLayer[position].HasValue)
				{
					RemoveNature(position);
				}
			}
			Assert.IsFalse(buildings.ContainsKey(id), "building id used");
			Assert.IsFalse(buildingVisuals.ContainsKey(id), "building visual id used");
			buildings[id] = building;
			BuildingsVersion++;
			buildingVisuals[id] = Pool.Allocate(Skins.GetBuildingVisualPrefab(building.type), buildingsParent);
			UpdateBuildingVisualAndFortificationNeighbors(building);
			GetBuildingVisual(id)?.OnPlace(building);
			changeVersion++;
			onBuildingsChanged?.Invoke();
		}

		private void AddBuildingRemains(Building remain)
		{
			Building.Id id = remain.id;
			int2[] local = remain.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				buildingRemainsLayer[remain.transform.Transform(local[i])] = id;
			}
			Assert.IsFalse(buildingRemains.ContainsKey(id), "remain id used");
			Assert.IsFalse(buildingVisuals.ContainsKey(id), "building visual id used");
			buildingRemains[id] = remain;
			buildingVisuals[id] = Pool.Allocate(Skins.GetBuildingVisualPrefab(remain.type), buildingsParent);
			GetBuildingVisual(id)?.Apply(remain, this);
		}

		// The building becomes remains (health 0) on the same tiles. Walls leave no remains. Losing a Castle burns every
		// other building and drops the storage capacity to zero.
		public void RemoveBuilding(Building.Id id, float delay = 0f)
		{
			Assert.IsTrue(buildings.ContainsKey(id), "building is in the grid.");
			Building building = buildings[id];
			int2[] local = building.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				int2 position = building.transform.Transform(local[i]);
				buildingsLayer[position] = null;
				buildingRemainsLayer[position] = id;
			}
			buildings.Remove(id);
			BuildingsVersion++;
			building.health = 0;
			buildingRemains[id] = building;
			UpdateBuildingVisualLater(building, delay);
			if (building.type.fortification)
			{
				RemoveBuildingRemains(id, delay);
				foreach (Building neighbor in Neighbors(building))
				{
					if (neighbor.type.fortification)
					{
						UpdateBuildingVisualLater(neighbor, delay);
					}
				}
			}
			if (building.type is BuildingTypeCastle)
			{
				BurnAllBuildings(building.transform.position);
				island.statistics.SetCapacity(ResourceAmount.ZERO);
			}
			changeVersion++;
			onBuildingsChanged?.Invoke();
		}

		public void RemoveBuildingRemains(Building.Id id, float delay = 0f)
		{
			changeVersion++;
			Assert.IsTrue(buildingRemains.ContainsKey(id), "remain is in the grid.");
			Building remains = buildingRemains[id];
			int2[] local = remains.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				buildingRemainsLayer[remains.transform.Transform(local[i])] = null;
			}
			buildingRemains.Remove(id);
			if (buildingVisuals.TryGetValue(id, out BuildingVisual visual) && (object)visual != null)
			{
				if (delay > 0f)
				{
					visual.FreeLater(delay);
				}
				else
				{
					Pool.Free(visual);
				}
				buildingVisuals.Remove(id);
			}
		}

		public GroundTile Ground(int2 position)
		{
			return groundLayer[position];
		}

		// Other buildings on the 4 sides of every footprint tile, in footprint then EAST/NORTH/WEST/SOUTH order.
		// A neighbour touching several tiles is returned several times (as in the original).
		public NeighborCollection Neighbors(in Building building)
		{
			return new NeighborCollection(this, building);
		}

		public IEnumerable<int2> NeighborTiles(Building building)
		{
			int2[] local = building.type.localPositions;
			GridTransform t = building.transform;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			for (int i = 0; i < local.Length; i++)
			{
				int2 position = t.Transform(local[i]);
				for (int o = 0; o < orientations.Length; o++)
				{
					yield return position + orientations[o].Direction;
				}
			}
		}

		protected override void StoreSnapshot(SnapshotStore.Key key, SyncData data)
		{
			island.GameState.snapshotStore.StoreGrid(key, data);
		}

		// Client apply of the host's island state:
		// 1. nature (models refreshed if anything changed), 2. ground (mesh rebuilt in LateUpdate), 3. inner cliffs,
		// 4. buildings missing from the data are removed - a missing Castle is removed alone and stops the scan (its
		//    removal burns the rest), 5. remains missing from the data are removed, 6. new remains added,
		// 7. new buildings added, changed ones (same id) updated, 8. soldier families recomputed.
		public override void ApplySync(SyncData data)
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Island.Auto();
#endif
			natureLayer.Load(data.natureTiles);
			if (natureLayer.AcknowledgeModifications())
			{
				UpdateNatureVisuals();
			}
			groundLayer.Load(data.groundTiles);
			if (!Application.isPlaying)
			{
				BuildMesh();
			}
			SetInnerCliffs(data.innerCliffs);

			syncKeys.Clear();
			syncRemoved.Clear();
			Building[] incoming = data.buildings;
			for (int i = 0; i < incoming.Length; i++)
			{
				syncKeys.Add(new TypeAndTransform(incoming[i]));
			}
			foreach (Building building in buildings.Values)
			{
				if (syncKeys.Contains(new TypeAndTransform(building)))
				{
					continue;
				}
				if (building.type is BuildingTypeCastle)
				{
					syncRemoved.Clear();
					syncRemoved.Add(building.id);
					break;
				}
				syncRemoved.Add(building.id);
			}
			for (int i = 0; i < syncRemoved.Count; i++)
			{
				RemoveBuilding(syncRemoved[i]);
			}

			syncKeys.Clear();
			syncRemoved.Clear();
			Building[] incomingRemains = data.remains;
			for (int i = 0; i < incomingRemains.Length; i++)
			{
				syncKeys.Add(new TypeAndTransform(incomingRemains[i]));
			}
			foreach (Building remains in buildingRemains.Values)
			{
				if (!syncKeys.Contains(new TypeAndTransform(remains)))
				{
					syncRemoved.Add(remains.id);
				}
			}
			for (int i = 0; i < syncRemoved.Count; i++)
			{
				RemoveBuildingRemains(syncRemoved[i]);
			}
			syncKeys.Clear();
			syncRemoved.Clear();

			for (int i = 0; i < incomingRemains.Length; i++)
			{
				if (!buildingRemains.ContainsKey(incomingRemains[i].id))
				{
					AddBuildingRemains(incomingRemains[i]);
				}
			}
			for (int i = 0; i < incoming.Length; i++)
			{
				Building building = incoming[i];
				if (!buildings.TryGetValue(building.id, out Building existing))
				{
					AddBuilding(building);
				}
				else if (existing != building)
				{
					UpdateBuilding(building);
				}
			}
			RecomputeUnlockedSoldierFamilies();
		}

		// Clears the island back to open water (models returned to their pools).
		public void Free()
		{
			foreach (BuildingVisual visual in buildingVisuals.Values)
			{
				Pool.Free(visual);
			}
			buildingVisuals.Clear();
			buildings.Clear();
			BuildingsVersion++;
			changeVersion++;
			onBuildingsChanged?.Invoke();
			buildingsLayer.Fill(null);
			buildingRemains.Clear();
			buildingRemainsLayer.Fill(null);
			natureLayer.Fill(null);
			UpdateNatureVisuals();
			groundLayer.Fill(GroundTile.WATER);
			while (innerCliffs.Count > 0)
			{
				RemoveInnerCliff(0);
			}
		}

		protected void OnDrawGizmos()
		{
		}

		// Built-in Revive: copies of the terrain layers (the game's snapshots point at the live arrays) into reused buffers.
		public GroundTile[] CopyGround(GroundTile[] buffer)
		{
			GroundTile[] live = groundLayer.Contents;
			if (buffer == null || buffer.Length != live.Length)
			{
				buffer = new GroundTile[live.Length];
			}
			Array.Copy(live, buffer, live.Length);
			return buffer;
		}

		public NatureTile?[] CopyNature(NatureTile?[] buffer)
		{
			NatureTile?[] live = natureLayer.Contents;
			if (buffer == null || buffer.Length != live.Length)
			{
				buffer = new NatureTile?[live.Length];
			}
			Array.Copy(live, buffer, live.Length);
			return buffer;
		}

		// Built-in Revive: the island state with every array copied (the backup if ApplySync of a revived island throws).
		public SyncData CopyOfData()
		{
			SyncData data = Data;
			data.buildings = data.buildings != null ? (Building[])data.buildings.Clone() : null;
			data.remains = data.remains != null ? (Building[])data.remains.Clone() : null;
			data.groundTiles = data.groundTiles != null ? (GroundTile[])data.groundTiles.Clone() : null;
			data.natureTiles = data.natureTiles != null ? (NatureTile?[])data.natureTiles.Clone() : null;
			data.innerCliffs = data.innerCliffs != null ? (InnerCliff[])data.innerCliffs.Clone() : null;
			return data;
		}

		// Island code bytes: the SyncData written with WriteObjectPacked (MLAPI custom serializer), stream padded.
		private byte[] ExportIsland()
		{
			using (PooledBitStream stream = PooledBitStream.Get())
			{
				using (PooledBitWriter writer = PooledBitWriter.Get(stream))
				{
					writer.WriteObjectPacked(Data);
				}
				stream.PadStream();
				return stream.ToArray();
			}
		}

		[ContextMenu("Save Island")]
		public void SaveIsland()
		{
			savedIsland = ExportIsland();
		}

		private void ImportIsland(byte[] data)
		{
			Assert.IsNotNull(savedIsland);
			if (!Application.isPlaying)
			{
				TestClear();
				Awake();
			}
			if (island.Owner == null)
			{
				island.skinsOverride = new PlayerSkins(testCivilization, testSkinRegistry);
			}
			using (PooledBitStream stream = PooledBitStream.Get())
			{
				stream.Write(data, 0, data.Length);
				stream.Position = 0;
				using (PooledBitReader reader = PooledBitReader.Get(stream))
				{
					ApplySync((SyncData)reader.ReadObjectPacked(typeof(SyncData)));
				}
			}
		}

		[ContextMenu("Load Island")]
		public void LoadIsland()
		{
			ImportIsland(savedIsland);
		}

		// Clipboard island code = Base64 of the ExportIsland bytes.
		public void SaveIslandToClipboard()
		{
			GUIUtility.systemCopyBuffer = Convert.ToBase64String(ExportIsland());
		}

		public void LoadIslandFromClipboard()
		{
			ImportIsland(Convert.FromBase64String(GUIUtility.systemCopyBuffer));
		}

		// Editor test helpers: generate in edit mode with the
		// test skins and remember the seed in preGeneratedSeed.
		[ContextMenu("Test - Generate")]
		public void TestGenerate()
		{
			TestGenerateFromSeed((uint)UnityEngine.Random.Range(1, int.MaxValue));
		}

		// The island's raw noise altitude (4 samples per tile) as the ground mesh, for a random seed.
		[ContextMenu("Test - Generate Altitude")]
		public void TestGenerateAltitude()
		{
			TestClear();
			Awake();
			Unity.Mathematics.Random altitudeRandom = new Unity.Mathematics.Random((uint)UnityEngine.Random.Range(1, int.MaxValue));
			PolygonMesh mesh = IslandGeneration.BuildAltitudeMesh(in generationParameters, groundLayer.Center, groundLayer.Size, ref altitudeRandom);
			groundMeshFilter.sharedMesh = mesh.ToMesh();
			mesh.Dispose();
		}

		// Generates (preGeneratedSeed, else a random seed) and shows the height map as the ground mesh.
		[ContextMenu("Test - Generate HeightMap")]
		public void TestGenerateHeightMap()
		{
			uint seed = preGeneratedSeed.hasValue ? preGeneratedSeed.value : (uint)UnityEngine.Random.Range(1, int.MaxValue);
			TestGenerateFromSeed(seed);
			PolygonMesh mesh = IslandGeneration.BuildHeightMapMesh(groundLayer, Skins.Biome, heightMapSubdivide, GetLavaTilePolygonMesh(), GetPierTileMesh());
			groundMeshFilter.sharedMesh = mesh.ToMesh();
			mesh.Dispose();
		}

		[ContextMenu("Test - Re Generate")]
		public void TestReGenerate()
		{
			TestGenerateFromSeed(preGeneratedSeed.value);
		}

		private void TestGenerateFromSeed(uint seed)
		{
			TestClear();
			Awake();
			island.skinsOverride = new PlayerSkins(testCivilization, testSkinRegistry);
			Generate(seed);
			preGeneratedSeed = new Opt<uint> { hasValue = true, value = seed };
		}

		[ContextMenu("Test - Snapshot Island")]
		public void TestSnapshotIsland()
		{
			throw new NotImplementedException("IslandGrid test generation belongs to the island generation rewrite.");
		}

		[ContextMenu("Test - Meteor")]
		public void TestMeteor()
		{
			throw new NotImplementedException("IslandGrid test generation belongs to the island generation rewrite.");
		}

		// Editor reset before an edit-mode import: nature models destroyed, meshes cleared, seed and skins override dropped.
		[ContextMenu("Test - Clear")]
		public void TestClear()
		{
			while (natureParent.childCount > 0)
			{
				DestroyImmediate(natureParent.GetChild(0).gameObject);
			}
			groundMeshFilter.mesh = null;
			MeshCollider collider = groundMeshFilter.GetComponent<MeshCollider>();
			if (collider != null)
			{
				collider.sharedMesh = null;
			}
			preGeneratedSeed = default;
			island.skinsOverride = null;
		}

		public void TestGenerateArray()
		{
			throw new NotImplementedException("IslandGrid test generation belongs to the island generation rewrite.");
		}

		// Unity.Mathematics.Random xorshift step returning the previous state (what NextInt uses inside).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static uint NextState(ref Unity.Mathematics.Random random)
		{
			uint state = random.state;
			uint next = state ^ (state << 13);
			next ^= next >> 17;
			next ^= next << 5;
			random.state = next;
			return state;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static int NextIndex(ref Unity.Mathematics.Random random, int count)
		{
			return (int)((ulong)NextState(ref random) * (ulong)(long)count >> 32);
		}

		private static void RemoveAtSwapBack<T>(List<T> list, int index)
		{
			int last = list.Count - 1;
			list[index] = list[last];
			list.RemoveAt(last);
		}

		// One draw: index n among the matching buildings (id order), or null when none match.
		private Building? RandomBuilding(ref Unity.Mathematics.Random random, Func<Building, bool> predicate)
		{
			int count = 0;
			foreach (Building building in buildings.Values)
			{
				if (predicate(building))
				{
					count++;
				}
			}
			int index = NextIndex(ref random, count);
			foreach (Building building in buildings.Values)
			{
				if (predicate(building) && index-- == 0)
				{
					return building;
				}
			}
			return null;
		}

		// One draw: index n among the matching tiles in row-major order, or null when none match.
		private int2? RandomTile(ref Unity.Mathematics.Random random, Func<int2, bool> predicate)
		{
			int count = 0;
			foreach (int2 position in groundLayer.Positions())
			{
				if (predicate(position))
				{
					count++;
				}
			}
			int index = NextIndex(ref random, count);
			foreach (int2 position in groundLayer.Positions())
			{
				if (predicate(position) && index-- == 0)
				{
					return position;
				}
			}
			return null;
		}

		private static readonly Func<Building, bool> IsActiveHousing = b => b.type is BuildingTypeHousing && b.Active;

		private static readonly Func<Building, bool> IsBurnable = b => !b.type.fortification && !(b.type is BuildingTypeCastle);

		private Func<int2, bool> isGrass;

		private Func<Building, bool> isHouse;

		public Building? GetRandomActiveHousing(ref Unity.Mathematics.Random random)
		{
			return RandomBuilding(ref random, IsActiveHousing);
		}

		public int2? GetRandomGrass(ref Unity.Mathematics.Random random)
		{
			return RandomTile(ref random, isGrass ??= position => groundLayer[position] == GroundTile.GRASS);
		}

		public int CountGround(GroundTile tile)
		{
			GroundTile[] contents = groundLayer.Contents;
			int count = 0;
			for (int i = 0; i < contents.Length; i++)
			{
				if (contents[i] == tile)
				{
					count++;
				}
			}
			return count;
		}

		// Tiles of the island's first Castle (id order) with |p - impact|^2 <= radius^2 (compared in double).
		public int MeteoriteNumberCastleTiles(int2 impact, int radius)
		{
			double radiusSq = Math.Pow(radius, 2.0);
			foreach (Building building in island.grid.buildings.Values)
			{
				if (building.type is BuildingTypeCastle)
				{
					int count = 0;
					int2[] local = building.type.localPositions;
					for (int i = 0; i < local.Length; i++)
					{
						if (IntMath.LengthSq(building.transform.Transform(local[i]) - impact) <= radiusSq)
						{
							count++;
						}
					}
					return count;
				}
			}
			return 0;
		}

		// Every tile within the radius and the hard limit, except WATER_ROCK: hill piece removed (first one covering the
		// tile), ground METEORITE, remains model shown at once, building removed, LAVA added.
		public void MeteoriteDisaster(int2 impact, int radius)
		{
			double radiusSq = Math.Pow(radius, 2.0);
			foreach (int2 position in groundLayer.Positions())
			{
				if (IntMath.LengthSq(position - impact) > radiusSq || !generationParameters.hardLimit.IsWithin(size, position))
				{
					continue;
				}
				GroundTile ground = groundLayer[position];
				if (ground == GroundTile.WATER_ROCK)
				{
					continue;
				}
				if (ground == GroundTile.INNER_CLIFF)
				{
					for (int i = 0; i < innerCliffs.Count; i++)
					{
						if (CliffCovers(innerCliffs[i], position))
						{
							RemoveInnerCliff(i);
							break;
						}
					}
				}
				groundLayer[position] = GroundTile.METEORITE;
				Building.Id? remains = buildingRemainsLayer[position];
				if (remains.HasValue)
				{
					GetBuildingVisual(remains.GetValueOrDefault())?.ApplyNow();
				}
				Building.Id? id = buildingsLayer[position];
				if (id.HasValue)
				{
					RemoveBuilding(id.GetValueOrDefault());
				}
				AddNature(position, NatureTile.LAVA);
			}
		}

		private static bool CliffCovers(InnerCliff innerCliff, int2 position)
		{
			foreach (int2 tile in innerCliff.Positions())
			{
				if (tile.x == position.x && tile.y == position.y)
				{
					return true;
				}
			}
			return false;
		}

		public Building? GetRandomHouse(ref Unity.Mathematics.Random random)
		{
			return RandomBuilding(ref random, isHouse ??= building => (object)building.type == buildingTypes.house);
		}

		// Housing, producers other than the farm, tech buildings and the market.
		public bool CanGetSick(BuildingType buildingType)
		{
			if (buildingType == null)
			{
				return false;
			}
			if (buildingType is BuildingTypeHousing)
			{
				return true;
			}
			if (buildingType is BuildingTypeProducer)
			{
				if ((object)buildingType != buildingTypes.farm)
				{
					return true;
				}
			}
			else if (buildingType is BuildingTypeTech)
			{
				return true;
			}
			return (object)buildingType == buildingTypes.market;
		}

		// A sickable type, unless a Hospital touches it or touches one of its non-wall neighbours.
		public bool CanGetSick(Building building)
		{
			if (!CanGetSick(building.type))
			{
				return false;
			}
			foreach (Building neighbor in Neighbors(building))
			{
				if (neighbor.type is BuildingTypeHospital)
				{
					return false;
				}
				if (!neighbor.type.fortification)
				{
					foreach (Building second in Neighbors(neighbor))
					{
						if (second.type is BuildingTypeHospital)
						{
							return false;
						}
					}
				}
			}
			return true;
		}

		public void ReplaceBuilding(Building.Id existing, Building replacement)
		{
			RemoveBuilding(existing);
			RemoveBuildingRemains(existing);
			AddBuilding(replacement);
		}

		// The house becomes a Sorcerer Tower lying inside the house's tiles: position = Middle(house tiles) - Middle(tower
		// local tiles), house mirroring, orientations tried E, N, W, S; the first whose tiles all lie in the house is used,
		// else the last one tried. Disaster mark and turnBuilt kept, health = the tower type's health.
		public void SatanismDisaster(Building house)
		{
			int2[] local = house.type.localPositions;
			int2[] positions = new int2[local.Length];
			for (int i = 0; i < local.Length; i++)
			{
				positions[i] = house.transform.Transform(local[i]);
			}
			BuildingType tower = buildingTypes.sorcererTower;
			Building replacement = default;
			replacement.type = tower;
			replacement.transform.position = Middle(positions) - Middle(tower.localPositions);
			replacement.transform.mirroring = house.transform.mirroring;
			replacement.affectedByDisaster = house.affectedByDisaster;
			replacement.health = tower.health;
			replacement.turnBuilt = house.turnBuilt;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			for (int o = 0; o < orientations.Length; o++)
			{
				replacement.transform.orientation = orientations[o];
				if (AllInside(replacement, positions))
				{
					break;
				}
			}
			Building.Id id = house.id;
			RemoveBuilding(id);
			RemoveBuildingRemains(id);
			AddBuilding(replacement);
		}

		private static bool AllInside(in Building building, int2[] positions)
		{
			int2[] local = building.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				if (!Contains(positions, building.transform.Transform(local[i])))
				{
					return false;
				}
			}
			return true;
		}

		// As in the original: the tile with the smallest sum of Manhattan distances to the others
		// (first one on ties); zero for no tiles.
		private static int2 Middle(int2[] positions)
		{
			int best = int.MaxValue;
			int2 result = int2.zero;
			for (int i = 0; i < positions.Length; i++)
			{
				int2 candidate = positions[i];
				int sum = 0;
				for (int j = 0; j < positions.Length; j++)
				{
					sum += math.abs(positions[j].x - candidate.x) + math.abs(positions[j].y - candidate.y);
				}
				if (sum < best)
				{
					best = sum;
					result = candidate;
				}
			}
			return result;
		}

		// Reused frontier of RandomFreeBlob (single-threaded, not re-entered).
		private readonly List<(int2 position, Tree<int2> parent)> blobFrontier = new List<(int2 position, Tree<int2> parent)>();

		// Random connected blob of free tiles grown from the start: frontier = [(start, null)]; while it is not empty and
		// fewer than maxSize tiles were taken: one NextSample of the frontier, removed, added as a child of its parent;
		// its E, N, W, S neighbours that are free, not in the tree and not in the frontier are appended. Null when the
		// start is not free.
		[CanBeNull]
		public Tree<int2> RandomFreeBlob(ref Unity.Mathematics.Random random, int2 startPosition, int maxSize)
		{
			if (!BlobFree(startPosition))
			{
				return null;
			}
			List<(int2 position, Tree<int2> parent)> frontier = blobFrontier;
			frontier.Clear();
			frontier.Add((startPosition, null));
			Tree<int2> root = null;
			int taken = 0;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			while (frontier.Count > 0 && taken < maxSize)
			{
				taken++;
				int index = NextIndex(ref random, frontier.Count);
				(int2 position, Tree<int2> parent) = frontier[index];
				frontier.RemoveAt(index);
				Tree<int2> node = new Tree<int2>(position);
				if (parent != null)
				{
					parent.Children.Add(node);
				}
				else
				{
					root = node;
				}
				for (int o = 0; o < orientations.Length; o++)
				{
					int2 neighbor = position + orientations[o].Direction;
					if (BlobFree(neighbor) && !TreeContains(root, neighbor) && !FrontierContains(frontier, neighbor))
					{
						frontier.Add((neighbor, node));
					}
				}
			}
			frontier.Clear();
			return root;
		}

		// As in the original: grass without nature, building or remains.
		private bool BlobFree(int2 position)
		{
			return groundLayer[position] == GroundTile.GRASS && !natureLayer[position].HasValue && !buildingsLayer[position].HasValue
				&& !buildingRemainsLayer[position].HasValue;
		}

		private static bool TreeContains(Tree<int2> tree, int2 value)
		{
			if (tree.Value.x == value.x && tree.Value.y == value.y)
			{
				return true;
			}
			List<Tree<int2>> children = tree.Children;
			for (int i = 0; i < children.Count; i++)
			{
				if (TreeContains(children[i], value))
				{
					return true;
				}
			}
			return false;
		}

		private static bool FrontierContains(List<(int2 position, Tree<int2> parent)> frontier, int2 value)
		{
			for (int i = 0; i < frontier.Count; i++)
			{
				int2 position = frontier[i].position;
				if (position.x == value.x && position.y == value.y)
				{
					return true;
				}
			}
			return false;
		}

		private Func<int2, bool> isStormStart;

		// One RandomTile draw among grass tiles without nature or building (remains allowed).
		public int2? GetRandomStormStartPosition(ref Unity.Mathematics.Random random)
		{
			return RandomTile(ref random, isStormStart ??= position =>
				groundLayer[position] == GroundTile.GRASS && !natureLayer[position].HasValue && !buildingsLayer[position].HasValue);
		}

		// Scorched earth on the tile; its connect model joins the given sides (E, N, W, S).
		public void StormDisaster(int2 position, bool4 connected)
		{
			AddNature(position, NatureTile.SCORCHED_EARTH);
			NatureVisual visual = natureVisuals[position];
			if (visual != null)
			{
				NatureVisualConnect connect = visual.GetComponent<NatureVisualConnect>();
				if (connect != null)
				{
					connect.SetConnected(connected);
				}
			}
		}

		public void DisasterAffectBuilding(Disaster disaster, Building.Id buildingId)
		{
			if (buildings.TryGetValue(buildingId, out Building building))
			{
				building.affectedByDisaster = disaster;
				UpdateBuilding(building);
			}
		}

		public Building? GetRandomBurnable(ref Unity.Mathematics.Random random)
		{
			return RandomBuilding(ref random, IsBurnable);
		}

		public void FireDisaster(Building.Id buildingId)
		{
			RemoveBuilding(buildingId);
		}

		private Func<int2, bool> isLand;

		// One RandomTile draw among land tiles (not WATER / WATER_ROCK), then along Ray(tile, size / 2, 3, 3) the first
		// land tile with water on a side (E, N, W, S). No extra draw.
		public int2? GetTsunamiImpact(ref Unity.Mathematics.Random random)
		{
			int2? start = RandomTile(ref random, isLand ??= position => !groundLayer[position].IsWater());
			if (!start.HasValue)
			{
				return null;
			}
			int2 difference = size / 2 - start.GetValueOrDefault();
			int2 from = start.GetValueOrDefault() - difference * 3;
			int2 to = size / 2 + difference * 3;
			int2 total = to - from;
			int2 position = from;
			while (true)
			{
				if (IsShore(position))
				{
					return position;
				}
				if (position.x == to.x && position.y == to.y)
				{
					return null;
				}
				RayStep(ref position, to, total);
			}
		}

		private bool IsShore(int2 position)
		{
			if (groundLayer[position].IsWater())
			{
				return false;
			}
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			for (int o = 0; o < orientations.Length; o++)
			{
				if (groundLayer[position + orientations[o].Direction].IsWater())
				{
					return true;
				}
			}
			return false;
		}

		// Grid line from start - d x extendBefore to end + d x extendAfter (d = end - start), both ends included; each
		// step moves one axis toward the end, the one that keeps the line closest to the total direction.
		public static IEnumerable<int2> Ray(int2 start, int2 end, int extendBefore = 0, int extendAfter = 0)
		{
			int2 difference = end - start;
			int2 from = start - difference * extendBefore;
			int2 to = end + difference * extendAfter;
			int2 total = to - from;
			int2 position = from;
			yield return position;
			while (position.x != to.x || position.y != to.y)
			{
				RayStep(ref position, to, total);
				yield return position;
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static void RayStep(ref int2 position, int2 end, int2 total)
		{
			int side = math.abs(total.y) * math.abs(end.x - position.x) - math.abs(end.y - position.y) * math.abs(total.x);
			if (side == 0)
			{
				side = math.abs(total.x) - math.abs(total.y);
			}
			if (side < 0)
			{
				position.y += IntMath.Sign(total.y);
			}
			else
			{
				position.x += IntMath.Sign(total.x);
			}
		}

		// Land tiles (row-major) at distance in [radius - 1, radius) from the centre (radius < 1: [-1, ...)) whose straight
		// line from the centre crosses no INNER_CLIFF except at the tile itself. (Not used by the Tsunami disaster.)
		public IEnumerable<int2> GetTsunamiTiles(int2 center, int radius)
		{
			int lowerRadiusSq = radius < 1 ? -1 : IntMath.Sq(radius - 1);
			int higherRadiusSq = IntMath.Sq(radius);
			foreach (int2 position in groundLayer.Positions())
			{
				if (groundLayer[position].IsWater())
				{
					continue;
				}
				int lengthSq = IntMath.LengthSq(position - center);
				if (lowerRadiusSq <= lengthSq && lengthSq < higherRadiusSq && ClearLine(center, position))
				{
					yield return position;
				}
			}
		}

		private bool ClearLine(int2 center, int2 end)
		{
			int2 total = end - center;
			int2 position = center;
			while (true)
			{
				if (groundLayer[position] == GroundTile.INNER_CLIFF && (position.x != end.x || position.y != end.y))
				{
					return false;
				}
				if (position.x == end.x && position.y == end.y)
				{
					return true;
				}
				RayStep(ref position, end, total);
			}
		}

		// Remains model shown at once, building removed (no Castle exception); WATER, WATER_ROCK and INNER_CLIFF stay,
		// other ground loses its nature and becomes WATER.
		public void TsunamiDisaster(int2 position)
		{
			Building.Id? remains = buildingRemainsLayer[position];
			if (remains.HasValue)
			{
				GetBuildingVisual(remains.GetValueOrDefault())?.ApplyNow();
			}
			Building.Id? id = buildingsLayer[position];
			if (id.HasValue)
			{
				RemoveBuilding(id.GetValueOrDefault());
			}
			GroundTile ground = groundLayer[position];
			if (ground == GroundTile.WATER || ground == GroundTile.WATER_ROCK || ground == GroundTile.INNER_CLIFF)
			{
				return;
			}
			if (natureLayer[position].HasValue)
			{
				RemoveNature(position);
			}
			groundLayer[position] = GroundTile.WATER;
		}

		// Disaster marks cleared; walls back to full health, other buildings +10 (capped).
		public void RepairBuildings()
		{
			foreach (Building building in ToArray(buildings))
			{
				Building repaired = building;
				repaired.affectedByDisaster = null;
				repaired.health = building.type.fortification ? building.type.health : math.min(building.health + 10, building.type.health);
				UpdateBuilding(repaired);
			}
		}

		// Every non-Castle building, nearest to the centre first (float distance, stable for ties); each non-wall adds
		// 0.1 s to the visual delay of the following ones.
		private void BurnAllBuildings(int2 center)
		{
			List<(Building building, float distanceSq)> burning = new List<(Building, float)>(buildings.Count);
			foreach (Building building in buildings.Values)
			{
				if (!(building.type is BuildingTypeCastle))
				{
					float dx = building.transform.position.x - center.x;
					float dy = building.transform.position.y - center.y;
					burning.Add((building, dx * dx + dy * dy));
				}
			}
			// Insertion sort keeps equal distances in id order, like the original's stable OrderBy.
			for (int i = 1; i < burning.Count; i++)
			{
				(Building building, float distanceSq) item = burning[i];
				int j = i - 1;
				while (j >= 0 && burning[j].distanceSq > item.distanceSq)
				{
					burning[j + 1] = burning[j];
					j--;
				}
				burning[j + 1] = item;
			}
			float delay = BURN_DELAY_STEP;
			for (int i = 0; i < burning.Count; i++)
			{
				Building building = burning[i].building;
				RemoveBuilding(building.id, delay);
				if (!building.type.fortification)
				{
					delay += BURN_DELAY_STEP;
				}
			}
		}

		public void BuildPier(int2 position)
		{
			changeVersion++;
			groundLayer[position] = GroundTile.PIER;
		}

		public void RecomputeUnlockedTiers()
		{
		}

		// SOLDIER_MELEE is always unlocked; any other family needs an active building of that soldier family.
		public void RecomputeUnlockedSoldierFamilies()
		{
			unlockedSoldierFamilies.Clear();
			for (int f = 0; f < SoldierFamilies.Length; f++)
			{
				Unit.Family family = SoldierFamilies[f];
				bool unlocked = family == Unit.Family.SOLDIER_MELEE;
				if (!unlocked)
				{
					foreach (Building building in buildings.Values)
					{
						if (building.Active && building.type is BuildingTypeSoldierFamily soldierFamily && soldierFamily.SoldierFamily == family)
						{
							unlocked = true;
						}
					}
				}
				if (unlocked)
				{
					unlockedSoldierFamilies.Add(family);
				}
			}
		}

		public bool IsSoldierFamilyUnlocked(Unit.Family soldierFamily)
		{
			return unlockedSoldierFamilies.Contains(soldierFamily);
		}
	}
}
