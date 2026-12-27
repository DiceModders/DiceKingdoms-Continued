using System.Collections.Generic;
using MLAPI;
using MLAPI.Messaging;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Serialization;

namespace DiceKingdoms.Game
{
	public class WaterRocks : NetworkedBehaviour
	{
		public struct Instance
		{
			public int prefabIndex;

			public float3 position;

			public quaternion rotation;
		}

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
		}

		private void ComputeBounds()
		{
		}

		private void Clear()
		{
		}

		[ContextMenu("Spawn")]
		private void Spawn()
		{
		}

		private void ObstructIslands(Instance instance)
		{
		}

		private void Add(Instance instance)
		{
		}

		[ClientRPC]
		private void SetRPC(Instance[] instances)
		{
		}

		private void Set(Instance[] instances)
		{
		}
	}
}
