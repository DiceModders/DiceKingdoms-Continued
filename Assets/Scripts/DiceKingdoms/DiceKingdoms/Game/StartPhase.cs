using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Start phase: runs once at match start (not in GameState.phaseOrder). Host-side end of phase: placements of
	// non-preview islands are checked again, missing start buildings are auto-placed (spiral from the centre,
	// no extra disease risk), storage is recomputed and the start resources are added.
	public class StartPhase : TurnPhase<StartData, StartIslandState>
	{
		[SerializeField]
		private ResourceAmount startResourceAmount;

		public override void Reset()
		{
		}

		protected override void ApplyChanges(Action done)
		{
			foreach (Island island in GameState.islands)
			{
				StartData data = Data(island);
				IslandGrid grid = island.grid;
				if (!data.Preview)
				{
					List<Building> placed = data.PlacedBuildings;
					for (int i = 0; i < placed.Count; i++)
					{
						Building building = placed[i];
						if (grid.CanPlaceBuilding(building))
						{
							grid.AddBuilding(building);
						}
						else
						{
							data.BuildingsToPlace.Add(building.type);
						}
					}
				}
				List<BuildingType> toPlace = data.BuildingsToPlace;
				for (int i = 0; i < toPlace.Count; i++)
				{
					Building? placeable = grid.PlaceableBuilding(toPlace[i]);
					if (placeable.HasValue)
					{
						grid.AddBuilding(placeable.Value);
					}
				}
				island.Recompute();
				island.statistics.AddResource(startResourceAmount);
			}
			done();
		}
	}
}
