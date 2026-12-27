using System;
using System.Collections.Generic;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// Like Disease with every building that can get sick (IslandGrid.CanGetSick, id order) as candidate. RNG: shuffle,
	// cut to floor(count x percentage / 100), then (after the log) a SECOND shuffle of the kept list, which sets the
	// order the buildings fall sick in.
	[Serializable]
	public class Plague : Disaster
	{
		[Header("Visual")]
		[SerializeField]
		private Transform visualPrefab;

		[Header("Constants")]
		[SerializeField]
		private int percentageAffected;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			List<Building> affectedBuildings = new List<Building>();
			foreach (Building building in grid.Buildings)
			{
				if (grid.CanGetSick(building))
				{
					affectedBuildings.Add(building);
				}
			}
			int keep = percentageAffected * affectedBuildings.Count / 100;
			random.Shuffle(affectedBuildings);
			if (affectedBuildings.Count > keep)
			{
				affectedBuildings.RemoveRange(keep, affectedBuildings.Count - keep);
			}
			if (affectedBuildings.Count == 0)
			{
				yield break;
			}
			yield return 0;

			HostLog(gameState, "{0} {1} ×{2} {3}", occurrence.Source, this, affectedBuildings.Count, occurrence.Target);
			SummaryLog(gameState, occurrence.Target, "{0} ×{1}", this, affectedBuildings.Count);
			random.Shuffle(affectedBuildings);
			for (int i = 0; i < affectedBuildings.Count; i++)
			{
				Building building = affectedBuildings[i];
				yield return 100;
				grid.DisasterAffectBuilding(this, building.id);
				SpawnVisual(visualPrefab, TilePoint(grid, building.transform.position, 3f), Quaternion.identity);
			}
			yield return 100;
		}
	}
}
