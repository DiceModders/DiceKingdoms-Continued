using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// One GetRandomBurnable draw on the target; tornado over the building, removed 1000 ms later.
	[Serializable]
	public class Tornado : Disaster
	{
		[Header("Visual")]
		[SerializeField]
		private TornadoVisual visualPrefab;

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
			SpawnVisual(visualPrefab, TilePoint(grid, building.transform.position, 0f), Quaternion.identity);
			yield return 1000;
			grid.FireDisaster(building.id);
			yield return 500;
		}
	}
}
