using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// One GetRandomHouse draw on the target; 500 ms after the effect the house becomes a Sorcerer Tower.
	[Serializable]
	public class Satanism : Disaster
	{
		[SerializeField]
		[Header("Visual")]
		private SatanismVisual visualPrefab;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			Building? found = grid.GetRandomHouse(ref random);
			if (!found.HasValue)
			{
				yield break;
			}
			Building house = found.GetValueOrDefault();
			yield return 0;

			HostLog(gameState, "{0} {1} {2}", occurrence.Source, this, occurrence.Target);
			SpawnVisual(visualPrefab, TilePoint(grid, house.transform.position, 0f), Quaternion.identity);
			yield return 500;
			grid.SatanismDisaster(house);
			// Built-in mods: Sorcerer Towers over the island's building limit burn, in this same step (ModCore 1.3.3); random is passed as a copy.
			DiceKingdoms.Mods.ModBuildingLimits.AfterSatanism(gameState, island, random);
			yield return 500;
		}
	}
}
