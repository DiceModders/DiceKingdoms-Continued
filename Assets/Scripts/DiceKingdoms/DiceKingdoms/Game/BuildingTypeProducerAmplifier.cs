using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Producer amplified by another building type (Cathedral: Churches, Windmill: Farms). Lock-step:
	// yield[resource] = active amplified on the island x amplifyFactor + distinct active amplified neighbours x bonus.
	[Serializable]
	public class BuildingTypeProducerAmplifier : BuildingTypeProducer
	{
		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Resource yieldResource;

		[SerializeField]
		private BuildingTypeName amplifiedBuildingTypeName;

		[SerializeField]
		private int amplifyFactor;

		[SerializeField]
		private int amplifyFactorProximityBonus;

		// Rebuild: dedupe buffer for neighbour ids (main thread only; the original used LINQ Distinct on buildings).
		private static readonly List<Building.Id> seenNeighbors = new List<Building.Id>(32);

		public Resource YieldResource => yieldResource;

		public int AmplifyFactor => amplifyFactor;

		public int ProximityBonus => amplifyFactorProximityBonus;

		public BuildingType AmplifiedBuildingType => buildingTypes.Get(amplifiedBuildingTypeName);

		public int AmplifiedCount(Island island)
		{
			BuildingType amplified = AmplifiedBuildingType;
			int count = 0;
			foreach (Building building in island.grid.Buildings)
			{
				if ((object)building.type == amplified && building.Active)
				{
					count++;
				}
			}
			return count;
		}

		// Distinct other buildings on the 4 sides of the footprint (same set as Distinct(Neighbors(building))).
		public int AmplifiedProximityCount(Island island, Building building)
		{
			IslandGrid grid = island.grid;
			BuildingType amplified = AmplifiedBuildingType;
			Building.Id self = building.id;
			int2[] local = building.type.localPositions;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			List<Building.Id> seen = seenNeighbors;
			seen.Clear();
			int count = 0;
			for (int i = 0; i < local.Length; i++)
			{
				int2 position = building.transform.Transform(local[i]);
				for (int o = 0; o < orientations.Length; o++)
				{
					Building.Id? idOpt = grid.BuildingAt(position + orientations[o].Direction);
					if (!idOpt.HasValue)
					{
						continue;
					}
					Building.Id id = idOpt.GetValueOrDefault();
					if (id == self || Contains(seen, id))
					{
						continue;
					}
					seen.Add(id);
					Building neighbor = grid.GetBuilding(id).GetValueOrDefault();
					if ((object)neighbor.type == amplified && neighbor.Active)
					{
						count++;
					}
				}
			}
			return count;
		}

		private static bool Contains(List<Building.Id> list, Building.Id id)
		{
			for (int i = 0; i < list.Count; i++)
			{
				if (list[i] == id)
				{
					return true;
				}
			}
			return false;
		}

		public float AverageAmplifiedProximityCount(Island island, Building[] buildings)
		{
			int sum = 0;
			for (int i = 0; i < buildings.Length; i++)
			{
				sum += AmplifiedProximityCount(island, buildings[i]);
			}
			return sum == 0 ? 0f : (float)sum / buildings.Length;
		}

		public override ResourceAmount Yield(Island island, Building building)
		{
			ResourceAmount yield = default;
			yield[yieldResource] = AmplifiedCount(island) * amplifyFactor + AmplifiedProximityCount(island, building) * amplifyFactorProximityBonus;
			// Built-in Upkeep 1.0.3: an offered Cathedral's culture x2 (the mod's Yield postfix).
			return DiceKingdoms.Mods.UpkeepFeature.AdjustYield(island, building, yield);
		}

		// Tooltip factor: (mean proximity count / amplified count) x bonus + factor, as the original computes it.
		public float AverageFactor(Island island, Building[] buildings)
		{
			// Built-in Upkeep 1.0.3: worked out again from the doubled yields (the mod's AverageFactor postfix).
			float? upkeep = DiceKingdoms.Mods.UpkeepFeature.AdjustAverageFactor(this, island, buildings);
			if (upkeep.HasValue)
			{
				return upkeep.Value;
			}
			float average = AverageAmplifiedProximityCount(island, buildings);
			return average / AmplifiedCount(island) * amplifyFactorProximityBonus + amplifyFactor;
		}
	}
}
