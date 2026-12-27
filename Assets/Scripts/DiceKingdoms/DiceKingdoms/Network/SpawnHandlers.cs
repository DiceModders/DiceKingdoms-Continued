using DiceKingdoms.Game;
using MLAPI;
using MLAPI.Spawning;
using UnityEngine;

namespace DiceKingdoms.Network
{
	// Custom MLAPI destroy handler for the island prefab: frees the island before destroying it.
	// No custom spawn handler is registered (spawning uses MLAPI's default instantiate).
	public class SpawnHandlers : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private NetworkedObject islandPrefab;

		protected void OnEnable()
		{
			SpawnManager.RegisterCustomDestroyHandler(islandPrefab.PrefabHash, OnDestroyIsland);
		}

		private void DestroyIsland(Island island)
		{
			island.Free();
			Destroy(island.gameObject);
		}

		protected void OnDisable()
		{
			SpawnManager.RemoveCustomDestroyHandler(islandPrefab.PrefabHash);
		}

		private void OnDestroyIsland(NetworkedObject networkedObject)
		{
			DestroyIsland(networkedObject.GetComponent<Island>());
		}
	}
}
