using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// One GetRandomBurnable draw; the building burns (fire effect over its model) and is removed 1500 ms later.
	[Serializable]
	public class Fire : Disaster
	{
		[SerializeField]
		[Header("Visual")]
		private FireVisual visualPrefab;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			Building? burnable = grid.GetRandomBurnable(ref random);
			if (!burnable.HasValue)
			{
				yield break;
			}
			Building building = burnable.GetValueOrDefault();
			yield return 0;

			Player target = occurrence.Target;
			HostLog(gameState, "{0} {1} {2} {3}", occurrence.Source, this, (building.type, target), target);
			SummaryLog(gameState, target, "{0}{1}", this, (building.type, target));
			BuildingVisual targetVisual = grid.GetBuildingVisual(building.id);
			if (targetVisual != null)
			{
				FireVisual fire = SpawnVisual(visualPrefab);
				if (fire != null)
				{
					fire.Init(building, targetVisual);
				}
			}
			yield return 1500;
			grid.FireDisaster(building.id);
			yield return 300;
		}
	}
}
