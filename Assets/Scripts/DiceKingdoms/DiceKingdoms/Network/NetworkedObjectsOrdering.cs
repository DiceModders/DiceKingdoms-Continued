using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using MLAPI;
using MLAPI.Spawning;
using UnityEngine;

namespace DiceKingdoms.Network
{
	// Sorts MLAPI's SpawnedObjectsList every frame so network objects are processed in a fixed
	// order: GameState, then the "Players"/"Islands" containers, then players, islands, everything else.
	public class NetworkedObjectsOrdering : MonoBehaviour
	{
		private const int PRIORITY_GAME_STATE = 1;
		private const int PRIORITY_CONTAINER = 2;
		private const int PRIORITY_PLAYER = 3;
		private const int PRIORITY_ISLAND = 4;
		private const int PRIORITY_OTHER = 5;

		private readonly Dictionary<ulong, int> priorities = new Dictionary<ulong, int>();

		private Comparison<NetworkedObject> comparison;

		protected void Update()
		{
			SpawnManager.SpawnedObjectsList.Sort(comparison ??= Compare);
		}

		// Cached per prefab hash; a destroyed object sorts last and is not cached.
		private int Priority(NetworkedObject networkedObject)
		{
			ulong prefabHash = networkedObject.PrefabHash;
			if (priorities.TryGetValue(prefabHash, out int priority))
			{
				return priority;
			}
			if (networkedObject == null)
			{
				return int.MaxValue;
			}

			if (networkedObject.GetComponent<GameState>() != null)
			{
				priority = PRIORITY_GAME_STATE;
			}
			else if (networkedObject.PrefabHashGenerator == "Players" || networkedObject.PrefabHashGenerator == "Islands")
			{
				priority = PRIORITY_CONTAINER;
			}
			else if (networkedObject.GetComponent<Player>() != null)
			{
				priority = PRIORITY_PLAYER;
			}
			else if (networkedObject.GetComponent<Island>() != null)
			{
				priority = PRIORITY_ISLAND;
			}
			else
			{
				priority = PRIORITY_OTHER;
			}

			priorities[prefabHash] = priority;
			return priority;
		}

		private int Compare(NetworkedObject lhs, NetworkedObject rhs)
		{
			return Priority(lhs) - Priority(rhs);
		}
	}
}
