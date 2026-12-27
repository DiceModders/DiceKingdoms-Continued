using System;
using System.Collections.Generic;
using DiceKingdoms.Interface.Particles;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// lost = floor(stored military x percentageLost / 100) soldiers removed one by one (particle from the first Castle).
	// Pace: speed 10, acceleration 10; after each removal wait period = 1000 / speed ms, then one NextInt(1000) draw:
	// speed += (period x acceleration + draw) / 1000. Nothing (no log) when lost is 0.
	[Serializable]
	public class Revolt : Disaster
	{
		[Header("Interface")]
		public ResourceParticle resourceParticlePrefab;

		[Header("Constants")]
		[SerializeField]
		private int percentageLost;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			int lost = island.statistics.Storage.stored.military * percentageLost / 100;
			if (lost <= 0)
			{
				yield break;
			}
			yield return 0;

			HostLog(gameState, "{0} {1} ×{2} {3}", occurrence.Source, occurrence.Disaster, lost, occurrence.Target);
			SummaryLog(gameState, occurrence.Target, "{0} ×{1}", this, lost);
			IslandGrid grid = island.grid;
			Building? castle = FirstCastle(grid);
			int speed = 10;
			int acceleration = 10;
			ResourceAmount one = default;
			one.military = 1;
			for (int i = 0; i < lost; i++)
			{
				if (castle.HasValue)
				{
					ResourceParticle particle = SpawnVisual(resourceParticlePrefab,
						TilePoint(grid, castle.GetValueOrDefault().transform.position, 5f), Quaternion.identity);
					if (particle != null)
					{
						particle.Resource = Resource.MILITARY;
					}
				}
				island.statistics.RemoveResource(one);
				int period = 1000 / speed;
				yield return period;
				speed += (period * acceleration + NextInt(ref random, 1000)) / 1000;
			}
			yield return 100;
		}
	}
}
