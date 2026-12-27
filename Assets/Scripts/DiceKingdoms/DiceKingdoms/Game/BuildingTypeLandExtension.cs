using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Utility;

namespace DiceKingdoms.Game
{
	// Land Camp: at the end of every harvest (host), turns up to tilesPerTurn free water tiles within range into pier,
	// spiralling out from the camp. Lock-step order: SpiralGrid(position, range x 4), first matching tiles first; tiles
	// turned earlier in the same pass count as land for the next ones.
	[Serializable]
	public class BuildingTypeLandExtension : BuildingType, IBuildingTypeUpdateOnHarvest
	{
		public int range;

		public int tilesPerTurn;

		public void ApplyHarvest(Island island, Building building)
		{
			IslandGrid grid = island.grid;
			int remaining = tilesPerTurn;
			int2 center = building.transform.position;
			int rangeSq = IntMath.Sq(range);
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			foreach (int2 position in SpiralGrid.Enumerate(center, range * 4))
			{
				if (!IsFreeWater(grid, position) || IntMath.LengthSq(position - center) > rangeSq)
				{
					continue;
				}
				bool nextToLand = false;
				for (int o = 0; o < orientations.Length; o++)
				{
					GroundTile ground = grid.Ground(position + orientations[o].Direction);
					if (ground != GroundTile.WATER && ground != GroundTile.WATER_ROCK)
					{
						nextToLand = true;
					}
				}
				if (nextToLand)
				{
					grid.BuildPier(position);
					remaining--;
					if (remaining < 1)
					{
						return;
					}
				}
			}
		}

		// Free water tiles within range (no land-neighbour check, no limit), spiral order.
		public int2[] AffectedPositions(Island island, Building building)
		{
			IslandGrid grid = island.grid;
			List<int2> positions = new List<int2>();
			int2 center = building.transform.position;
			int rangeSq = IntMath.Sq(range);
			foreach (int2 position in SpiralGrid.Enumerate(center, range * 4))
			{
				if (IsFreeWater(grid, position) && IntMath.LengthSq(position - center) <= rangeSq)
				{
					positions.Add(position);
				}
			}
			return positions.ToArray();
		}

		// Water, no building, no remains, no nature, inside the generation hard limit (checks in the original order).
		private static bool IsFreeWater(IslandGrid grid, int2 position)
		{
			return grid.Ground(position) == GroundTile.WATER && !grid.BuildingAt(position).HasValue && !grid.RemainsAt(position).HasValue && !grid.GetNature(position).HasValue && grid.generationParameters.hardLimit.IsWithin(grid.size, position);
		}
	}
}
