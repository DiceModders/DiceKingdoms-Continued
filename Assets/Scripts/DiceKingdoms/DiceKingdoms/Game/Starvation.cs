using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Food upkeep (every island, every turn): needed = active population (food), consumed = min(stored, needed) is
	// removed at once. For every missing food: one GetRandomActiveHousing draw; a found building becomes hungry 100 ms
	// later (icon 3 above its tile). Nothing (no log) when nothing is missing.
	[Serializable]
	public class Starvation : Disaster
	{
		[SerializeField]
		[Header("Visual")]
		private Transform visualPrefab;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			// Built-in Upkeep 1.0.3: towers / lighthouses pay before the houses or after this first
			// step (it runs up to the first yield or the yield break), at the same two places as in the mod.
			string upkeepAfter = DiceKingdoms.Mods.UpkeepFeature.BeforeStarvation(gameState, occurrence, this, out int upkeepTurn);
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			ResourceAmount needed = default;
			needed.food = grid.ActivePopulation;
			ResourceAmount consumed = ResourceAmount.Min(island.statistics.Storage.stored, needed);
			island.statistics.RemoveResource(consumed);
			int missing = (needed - consumed).Total;
			DiceKingdoms.Mods.UpkeepFeature.AfterStarvation(gameState, occurrence, this, upkeepAfter, upkeepTurn);
			if (missing <= 0)
			{
				yield break;
			}
			yield return 0;

			HostLog(gameState, "{0} {1} ×{2} {3}", island.Owner, this, missing, island.Owner);
			DiceKingdoms.Interface.Interface hud = gameState.@interface;
			if (hud != null && hud.Island == island)
			{
				hud.OnOnStarvation((needed.Total, consumed.Total, missing));
			}
			SummaryLog(gameState, occurrence.Target, "{0} ×{1}", this, missing);

			for (int i = 0; i < missing; i++)
			{
				Building? hungry = grid.GetRandomActiveHousing(ref random);
				if (!hungry.HasValue)
				{
					continue;
				}
				Building building = hungry.GetValueOrDefault();
				yield return 100;
				grid.DisasterAffectBuilding(this, building.id);
				SpawnVisual(visualPrefab, TilePoint(grid, building.transform.position, 3f), Quaternion.identity);
			}
			yield return 100;
		}
	}
}
