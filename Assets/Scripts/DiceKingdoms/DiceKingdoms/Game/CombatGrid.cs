using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using DiceKingdoms.Interface;
using DiceKingdoms.Interface.Particles;
using JetBrains.Annotations;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
using Utility;
using Utility.Inspector;
using Utility.SoftFloat;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Game
{
	// Combat on one island (lock-step). The island is split into a grid twice as fine (every island tile = 2x2 combat
	// tiles). One tick every TICK_PERIOD seconds of combat time: a Burst job finds every unit's next step (A* on a
	// per-player movement layer), then SimulationStep moves/attacks, lands deployments, fires towers, resolves
	// projectiles, hits, deaths, conversions and building damage, all in a fixed order with one random stream.
	// Every client runs the same simulation; Hash() is logged every 100 ticks to compare clients.
	// Same rules and same order as the original, or the two would not fight the same fight.
	public class CombatGrid : MonoBehaviour
	{
		// Native copy of a MovementLayer for the pathfinding job.
		public struct UnsafeMovementLayer : IDisposable
		{
			public UnsafeLayer<MovementTile> movement;

			public UnsafeLayer<int2> connectedComponents;

			public static UnsafeMovementLayer Copy(MovementLayer movementLayer)
			{
				return new UnsafeMovementLayer
				{
					movement = UnsafeLayer<MovementTile>.Copy(movementLayer.movement, Allocator.Persistent),
					connectedComponents = UnsafeLayer<int2>.Copy(movementLayer.connectedComponents, Allocator.Persistent)
				};
			}

			// Rebuild: refreshes an existing copy in place (same result as a new Copy, without the allocation).
			public void Load(MovementLayer movementLayer)
			{
				movement.Load(movementLayer.movement.Contents);
				connectedComponents.Load(movementLayer.connectedComponents.Contents);
			}

			public void Dispose()
			{
				movement.Dispose();
				connectedComponents.Dispose();
			}
		}

		public struct UnsafeLayer<T> : IDisposable where T : unmanaged
		{
			public readonly struct PositionsEnumerable
			{
				public struct Enumerator : IEnumerator<int2>, IEnumerator, IDisposable
				{
					private int2 current;

					private readonly int2 from;

					private readonly int2 to;

					public int2 Current => current;

					object IEnumerator.Current => current;

					// Row-major walk of [from, to): x fastest, then y.
					public Enumerator(int2 from, int2 to)
					{
						this.from = from;
						this.to = to;
						current = new int2(from.x - 1, from.y);
					}

					public bool MoveNext()
					{
						current.x++;
						if (current.x >= to.x)
						{
							current.x = from.x;
							current.y++;
							return current.y < to.y;
						}
						return true;
					}

					public void Reset()
					{
						current = new int2(from.x - 1, from.y);
					}

					public void Dispose()
					{
					}
				}

				private readonly int2 from;

				private readonly int2 to;

				public PositionsEnumerable(int2 from, int2 to)
				{
					this.from = from;
					this.to = to;
				}

				public Enumerator GetEnumerator()
				{
					return new Enumerator(from, to);
				}
			}

			// Row-major grid in an UnsafeList (Burst/job friendly). Reads outside give default, writes outside are ignored.
			private UnsafeList<T> contents;

			private readonly int2 size;

			public bool IsCreated => contents.IsCreated;

			public T this[int2 position]
			{
				get
				{
					if (position.x >= 0 && position.y >= 0 && position.x < size.x && position.y < size.y)
					{
						return contents[position.x + position.y * size.x];
					}
					return default;
				}
				set
				{
					if (position.x >= 0 && position.y >= 0 && position.x < size.x && position.y < size.y)
					{
						contents[position.x + position.y * size.x] = value;
					}
				}
			}

			public readonly int2 Size => size;

			public readonly float2 Center => (float2)size * 0.5f;

			// All tiles default (zeroed).
			public UnsafeLayer(int2 size, Allocator allocator)
			{
				this.size = size;
				int length = size.x * size.y;
				contents = new UnsafeList<T>(length, allocator, NativeArrayOptions.ClearMemory);
				contents.Resize(length, NativeArrayOptions.ClearMemory);
			}

			public void Fill(T value)
			{
				for (int i = 0; i < contents.Length; i++)
				{
					contents[i] = value;
				}
			}

			public readonly bool IsWithin(int2 position)
			{
				return position.x >= 0 && position.y >= 0 && position.x < size.x && position.y < size.y;
			}

			// Copies this layer's length of elements (the source must be at least as long).
			public unsafe void Load(T[] contents)
			{
				int length = this.contents.Length;
				if (contents.Length < length)
				{
					throw new IndexOutOfRangeException();
				}
				fixed (T* source = contents)
				{
					UnsafeUtility.MemCpy(this.contents.Ptr, source, (long)length * UnsafeUtility.SizeOf<T>());
				}
			}

			public unsafe void Load(UnsafeLayer<T> that)
			{
				UnsafeUtility.MemCpy(contents.Ptr, that.contents.Ptr, (long)contents.Length * UnsafeUtility.SizeOf<T>());
			}

			public readonly PositionsEnumerable Positions()
			{
				return new PositionsEnumerable(int2.zero, size);
			}

			public readonly PositionsEnumerable PositionsWithBorder()
			{
				return new PositionsEnumerable(new int2(-1, -1), size + 1);
			}

			public void Dispose()
			{
				contents.Dispose();
			}

			public static UnsafeLayer<T> Copy(IslandGrid.Layer<T> layer, Allocator allocator)
			{
				UnsafeLayer<T> copy = new UnsafeLayer<T>(layer.Size, allocator);
				copy.Load(layer.Contents);
				return copy;
			}

			public static UnsafeLayer<T> Copy(UnsafeLayer<T> layer, Allocator allocator)
			{
				UnsafeLayer<T> copy = new UnsafeLayer<T>(layer.size, allocator);
				copy.Load(layer);
				return copy;
			}
		}

		// One unit per index: Execute finds the first step toward the unit's target. Results orders the units so a
		// unit stepping onto a tile another unit is leaving is processed after it (chains followed to their end).
		[BurstCompile(CompileSynchronously = true)]
		private struct PathfindingJob : IJobParallelFor, IDisposable
		{
			public readonly struct InputUnit
			{
				public readonly Unit.Id id;

				public readonly int2 position;

				public readonly int2? target;

				public readonly int movementLayerIndex;

				public InputUnit(Unit.Id id, int2 position, int2? target, int movementLayerIndex)
				{
					this.id = id;
					this.position = position;
					this.target = target;
					this.movementLayerIndex = movementLayerIndex;
				}
			}

			[ReadOnly]
			private NativeArray<InputUnit> units;

			// Owned by the CombatGrid (kept between ticks); not disposed with the job.
			[ReadOnly]
			private NativeList<UnsafeMovementLayer> movementLayers;

			[WriteOnly]
			private NativeArray<int2> preferredDirections;

			private NativeArray<(Unit.Id, int2, int2?)> orderedResults;

			// The A* step limit of this match (CombatGrid.PathExpansionLimit, read in managed code here).
			private readonly int maxExpansions;

			public int Lenght => units.Length;

			public PathfindingJob(NativeArray<InputUnit> units, NativeList<UnsafeMovementLayer> movementLayers)
			{
				this.units = units;
				this.movementLayers = movementLayers;
				maxExpansions = PathExpansionLimit;
				preferredDirections = new NativeArray<int2>(units.Length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
				orderedResults = new NativeArray<(Unit.Id, int2, int2?)>(units.Length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			}

			public void Execute(int i)
			{
				InputUnit unit = units[i];
				int2 direction = int2.zero;
				if (unit.target.HasValue)
				{
					int2? next = Pathfinding.MoveTowards(movementLayers[unit.movementLayerIndex], unit.position, unit.target.Value, maxExpansions);
					if (next.HasValue)
					{
						direction = next.Value - unit.position;
					}
				}
				preferredDirections[i] = direction;
			}

			// From every unit, follows "the unit standing where I want to go" until a unit already placed (or none, -1);
			// the chain is emitted last-first. Outside the grid the index layer reads 0, i.e. unit index 0 (original).
			public NativeArray<(Unit.Id, int2, int2?)> Results()
			{
				int count = units.Length;
				if (movementLayers.Length != 0)
				{
					UnsafeLayer<int> indexLayer = new UnsafeLayer<int>(movementLayers[0].movement.Size, Allocator.Temp);
					indexLayer.Fill(-1);
					for (int i = 0; i < count; i++)
					{
						indexLayer[units[i].position] = i;
					}
					NativeArray<bool> visited = new NativeArray<bool>(count, Allocator.Temp, NativeArrayOptions.ClearMemory);
					NativeList<int> chain = new NativeList<int>(count, Allocator.Temp);
					NativeArray<int2> directions = preferredDirections;
					int next = 0;
					for (int i = 0; i < count; i++)
					{
						chain.Clear();
						int j = i;
						while (j >= 0 && !visited[j])
						{
							visited[j] = true;
							chain.Add(j);
							j = indexLayer[units[j].position + directions[j]];
						}
						for (int k = chain.Length - 1; k >= 0; k--)
						{
							int index = chain[k];
							InputUnit unit = units[index];
							orderedResults[next++] = (unit.id, directions[index], unit.target);
						}
					}
					chain.Dispose();
					visited.Dispose();
					indexLayer.Dispose();
				}
				return orderedResults;
			}

			public void Dispose()
			{
				units.Dispose();
				preferredDirections.Dispose();
				orderedResults.Dispose();
			}
		}

		public readonly struct MovementTile
		{
			public enum Type
			{
				IMPASSABLE = 0,
				BREAKABLE = 1,
				PASSABLE = 2
			}

			public readonly Type type;

			public readonly int weight;

			// Tiles of the same building share it: walking from one to another costs like a passable tile.
			public readonly int? deduplicateId;

			// Part of the weight added by a waiting friendly unit (removed again for the move duration).
			public readonly int waitOffset;

			public int MovementMultiplier
			{
				get
				{
					if (type != Type.PASSABLE)
					{
						throw new ArgumentOutOfRangeException("type");
					}
					return weight - waitOffset;
				}
			}

			public int WeightWithoutWait => weight - waitOffset;

			public static MovementTile Impassable => default;

			public static MovementTile Passable => new MovementTile(Type.PASSABLE, 1);

			public static MovementTile PassableDifficult => new MovementTile(Type.PASSABLE, 2);

			private MovementTile(Type type, int weight, int? deduplicateId = null, int waitOffset = 0)
			{
				this.type = type;
				this.weight = weight;
				this.deduplicateId = deduplicateId;
				this.waitOffset = waitOffset;
			}

			public static MovementTile Breakable(int health, int deduplicateId)
			{
				return new MovementTile(Type.BREAKABLE, health / 5 + 5, deduplicateId);
			}

			public MovementTile WithWait(int offset)
			{
				return new MovementTile(type, weight + offset, null, waitOffset + offset);
			}
		}

		// What one player sees: movement costs (own buildings passable, enemy buildings breakable) and the 4-connected
		// areas (computed once, at the second tick).
		public readonly struct MovementLayer
		{
			public readonly IslandGrid.Layer<MovementTile> movement;

			public readonly IslandGrid.Layer<int2> connectedComponents;

			public MovementLayer(int2 size)
			{
				movement = new IslandGrid.Layer<MovementTile>(size);
				connectedComponents = new IslandGrid.Layer<int2>(size);
			}
		}

		private readonly struct UnitHitOccurrence
		{
			public Player Source { get; }

			public Unit.Id Target { get; }

			public float3 HitDirection { get; }

			public UnitHitOccurrence(Player source, Unit.Id target, float3 hitDirection)
			{
				Source = source;
				Target = target;
				HitDirection = hitDirection;
			}
		}

		private readonly struct UnitDieOccurrence
		{
			public Player Source { get; }

			public Unit.Id Target { get; }

			public float3 HitDirection { get; }

			public UnitDieOccurrence(Player source, Unit.Id target, float3 hitDirection)
			{
				Source = source;
				Target = target;
				HitDirection = hitDirection;
			}
		}

		private readonly struct BuildingHitOccurrence
		{
			public Player Source { get; }

			public Building.Id Target { get; }

			public int Damage { get; }

			public BuildingHitOccurrence(Player source, Building.Id target, int damage)
			{
				Source = source;
				Target = target;
				Damage = damage;
			}
		}

		private enum DebugType
		{
			NONE = 0,
			MOVEMENT_LAYER = 1,
			CONNECTED_COMPONENTS = 2
		}

		// Built-in mods (LobbyRules island grid): the soldiers' A* step limit of this match, the same on every computer. The LobbyRules mod patches
		// the Burst compare "cmp eax, 3999" (= MAX_EXPANSIONS - 1) to 4000 * (side / 49)^2 - 1, i.e. this value - 1; put back after the match.
		public static int PathExpansionLimit = Pathfinding.MAX_EXPANSIONS;

		[Header("References")]
		[SerializeField]
		private UnitStats unitStats;

		[SerializeField]
		private Transform unitVisualHolder;

		[SerializeField]
		private TileCursor targetCursorPrefab;

		[SerializeField]
		private List<ProjectileVisual> projectileVisualPrefabs;

		[SerializeField]
		private ResourceParticle resourceParticlePrefab;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[Header("Test")]
		[SerializeField]
		private Opt<int> tickLimit;

		[HideInInspector]
		public IslandGrid islandGrid;

		private DiceKingdoms.Interface.Interface @interface;

		private bool ended;

		private IslandGrid.Layer<GroundTile> groundLayer;

		private IslandGrid.Layer<NatureTile?> natureLayer;

		private IslandGrid.Layer<Building.Id?> remainsLayer;

		private IslandGrid.Layer<Building.Id?> buildingsLayer;

		private IslandGrid.Layer<Unit.Id?> unitsLayer;

		private Dictionary<Player, MovementLayer> movementLayers;

		private List<bool> unitExists;

		private List<Unit> units;

		private List<UnitVisual> unitVisuals;

		private List<Projectile> projectiles;

		private List<ProjectileVisual> projectileVisuals;

		private List<Tower> towers;

		private Dictionary<Player, Dictionary<Unit.Type, int>> soldiersInitial;

		private Dictionary<Player, Dictionary<Unit.Type, int>> soldiersDelta;

		private Dictionary<Player, List<BuildingType>> pillagedBuildings;

		private Dictionary<Player, List<Unit.Type>> pillagedInhabitants;

		private Dictionary<Player, ResourceAmount> pillagedResources;

		private List<TileCursor> tileCursors;

		private Deployment[] deployments;

		private IslandGrid.Layer<Deployment> deploymentWalkableLayer;

		private Func<float> time;

		private Action done;

		private Unity.Mathematics.Random random;

		private int? idleSinceTick;

		private const int TICK_FREQUENCY = 10;

		public const float TICK_PERIOD = 0.1f;

		public static readonly sfloat TOWER_MISS_CHANCE = (sfloat)1 / (sfloat)2;

		private const int MAX_TICKS = 3000;

		private const int MAX_IDLE_TICKS = 10;

		private JobHandle? currentPathfindingJobHandle;

		private PathfindingJob? currentPathfindingJob;

		private static readonly int2[] buffer = new int2[4];

		private readonly List<UnitHitOccurrence> unitHits = new List<UnitHitOccurrence>();

		private readonly List<UnitDieOccurrence> unitDies = new List<UnitDieOccurrence>();

		private readonly List<UnitDieOccurrence> unitConverted = new List<UnitDieOccurrence>();

		private readonly List<BuildingHitOccurrence> buildingHits = new List<BuildingHitOccurrence>();

		private readonly List<BuildingHitOccurrence> buildingDies = new List<BuildingHitOccurrence>();

		private readonly HashSet<int2> movementLayerUpdates = new HashSet<int2>();

		[Header("Debug")]
		[SerializeField]
		private int debugPlayer;

		[SerializeField]
		private string debugPlayerName;

		[SerializeField]
		private DebugType debugType;

		private const int BUILDING_PROTECT_UNIT_CHANCE_PERCENT = 25;

		// Rebuild: native copies of the movement layers, kept between ticks (index = movementLayers enumeration order)
		// and refreshed in PrepareSimulationStep instead of being allocated every tick.
		private NativeList<UnsafeMovementLayer> nativeMovementLayers;

		private readonly Dictionary<Player, int> movementLayerIndices = new Dictionary<Player, int>();

		// Rebuild (tests): no visuals, no coroutine, no UI/log side effects; ticks are driven by StepImmediate.
		[NonSerialized]
		public bool headless;

		private GameState GameState { get; set; }

		public Island Island => islandGrid.island;

		public Player Owner => Island.Owner;

		public int Tick { get; private set; }

		public bool Ended => ended;

		public IReadOnlyCollection<Deployment> Deployments => deployments;

		public int2 Size { get; private set; }

		public float Elapsed => time();

		public float Interpolation => math.clamp(time() / TICK_PERIOD - (Tick - 1), 0f, 1f);

		private bool ShowVisuals => !headless;

		protected void Awake()
		{
			GameState = FindObjectOfType<GameState>();
			@interface = FindObjectOfType<DiceKingdoms.Interface.Interface>();
		}

		protected void OnDestroy()
		{
			CompleteAndDisposeJob();
			DisposeNativeLayers();
		}

		// Combat starts at once (tick 0 is taken as soon as time() >= 0). The random stream always starts from the same
		// state, set directly.
		public void Init(IslandGrid islandGrid, Deployment[] deployments, Func<float> time, Action done)
		{
			ended = false;
			random.state = 0x90A4C7u;
			this.islandGrid = islandGrid;
			this.deployments = deployments;
			this.time = time;
			this.done = done;
			Size = islandGrid.size * 2;
			groundLayer = new IslandGrid.Layer<GroundTile>(Size);
			natureLayer = new IslandGrid.Layer<NatureTile?>(Size);
			remainsLayer = new IslandGrid.Layer<Building.Id?>(Size);
			buildingsLayer = new IslandGrid.Layer<Building.Id?>(Size);
			unitsLayer = new IslandGrid.Layer<Unit.Id?>(Size);
			movementLayers = new Dictionary<Player, MovementLayer>();
			unitExists = new List<bool>();
			units = new List<Unit>();
			unitVisuals = new List<UnitVisual>();
			projectiles = new List<Projectile>();
			projectileVisuals = new List<ProjectileVisual>();
			towers = new List<Tower>();
			soldiersInitial = new Dictionary<Player, Dictionary<Unit.Type, int>>();
			soldiersDelta = new Dictionary<Player, Dictionary<Unit.Type, int>>();
			pillagedBuildings = new Dictionary<Player, List<BuildingType>>();
			pillagedInhabitants = new Dictionary<Player, List<Unit.Type>>();
			pillagedResources = new Dictionary<Player, ResourceAmount>();
			DisposeNativeLayers();
			movementLayerIndices.Clear();
			if (GameState != null)
			{
				foreach (Player player in GameState.Players)
				{
					AddPlayerCounters(player);
				}
			}
			tileCursors = new List<TileCursor>();
			idleSinceTick = null;
			foreach (int2 islandPosition in islandGrid.Positions)
			{
				int2[] cells = FromIsland(islandPosition);
				for (int i = 0; i < cells.Length; i++)
				{
					int2 cell = cells[i];
					groundLayer[cell] = islandGrid.Ground(islandPosition);
					natureLayer[cell] = islandGrid.GetNature(islandPosition);
					remainsLayer[cell] = islandGrid.RemainsAt(islandPosition);
					buildingsLayer[cell] = islandGrid.BuildingAt(islandPosition);
					UpdateMovementLayers(cell);
				}
			}
			// Landing tiles in the water become sand for the fight.
			deploymentWalkableLayer = new IslandGrid.Layer<Deployment>(Size);
			foreach (Deployment deployment in deployments)
			{
				int2[] walkable = deployment.Walkable;
				for (int i = 0; i < walkable.Length; i++)
				{
					int2 cell = walkable[i];
					if (groundLayer[cell] == GroundTile.WATER)
					{
						groundLayer[cell] = GroundTile.SAND;
						UpdateMovementLayers(cell);
					}
					deploymentWalkableLayer[cell] = deployment;
				}
			}
			// One target cursor per (owner, first target tile).
			HashSet<(Player, int2)> cursorKeys = new HashSet<(Player, int2)>();
			foreach (Deployment deployment in deployments)
			{
				if (deployment.Target.Length == 0)
				{
					continue;
				}
				(Player, int2) key = (deployment.Owner, deployment.Target[0]);
				if (cursorKeys.Contains(key))
				{
					continue;
				}
				cursorKeys.Add(key);
				if (!ShowVisuals || targetCursorPrefab == null)
				{
					continue;
				}
				TileCursor cursor = Pool.Allocate(targetCursorPrefab, transform);
				cursor.transform.name = "Target Cursor";
				cursor.transform.localPosition = Vector3.zero;
				cursor.Color = DiceKingdoms.Mods.TweaksFeature.ColorOf(deployment.Owner);
				cursor.SetTiles(deployment.Target.Select(ToIsland).ToHashSet().ToArray());
				tileCursors.Add(cursor);
			}
			// Towers in building id order; each takes one draw for its first cooldown.
			foreach (Building building in islandGrid.Buildings)
			{
				BuildingType.Tower? tower = building.type.tower;
				if (tower.HasValue)
				{
					BuildingType.Tower specifications = tower.Value.ForIsland(islandGrid.island);
					int2 position = building.transform.TransformCombat(tower.Value.combatGridOffset);
					AddTower(new Tower(specifications, position, ref random));
				}
			}
			// Built-in Upkeep 1.0.3: unpaid guard towers / lighthouses of this turn do not shoot (the mod's CombatGrid.Init postfix).
			DiceKingdoms.Mods.UpkeepFeature.SilenceTowers(islandGrid, towers);
			if (!headless)
			{
				StartCoroutine(SimulationRoutine());
			}
		}

		// soldiersInitial: per soldier type, the sum of that type over the player's deployments; delta starts at 0.
		private void AddPlayerCounters(Player player)
		{
			Dictionary<Unit.Type, int> initial = new Dictionary<Unit.Type, int>();
			Dictionary<Unit.Type, int> delta = new Dictionary<Unit.Type, int>();
			foreach (Unit.Type type in (Unit.Type[])Enum.GetValues(typeof(Unit.Type)))
			{
				if (!type.IsSoldier())
				{
					continue;
				}
				int sum = 0;
				foreach (Deployment deployment in deployments)
				{
					if (deployment.Owner == player && deployment.UnitTypes.Contains(type))
					{
						sum += deployment.Counts[Array.IndexOf(deployment.UnitTypes, type)];
					}
				}
				initial[type] = sum;
				delta[type] = 0;
			}
			soldiersInitial[player] = initial;
			soldiersDelta[player] = delta;
			pillagedBuildings[player] = new List<BuildingType>();
			pillagedInhabitants[player] = new List<Unit.Type>();
			pillagedResources[player] = ResourceAmount.ZERO;
		}

		private void UpdateMovementLayersLater(int2 position)
		{
			movementLayerUpdates.Add(position);
		}

		private void UpdateMovementLayers(int2 position)
		{
			foreach (KeyValuePair<Player, MovementLayer> pair in movementLayers)
			{
				UpdateMovementLayer(position, pair.Key, pair.Value);
			}
		}

		// Building: the defender walks through his own (difficult), others must break it (weight from its health).
		// Remains, nature other than flowers: difficult. Impassable ground: impassable. A friendly unit adds a wait
		// (idle 2, moving 3, attacking 20); an enemy unit on a passable tile makes it breakable.
		private void UpdateMovementLayer(int2 position, Player player, MovementLayer movementLayer)
		{
			MovementTile tile;
			Building.Id? buildingId = buildingsLayer[position];
			Building? building = buildingId.HasValue ? islandGrid.GetBuilding(buildingId.GetValueOrDefault()) : null;
			if (building.HasValue)
			{
				if (player == Island.Owner)
				{
					tile = MovementTile.PassableDifficult;
				}
				else
				{
					Building value = building.GetValueOrDefault();
					tile = MovementTile.Breakable(value.health, value.id.value);
				}
			}
			else if (remainsLayer[position].HasValue)
			{
				tile = MovementTile.PassableDifficult;
			}
			else if (!groundLayer[position].IsPassable())
			{
				tile = MovementTile.Impassable;
			}
			else
			{
				NatureTile? nature = natureLayer[position];
				tile = nature.HasValue && nature.GetValueOrDefault() != NatureTile.FLOWER ? MovementTile.PassableDifficult : MovementTile.Passable;
			}
			Unit.Id? unitId = unitsLayer[position];
			if (unitId.HasValue)
			{
				Unit unit = units[unitId.GetValueOrDefault()];
				if (Team.Same(unit.owner, player))
				{
					int wait;
					switch (unit.state)
					{
						case Unit.State.IDLE:
							wait = 2;
							break;
						case Unit.State.MOVE:
							wait = 3;
							break;
						case Unit.State.ATTACK:
							wait = 20;
							break;
						default:
							throw new ArgumentOutOfRangeException();
					}
					tile = tile.WithWait(wait);
				}
				else if (tile.type == MovementTile.Type.PASSABLE)
				{
					tile = MovementTile.Breakable(0, int.MinValue);
				}
			}
			movementLayer.movement[position] = tile;
		}

		// One tick per TICK_PERIOD of time(): the job for tick N+1 is computed while waiting for its time.
		private IEnumerator SimulationRoutine()
		{
			bool stop = false;
			while (true)
			{
				PathfindingJob job = PrepareSimulationStep();
				currentPathfindingJob = job;
				JobHandle handle = job.Schedule(job.Lenght, 16);
				currentPathfindingJobHandle = handle;
				JobHandle.ScheduleBatchedJobs();
				while (!handle.IsCompleted)
				{
					yield return null;
				}
				while (time() < Tick * TICK_PERIOD)
				{
					yield return null;
				}
				handle.Complete();
				currentPathfindingJobHandle = null;
				int? limit = tickLimit;
				if (!limit.HasValue || Tick <= limit.GetValueOrDefault())
				{
					stop = SimulationStep(job);
				}
				job.Dispose();
				currentPathfindingJob = null;
				if (stop)
				{
					break;
				}
				yield return null;
			}
			End();
		}

		// Rebuild (tests): one full tick on the calling thread. burst: run the job through the job system (Burst when
		// enabled), else call Execute directly as plain managed code. Returns true when the combat is over (the
		// routine would end it there).
		public bool StepImmediate(bool burst = true)
		{
			PathfindingJob job = PrepareSimulationStep();
			if (burst)
			{
				job.Schedule(job.Lenght, 16).Complete();
			}
			else
			{
				for (int i = 0; i < job.Lenght; i++)
				{
					job.Execute(i);
				}
			}
			bool stop = SimulationStep(job);
			job.Dispose();
			return stop;
		}

		public static int2 ToIsland(int2 combatPosition)
		{
			return combatPosition / 2;
		}

		// Shared buffer (the original's static array): (2x, 2y), (2x+1, 2y), (2x, 2y+1), (2x+1, 2y+1).
		public static int2[] FromIsland(int2 islandPosition)
		{
			for (int i = 0; i < 4; i++)
			{
				buffer[i] = new int2(islandPosition.x * 2 + i % 2, islandPosition.y * 2 + i / 2);
			}
			return buffer;
		}

		public float2 ToIsland2D(int2 combatPosition)
		{
			return new float2((combatPosition.x + 0.5f) * 0.5f, (combatPosition.y + 0.5f) * 0.5f);
		}

		public float3 Direction3D(float2 direction)
		{
			return direction.X0Y();
		}

		// Deck height of a ship whose landing tiles cover this point.
		private float? ShipHeight(float2 island2dPosition)
		{
			int2 cell = new int2((int)(island2dPosition.x + island2dPosition.x), (int)(island2dPosition.y + island2dPosition.y));
			Deployment deployment = deploymentWalkableLayer[cell];
			ShipVisual ship = deployment?.ShipVisual;
			if ((object)ship == null)
			{
				return null;
			}
			Vector3 world = islandGrid.transform.TransformPoint(island2dPosition.X0Y());
			return ship.Height(new float2(world.x, world.z));
		}

		public float Height(Unit unit, float2 island2dPosition)
		{
			return Height(island2dPosition);
		}

		public float Height(float2 island2dPosition)
		{
			float? ship = ShipHeight(island2dPosition);
			return math.max(ship ?? float.NegativeInfinity, islandGrid.Height(island2dPosition));
		}

		public float3 WithHeight(float2 island2dPosition)
		{
			return island2dPosition.X0Y() + new float3(0f, 1f, 0f) * Height(island2dPosition);
		}

		private void End()
		{
			if (ended)
			{
				return;
			}
			ended = true;
			foreach (Deployment deployment in deployments)
			{
				if (!deployment.Left)
				{
					deployment.Leave(Array.Empty<Unit.Id>());
				}
			}
			done?.Invoke();
		}

		public bool IsFree(int2 position)
		{
			return groundLayer[position].IsPassable() && !unitsLayer[position].HasValue;
		}

		// Attackers coming from a ship take their figure from the ship; others get a pooled one.
		private Unit.Id AddUnit(Unit unit, PlayerSkins skinOverride = null)
		{
			Unit.Id unitId = new Unit.Id(unitExists.Count);
			Assert.IsFalse(unitsLayer[unit.position].HasValue, "No other unit");
			Assert.AreEqual(unitExists.Count, units.Count);
			Assert.AreEqual(unitExists.Count, unitVisuals.Count);
			unitExists.Add(true);
			units.Add(unit);
			unitsLayer[unit.position] = unitId;
			UnitVisual visual = null;
			if (ShowVisuals)
			{
				if (Team.Different(unit.owner, Island.Owner) && unit.deployment?.ShipVisual != null)
				{
					float3 world = islandGrid.transform.TransformPoint(ToIsland2D(unit.position).X0Y());
					visual = unit.deployment.ShipVisual.RemoveClosestUnitVisual(world);
					if (visual != null)
					{
						visual.transform.parent = unitVisualHolder;
					}
				}
				if (visual == null)
				{
					UnitVisual prefab = (skinOverride ?? unit.owner.Skins).GetUnitVisualPrefab(unit.type);
					if (prefab != null)
					{
						visual = Pool.Allocate(prefab, unitVisualHolder);
					}
				}
				if (visual != null)
				{
					visual.Init(unitId, this, unit);
				}
			}
			unitVisuals.Add(visual);
			if (movementLayers.ContainsKey(unit.owner))
			{
				UpdateMovementLayers(unit.position);
			}
			else
			{
				MovementLayer movementLayer = new MovementLayer(Size);
				movementLayers.Add(unit.owner, movementLayer);
				foreach (int2 position in movementLayer.movement.Positions())
				{
					UpdateMovementLayer(position, unit.owner, movementLayer);
				}
				UpdateMovementLayers(unit.position);
			}
			return unitId;
		}

		// A figure that is not under the holder any more (taken back to a ship) is left alone.
		private void RemoveUnit(Unit.Id unitId)
		{
			int2 position = units[unitId].position;
			unitsLayer[position] = null;
			unitExists[unitId] = false;
			units[unitId] = default;
			UnitVisual visual = unitVisuals[unitId];
			if (visual != null && visual.transform.parent == unitVisualHolder)
			{
				Pool.Free(visual);
				unitVisuals[unitId] = null;
			}
			UpdateMovementLayers(position);
		}

		// The visual end point is jittered inside the target tile: two draws from the combat random, always taken.
		private void AddProjectile(Projectile projectile, float visualStartHeight)
		{
			Assert.AreEqual(projectile.startTick, Tick);
			projectiles.Add(projectile);
			ProjectileVisual visual = null;
			if (ShowVisuals && projectileVisualPrefabs != null)
			{
				ProjectileVisual prefab = projectileVisualPrefabs.Find(v => v.type == projectile.type);
				if (prefab != null)
				{
					visual = Pool.Allocate(prefab, unitVisualHolder);
				}
			}
			float2 offset = random.NextFloat2();
			if (visual != null)
			{
				float2 start = new float2((projectile.startPosition.x + 0.5f) * 0.5f, (projectile.startPosition.y + 0.5f) * 0.5f);
				float2 end = new float2((projectile.endPosition.x + offset.x) * 0.5f, (projectile.endPosition.y + offset.y) * 0.5f);
				float startHeight = Height(start);
				float endHeight = Height(end);
				float endOffset = projectile.type.HeightEndOffset();
				visual.SetTrajectory(new float3(start.x, startHeight + visualStartHeight, start.y),
					new float3(end.x, endHeight + endOffset, end.y), projectile.endTick - Tick, this);
				ColoredPaperUtils paper = visual.ColoredPaper;
				if (paper != null && projectile.owner != null)
				{
					paper.Owner = projectile.owner;
				}
			}
			projectileVisuals.Add(visual);
		}

		private void RemoveProjectile(int index)
		{
			ProjectileVisual visual = projectileVisuals[index];
			GroundTile tile = groundLayer[projectiles[index].endPosition];
			if (visual != null && visual.HitGround(tile))
			{
				Pool.Free(visual);
			}
			projectiles.RemoveAt(index);
			projectileVisuals.RemoveAt(index);
		}

		private void AddTower(Tower tower)
		{
			towers.Add(tower);
		}

		private void UnitHit(Player source, Unit.Id target, float3 hitDirection)
		{
			unitHits.Add(new UnitHitOccurrence(source, target, hitDirection));
		}

		private void UnitParry(Unit.Id target)
		{
			UnitVisual visual = unitVisuals[target];
			if (visual != null)
			{
				visual.OnParry();
			}
		}

		private void UnitDie(Player source, Unit.Id target, float3 hitDirection)
		{
			unitDies.Add(new UnitDieOccurrence(source, target, hitDirection));
		}

		private void ConvertUnit(Player source, Unit.Id target)
		{
			unitConverted.Add(new UnitDieOccurrence(source, target, float3.zero));
		}

		// No owner check. A hit on a wall also hits the walls next to its anchor (EAST, NORTH, WEST, SOUTH), queued first.
		private void BuildingHit(Player source, Building.Id target, int damage = 1)
		{
			Building? building = islandGrid.GetBuilding(target);
			if (building.HasValue && building.GetValueOrDefault().type == buildingTypes.wall)
			{
				int2 anchor = building.GetValueOrDefault().transform.position;
				GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
				for (int i = 0; i < orientations.Length; i++)
				{
					Building.Id? neighborId = islandGrid.BuildingAt(anchor + orientations[i].Direction);
					if (!neighborId.HasValue)
					{
						continue;
					}
					Building? neighbor = islandGrid.GetBuilding(neighborId.GetValueOrDefault());
					if (neighbor.HasValue && neighbor.GetValueOrDefault().type == buildingTypes.wall)
					{
						buildingHits.Add(new BuildingHitOccurrence(source, neighborId.GetValueOrDefault(), damage));
					}
				}
			}
			buildingHits.Add(new BuildingHitOccurrence(source, target, damage));
			if (ShowVisuals)
			{
				BuildingVisual visual = islandGrid.GetBuildingVisual(target);
				if (visual != null)
				{
					visual.OnHit();
				}
			}
		}

		// Tick 1 computes the connected areas of every movement layer (only then: later changes and layers made later
		// keep their values). Units that will leave their state this tick get a target (FindTarget).
		private PathfindingJob PrepareSimulationStep()
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Combat.Auto();
#endif
			if (Tick == 1)
			{
				foreach (MovementLayer movementLayer in movementLayers.Values)
				{
					Pathfinding.UpdateConnectedComponents(movementLayer);
				}
			}
			if (!nativeMovementLayers.IsCreated)
			{
				nativeMovementLayers = new NativeList<UnsafeMovementLayer>(4, Allocator.Persistent);
			}
			int layerIndex = 0;
			foreach (KeyValuePair<Player, MovementLayer> pair in movementLayers)
			{
				movementLayerIndices[pair.Key] = layerIndex;
				if (layerIndex < nativeMovementLayers.Length)
				{
					nativeMovementLayers[layerIndex].Load(pair.Value);
				}
				else
				{
					nativeMovementLayers.Add(UnsafeMovementLayer.Copy(pair.Value));
				}
				layerIndex++;
			}
			int count = 0;
			for (int i = 0; i < unitExists.Count; i++)
			{
				if (unitExists[i])
				{
					count++;
				}
			}
			NativeArray<PathfindingJob.InputUnit> inputs = new NativeArray<PathfindingJob.InputUnit>(count, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			int next = 0;
			for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
			{
				if (!unitExists[id])
				{
					continue;
				}
				Unit unit = units[id];
				int2? target = UnitWillExitState(in unit) ? FindTarget(id, unit) : null;
				inputs[next++] = new PathfindingJob.InputUnit(id, unit.position, target, movementLayerIndices[unit.owner]);
			}
			return new PathfindingJob(inputs, nativeMovementLayers);
		}

		// One tick. Order: units (pathfinding order), deployments, towers, projectiles, hits (parry roll), deaths
		// (shuffled), conversions, building hits (shuffled), destroyed buildings, movement layer refresh.
		private bool SimulationStep(PathfindingJob completedJob)
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Combat.Auto();
#endif
			Tick++;
			unitHits.Clear();
			unitDies.Clear();
			unitConverted.Clear();
			buildingHits.Clear();
			buildingDies.Clear();
			movementLayerUpdates.Clear();
			NativeArray<(Unit.Id, int2, int2?)> results = completedJob.Results();
			bool allIdle = true;
			for (int i = 0; i < results.Length; i++)
			{
				(Unit.Id id, int2 direction, int2? target) = results[i];
				Unit unit = units[id];
				Assert.IsTrue(unitsLayer[unit.position] == id, "Unit is at its position");
				StepUnit(ref unit, direction, target);
				units[id] = unit;
				UnitVisual visual = unitVisuals[id];
				if (visual != null)
				{
					visual.unit = unit;
					if (unit.state == Unit.State.ATTACK && unit.stateEnterTick == Tick)
					{
						visual.OnAttack((unit.stateExitTick - unit.stateEnterTick) * TICK_PERIOD);
					}
				}
				if (unit.state != Unit.State.IDLE)
				{
					allIdle = false;
				}
			}
			if (!allIdle)
			{
				idleSinceTick = null;
			}
			else if (!idleSinceTick.HasValue)
			{
				idleSinceTick = Tick;
			}
			foreach (Deployment deployment in deployments)
			{
				StepDeployment(deployment);
			}
			for (int i = 0; i < towers.Count; i++)
			{
				Tower tower = towers[i];
				StepTower(ref tower);
				towers[i] = tower;
			}
			for (int i = 0; i < projectiles.Count; i++)
			{
				Projectile projectile = projectiles[i];
				if (StepProjectile(ref projectile))
				{
					RemoveProjectile(i);
					i--;
				}
				else
				{
					projectiles[i] = projectile;
				}
			}
			// Hits in the order they happened: parry roll, else death.
			for (int i = 0; i < unitHits.Count; i++)
			{
				UnitHitOccurrence hit = unitHits[i];
				Unit unit = units[hit.Target];
				if (unit.parry.Sample(ref random))
				{
					UnitParry(hit.Target);
				}
				else
				{
					UnitDie(hit.Source, hit.Target, hit.HitDirection);
				}
				units[hit.Target] = unit;
			}
			random.Shuffle(unitDies);
			for (int i = 0; i < unitDies.Count; i++)
			{
				UnitDieOccurrence die = unitDies[i];
				if (!unitExists[die.Target])
				{
					continue;
				}
				UnitVisual visual = unitVisuals[die.Target];
				if (visual != null)
				{
					visual.OnDie(die.HitDirection);
				}
				Unit unit = units[die.Target];
				if (unit.type.IsSoldier())
				{
					Dictionary<Unit.Type, int> delta = soldiersDelta[unit.owner];
					delta[unit.type] = delta[unit.type] - 1;
					Island ownerIsland = IslandOf(unit.owner);
					if (ownerIsland != null && ownerIsland.statistics.Storage.stored.military > 0)
					{
						ownerIsland.statistics.RemoveResource(OneOf(Resource.MILITARY));
					}
				}
				else
				{
					pillagedInhabitants[die.Source].Add(unit.type);
				}
				if (Team.Different(die.Source, unit.owner))
				{
					Island killerIsland = IslandOf(die.Source);
					if (killerIsland != null && unit.stats.killRewardPool.Length != 0)
					{
						Resource reward = random.NextSample(unit.stats.killRewardPool);
						ResourceAmount amount = OneOf(reward);
						killerIsland.statistics.AddResource(amount);
						pillagedResources[die.Source] = pillagedResources[die.Source] + amount;
						if (ShowVisuals && resourceParticlePrefab != null && TempEffects.Instance != null)
						{
							Vector3 local = new Vector3((unit.position.x + 0.5f) * 0.5f, 2f, (unit.position.y + 0.5f) * 0.5f);
							Vector3 world = islandGrid.transform.TransformPoint(local);
							ResourceParticle particle = Pool.Allocate(resourceParticlePrefab, world, Quaternion.identity, TempEffects.Instance.transform);
							particle.Resource = reward;
							particle.IsForLocalPlayer = killerIsland.Owner.IsInitialOwner;
						}
					}
				}
				RemoveUnit(die.Target);
			}
			// Conversions (priests), not shuffled: the figure changes owner where it stands; a moving one keeps moving.
			for (int i = 0; i < unitConverted.Count; i++)
			{
				UnitDieOccurrence conversion = unitConverted[i];
				if (!unitExists[conversion.Target])
				{
					continue;
				}
				UnitVisual visual = unitVisuals[conversion.Target];
				if (visual != null)
				{
					visual.OnConvert();
				}
				Unit unit = units[conversion.Target];
				if (unit.owner == conversion.Source)
				{
					continue;
				}
				if (unit.type.IsSoldier())
				{
					Dictionary<Unit.Type, int> oldDelta = soldiersDelta[unit.owner];
					oldDelta[unit.type] = oldDelta[unit.type] - 1;
					Dictionary<Unit.Type, int> newDelta = soldiersDelta[conversion.Source];
					newDelta[unit.type] = newDelta[unit.type] + 1;
					Island oldIsland = IslandOf(unit.owner);
					if (oldIsland != null && oldIsland.statistics.Storage.stored.military > 0)
					{
						oldIsland.statistics.RemoveResource(OneOf(Resource.MILITARY));
					}
					Island newIsland = IslandOf(conversion.Source);
					if (newIsland != null)
					{
						newIsland.statistics.AddResource(OneOf(Resource.MILITARY));
					}
				}
				RemoveUnit(conversion.Target);
				Unit converted = NewUnit(unit.type, conversion.Source, unit.position);
				if (unit.state == Unit.State.MOVE)
				{
					converted.state = Unit.State.MOVE;
					converted.statePosition = unit.statePosition;
					converted.stateEnterTick = unit.stateEnterTick;
					converted.stateExitTick = unit.stateExitTick;
				}
				AddUnit(converted, unit.owner.Skins);
			}
			random.Shuffle(buildingHits);
			for (int i = 0; i < buildingHits.Count; i++)
			{
				BuildingHitOccurrence hit = buildingHits[i];
				Building? buildingOpt = islandGrid.GetBuilding(hit.Target);
				if (!buildingOpt.HasValue)
				{
					continue;
				}
				Building building = buildingOpt.GetValueOrDefault();
				if (building.health <= 0)
				{
					continue;
				}
				if (building.health <= hit.Damage)
				{
					buildingDies.Add(hit);
				}
				islandGrid.SetBuildingHealth(hit.Target, building.health - hit.Damage);
				int2[] local = building.type.localPositions;
				for (int k = 0; k < local.Length; k++)
				{
					int2[] cells = FromIsland(building.transform.Transform(local[k]));
					for (int c = 0; c < cells.Length; c++)
					{
						UpdateMovementLayersLater(cells[c]);
					}
				}
			}
			for (int i = 0; i < buildingDies.Count; i++)
			{
				BuildingHitOccurrence die = buildingDies[i];
				Building? buildingOpt = islandGrid.GetBuilding(die.Target);
				if (!buildingOpt.HasValue)
				{
					continue;
				}
				Building building = buildingOpt.GetValueOrDefault();
				if (ShowVisuals && @interface != null && @interface.Island != null && @interface.Island.Owner == die.Source
					&& islandGrid.island != @interface.Island)
				{
					@interface.OnOnPillage();
				}
				pillagedBuildings[die.Source].Add(building.type);
				// The castle falls: every building of the island becomes remains for the rest of the fight.
				if (building.type is BuildingTypeCastle)
				{
					foreach (int2 position in buildingsLayer.Positions())
					{
						if (!remainsLayer[position].HasValue)
						{
							remainsLayer[position] = buildingsLayer[position];
						}
					}
					buildingsLayer.Fill(null);
					foreach (int2 position in buildingsLayer.Positions())
					{
						UpdateMovementLayers(position);
					}
				}
				if (ShowVisuals && GameState != null && GameState.IsOwner && !building.type.fortification)
				{
					Player owner = Island.Owner;
					GameState.log.AddMessage(FormattableStringFactory.Create("{0} {1} {2} {3}", die.Source, Resource.MILITARY, (building.type, owner), owner));
				}
				if (die.Source != Island.Owner)
				{
					Island collectorIsland = IslandOf(die.Source);
					if (collectorIsland != null)
					{
						IEnumerator animation = PillageAnimation(collectorIsland.Owner, building.type.pillageReward, building, islandGrid);
						if (ShowVisuals && TempEffects.Instance != null)
						{
							TempEffects.Instance.StartCoroutine(animation);
						}
						collectorIsland.statistics.AddResource(building.type.pillageReward);
						pillagedResources[die.Source] = pillagedResources[die.Source] + building.type.pillageReward;
					}
				}
				islandGrid.RemoveBuilding(die.Target, 0f);
				int2[] local = building.type.localPositions;
				for (int k = 0; k < local.Length; k++)
				{
					int2[] cells = FromIsland(building.transform.Transform(local[k]));
					for (int c = 0; c < cells.Length; c++)
					{
						int2 cell = cells[c];
						if (!building.type.fortification)
						{
							remainsLayer[cell] = buildingsLayer[cell];
						}
						buildingsLayer[cell] = null;
						UpdateMovementLayersLater(cell);
					}
				}
			}
			// Each position is refreshed from its own tiles only, so the set order does not matter.
			foreach (int2 position in movementLayerUpdates)
			{
				UpdateMovementLayers(position);
			}
			if (Tick % 100 == 0)
			{
				int turn = GameState != null ? GameState.TurnCounter : 0;
				Debug.Log(string.Format("Turn {0} - Island {1} - Tick {2} - Hash {3:x8}", turn, Island.Owner.Color.Name, Tick, Hash()));
			}
			return Tick >= MAX_TICKS || (idleSinceTick.HasValue && Tick - idleSinceTick.GetValueOrDefault() >= MAX_IDLE_TICKS);
		}

		private static ResourceAmount OneOf(Resource resource)
		{
			ResourceAmount amount = ResourceAmount.ZERO;
			amount[resource] = 1;
			return amount;
		}

		[CanBeNull]
		private Island IslandOf(Player player)
		{
			return GameState != null ? GameState.Island(player) : null;
		}

		// The reward is shuffled at once with the island's random (part of the simulation: the original coroutine does
		// it before its first yield); the returned routine only shows one particle per resource, 0.1 s apart.
		private IEnumerator PillageAnimation(Player collector, ResourceAmount pillage, Building building, IslandGrid grid)
		{
			List<Resource> resources = new List<Resource>();
			foreach (Resource resource in (Resource[])Enum.GetValues(typeof(Resource)))
			{
				for (int i = 0; i < pillage[resource]; i++)
				{
					resources.Add(resource);
				}
			}
			grid.random.Shuffle(resources);
			return PillageParticles(collector, resources, building, grid);
		}

		private IEnumerator PillageParticles(Player collector, List<Resource> resources, Building building, IslandGrid grid)
		{
			WaitForSeconds delay = new WaitForSeconds(TICK_PERIOD);
			foreach (Resource resource in resources)
			{
				if (resourceParticlePrefab != null && TempEffects.Instance != null)
				{
					Vector3 local = new Vector3(building.transform.position.x + 0.5f, 0f, building.transform.position.y + 0.5f);
					Vector3 world = grid.transform.TransformPoint(local);
					ResourceParticle particle = Pool.Allocate(resourceParticlePrefab, world, Quaternion.identity, TempEffects.Instance.transform);
					particle.Resource = resource;
					particle.IsForLocalPlayer = collector.IsInitialOwner;
				}
				yield return delay;
			}
		}

		[CanBeNull]
		public UnitVisual GetUnitVisual(Unit.Id unitId)
		{
			return unitExists[unitId] ? unitVisuals[unitId] : null;
		}

		public int SoldiersInitial(Player player)
		{
			int sum = 0;
			foreach (int count in soldiersInitial[player].Values)
			{
				sum += count;
			}
			return sum;
		}

		public int SoldiersDelta(Player player)
		{
			int sum = 0;
			foreach (int count in soldiersDelta[player].Values)
			{
				sum += count;
			}
			return sum;
		}

		public int SoldiersInitial(Player player, Unit.Type type)
		{
			return soldiersInitial[player][type];
		}

		public int SoldiersDelta(Player player, Unit.Type type)
		{
			return soldiersDelta[player][type];
		}

		public IReadOnlyList<BuildingType> PillagedBuildings(Player player)
		{
			return pillagedBuildings[player];
		}

		public IReadOnlyList<Unit.Type> PillagedInhabitants(Player player)
		{
			return pillagedInhabitants[player];
		}

		public ResourceAmount PillagedResources(Player player)
		{
			return pillagedResources[player];
		}

		public void Reset()
		{
			CompleteAndDisposeJob();
			if (!ended)
			{
				StopAllCoroutines();
			}
			if (tileCursors != null)
			{
				foreach (TileCursor cursor in tileCursors)
				{
					cursor.Reset();
					Pool.Free(cursor);
				}
				tileCursors.Clear();
			}
			if (unitExists != null)
			{
				for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
				{
					if (unitExists[id])
					{
						RemoveUnit(id);
					}
				}
			}
			if (projectiles != null)
			{
				while (projectiles.Count > 0)
				{
					RemoveProjectile(projectiles.Count - 1);
				}
			}
			if (unitVisualHolder != null)
			{
				while (unitVisualHolder.childCount > 0)
				{
					Pool.Free(unitVisualHolder.GetChild(0));
				}
			}
			DisposeNativeLayers();
		}

		private void CompleteAndDisposeJob()
		{
			if (currentPathfindingJobHandle.HasValue)
			{
				currentPathfindingJobHandle.GetValueOrDefault().Complete();
				currentPathfindingJobHandle = null;
			}
			if (currentPathfindingJob.HasValue)
			{
				currentPathfindingJob.GetValueOrDefault().Dispose();
				currentPathfindingJob = null;
			}
		}

		private void DisposeNativeLayers()
		{
			if (!nativeMovementLayers.IsCreated)
			{
				return;
			}
			for (int i = 0; i < nativeMovementLayers.Length; i++)
			{
				nativeMovementLayers[i].Dispose();
			}
			nativeMovementLayers.Dispose();
			nativeMovementLayers = default;
		}

		// Built-in mods: the stats come through ModUnitStats (ModCore's UnitStats lookup with the new unit's owner, else its deployment's owner,
		// as civilization context); with no unit-stat layer it returns unitStats[unitType] itself.
		private Unit NewUnit(Unit.Type unitType, Player owner, int2 position)
		{
			return new Unit(unitType, owner, null, position, DiceKingdoms.Mods.ModUnitStats.ForNewUnit(unitStats, unitType, owner, null));
		}

		private Unit NewUnit(Unit.Type unitType, Deployment deployment, int2 position)
		{
			return new Unit(unitType, deployment.Owner, deployment, position, DiceKingdoms.Mods.ModUnitStats.ForNewUnit(unitStats, unitType, null, deployment));
		}

		private Unit NewUnit(Unit.Type unitType, Player owner, Deployment deployment, int2 position)
		{
			return new Unit(unitType, owner, deployment, position, DiceKingdoms.Mods.ModUnitStats.ForNewUnit(unitStats, unitType, owner, deployment));
		}

		// Lands one figure per free landing tile per tick. When every exit tile is taken, idle figures of this
		// deployment heading for an exit are removed (they are on board). When all landed figures are idle on exit
		// tiles (and nothing landed this tick), the deployment leaves with them.
		private void StepDeployment(Deployment deployment)
		{
			if (deployment.Left)
			{
				return;
			}
			bool deployed = false;
			if (deployment.NextUnDeployedType.HasValue)
			{
				int2[] deploy = deployment.Deploy;
				for (int i = 0; i < deploy.Length; i++)
				{
					Unit.Type? type = deployment.NextUnDeployedType;
					if (!type.HasValue)
					{
						break;
					}
					int2 position = deploy[i];
					if (IsFree(position))
					{
						Unit.Id id = AddUnit(NewUnit(type.GetValueOrDefault(), deployment, position));
						deployment.IncrementDeployed(type.GetValueOrDefault());
						Unit.Id? at = unitsLayer[position];
						Assert.IsTrue(at.HasValue && at.GetValueOrDefault() == id, "Unit is at its position when deploying");
						deployed = true;
					}
				}
			}
			bool exitsTaken = false;
			int2[] exit = deployment.Exit;
			bool allExitsTaken = true;
			for (int i = 0; i < exit.Length; i++)
			{
				if (!unitsLayer[exit[i]].HasValue)
				{
					allExitsTaken = false;
					break;
				}
			}
			if (allExitsTaken)
			{
				exitsTaken = true;
				for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
				{
					if (!unitExists[id])
					{
						continue;
					}
					Unit unit = units[id];
					if (unit.deployment == deployment && unit.state == Unit.State.IDLE && !Contains(exit, unit.position)
						&& Contains(exit, unit.statePosition))
					{
						RemoveUnit(id);
					}
				}
			}
			for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
			{
				if (!unitExists[id])
				{
					continue;
				}
				Unit unit = units[id];
				if (unit.deployment == deployment)
				{
					if (unit.state != Unit.State.IDLE || !Contains(exit, unit.position))
					{
						return;
					}
				}
			}
			if (deployed)
			{
				return;
			}
			if (!deployment.NextUnDeployedType.HasValue)
			{
				exitsTaken = true;
			}
			if (!exitsTaken)
			{
				return;
			}
			List<Unit.Id> survivors = new List<Unit.Id>();
			for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
			{
				if (unitExists[id] && units[id].deployment == deployment)
				{
					survivors.Add(id);
				}
			}
			deployment.Leave(survivors.ToArray());
			foreach (Unit.Id id in survivors)
			{
				RemoveUnit(id);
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

		// h = h * 397 ^ value (int wrap) over: existing units in id order (id, parry state bits, state, enter tick,
		// exit tick, state position x, y), towers (cooldown, miss state bits, position x, y), projectiles (start tick,
		// end tick, start x, y, end x, y).
		public int Hash()
		{
			int hash = 0;
			for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
			{
				if (!unitExists[id])
				{
					continue;
				}
				Unit unit = units[id];
				hash = Add(hash, id.value);
				hash = Add(hash, (int)unit.parry.State.RawValue);
				hash = Add(hash, (int)unit.state);
				hash = Add(hash, unit.stateEnterTick);
				hash = Add(hash, unit.stateExitTick);
				hash = Add(hash, unit.statePosition.x);
				hash = Add(hash, unit.statePosition.y);
			}
			foreach (Tower tower in towers)
			{
				hash = Add(hash, tower.cooldown);
				hash = Add(hash, (int)tower.miss.State.RawValue);
				hash = Add(hash, tower.position.x);
				hash = Add(hash, tower.position.y);
			}
			foreach (Projectile projectile in projectiles)
			{
				hash = Add(hash, projectile.startTick);
				hash = Add(hash, projectile.endTick);
				hash = Add(hash, projectile.startPosition.x);
				hash = Add(hash, projectile.startPosition.y);
				hash = Add(hash, projectile.endPosition.x);
				hash = Add(hash, projectile.endPosition.y);
			}
			return hash;

			static int Add(int hash, int value)
			{
				return unchecked(hash * 397 ^ value);
			}
		}

		// Landing tile: a building there takes the hit unless a unit stands on it too (then 25% building, else the
		// unit). No team check. A fireball kills, an arrow can be blocked.
		private bool StepProjectile(ref Projectile projectile)
		{
			if (Tick < projectile.endTick)
			{
				return false;
			}
			Building.Id? buildingId = buildingsLayer[projectile.endPosition];
			if (buildingId.HasValue)
			{
				if (!unitsLayer[projectile.endPosition].HasValue || random.NextInt(100) < BUILDING_PROTECT_UNIT_CHANCE_PERCENT)
				{
					if (projectile.type.BuildingDamage() >= 1)
					{
						BuildingHit(projectile.owner, buildingId.GetValueOrDefault(), projectile.type.BuildingDamage());
					}
					return true;
				}
			}
			Unit.Id? unitId = unitsLayer[projectile.endPosition];
			if (!unitId.HasValue)
			{
				return true;
			}
			Unit.Id target = unitId.GetValueOrDefault();
			Unit unit = units[target];
			if (projectile.type == Projectile.Type.FIREBALL || !unit.block.Sample(ref random))
			{
				int2 delta = projectile.endPosition - projectile.startPosition;
				float3 direction = IntMath.LengthSq(delta) < 1 ? float3.zero : math.normalize((float3)delta.X0Y());
				UnitDie(projectile.owner, target, direction);
			}
			else
			{
				UnitParry(target);
			}
			units[target] = unit;
			return true;
		}

		// Fires at the enemy in range with the best random(256) - distance^2; next shot in period-4 .. period+4 ticks.
		private void StepTower(ref Tower tower)
		{
			if (!buildingsLayer[tower.position].HasValue)
			{
				return;
			}
			if (tower.cooldown >= 1)
			{
				tower.cooldown--;
				return;
			}
			int best = int.MinValue;
			Unit? target = null;
			Player owner = Island.Owner;
			int rangeSq = IntMath.Sq(tower.specifications.range);
			for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
			{
				if (!unitExists[id])
				{
					continue;
				}
				Unit unit = units[id];
				if (Team.Same(unit.owner, owner))
				{
					continue;
				}
				int distanceSq = Projectile.DistanceSq(tower.position, unit.position);
				if (distanceSq > rangeSq)
				{
					continue;
				}
				int score = random.NextInt(IntMath.Sq(16)) - distanceSq;
				if (best <= score)
				{
					target = unit;
					best = score;
				}
			}
			if (!target.HasValue)
			{
				return;
			}
			int2 aim = ProjectileAnticipateUnitMovement(tower.position, target.GetValueOrDefault(), Projectile.Type.ARROW_TOWER);
			ShootProjectile(owner, tower.position, aim, Projectile.Type.ARROW_TOWER, ref tower.miss, tower.specifications.visualHeight);
			tower.cooldown = tower.specifications.period - 4 + random.NextInt(9);
		}

		// Where a moving target will be when the projectile lands: steps of its current move, stopping before a tile
		// blocked by one of its enemies or by a building of the defender's enemies.
		private int2 ProjectileAnticipateUnitMovement(int2 source, Unit target, Projectile.Type type)
		{
			int2 position = target.position;
			if (target.state != Unit.State.MOVE)
			{
				return position;
			}
			int2 step = target.position - target.statePosition;
			int duration = target.stateExitTick - target.stateEnterTick;
			int remaining = Tick - target.stateExitTick + type.Duration(source, target.position);
			while (remaining > 0)
			{
				remaining -= duration;
				int2 next = position + step;
				Unit.Id? unitId = unitsLayer[next];
				if (unitId.HasValue && Team.Different(units[unitId.GetValueOrDefault()].owner, target.owner))
				{
					return position;
				}
				if (buildingsLayer[next].HasValue && Team.Different(Island.Owner, target.owner))
				{
					return position;
				}
				position = next;
			}
			return position;
		}

		// A miss lands one tile off in a random direction.
		private void ShootProjectile(Player owner, int2 source, int2 target, Projectile.Type type, ref PseudoRandom miss, float visualStartHeight)
		{
			if (miss.Sample(ref random))
			{
				target += random.NextSample(GridTransform.Orientation.VALUES).Direction;
			}
			Projectile projectile = new Projectile
			{
				owner = owner,
				startPosition = source,
				endPosition = target,
				startTick = Tick,
				endTick = Tick + type.Duration(source, target),
				type = type
			};
			AddProjectile(projectile, visualStartHeight);
		}

		private void SetState(ref Unit unit, Unit.State state, int duration)
		{
			unit.state = state;
			unit.stateEnterTick = Tick;
			unit.stateExitTick = Tick + duration;
		}

		private void Idle(ref Unit unit)
		{
			unit.state = Unit.State.IDLE;
			unit.stateEnterTick = Tick;
			unit.stateExitTick = Tick + 1;
			movementLayerUpdates.Add(unit.position);
		}

		// Takes 3 ticks per straight tile, 4 per diagonal, times the tile multiplier.
		private void Move(ref Unit unit, int2 target, int movementMultiplier)
		{
			unit.state = Unit.State.MOVE;
			unit.stateEnterTick = Tick;
			unit.stateExitTick = Pathfinding.Distance(unit.position, target) * movementMultiplier + Tick;
			unit.statePosition = unit.position;
			Assert.IsFalse(unitsLayer[target].HasValue, "Target position is free.");
			unitsLayer[target] = unitsLayer[unit.position];
			unitsLayer[unit.position] = null;
			movementLayerUpdates.Add(target);
			movementLayerUpdates.Add(unit.position);
			unit.position = target;
		}

		private void Attack(ref Unit unit, int2 target)
		{
			unit.state = Unit.State.ATTACK;
			unit.stateEnterTick = Tick;
			unit.stateExitTick = unit.stats.attackPeriod + Tick;
			unit.statePosition = target;
			unit.stateUnitTarget = null;
			movementLayerUpdates.Add(unit.position);
		}

		private void Attack(ref Unit unit, Unit.Id target)
		{
			unit.state = Unit.State.ATTACK;
			unit.stateEnterTick = Tick;
			unit.stateExitTick = unit.stats.attackPeriod + Tick;
			unit.statePosition = units[target].position;
			unit.stateUnitTarget = target;
			movementLayerUpdates.Add(unit.position);
		}

		// Melee: first neighbour (EAST, NORTH, WEST, SOUTH) with an enemy unit, else an enemy-owned building. Ranged:
		// the same over SpiralGrid.Enumerate(position, range) within range. Else idle.
		private void AttackAnyOrIdle(ref Unit unit)
		{
			UnitStats.Ranged? ranged = unit.stats.rangedOpt;
			if (!ranged.HasValue)
			{
				GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
				for (int i = 0; i < orientations.Length; i++)
				{
					int2 position = unit.position + orientations[i].Direction;
					Unit.Id? unitId = unitsLayer[position];
					if (unitId.HasValue && Team.Different(units[unitId.GetValueOrDefault()].owner, unit.owner))
					{
						Attack(ref unit, unitId.GetValueOrDefault());
						return;
					}
					if (buildingsLayer[position].HasValue && Team.Different(Island.Owner, unit.owner))
					{
						Attack(ref unit, position);
						return;
					}
				}
			}
			else
			{
				int range = ranged.GetValueOrDefault().range;
				foreach (int2 position in SpiralGrid.Enumerate(unit.position, range))
				{
					if (Projectile.DistanceSq(unit.position, position) > IntMath.Sq(range))
					{
						continue;
					}
					Unit.Id? unitId = unitsLayer[position];
					if (unitId.HasValue && Team.Different(units[unitId.GetValueOrDefault()].owner, unit.owner))
					{
						Attack(ref unit, unitId.GetValueOrDefault());
						return;
					}
					if (buildingsLayer[position].HasValue && Team.Different(Island.Owner, unit.owner))
					{
						Attack(ref unit, position);
						return;
					}
				}
			}
			Idle(ref unit);
		}

		// Cost = octile distance + per-pair jitter (random from the unit id: 0..9 ranged, 0..3 melee, drawn for every
		// id). Nearest enemy if within 2 tiles, else nearest defender within agroDistance, else (soldiers of a
		// deployment) the closest target building tile (+ jitter) or the first free exit tile, else nearest enemy.
		private int2? FindTarget(Unit.Id unitId, Unit unit)
		{
			bool ranged = unit.stats.rangedOpt.hasValue;
			int jitterRange = ranged ? 10 : 4;
			Player islandOwner = Island.Owner;
			int bestEnemy = int.MaxValue;
			int bestDefender = int.MaxValue;
			int2? nearestEnemy = null;
			int2? nearestDefender = null;
			Unity.Mathematics.Random jitter = Unity.Mathematics.Random.CreateFromIndex((uint)unitId.value);
			for (Unit.Id id = Unit.Id.FIRST; id < unitExists.Count; id = id.Next)
			{
				int offset = jitter.NextInt(jitterRange);
				if (!unitExists[id])
				{
					continue;
				}
				Unit other = units[id];
				if (Team.Same(unit.owner, other.owner))
				{
					continue;
				}
				int dx = math.abs(other.position.x - unit.position.x);
				int dy = math.abs(other.position.y - unit.position.y);
				int cost = math.min(dx, dy) + offset + math.max(dx, dy) * 3;
				if (cost < bestEnemy)
				{
					nearestEnemy = other.position;
					bestEnemy = cost;
				}
				if (Team.Same(other.owner, islandOwner) && cost < bestDefender)
				{
					nearestDefender = other.position;
					bestDefender = cost;
				}
			}
			int2? goal = null;
			if (unit.type.IsSoldier())
			{
				jitter = Unity.Mathematics.Random.CreateFromIndex((uint)unitId.value);
				if (unit.deployment != null)
				{
					int bestGoal = int.MaxValue;
					int2[] targets = unit.deployment.Target;
					for (int i = 0; i < targets.Length; i++)
					{
						int2 tile = targets[i];
						int offset = jitter.NextInt(jitterRange);
						if (buildingsLayer[tile].HasValue)
						{
							int cost = Pathfinding.Distance(unit.position, tile) + offset;
							if (cost < bestGoal)
							{
								goal = tile;
								bestGoal = cost;
							}
						}
					}
				}
				if (!goal.HasValue && unit.deployment != null)
				{
					int2[] exit = unit.deployment.Exit;
					for (int i = 0; i < exit.Length; i++)
					{
						int2 tile = exit[i];
						if (!unitsLayer[tile].HasValue || i >= exit.Length - 1 || (unit.position.x == tile.x && unit.position.y == tile.y))
						{
							goal = tile;
							break;
						}
					}
				}
			}
			if (nearestEnemy.HasValue && IntMath.LengthSq(unit.position - nearestEnemy.GetValueOrDefault()) <= IntMath.Sq(2))
			{
				return nearestEnemy;
			}
			if (nearestDefender.HasValue && IntMath.LengthSq(unit.position - nearestDefender.GetValueOrDefault()) <= IntMath.Sq(unit.stats.agroDistance))
			{
				return nearestDefender;
			}
			return goal ?? nearestEnemy;
		}

		// 2 against a wall when standing on a landing tile, else 1.
		private int MeleeBuildingDamage(in Unit unit, in Building.Id buildingId)
		{
			Building? building = islandGrid.GetBuilding(buildingId);
			if (building.HasValue && building.GetValueOrDefault().type == buildingTypes.wall && deploymentWalkableLayer[unit.position] != null)
			{
				return 2;
			}
			return 1;
		}

		// Whether the unit picks a new action this tick (used to skip pathfinding for busy units).
		private bool UnitWillExitState(in Unit unit)
		{
			switch (unit.state)
			{
				case Unit.State.IDLE:
					return true;
				case Unit.State.MOVE:
					return unit.stateExitTick <= Tick + 1;
				case Unit.State.ATTACK:
					if (Tick + 1 < unit.stateExitTick)
					{
						Unit.Id? target = unit.stateUnitTarget;
						return unit.stats.rangedOpt.hasValue && target.HasValue && !unitExists[target.GetValueOrDefault()];
					}
					return true;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		// Idle: shoot a reachable distant target, else step toward the preferred direction (attacking whatever is in the
		// way). Move/attack: wait for the exit tick, then idle and decide again the same tick. The hit lands at
		// enterTick + attackDelay: priests convert, melee hit the building (25% if a unit is on it too) or the unit,
		// ranged shoot (aiming ahead of a moving unit target).
		private void StepUnit(ref Unit unit, int2 preferredDirection, int2? distantTargetOpt)
		{
			MovementLayer movementLayer = movementLayers[unit.owner];
			switch (unit.state)
			{
				case Unit.State.IDLE:
				{
					if (preferredDirection.x == 0 && preferredDirection.y == 0)
					{
						Idle(ref unit);
						return;
					}
					UnitStats.Ranged? ranged = unit.stats.rangedOpt;
					if (ranged.HasValue && distantTargetOpt.HasValue)
					{
						int2 distant = distantTargetOpt.GetValueOrDefault();
						if (IntMath.LengthSq(distant - unit.position) <= IntMath.Sq(ranged.GetValueOrDefault().range))
						{
							Unit.Id? atTarget = unitsLayer[distant];
							if (atTarget.HasValue && Team.Different(unit.owner, units[atTarget.GetValueOrDefault()].owner))
							{
								Attack(ref unit, atTarget.GetValueOrDefault());
								return;
							}
							if (movementLayer.movement[distant].type == MovementTile.Type.BREAKABLE)
							{
								Attack(ref unit, distant);
								return;
							}
						}
					}
					int2 next = unit.position + preferredDirection;
					unit.statePosition = next;
					Unit.Id? atNext = unitsLayer[next];
					if (atNext.HasValue)
					{
						if (Team.Different(unit.owner, units[atNext.GetValueOrDefault()].owner))
						{
							Attack(ref unit, atNext.GetValueOrDefault());
						}
						else
						{
							AttackAnyOrIdle(ref unit);
						}
						return;
					}
					MovementTile tile = movementLayer.movement[next];
					if (tile.type == MovementTile.Type.BREAKABLE)
					{
						Attack(ref unit, next);
						return;
					}
					if (tile.type != MovementTile.Type.PASSABLE)
					{
						AttackAnyOrIdle(ref unit);
						return;
					}
					Move(ref unit, next, tile.MovementMultiplier);
					return;
				}
				case Unit.State.MOVE:
					if (Tick < unit.stateExitTick)
					{
						return;
					}
					Idle(ref unit);
					StepUnit(ref unit, preferredDirection, distantTargetOpt);
					return;
				case Unit.State.ATTACK:
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			UnitStats.Stats stats = unit.stats;
			int hitTick = stats.attackDelay + unit.stateEnterTick;
			if (Tick < hitTick)
			{
				Unit.Id? target = unit.stateUnitTarget;
				if (stats.rangedOpt.hasValue && target.HasValue && !unitExists[target.GetValueOrDefault()])
				{
					Idle(ref unit);
					StepUnit(ref unit, preferredDirection, distantTargetOpt);
					return;
				}
			}
			if (Tick == hitTick)
			{
				if (unit.type == Unit.Type.PRIEST)
				{
					Unit.Id? converted = unitsLayer[unit.statePosition];
					if (converted.HasValue)
					{
						ConvertUnit(unit.owner, converted.GetValueOrDefault());
					}
				}
				else if (!stats.rangedOpt.hasValue)
				{
					bool hitBuilding = false;
					Building.Id? buildingId = buildingsLayer[unit.statePosition];
					if (buildingId.HasValue)
					{
						if (!unitsLayer[unit.statePosition].HasValue || random.NextInt(100) < BUILDING_PROTECT_UNIT_CHANCE_PERCENT)
						{
							Building.Id id = buildingId.GetValueOrDefault();
							BuildingHit(unit.owner, id, MeleeBuildingDamage(in unit, in id));
							hitBuilding = true;
						}
					}
					if (!hitBuilding)
					{
						Unit.Id? hit = unitsLayer[unit.statePosition];
						if (hit.HasValue)
						{
							int2 delta = unit.statePosition - unit.position;
							UnitHit(unit.owner, hit.GetValueOrDefault(), math.normalize((float3)delta.X0Y()));
						}
					}
				}
				else
				{
					Projectile.Type projectileType = stats.rangedOpt.value.projectile;
					Unit.Id? target = unit.stateUnitTarget;
					int2 aim = target.HasValue && unitExists[target.GetValueOrDefault()]
						? ProjectileAnticipateUnitMovement(unit.position, units[target.GetValueOrDefault()], projectileType)
						: unit.statePosition;
					ShootProjectile(unit.owner, unit.position, aim, projectileType, ref unit.rangedMiss, 0.5f);
				}
			}
			if (Tick < unit.stateExitTick)
			{
				return;
			}
			Idle(ref unit);
			StepUnit(ref unit, preferredDirection, distantTargetOpt);
		}
	}
}
