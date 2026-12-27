using System;
using System.Collections.Generic;
using DiceKingdoms.Interface.Particles;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Target loses 1 of a random losable resource it has (one NextInt over the stored ones, losableResources order),
	// the source gains it. Particle from the target's first Castle. Nothing when the target has none of them.
	[Serializable]
	public class Robbers : Disaster
	{
		[SerializeField]
		[Header("Constants")]
		private Resource[] losableResources;

		[Header("Interface")]
		public ResourceParticle resourceParticlePrefab;

		// Filled and read without a yield in between, so sharing it between occurrences is safe.
		private readonly List<Resource> storedLosableResources = new List<Resource>();

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			ResourceAmount stored = island.statistics.Storage.stored;
			storedLosableResources.Clear();
			for (int i = 0; i < losableResources.Length; i++)
			{
				if (stored[losableResources[i]] > 0)
				{
					storedLosableResources.Add(losableResources[i]);
				}
			}
			if (storedLosableResources.Count <= 0)
			{
				yield break;
			}
			Resource resource = storedLosableResources[NextInt(ref random, storedLosableResources.Count)];
			storedLosableResources.Clear();
			yield return 0;

			HostLog(gameState, "{0} {1} {2} {3}", occurrence.Source, this, resource, occurrence.Target);
			ResourceAmount amount = default;
			amount[resource] = 1;
			island.statistics.RemoveResource(amount);
			gameState.Island(occurrence.Source).statistics.AddResource(amount);
			Building? castle = FirstCastle(island.grid);
			if (castle.HasValue)
			{
				ResourceParticle particle = SpawnVisual(resourceParticlePrefab,
					TilePoint(island.grid, castle.GetValueOrDefault().transform.position, 5f), Quaternion.identity);
				if (particle != null)
				{
					particle.Resource = resource;
				}
			}
			yield return 300;
		}
	}
}
