using System;
using System.Collections.Generic;
using DiceKingdoms.Interface.Particles;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// lost[r] = floor(stored[r] x percentageLost / 100) for every losable resource; one list entry per lost unit
	// (Resource enum order), shuffled once, then removed one by one with the Revolt pace (one NextInt(1000) draw after
	// each removal). Nothing (no log) when nothing is lost; nobody receives the resources.
	[Serializable]
	public class Pirates : Disaster
	{
		[SerializeField]
		[Header("Constants")]
		private Resource[] losableResources;

		[SerializeField]
		private int percentageLost;

		[Header("Interface")]
		public ResourceParticle resourceParticlePrefab;

		private static readonly Resource[] AllResources = (Resource[])Enum.GetValues(typeof(Resource));

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			ResourceAmount stored = island.statistics.Storage.stored;
			ResourceAmount lostAmount = ResourceAmount.ZERO;
			for (int i = 0; i < losableResources.Length; i++)
			{
				Resource resource = losableResources[i];
				lostAmount[resource] = stored[resource] * percentageLost / 100;
			}
			if (lostAmount.Total == 0)
			{
				yield break;
			}
			yield return 0;

			HostLog(gameState, "{0} {1} {2} {3}", occurrence.Source, this, lostAmount, occurrence.Target);
			SummaryLog(gameState, occurrence.Target, "{0} {1}", this, lostAmount);
			List<Resource> lost = new List<Resource>(lostAmount.Total);
			for (int r = 0; r < AllResources.Length; r++)
			{
				Resource resource = AllResources[r];
				int count = lostAmount[resource];
				for (int k = 0; k < count; k++)
				{
					lost.Add(resource);
				}
			}
			random.Shuffle(lost);
			IslandGrid grid = island.grid;
			Building? castle = FirstCastle(grid);
			int speed = 10;
			int acceleration = 10;
			for (int i = 0; i < lost.Count; i++)
			{
				Resource resource = lost[i];
				if (castle.HasValue)
				{
					ResourceParticle particle = SpawnVisual(resourceParticlePrefab,
						TilePoint(grid, castle.GetValueOrDefault().transform.position, 5f), Quaternion.identity);
					if (particle != null)
					{
						particle.Resource = resource;
					}
				}
				ResourceAmount one = default;
				one[resource] = 1;
				island.statistics.RemoveResource(one);
				int period = 1000 / speed;
				yield return period;
				speed += (acceleration * period + NextInt(ref random, 1000)) / 1000;
			}
			yield return 100;
		}
	}
}
