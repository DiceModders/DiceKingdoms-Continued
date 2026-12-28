using System.Collections.Generic;
using MLAPI;
using MLAPI.Messaging;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Serialization;
using Utility;

namespace DiceKingdoms.Game
{
	// Rocks in the sea near the islands. The host places them once the islands stand and marks the tiles under them as
	// WATER_ROCK (nothing can be built there); the clients get the list when the game starts. Ships steer around them.
	public class WaterRocks : NetworkedBehaviour
	{
		public struct Instance
		{
			public int prefabIndex;

			public float3 position;

			public quaternion rotation;
		}

		// A rock reaches at most this many tiles from its middle.
		private const int REACH = 5;

		[Header("References")]
		[FormerlySerializedAs("waterRockPrefabs")]
		[SerializeField]
		private GameObject[] prefabs;

		[SerializeField]
		private LayerMask shipObstacleLayer;

		[SerializeField]
		[Header("Constants")]
		private float samplingStandardDeviation;

		[SerializeField]
		private float minimumSpacing;

		[SerializeField]
		private int maximumInstances;

		[SerializeField]
		private int maximumSamples;

		[SerializeField]
		private float boundsMargin;

		[SerializeField]
		private float waterAltitude;

		private GameState gameState;

		private Bounds[] prefabBounds;

		private List<GameObject> objects;

		private List<Instance> instances;

		protected void Awake()
		{
			gameState = FindFirstObjectByType<GameState>();
			objects = new List<GameObject>();
			instances = new List<Instance>();
			gameState.onIslandSpawned += () =>
			{
				if (IsServer)
				{
					Spawn();
				}
			};
			gameState.onStartGame += () =>
			{
				if (IsServer)
				{
					Set(instances.ToArray());
				}
			};
		}

		// The box around every prefab with a margin, from the water up.
		private void ComputeBounds()
		{
			prefabBounds = new Bounds[prefabs.Length];
			for (int i = 0; i < prefabs.Length; i++)
			{
				Bounds bounds = default;
				foreach (MeshFilter filter in prefabs[i].GetComponentsInChildren<MeshFilter>())
				{
					// Not Renderer.bounds: a prefab was never drawn.
					Bounds mesh = filter.sharedMesh.bounds;
					Matrix4x4 matrix = filter.transform.localToWorldMatrix;
					for (int c = 0; c < 8; c++)
					{
						Vector3 side = new Vector3((c & 1) * 2 - 1, (c & 2) - 1, (c & 4) / 2 - 1);
						bounds.Encapsulate(matrix.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents, side)));
					}
				}
				bounds.extents += Vector3.one * boundsMargin;
				Vector3 min = bounds.min;
				bounds.min = new Vector3(min.x, waterAltitude, min.z);
				prefabBounds[i] = bounds;
			}
		}

		private void Clear()
		{
			foreach (GameObject rock in objects)
			{
				Destroy(rock);
			}
			objects.Clear();
			instances.Clear();
		}

		[ContextMenu("Spawn")]
		private void Spawn()
		{
			Clear();
			ComputeBounds();
			Physics.SyncTransforms();
			var random = new Unity.Mathematics.Random((uint)UnityEngine.Random.Range(1, int.MaxValue));
			for (int i = 0; i < maximumSamples && instances.Count < maximumInstances; i++)
			{
				Instance instance = Sample(ref random);
				if (IsValid(instance))
				{
					Add(instance);
					ObstructIslands(instance);
				}
			}
		}

		private Instance Sample(ref Unity.Mathematics.Random random)
		{
			Instance instance = default;
			instance.prefabIndex = random.NextInt(prefabs.Length);
			float3 center = random.NextSample(gameState.islands).grid.Center;
			float x = random.NextFloatNormal(), z = random.NextFloatNormal();
			instance.position = center + (new float2(x, z) * samplingStandardDeviation).X0Y();
			instance.rotation = quaternion.RotateY(random.NextFloat(math.PI * 2f));
			return instance;
		}

		// Far enough from the other rocks, not in an island or dock, and not over land or fish.
		private bool IsValid(in Instance instance)
		{
			foreach (Instance other in instances)
			{
				if (math.distancesq(other.position, instance.position) < minimumSpacing * minimumSpacing)
				{
					return false;
				}
			}
			Bounds bounds = prefabBounds[instance.prefabIndex];
			float3 center = instance.position + math.rotate(instance.rotation, bounds.center);
			if (Physics.CheckBox(center, bounds.extents, instance.rotation, shipObstacleLayer))
			{
				return false;
			}
			foreach (Island island in gameState.islands)
			{
				foreach (int2 position in NearbyTiles(island.grid, instance))
				{
					if ((island.grid.Ground(position) != GroundTile.WATER || island.grid.GetNature(position).HasValue)
						&& Covers(instance, island.grid, position))
					{
						return false;
					}
				}
			}
			return true;
		}

		private void ObstructIslands(in Instance instance)
		{
			foreach (Island island in gameState.islands)
			{
				foreach (int2 position in NearbyTiles(island.grid, instance))
				{
					if (Covers(instance, island.grid, position))
					{
						island.grid.WaterRockObstruct(position);
					}
				}
			}
		}

		private static CombatGrid.UnsafeLayer<int>.PositionsEnumerable NearbyTiles(IslandGrid grid, in Instance instance)
		{
			float3 local = grid.transform.InverseTransformPoint(instance.position);
			int2 middle = (int2)math.round(local.xz);
			return new CombatGrid.UnsafeLayer<int>.PositionsEnumerable(middle - REACH, middle + REACH + 1);
		}

		private bool Covers(in Instance instance, IslandGrid grid, int2 position)
		{
			if (!grid.IsWithin(position))
			{
				return false;
			}
			float3 world = grid.transform.TransformPoint((float3)position.X0Y() + 0.5f);
			return prefabBounds[instance.prefabIndex].Contains(math.rotate(math.inverse(instance.rotation), world - instance.position));
		}

		private void Add(in Instance instance)
		{
			objects.Add(Instantiate(prefabs[instance.prefabIndex], instance.position, instance.rotation, transform));
			instances.Add(instance);
		}

		[ClientRPC]
		private void SetRPC(Instance[] instances)
		{
			if (!IsServer)
			{
				Set(instances);
			}
		}

		private void Set(Instance[] instances)
		{
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(SetRPC, instances);
			}
			Clear();
			foreach (Instance instance in instances)
			{
				Add(instance);
			}
		}
	}
}
