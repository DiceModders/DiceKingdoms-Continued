using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Producer that yields per neighbouring nature tile (Lumber Camp: TREE, Stone Quarry: ROCK, Fishing Ship: FISH).
	// Lock-step: yield[resource] = (distinct neighbour tiles with the nature / tilesNeeded) x (2 with DOUBLE_FISH).
	[Serializable]
	public class BuildingTypeProducerNature : BuildingTypeProducer
	{
		[SerializeField]
		private Resource yieldResource;

		[SerializeField]
		private NatureTile natureTile;

		[SerializeField]
		private int tilesNeeded;

		// Rebuild: dedupe buffer for the neighbour tiles (main thread only; the original used LINQ Distinct).
		private static readonly List<int2> seenTiles = new List<int2>(64);

		public Resource YieldResource => yieldResource;

		public NatureTile NatureTile => natureTile;

		public int TilesNeeded => tilesNeeded;

		// Distinct tiles on the 4 sides of every footprint tile that hold this building's nature.
		public int NatureNeighborsCount(Island island, Building building)
		{
			IslandGrid grid = island.grid;
			int2[] local = building.type.localPositions;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			List<int2> seen = seenTiles;
			seen.Clear();
			int count = 0;
			for (int i = 0; i < local.Length; i++)
			{
				int2 position = building.transform.Transform(local[i]);
				for (int o = 0; o < orientations.Length; o++)
				{
					int2 tile = position + orientations[o].Direction;
					if (Contains(seen, tile))
					{
						continue;
					}
					seen.Add(tile);
					NatureTile? nature = grid.GetNature(tile);
					if (nature.HasValue && nature.GetValueOrDefault() == natureTile)
					{
						count++;
					}
				}
			}
			return count;
		}

		private static bool Contains(List<int2> list, int2 value)
		{
			for (int i = 0; i < list.Count; i++)
			{
				if (list[i].Equals(value))
				{
					return true;
				}
			}
			return false;
		}

		public override ResourceAmount Yield(Island island, Building building)
		{
			int perTiles = NatureNeighborsCount(island, building) / tilesNeeded;
			ResourceAmount yield = default;
			// The modifier lookup has no side effects: skipped when it cannot change the result.
			yield[yieldResource] = perTiles == 0 ? 0 : perTiles * (BuildingTypeApplyModifierInRange.HasModifier(island, BuildingModifier.DOUBLE_FISH, building) ? 2 : 1);
			return yield;
		}

		// Mean of the total yield over the buildings (harvest producer tooltip). No empty guard, as the original.
		public float AverageYield(Island island, Building[] buildings)
		{
			int sum = 0;
			for (int i = 0; i < buildings.Length; i++)
			{
				sum += Yield(island, buildings[i]).Total;
			}
			return (float)sum / buildings.Length;
		}
	}
}
